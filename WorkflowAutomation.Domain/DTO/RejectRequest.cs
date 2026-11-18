using System.ComponentModel.DataAnnotations;

namespace WorkflowAutomation.Domain.DTO
{
    public class RejectRequest
    {
        [MaxLength(500)]
        public string? Remarks { get; set; }
    }
}
