using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Services
{
    public class AuditLogService : IAuditLogService
    {
        private readonly ApplicationDbContext _context;
        public AuditLogService(ApplicationDbContext context) => _context = context;

        public async Task<PagedResult<AuditLog>> GetAsync(PageQuery page, string? entityType, int? entityId, int? actorUserId)
        {
            var q = _context.AuditLogs.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(a => a.EntityType == entityType);
            if (entityId != null) q = q.Where(a => a.EntityId == entityId);
            if (actorUserId != null) q = q.Where(a => a.ActorUserId == actorUserId);

            var total = await q.CountAsync();
            var items = await q.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
                .Skip((page.Page - 1) * page.PageSize).Take(page.PageSize).ToListAsync();
            return new PagedResult<AuditLog> { Items = items, Page = page.Page, PageSize = page.PageSize, TotalCount = total };
        }
    }
}
