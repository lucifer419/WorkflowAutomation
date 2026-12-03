using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace WorkflowAutomation.Domain.DTO
{
    // Body for create and update.
    public class LeaveRequestDTO
    {
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public LeaveType LeaveType { get; set; }
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Reason { get; set; } = string.Empty;
    }

    public class LeaveRequestResponseDTO
    {
        public int Id { get; set; }
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public LeaveType LeaveType { get; set; }
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int Days { get; set; }
        public string Reason { get; set; } = string.Empty;
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public RequestStatus Status { get; set; }
        public string? Remarks { get; set; }
        public int CreatedByUserId { get; set; }
        public string? CreatedByName { get; set; }
        public int? ActionByUserId { get; set; }
        public string? ActionByName { get; set; }
        public DateTime? ActionDate { get; set; }
        public DateTime CreatedDate { get; set; }
    }

    public class LeaveFilter : PageQuery
    {
        public RequestStatus? Status { get; set; }
        public LeaveType? LeaveType { get; set; }
        // Leaves that overlap this date range.
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        // true -> only my own leaves (role filter skipped).
        public bool Mine { get; set; }
    }
}

namespace WorkflowAutomation.Domain.DTO
{
    // GET api/LeaveRequest/balance -> one row per leave type.
    public class LeaveBalanceDTO
    {
        [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
        public LeaveType LeaveType { get; set; }
        // Days allowed per year; null = no limit set for this type.
        public int? Quota { get; set; }
        public int Approved { get; set; }
        public int Pending { get; set; }
        // Quota - Approved - Pending; null when there is no limit.
        public int? Remaining { get; set; }
    }

    public class LeaveBalanceSummaryDTO
    {
        public int Year { get; set; }
        public List<LeaveBalanceDTO> Balances { get; set; } = new();
    }
}
