using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WorkflowAutomation.Domain.DTO
{
    public class PurchaseRequest
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(150)]
        public string? Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        [ForeignKey(nameof(User))]
        public int CreatedByUserId { get; set; }

        public bool IsActive { get; set; }

        public RequestStatus Status { get; set; } = RequestStatus.Pending;

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public int? ActionByUserId { get; set; }

        public DateTime? ActionDate { get; set; }

        public DateTime CreatedDate { get; set; }

        public User? User { get; set; } = null!;
    }
}

