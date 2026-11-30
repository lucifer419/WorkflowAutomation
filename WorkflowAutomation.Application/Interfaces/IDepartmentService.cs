using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IDepartmentService
    {
        Task<IEnumerable<Department>> GetAllAsync();
        Task<PagedResult<DepartmentResponseDTO>> SearchAsync(DepartmentFilter filter);
        Task<DepartmentResponseDTO> CreateAsync(string name, int userId);
        Task<DepartmentResponseDTO?> UpdateAsync(int id, string name, int userId);
        Task<bool> DeleteAsync(int id, int userId);
    }
}
