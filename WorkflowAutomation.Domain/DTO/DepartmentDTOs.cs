using System.ComponentModel.DataAnnotations;

namespace WorkflowAutomation.Domain.DTO
{
    public class DepartmentFilter : PageQuery
    {
        public string? Search { get; set; }
    }

    public class DepartmentRequest
    {
        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty;
    }

    public class DepartmentResponseDTO
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int UserCount { get; set; }
    }
}
