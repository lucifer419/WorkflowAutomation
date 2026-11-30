using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WorkflowAutomation.Domain.DTO
{
    public class Attendance
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey(nameof(User))]
        public int UserId { get; set; }
        public User User { get; set; } = null!;

        // Calendar day in IST.
        [Column(TypeName = "date")]
        public DateTime WorkDate { get; set; }

        // UTC.
        public DateTime CheckInTime { get; set; }

        // UTC.
        public DateTime? CheckOutTime { get; set; }
    }
}
