using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Interfaces
{
    public interface IAuditLogService
    {
        Task<PagedResult<AuditLog>> GetAsync(PageQuery page, string? entityType, int? entityId, int? actorUserId);
    }
}
