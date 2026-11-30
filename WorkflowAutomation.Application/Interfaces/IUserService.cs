using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IUserService
    {
        Task<IEnumerable<GetUserDTO>> GetAllAsync(int userId, string role);
        Task<PagedResult<GetUserDTO>> SearchAsync(UserFilter filter, int userId, string role);
        Task<CurrentUserDTO?> GetCurrentAsync(int userId);
        Task<string> UpdateProfilePictureAsync(int userId, Stream content, string fileName, string? contentType, long length, string webRootPath);
        Task<GetUserDTO?> GetByIdAsync(int id);
        Task<GetUserDTO?> GetByIdAsync(int id, int userId, string role);
        Task<GetUserDTO> CreateAsync(RegisterRequest request);
        Task<GetUserDTO?> UpdateAsync(int id, UpdateUserRequest request);
        Task<bool> DeleteAsync(int id);
    }
}
