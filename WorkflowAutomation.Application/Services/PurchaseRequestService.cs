using AutoMapper;
using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class PurchaseRequestService : IPurchaseRequestService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMapper _mapper;

        public PurchaseRequestService(ApplicationDbContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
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
            return _mapper.Map<IEnumerable<PurchaseRequestResponseDTO>>(list);
        }

        public async Task<int> CreateAsync(PurchaseRequestDTO request, int userId)
        {
            var entity = _mapper.Map<PurchaseRequest>(request);
            entity.CreatedByUserId = userId;
            await _context.PurchaseRequests.AddAsync(entity);
            await _context.SaveChangesAsync();
            return entity.Id;
        }

        public async Task<PurchaseRequestResponseDTO?> GetByIdAsync(int id, int userId, string role)
        {
            var entity = await Visible(userId, role)
                .AsNoTracking()
                .Include(p => p.User).ThenInclude(u => u!.Department)
                .Include(p => p.User).ThenInclude(u => u!.Role)
                .FirstOrDefaultAsync(x => x.Id == id);
            return entity == null ? null : _mapper.Map<PurchaseRequestResponseDTO>(entity);
        }

        public async Task<bool> UpdateAsync(int id, PurchaseRequest request, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (existing == null) return false;

            existing.Name = request.Name;
            existing.Description = request.Description;
            await _context.SaveChangesAsync();
            return true;
        }

        public Task<bool> ApproveAsync(int id, int userId, string role) =>
            ActAsync(id, userId, role, RequestStatus.Approved, null);

        public Task<bool> RejectAsync(int id, string? remarks, int userId, string role) =>
            ActAsync(id, userId, role, RequestStatus.Rejected, remarks);

        // Returns false if not found / not visible. Throws InvalidOperationException for rule violations (-> 400).
        private async Task<bool> ActAsync(int id, int userId, string role, RequestStatus newStatus, string? remarks)
        {
            if (role != "Admin" && role != "Manager")
                throw new InvalidOperationException("Only a Manager or Admin can act on requests.");

            var request = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (request == null) return false;

            if (role == "Manager" && request.CreatedByUserId == userId)
                throw new InvalidOperationException("You cannot approve or reject your own request.");

            if (request.Status != RequestStatus.Pending)
                throw new InvalidOperationException($"Request is already {request.Status}.");

            request.Status = newStatus;
            request.Remarks = remarks;
            request.ActionByUserId = userId;
            request.ActionDate = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteAsync(int id, int userId, string role)
        {
            var existing = await Visible(userId, role).FirstOrDefaultAsync(x => x.Id == id);
            if (existing == null) return false;

            _context.PurchaseRequests.Remove(existing);
            await _context.SaveChangesAsync();
            return true;
        }
    }
}
