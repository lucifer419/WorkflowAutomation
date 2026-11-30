using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IPurchaseRequestService
    {
        Task<IEnumerable<PurchaseRequestResponseDTO>> GetAllAsync(int userId, string role);
        Task<int> CreateAsync(PurchaseRequestDTO request, int userId);
        Task<PurchaseRequestResponseDTO?> GetByIdAsync(int id, int userId, string role);
        Task<bool> UpdateAsync(int id, PurchaseRequest request, int userId, string role);
        Task<PagedResult<PurchaseRequestResponseDTO>> SearchAsync(RequestFilter filter, int userId, string role);
        Task<bool> CancelAsync(int id, int userId, string role);
        Task<bool> DeleteAsync(int id, int userId, string role);
        Task<bool> ApproveAsync(int id, int userId, string role);
        Task<bool> RejectAsync(int id, string? remarks, int userId, string role);
    }
}
