using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface ILeaveRequestService
    {
        Task<PagedResult<LeaveRequestResponseDTO>> SearchAsync(LeaveFilter filter, int userId, string role);
        Task<LeaveRequestResponseDTO?> GetByIdAsync(int id, int userId, string role);
        Task<int> CreateAsync(LeaveRequestDTO request, int userId);
        Task<bool> UpdateAsync(int id, LeaveRequestDTO request, int userId, string role);
        Task<bool> CancelAsync(int id, int userId, string role);
        Task<bool> ApproveAsync(int id, int userId, string role);
        Task<bool> RejectAsync(int id, string? remarks, int userId, string role);
        Task<LeaveBalanceSummaryDTO> GetBalanceAsync(int userId, int? year);
    }
}
