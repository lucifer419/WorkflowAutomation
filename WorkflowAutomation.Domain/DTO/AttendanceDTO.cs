namespace WorkflowAutomation.Domain.DTO
{
    public class AttendanceDTO
    {
        public int Id { get; set; }
        public DateTime WorkDate { get; set; }
        public DateTime CheckInTime { get; set; }
        public DateTime? CheckOutTime { get; set; }
    }

    public class AttendanceTodayDTO
    {
        public List<AttendanceDTO> Sessions { get; set; } = new();
        // Sum of all sessions today; an open session counts up to now.
        public int TotalMinutes { get; set; }
        public int TotalSeconds { get; set; }
        public bool IsCheckedIn { get; set; }
    }

    public class AttendanceFilter : PageQuery
    {
        public int? Year { get; set; }
        public int? Month { get; set; }
    }

    public class TeamAttendanceDTO
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public DateTime? CheckInTime { get; set; }
        public DateTime? CheckOutTime { get; set; }
    }
}
