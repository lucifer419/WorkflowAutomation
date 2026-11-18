namespace WorkflowAutomation.Domain.DTO
{
    public class UpdateUserRequest
    {
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public int DeptId { get; set; }
        public int RoleId { get; set; }
        public int ManagerId { get; set; }
        // Optional: only set if password needs to change
        public string? Password { get; set; }
    }
}
