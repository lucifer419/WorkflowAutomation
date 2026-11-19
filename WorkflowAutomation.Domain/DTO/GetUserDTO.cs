using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WorkflowAutomation.Domain.DTO
{
    public class GetUserDTO
    {
        public int Id { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public int DeptId { get; set; }
        public int RoleId { get; set; }
        public string Email { get; set; }
        public int ManagerId {  get; set; }
        public Department Department { get; set; }
        public Role Role { get; set; }
    }
}
