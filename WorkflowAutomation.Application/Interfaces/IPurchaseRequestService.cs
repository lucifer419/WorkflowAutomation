using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IPurchaseRequestService
    {
        Task<IEnumerable<PurchaseRequest>> GetAllAsync();
        Task<int> CreateAsync(PurchaseRequestDTO request);
        Task<PurchaseRequest?> GetByIdAsync(int id);
        Task<bool> UpdateAsync(int id, PurchaseRequest request);
        Task<bool> DeleteAsync(int id);
    }
}
