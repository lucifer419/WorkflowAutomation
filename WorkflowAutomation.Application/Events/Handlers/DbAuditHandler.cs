using System.Text.Json;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;

namespace WorkflowAutomation.Application.Events.Handlers
{
    // Stores every IAuditable event in the AuditLogs table. Registered as an open generic.
    public class DbAuditHandler<TEvent> : IEventHandler<TEvent> where TEvent : IDomainEvent
    {
        private readonly ApplicationDbContext _context;
        public DbAuditHandler(ApplicationDbContext context) => _context = context;

        public async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken = default)
        {
            if (domainEvent is not IAuditable a) return;

            _context.AuditLogs.Add(new AuditLog
            {
                Action = a.Action,
                ActorUserId = a.ActorUserId,
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                Details = JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                CreatedAt = domainEvent.OccurredOn
            });
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
