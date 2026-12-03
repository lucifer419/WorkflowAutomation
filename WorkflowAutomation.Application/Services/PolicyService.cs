using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Application.Mcp;
using WorkflowAutomation.Application.Services.ChatBot;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Services
{
    public class PolicyService : IPolicyService
    {
        private readonly ApplicationDbContext _context;
        private readonly IEventPublisher _events;
        private readonly IOllamaClient _ollama;
        private readonly IPolicyVectorStore _vectors;
        private readonly RagOptions _options;
        private readonly TimeProvider _time;
        // Chat helpers (Services/ChatBot/). Created here so this class keeps one constructor.
        private readonly ChatRouter _router;
        private readonly PolicyAnswerer _policy;
        private readonly DataAnswerer _data;
        private readonly ChatActions _actions;

        public PolicyService(ApplicationDbContext context, IEventPublisher events, IOllamaClient ollama,
            IPolicyVectorStore vectors, RagOptions options, TimeProvider time, IMcpToolRegistry tools)
        {
            _context = context;
            _events = events;
            _ollama = ollama;
            _vectors = vectors;
            _options = options;
            _time = time;
            _router = new ChatRouter(ollama);
            _policy = new PolicyAnswerer(context, ollama, vectors, options);
            _data = new DataAnswerer(ollama, tools, time);
            _actions = new ChatActions(ollama, tools, time);
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        // ---------- Documents ----------

        public async Task<PolicyDocumentDTO> UploadAsync(int userId, Stream content, string fileName, long length)
        {
            var bytes = await ReadPdfAsync(content, fileName, length);
            var (pageCount, chunks) = await BuildChunksAsync(bytes);

            var storedName = await SaveFileAsync(bytes);
            var doc = new PolicyDocument
            {
                Title = Path.GetFileNameWithoutExtension(fileName),
                FileName = Path.GetFileName(fileName),
                StoredFileName = storedName,
                PageCount = pageCount,
                ChunkCount = chunks.Count,
                UploadedByUserId = userId,
                UploadedAt = UtcNow,
                IndexedAt = UtcNow
            };
            _context.PolicyDocuments.Add(doc);
            await _context.SaveChangesAsync();

            try
            {
                await _vectors.ReplaceChunksAsync(doc.Id, chunks);
            }
            catch
            {
                // Keep SQL Server, disk and the vector store in sync.
                _context.PolicyDocuments.Remove(doc);
                await _context.SaveChangesAsync();
                DeleteFile(storedName);
                throw;
            }

            await _events.PublishAsync(new PolicyUploadedEvent(doc.Id, doc.Title, userId));
            return await GetDtoAsync(doc.Id);
        }

        public async Task<PolicyDocumentDTO> ReplaceAsync(int id, int userId, Stream content, string fileName, long length)
        {
            var doc = await FindAsync(id);
            var bytes = await ReadPdfAsync(content, fileName, length);
            var (pageCount, chunks) = await BuildChunksAsync(bytes);

            var storedName = await SaveFileAsync(bytes);
            try
            {
                await _vectors.ReplaceChunksAsync(doc.Id, chunks);
            }
            catch
            {
                DeleteFile(storedName);
                throw;
            }

            var oldStoredName = doc.StoredFileName;
            doc.Title = Path.GetFileNameWithoutExtension(fileName);
            doc.FileName = Path.GetFileName(fileName);
            doc.StoredFileName = storedName;
            doc.PageCount = pageCount;
            doc.ChunkCount = chunks.Count;
            doc.IndexedAt = UtcNow;
            await _context.SaveChangesAsync();
            DeleteFile(oldStoredName);

            await _events.PublishAsync(new PolicyReindexedEvent(doc.Id, true, userId));
            return await GetDtoAsync(doc.Id);
        }

        public async Task<PolicyDocumentDTO> ReindexAsync(int id, int userId)
        {
            var doc = await FindAsync(id);
            var path = FilePath(doc.StoredFileName);
            if (!File.Exists(path))
                throw new InvalidOperationException("Policy file is missing. Upload it again.");

            var (pageCount, chunks) = await BuildChunksAsync(await File.ReadAllBytesAsync(path));
            await _vectors.ReplaceChunksAsync(doc.Id, chunks);

            doc.PageCount = pageCount;
            doc.ChunkCount = chunks.Count;
            doc.IndexedAt = UtcNow;
            await _context.SaveChangesAsync();

            await _events.PublishAsync(new PolicyReindexedEvent(doc.Id, false, userId));
            return await GetDtoAsync(doc.Id);
        }

        public async Task DeleteAsync(int id, int userId)
        {
            var doc = await FindAsync(id);
            await _vectors.DeleteDocumentAsync(doc.Id);
            _context.PolicyDocuments.Remove(doc);
            await _context.SaveChangesAsync();
            DeleteFile(doc.StoredFileName);
            await _events.PublishAsync(new PolicyDeletedEvent(doc.Id, doc.Title, userId));
        }

        public async Task<PagedResult<PolicyDocumentDTO>> SearchAsync(PolicyFilter filter)
        {
            var q = _context.PolicyDocuments.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(filter.Search))
                q = q.Where(d => d.Title.Contains(filter.Search) || d.FileName.Contains(filter.Search));

            var total = await q.CountAsync();
            var items = await Project(q.OrderByDescending(d => d.UploadedAt))
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
                .ToListAsync();

            return new PagedResult<PolicyDocumentDTO>
            {
                Items = items.Select(AsUtc).ToList(), Page = filter.Page, PageSize = filter.PageSize, TotalCount = total
            };
        }

        public async Task<PolicyFileDTO> GetFileAsync(int id)
        {
            var doc = await FindAsync(id);
            var path = FilePath(doc.StoredFileName);
            if (!File.Exists(path))
                throw new InvalidOperationException("Policy file is missing.");
            return new PolicyFileDTO { Path = path, FileName = doc.FileName };
        }

        // ---------- Chat ----------

        public async Task<PolicyAnswerDTO> AskAsync(int userId, string role, AskPolicyRequest request)
        {
            var question = request.Question?.Trim() ?? string.Empty;
            if (question.Length == 0)
                throw new InvalidOperationException("Question is required.");
            if (question.Length > 2000)
                throw new InvalidOperationException("Question must be 2000 characters or fewer.");

            PolicyChat chat;
            List<PolicyChatMessage> history;
            if (request.ChatId != null)
            {
                chat = await _context.PolicyChats.FirstOrDefaultAsync(c => c.Id == request.ChatId && c.UserId == userId)
                    ?? throw new InvalidOperationException("Chat not found.");
                history = await _context.PolicyChatMessages.AsNoTracking()
                    .Where(m => m.ChatId == chat.Id)
                    .OrderByDescending(m => m.Id).Take(_options.HistoryMessages)
                    .OrderBy(m => m.Id)
                    .ToListAsync();
            }
            else
            {
                chat = new PolicyChat
                {
                    UserId = userId,
                    Title = question.Length > 200 ? question[..200] : question,
                    CreatedAt = UtcNow
                };
                _context.PolicyChats.Add(chat);
                history = new();
            }

            var reply = await ReplyAsync(chat, question, history, new McpUser(userId, role));
            chat.PendingAction = reply.PendingAction;

            var now = UtcNow;
            chat.UpdatedAt = now;
            chat.Messages.Add(new PolicyChatMessage { Role = "user", Content = question, CreatedAt = now });
            chat.Messages.Add(new PolicyChatMessage
            {
                Role = "assistant",
                Content = reply.Answer,
                Sources = JsonSerializer.Serialize(reply.Sources),
                CreatedAt = now
            });
            await _context.SaveChangesAsync();

            return new PolicyAnswerDTO { ChatId = chat.Id, Answer = reply.Answer, Sources = reply.Sources };
        }

        public async Task<PagedResult<PolicyChatDTO>> GetChatsAsync(int userId, PageQuery query)
        {
            var q = _context.PolicyChats.AsNoTracking().Where(c => c.UserId == userId);
            var total = await q.CountAsync();
            var items = await q.OrderByDescending(c => c.UpdatedAt)
                .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
                .Select(c => new PolicyChatDTO { Id = c.Id, Title = c.Title, CreatedAt = c.CreatedAt, UpdatedAt = c.UpdatedAt })
                .ToListAsync();

            foreach (var c in items)
            {
                c.CreatedAt = DateTime.SpecifyKind(c.CreatedAt, DateTimeKind.Utc);
                c.UpdatedAt = DateTime.SpecifyKind(c.UpdatedAt, DateTimeKind.Utc);
            }
            return new PagedResult<PolicyChatDTO> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
        }

        public async Task<List<PolicyChatMessageDTO>> GetChatMessagesAsync(int userId, int chatId)
        {
            if (!await _context.PolicyChats.AnyAsync(c => c.Id == chatId && c.UserId == userId))
                throw new InvalidOperationException("Chat not found.");

            var messages = await _context.PolicyChatMessages.AsNoTracking()
                .Where(m => m.ChatId == chatId).OrderBy(m => m.Id).ToListAsync();

            return messages.Select(m => new PolicyChatMessageDTO
            {
                Id = m.Id,
                Role = m.Role,
                Content = m.Content,
                Sources = m.Sources == null ? new() : JsonSerializer.Deserialize<List<PolicySourceDTO>>(m.Sources) ?? new(),
                CreatedAt = DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc)
            }).ToList();
        }

        public async Task DeleteChatAsync(int userId, int chatId)
        {
            var chat = await _context.PolicyChats.FirstOrDefaultAsync(c => c.Id == chatId && c.UserId == userId)
                ?? throw new InvalidOperationException("Chat not found.");
            _context.PolicyChats.Remove(chat);
            await _context.SaveChangesAsync();
        }

        // One user message -> one bot reply. READ THIS METHOD FIRST: it is the whole chat flow.
        // The helpers live in Services/ChatBot/:
        //   ChatChecks     - simple text rules (yes/no, small talk, "did the user really ask for this?")
        //   ChatRouter     - POLICY or DATA question?
        //   PolicyAnswerer - search the policy PDFs (RAG) and answer from them
        //   DataAnswerer   - answer with the MCP tools (my leaves, balance, apply leave...)
        //   ChatActions    - tools that change data: ask for details, then "yes/no", then run
        private async Task<ChatReply> ReplyAsync(PolicyChat chat, string question, List<PolicyChatMessage> history, McpUser user)
        {
            // 1. Was the bot waiting for "yes/no" or for missing details?
            if (chat.PendingAction != null)
            {
                var pending = JsonDocument.Parse(chat.PendingAction).RootElement.Clone();
                var kind = pending.TryGetProperty("kind", out var k) ? k.GetString() : "confirm";

                if (ChatChecks.IsNo(question))
                    return new ChatReply("Okay, cancelled. Nothing was changed.", new());
                if (kind == "confirm" && ChatChecks.IsYes(question))
                    return new ChatReply(await _actions.RunAsync(pending, user), new());
                if (kind == "details" && ChatChecks.IsDetailsReply(question) && pending.TryGetProperty("text", out var earlierText))
                {
                    var allText = earlierText.GetString() + "\n" + question;
                    var filled = await _actions.FillDetailsAsync(pending.GetProperty("name").GetString() ?? "", allText, user);
                    if (filled != null)
                        return filled;
                }
                // Anything else: the waiting action is dropped and this is a normal new question.
            }

            // 2. "hi", "thanks" -> fixed reply (no search, no sources).
            if (ChatChecks.IsSmallTalk(question))
                return new ChatReply(ChatChecks.SmallTalkAnswer, new());

            // 3. DATA question (my records / an action) -> MCP tools.
            if (await _router.IsDataQuestionAsync(question))
                return await _data.AnswerAsync(question, user, await _policy.SearchAsync(question));

            // 4. POLICY question -> fix spelling for the search only, then answer from the policy PDFs.
            var found = await _policy.SearchAsync(await _policy.FixSpellingAsync(question));
            return await _policy.AnswerAsync(question, found, history);
        }

        // ---------- Helpers ----------

        private async Task<byte[]> ReadPdfAsync(Stream content, string fileName, long length)
        {
            if (length == 0)
                throw new InvalidOperationException("File is required.");
            if (!string.Equals(Path.GetExtension(fileName), ".pdf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only PDF files are allowed.");
            if (length > _options.MaxFileSizeMb * 1024L * 1024L)
                throw new InvalidOperationException($"PDF must be {_options.MaxFileSizeMb} MB or smaller.");

            using var ms = new MemoryStream();
            await content.CopyToAsync(ms);
            return ms.ToArray();
        }

        // Extracts text per page, splits it into overlapping chunks and embeds them.
        private async Task<(int PageCount, List<PolicyChunk> Chunks)> BuildChunksAsync(byte[] pdf)
        {
            var pieces = new List<(int Page, string Text)>();
            int pageCount;
            try
            {
                using var document = PdfDocument.Open(pdf);
                pageCount = document.NumberOfPages;
                foreach (var page in document.GetPages())
                {
                    var text = Regex.Replace(ContentOrderTextExtractor.GetText(page), @"\s+", " ").Trim();
                    foreach (var chunk in SplitText(text, _options.ChunkSize, _options.ChunkOverlap))
                        pieces.Add((page.Number, chunk));
                }
            }
            catch (Exception ex) when (ex is not InvalidOperationException)
            {
                throw new InvalidOperationException("The file is not a valid PDF.");
            }

            if (pieces.Count == 0)
                throw new InvalidOperationException("No text found in the PDF (scanned PDFs are not supported).");

            // The prefix is only for the embedding; the stored chunk text stays clean.
            var embeddings = await _ollama.EmbedAsync(pieces.Select(p => _options.DocumentPrefix + p.Text).ToList());
            var chunks = pieces.Select((p, i) => new PolicyChunk(p.Page, i, p.Text, embeddings[i])).ToList();
            return (pageCount, chunks);
        }

        public static IEnumerable<string> SplitText(string text, int size, int overlap)
        {
            var start = 0;
            while (start < text.Length)
            {
                var end = Math.Min(start + size, text.Length);
                if (end < text.Length)
                {
                    var space = text.LastIndexOf(' ', end, end - start);
                    if (space > start + size / 2) end = space;
                }
                var chunk = text[start..end].Trim();
                if (chunk.Length > 0) yield return chunk;
                if (end >= text.Length) break;
                start = Math.Max(end - overlap, start + 1);
            }
        }

        private async Task<string> SaveFileAsync(byte[] bytes)
        {
            Directory.CreateDirectory(_options.StoragePath);
            var name = $"{Guid.NewGuid():N}.pdf";
            await File.WriteAllBytesAsync(FilePath(name), bytes);
            return name;
        }

        private string FilePath(string storedName) => Path.Combine(_options.StoragePath, storedName);

        private void DeleteFile(string storedName)
        {
            var path = FilePath(storedName);
            if (File.Exists(path)) File.Delete(path);
        }

        private async Task<PolicyDocument> FindAsync(int id) =>
            await _context.PolicyDocuments.FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new InvalidOperationException("Policy document not found.");

        private async Task<PolicyDocumentDTO> GetDtoAsync(int id) =>
            AsUtc(await Project(_context.PolicyDocuments.AsNoTracking().Where(d => d.Id == id)).FirstAsync());

        private static IQueryable<PolicyDocumentDTO> Project(IQueryable<PolicyDocument> q) =>
            q.Select(d => new PolicyDocumentDTO
            {
                Id = d.Id,
                Title = d.Title,
                FileName = d.FileName,
                PageCount = d.PageCount,
                ChunkCount = d.ChunkCount,
                UploadedByName = d.UploadedBy.FirstName + " " + d.UploadedBy.LastName,
                UploadedAt = d.UploadedAt,
                IndexedAt = d.IndexedAt
            });

        private static PolicyDocumentDTO AsUtc(PolicyDocumentDTO d)
        {
            d.UploadedAt = DateTime.SpecifyKind(d.UploadedAt, DateTimeKind.Utc);
            d.IndexedAt = d.IndexedAt == null ? null : DateTime.SpecifyKind(d.IndexedAt.Value, DateTimeKind.Utc);
            return d;
        }
    }
}
