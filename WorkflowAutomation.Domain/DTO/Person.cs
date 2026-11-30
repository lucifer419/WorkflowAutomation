using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WorkflowAutomation.Domain.DTO
{
    public class User
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(150)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string LastName { get; set; } = string.Empty;

        [ForeignKey(nameof(Department))]
        public int DeptId { get; set; }

        [ForeignKey(nameof(Role))]
        public int RoleId { get; set; }

        [Required]
        [EmailAddress]
        [MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        public string PasswordHash { get; set; } = string.Empty;
        public int ManagerId { get; set; }

        [MaxLength(300)]
        public string? ProfilePicture { get; set; }
        public Department Department { get; set; } = null!;

        public Role Role { get; set; } = null!;
    }
}
