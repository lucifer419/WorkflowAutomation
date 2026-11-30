using Npgsql;
using NpgsqlTypes;

namespace WorkflowAutomation.Infrastructure.Rag
{
    public record PolicyChunk(int Page, int ChunkIndex, string Content, float[] Embedding);

    public record PolicyChunkMatch(int DocumentId, int Page, string Content, double Distance);

    public interface IPolicyVectorStore
    {
        // Deletes the document's old chunks and inserts the new ones in one transaction.
        Task ReplaceChunksAsync(int documentId, IReadOnlyList<PolicyChunk> chunks, CancellationToken ct = default);
        Task DeleteDocumentAsync(int documentId, CancellationToken ct = default);
        Task<List<PolicyChunkMatch>> SearchAsync(float[] embedding, int topK, CancellationToken ct = default);
    }

    // PostgreSQL + pgvector (ConnectionStrings:VectorDb). Table is created on first use.
    public class PgPolicyVectorStore : IPolicyVectorStore
    {
        private const string Schema = """
            CREATE EXTENSION IF NOT EXISTS vector;
            CREATE TABLE IF NOT EXISTS policy_chunks (
                id bigserial PRIMARY KEY,
                document_id int NOT NULL,
                page int NOT NULL,
                chunk_index int NOT NULL,
                content text NOT NULL,
                embedding vector NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_policy_chunks_document_id ON policy_chunks (document_id);
            """;

        private readonly NpgsqlDataSource _dataSource;
        private readonly SemaphoreSlim _initLock = new(1, 1);
        private bool _initialized;

        public PgPolicyVectorStore(NpgsqlDataSource dataSource)
        {
            _dataSource = dataSource;
        }

        public async Task ReplaceChunksAsync(int documentId, IReadOnlyList<PolicyChunk> chunks, CancellationToken ct = default)
        {
            await EnsureSchemaAsync(ct);
            await using var conn = await _dataSource.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            await using (var delete = new NpgsqlCommand("DELETE FROM policy_chunks WHERE document_id = @doc", conn, tx))
            {
                delete.Parameters.AddWithValue("doc", documentId);
                await delete.ExecuteNonQueryAsync(ct);
            }

            foreach (var chunk in chunks)
            {
                await using var insert = new NpgsqlCommand(
                    "INSERT INTO policy_chunks (document_id, page, chunk_index, content, embedding) VALUES (@doc, @page, @idx, @content, @emb::real[]::vector)",
                    conn, tx);
                insert.Parameters.AddWithValue("doc", documentId);
                insert.Parameters.AddWithValue("page", chunk.Page);
                insert.Parameters.AddWithValue("idx", chunk.ChunkIndex);
                insert.Parameters.AddWithValue("content", chunk.Content);
                insert.Parameters.Add(new NpgsqlParameter("emb", NpgsqlDbType.Array | NpgsqlDbType.Real) { Value = chunk.Embedding });
                await insert.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
        }

        public async Task DeleteDocumentAsync(int documentId, CancellationToken ct = default)
        {
            await EnsureSchemaAsync(ct);
            await using var cmd = _dataSource.CreateCommand("DELETE FROM policy_chunks WHERE document_id = @doc");
            cmd.Parameters.AddWithValue("doc", documentId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        public async Task<List<PolicyChunkMatch>> SearchAsync(float[] embedding, int topK, CancellationToken ct = default)
        {
            await EnsureSchemaAsync(ct);
            await using var cmd = _dataSource.CreateCommand("""
                SELECT document_id, page, content, embedding <=> @emb::real[]::vector AS distance
                FROM policy_chunks
                ORDER BY distance
                LIMIT @k
                """);
            cmd.Parameters.Add(new NpgsqlParameter("emb", NpgsqlDbType.Array | NpgsqlDbType.Real) { Value = embedding });
            cmd.Parameters.AddWithValue("k", topK);

            var result = new List<PolicyChunkMatch>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                result.Add(new PolicyChunkMatch(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2), reader.GetDouble(3)));
            return result;
        }

        private async Task EnsureSchemaAsync(CancellationToken ct)
        {
            if (_initialized) return;
            await _initLock.WaitAsync(ct);
            try
            {
                if (_initialized) return;
                await using var cmd = _dataSource.CreateCommand(Schema);
                await cmd.ExecuteNonQueryAsync(ct);
                _initialized = true;
            }
            finally
            {
                _initLock.Release();
            }
        }
    }
}
