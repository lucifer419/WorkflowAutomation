using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Events;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    // Same rules as purchase requests:
    //  - Admin sees all, Manager sees own + direct reports, others see only own.
    //  - Only the creator can edit/cancel, and only while Pending.
    //  - Only Admin/Manager can approve/reject; a Manager cannot act on their own leave.
    // Extra leave rules: ToDate >= FromDate, and no overlap with my other Pending/Approved leave.
    public class LeaveRequestService : ILeaveRequestService
    {
        private readonly ApplicationDbContext _context;
        private readonly IEventPublisher _events;
        private readonly TimeProvider _time;
        private readonly LeaveOptions _options;

        public LeaveRequestService(ApplicationDbContext context, IEventPublisher events, TimeProvider time, LeaveOptions options)
        {
            _context = context;
            _events = events;
            _time = time;
            _options = options;
        }

        private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

        private IQueryable<LeaveRequest> Visible(int userId, string role)
        {
            var query = _context.LeaveRequests.AsQueryable();
            if (role == "Admin") return query;
            if (role == "Manager")
                return query.Where(l => l.CreatedByUserId == userId || l.User!.ManagerId == userId);
            return query.Where(l => l.CreatedByUserId == userId);
        }

        public async Task<PagedResult<LeaveRequestResponseDTO>> SearchAsync(LeaveFilter filter, int userId, string role)
        {
            var query = filter.Mine
                ? _context.LeaveRequests.Where(l => l.CreatedByUserId == userId)
                : Visible(userId, role);
            if (filter.Status != null) query = query.Where(l => l.Status == filter.Status);
            if (filter.LeaveType != null) query = query.Where(l => l.LeaveType == filter.LeaveType);
            if (filter.FromDate != null) query = query.Where(l => l.ToDate >= filter.FromDate.Value.Date);
            if (filter.ToDate != null) query = query.Where(l => l.FromDate <= filter.ToDate.Value.Date);

            var total = await query.CountAsync();
            var items = await Project(query.OrderByDescending(l => l.CreatedDate).ThenByDescending(l => l.Id))
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
                .ToListAsync();

            return new PagedResult<LeaveRequestResponseDTO>
            {
                Items = items.Select(AsUtc).ToList(), Page = filter.Page, PageSize = filter.PageSize, TotalCount = total
            };
        }

        public async Task<LeaveRequestResponseDTO?> GetByIdAsync(int id, int userId, string role)
        {
            var dto = await Project(Visible(userId, role).Where(l => l.Id == id)).FirstOrDefaultAsync();
            return dto == null ? null : AsUtc(dto);
        }

        public async Task<int> CreateAsync(LeaveRequestDTO request, int userId)
        {
            await ValidateAsync(request, userId, null);

            var entity = new LeaveRequest
            {
                CreatedByUserId = userId,
                LeaveType = request.LeaveType,
                FromDate = request.FromDate.Date,
                ToDate = request.ToDate.Date,
                Days = CountDays(request),
                Reason = request.Reason.Trim(),
                CreatedDate = UtcNow
            };
            _context.LeaveRequests.Add(entity);
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new LeaveRequestCreatedEvent(entity.Id, userId, entity.LeaveType, entity.FromDate, entity.ToDate));
            return entity.Id;
        }

        public async Task<bool> UpdateAsync(int id, LeaveRequestDTO request, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(l => l.Id == id);
            if (existing == null) return false;

            EnsureEditable(existing, userId);
            await ValidateAsync(request, userId, id);

            existing.LeaveType = request.LeaveType;
            existing.FromDate = request.FromDate.Date;
            existing.ToDate = request.ToDate.Date;
            existing.Days = CountDays(request);
            existing.Reason = request.Reason.Trim();
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new LeaveRequestUpdatedEvent(id, userId));
            return true;
        }

        public async Task<bool> CancelAsync(int id, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(l => l.Id == id);
            if (existing == null) return false;

            EnsureEditable(existing, userId);

            existing.Status = RequestStatus.Cancelled;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new LeaveRequestCancelledEvent(id, userId));
            return true;
        }

        public Task<bool> ApproveAsync(int id, int userId, string role) =>
            ActAsync(id, userId, role, RequestStatus.Approved, null);

        public Task<bool> RejectAsync(int id, string? remarks, int userId, string role) =>
            ActAsync(id, userId, role, RequestStatus.Rejected, remarks);

        private async Task<bool> ActAsync(int id, int userId, string role, RequestStatus newStatus, string? remarks)
        {
            if (role != "Admin" && role != "Manager")
                throw new InvalidOperationException("Only a Manager or Admin can act on leave requests.");

            var leave = await Visible(userId, role).FirstOrDefaultAsync(l => l.Id == id);
            if (leave == null) return false;

            if (role == "Manager" && leave.CreatedByUserId == userId)
                throw new InvalidOperationException("You cannot approve or reject your own leave request.");
            if (leave.Status != RequestStatus.Pending)
                throw new InvalidOperationException($"Leave request is already {leave.Status}.");

            leave.Status = newStatus;
            leave.Remarks = remarks;
            leave.ActionByUserId = userId;
            leave.ActionDate = UtcNow;
            await _context.SaveChangesAsync();
            await _events.PublishAsync(new LeaveRequestStatusChangedEvent(id, newStatus, userId, remarks));
            return true;
        }

        // ---------- Balance ----------

        // My leave balance for a calendar year (default: current IST year).
        // Approved and Pending leaves are counted (Pending too, so the user cannot plan more than the quota).
        // Only the days inside the year are counted (a leave from 30 Dec to 2 Jan counts 2 days in each year).
        public async Task<LeaveBalanceSummaryDTO> GetBalanceAsync(int userId, int? year)
        {
            var y = year ?? UtcNow.AddHours(5.5).Year;
            if (y < 2000 || y > 2100)
                throw new InvalidOperationException("Invalid year.");

            var yearStart = new DateTime(y, 1, 1);
            var yearEnd = new DateTime(y, 12, 31);
            var leaves = await _context.LeaveRequests.AsNoTracking()
                .Where(l => l.CreatedByUserId == userId &&
                            (l.Status == RequestStatus.Approved || l.Status == RequestStatus.Pending) &&
                            l.FromDate <= yearEnd && l.ToDate >= yearStart)
                .ToListAsync();

            var balances = Enum.GetValues<LeaveType>().Select(type =>
            {
                int DaysWithStatus(RequestStatus status) => leaves
                    .Where(l => l.LeaveType == type && l.Status == status)
                    .Sum(l => ((l.ToDate < yearEnd ? l.ToDate : yearEnd) - (l.FromDate > yearStart ? l.FromDate : yearStart)).Days + 1);

                var approved = DaysWithStatus(RequestStatus.Approved);
                var pending = DaysWithStatus(RequestStatus.Pending);
                int? quota = _options.YearlyQuota.TryGetValue(type.ToString(), out var q) ? q : null;
                return new LeaveBalanceDTO
                {
                    LeaveType = type,
                    Quota = quota,
                    Approved = approved,
                    Pending = pending,
                    Remaining = quota == null ? null : quota - approved - pending
                };
            }).ToList();

            return new LeaveBalanceSummaryDTO { Year = y, Balances = balances };
        }

        // ---------- Helpers ----------

        private async Task ValidateAsync(LeaveRequestDTO request, int userId, int? excludeId)
        {
            if (!Enum.IsDefined(request.LeaveType))
                throw new InvalidOperationException("Invalid leave type.");
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new InvalidOperationException("Reason is required.");
            if (request.FromDate == default || request.ToDate == default)
                throw new InvalidOperationException("From date and to date are required.");
            if (request.ToDate.Date < request.FromDate.Date)
                throw new InvalidOperationException("To date must be on or after from date.");

            var from = request.FromDate.Date;
            var to = request.ToDate.Date;
            var overlaps = await _context.LeaveRequests.AnyAsync(l =>
                l.CreatedByUserId == userId &&
                l.Id != excludeId &&
                (l.Status == RequestStatus.Pending || l.Status == RequestStatus.Approved) &&
                l.FromDate <= to && l.ToDate >= from);
            if (overlaps)
                throw new InvalidOperationException("You already have a leave request for these dates.");
        }

        private static void EnsureEditable(LeaveRequest leave, int userId)
        {
            if (leave.CreatedByUserId != userId)
                throw new InvalidOperationException("Only the creator can edit or cancel this leave request.");
            if (leave.Status != RequestStatus.Pending)
                throw new InvalidOperationException($"Leave request is already {leave.Status}.");
        }

        // Both days included: 1st to 3rd = 3 days.
        private static int CountDays(LeaveRequestDTO request) => (request.ToDate.Date - request.FromDate.Date).Days + 1;

        private IQueryable<LeaveRequestResponseDTO> Project(IQueryable<LeaveRequest> query) =>
            query.Select(l => new LeaveRequestResponseDTO
            {
                Id = l.Id,
                LeaveType = l.LeaveType,
                FromDate = l.FromDate,
                ToDate = l.ToDate,
                Days = l.Days,
                Reason = l.Reason,
                Status = l.Status,
                Remarks = l.Remarks,
                CreatedByUserId = l.CreatedByUserId,
                CreatedByName = l.User!.FirstName + " " + l.User.LastName,
                ActionByUserId = l.ActionByUserId,
                ActionByName = _context.Users.Where(u => u.Id == l.ActionByUserId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault(),
                ActionDate = l.ActionDate,
                CreatedDate = l.CreatedDate
            });

        private static LeaveRequestResponseDTO AsUtc(LeaveRequestResponseDTO d)
        {
            d.CreatedDate = DateTime.SpecifyKind(d.CreatedDate, DateTimeKind.Utc);
            d.ActionDate = d.ActionDate == null ? null : DateTime.SpecifyKind(d.ActionDate.Value, DateTimeKind.Utc);
            return d;
        }
    }
}
