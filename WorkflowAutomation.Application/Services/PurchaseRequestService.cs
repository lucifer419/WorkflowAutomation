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

        public async Task<IEnumerable<PurchaseRequest>> GetAllAsync()
        {
            return await _context.PurchaseRequests
                .Include(p => p.User)
                    .ThenInclude(u => u.Department)
                .Include(p => p.User)
                    .ThenInclude(u => u.Role)
                .ToListAsync();

        }
        public async Task<int> CreateAsync(PurchaseRequestDTO request)
        {
            try
            {
                var entity = _mapper.Map<PurchaseRequest>(request);
                entity.CreatedByUserId = 52;
                await _context.PurchaseRequests.AddAsync(entity);

                await _context.SaveChangesAsync();
                return entity.Id;
            }
            catch (Exception ex) { }
            return 0;
        }

        public async Task<PurchaseRequest?> GetByIdAsync(int id)
        {
            return await _context.PurchaseRequests
                .FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task<bool> UpdateAsync(int id, PurchaseRequest request)
        {
            var existingRequest = await _context.PurchaseRequests
                .FirstOrDefaultAsync(x => x.Id == id);

            if (existingRequest == null)
                return false;

            existingRequest.Name = request.Name;
            existingRequest.Description = request.Description;

            await _context.SaveChangesAsync();

            return true;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var request = await _context.PurchaseRequests
                .FirstOrDefaultAsync(x => x.Id == id);

            if (request == null)
                return false;

            _context.PurchaseRequests.Remove(request);
            await _context.SaveChangesAsync();

            return true;
        }
    }
}
