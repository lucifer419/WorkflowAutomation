using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IAuthService
    {
        Task<int> RegisterAsync(User user, string password);

        Task<string> LoginAsync(string email, string password);

        Task ChangePasswordAsync(int userId, string currentPassword, string newPassword);
    }
}
