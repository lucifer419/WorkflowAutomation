using System.ComponentModel.DataAnnotations;

namespace WorkflowAutomation.Domain.DTO
{
    public class RevokedToken
    {
        [Key]
        [MaxLength(64)]
        public string Jti { get; set; } = string.Empty;

        public DateTime ExpiresAt { get; set; }

        public DateTime RevokedAt { get; set; } = DateTime.UtcNow;
    }
}
