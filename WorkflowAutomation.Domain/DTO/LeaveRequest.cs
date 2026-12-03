using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WorkflowAutomation.Domain.DTO
{
    public enum LeaveType
    {
        Casual = 0,
        Sick = 1,
        Earned = 2,
        Unpaid = 3
    }

    // One leave application. Same flow as PurchaseRequest: Pending -> Approved / Rejected / Cancelled.
    public class LeaveRequest
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey(nameof(User))]
        public int CreatedByUserId { get; set; }

        public LeaveType LeaveType { get; set; }

        // Dates only (no time). Both days are included.
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int Days { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Reason { get; set; } = string.Empty;

        public RequestStatus Status { get; set; } = RequestStatus.Pending;

        [MaxLength(500)]
        public string? Remarks { get; set; }

        public int? ActionByUserId { get; set; }
        public DateTime? ActionDate { get; set; }
        public DateTime CreatedDate { get; set; }

        public User? User { get; set; }
    }
}
