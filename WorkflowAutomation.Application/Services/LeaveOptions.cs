namespace WorkflowAutomation.Application.Services
{
    // Bound from the "Leave" section of appsettings.json.
    public class LeaveOptions
    {
        // Days allowed per calendar year, by leave type name (e.g. "Casual": 12).
        // A type that is not listed has no limit (balance shows only used days).
        public Dictionary<string, int> YearlyQuota { get; set; } = new();
    }
}
