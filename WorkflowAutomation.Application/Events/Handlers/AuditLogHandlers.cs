using Microsoft.Extensions.Logging;

namespace WorkflowAutomation.Application.Events.Handlers
{
    // Writes one structured log line per domain event. Add more handlers
    // (email, notifications, DB audit trail) by implementing IEventHandler<T>.
    public class AuditLogHandler :
        IEventHandler<PurchaseRequestCreatedEvent>,
        IEventHandler<PurchaseRequestUpdatedEvent>,
        IEventHandler<PurchaseRequestDeletedEvent>,
        IEventHandler<PurchaseRequestCancelledEvent>,
        IEventHandler<PurchaseRequestStatusChangedEvent>,
        IEventHandler<DepartmentCreatedEvent>,
        IEventHandler<DepartmentUpdatedEvent>,
        IEventHandler<DepartmentDeletedEvent>,
        IEventHandler<UserLoggedInEvent>,
        IEventHandler<UserLoginFailedEvent>
    {
        private readonly ILogger<AuditLogHandler> _logger;
        public AuditLogHandler(ILogger<AuditLogHandler> logger) => _logger = logger;

        public Task HandleAsync(PurchaseRequestCreatedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Purchase request {RequestId} '{Name}' created by user {UserId}", e.RequestId, e.Name, e.CreatedByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(PurchaseRequestUpdatedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Purchase request {RequestId} updated by user {UserId}", e.RequestId, e.UpdatedByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(PurchaseRequestDeletedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Purchase request {RequestId} deleted by user {UserId}", e.RequestId, e.DeletedByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(PurchaseRequestCancelledEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Purchase request {RequestId} cancelled by user {UserId}", e.RequestId, e.CancelledByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(PurchaseRequestStatusChangedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Purchase request {RequestId} {Status} by user {UserId}. Remarks: {Remarks}",
                e.RequestId, e.NewStatus, e.ActionByUserId, e.Remarks);
            return Task.CompletedTask;
        }

        public Task HandleAsync(DepartmentCreatedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Department {DepartmentId} '{Name}' created by user {UserId}", e.DepartmentId, e.Name, e.CreatedByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(DepartmentUpdatedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Department {DepartmentId} renamed to '{Name}' by user {UserId}", e.DepartmentId, e.Name, e.UpdatedByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(DepartmentDeletedEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("Department {DepartmentId} '{Name}' deleted by user {UserId}", e.DepartmentId, e.Name, e.DeletedByUserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(UserLoggedInEvent e, CancellationToken ct = default)
        {
            _logger.LogInformation("User {UserId} logged in", e.UserId);
            return Task.CompletedTask;
        }

        public Task HandleAsync(UserLoginFailedEvent e, CancellationToken ct = default)
        {
            _logger.LogWarning("Failed login attempt for {Email}", e.Email);
            return Task.CompletedTask;
        }
    }
}
