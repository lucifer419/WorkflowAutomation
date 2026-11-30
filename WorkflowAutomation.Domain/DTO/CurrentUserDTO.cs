namespace WorkflowAutomation.Domain.DTO
{
    public class CurrentUserDTO
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string? ManagerName { get; set; }
        public string? ProfilePicture { get; set; }
    }
}
