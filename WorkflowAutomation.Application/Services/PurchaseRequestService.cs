using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class PurchaseRequestService : IPurchaseRequestService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMapper _mapper;

        private readonly IEventPublisher _events;
        private readonly ILogger<PurchaseRequestService> _logger;

        public PurchaseRequestService(ApplicationDbContext context, IMapper mapper,
            IEventPublisher events, ILogger<PurchaseRequestService> logger)
        {
            _context = context;
            _mapper = mapper;
            _events = events;
            _logger = logger;
        }

        // Visibility rules:
        //  Admin   -> everything
        //  Manager -> own requests + requests of direct reports (ManagerId == me)
        //  Others  -> only own requests
        private IQueryable<PurchaseRequest> Visible(int userId, string role)
        {
            var query = _context.PurchaseRequests.AsQueryable();

            if (role == "Admin") return query;

            if (role == "Manager")
            {
                return query.Where(p =>
                    p.CreatedByUserId == userId ||
                    p.User!.ManagerId == userId);
            }

            return query.Where(p => p.CreatedByUserId == userId);
        }

        public async Task<IEnumerable<PurchaseRequestResponseDTO>> GetAllAsync(int userId, string role)
        {
            var list = await Visible(userId, role)
                .Include(p => p.User)
                    .ThenInclude(u => u!.Department)
                .Include(p => p.User)
                    .ThenInclude(u => u!.Role)
                .AsNoTracking()
                .ToListAsync();
            var result = _mapper.Map<List<PurchaseRequestResponseDTO>>(list);
            await FillActionNamesAsync(result);
            return result;
        }

        public async Task<PagedResult<PurchaseRequestResponseDTO>> SearchAsync(RequestFilter filter, int userId, string role)
        {
            var query = filter.Mine
                ? _context.PurchaseRequests.Where(p => p.CreatedByUserId == userId)
                : Visible(userId, role);
            if (filter.Status != null) query = query.Where(p => p.Status == filter.Status);
            if (filter.FromDate != null) query = query.Where(p => p.CreatedDate >= filter.FromDate.Value.Date);
            if (filter.ToDate != null) query = query.Where(p => p.CreatedDate < filter.ToDate.Value.Date.AddDays(1));
            if (!string.IsNullOrWhiteSpace(filter.Name)) query = query.Where(p => p.Name!.Contains(filter.Name));

            var total = await query.CountAsync();
            var list = await query
                .Include(p => p.User).ThenInclude(u => u!.Department)
                .Include(p => p.User).ThenInclude(u => u!.Role)
                .AsNoTracking()
                .OrderByDescending(p => p.CreatedDate).ThenByDescending(p => p.Id)
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
                .ToListAsync();

            var items = _mapper.Map<List<PurchaseRequestResponseDTO>>(list);
            await FillActionNamesAsync(items);
            return new PagedResult<PurchaseRequestResponseDTO>
            {
                Items = items, Page = filter.Page, PageSize = filter.PageSize, TotalCount = total
            };
        }

        public async Task<int> CreateAsync(PurchaseRequestDTO request, int userId)
        {
            var entity = _mapper.Map<PurchaseRequest>(request);
            entity.CreatedByUserId = userId;
            await _context.PurchaseRequests.AddAsync(entity);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new PurchaseRequestCreatedEvent(entity.Id, userId, entity.Name));
            return entity.Id;
        }

        public async Task<PurchaseRequestResponseDTO?> GetByIdAsync(int id, int userId, string role)
        {
            var entity = await Visible(userId, role)
                .AsNoTracking()
                .Include(p => p.User).ThenInclude(u => u!.Department)
                .Include(p => p.User).ThenInclude(u => u!.Role)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (entity == null) return null;
            var dto = _mapper.Map<PurchaseRequestResponseDTO>(entity);
            await FillActionNamesAsync(new[] { dto });
            return dto;
        }

        public async Task<bool> UpdateAsync(int id, PurchaseRequest request, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (existing == null)
            {
                _logger.LogWarning("Update: request {RequestId} not found or not visible to user {UserId}", id, userId);
                return false;
            }

            EnsureEditable(existing, userId);

            existing.Name = request.Name;
            existing.Description = request.Description;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new PurchaseRequestUpdatedEvent(id, userId));
            return true;
        }

        public async Task<bool> CancelAsync(int id, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (existing == null) return false;

            EnsureEditable(existing, userId);

            existing.Status = RequestStatus.Cancelled;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new PurchaseRequestCancelledEvent(id, userId));
            return true;
        }

        // Only the creator can edit or cancel, and only while Pending.
        private static void EnsureEditable(PurchaseRequest request, int userId)
        {
            if (request.CreatedByUserId != userId)
                throw new InvalidOperationException("Only the creator can edit or cancel this request.");
            if (request.Status != RequestStatus.Pending)
                throw new InvalidOperationException($"Request is already {request.Status}.");
        }

        private async Task FillActionNamesAsync(IEnumerable<PurchaseRequestResponseDTO> items)
        {
            var ids = items.Where(i => i.ActionByUserId != null).Select(i => i.ActionByUserId!.Value).Distinct().ToList();
            if (ids.Count == 0) return;

            var names = await _context.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FirstName + " " + u.LastName);
            foreach (var i in items)
                if (i.ActionByUserId != null && names.TryGetValue(i.ActionByUserId.Value, out var n))
                    i.ActionByName = n;
        }

        public Task<bool> ApproveAsync(int id, int userId, string role) =>
            ActAsync(id, userId, role, RequestStatus.Approved, null);

        public Task<bool> RejectAsync(int id, string? remarks, int userId, string role) =>
            ActAsync(id, userId, role, RequestStatus.Rejected, remarks);

        // Returns false if not found / not visible. Throws InvalidOperationException for rule violations (-> 400).
        private async Task<bool> ActAsync(int id, int userId, string role, RequestStatus newStatus, string? remarks)
        {
            if (role != "Admin" && role != "Manager")
            {
                _logger.LogWarning("User {UserId} with role {Role} tried to act on request {RequestId}", userId, role, id);
                throw new InvalidOperationException("Only a Manager or Admin can act on requests.");
            }

            var request = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (request == null)
            {
                _logger.LogWarning("Action: request {RequestId} not found or not visible to user {UserId}", id, userId);
                return false;
            }

            if (role == "Manager" && request.CreatedByUserId == userId)
                throw new InvalidOperationException("You cannot approve or reject your own request.");

            if (request.Status != RequestStatus.Pending)
                throw new InvalidOperationException($"Request is already {request.Status}.");

            request.Status = newStatus;
            request.Remarks = remarks;
            request.ActionByUserId = userId;
            request.ActionDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new PurchaseRequestStatusChangedEvent(id, newStatus, userId, remarks));
            return true;
        }

        public async Task<bool> DeleteAsync(int id, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (existing == null) return false;

            _context.PurchaseRequests.Remove(existing);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new PurchaseRequestDeletedEvent(id, userId));
            return true;
        }
    }
}
