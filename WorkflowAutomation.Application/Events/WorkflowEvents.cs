using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Events
{
    public abstract record DomainEvent : IDomainEvent
    {
        public DateTime OccurredOn { get; } = DateTime.UtcNow;
    }

    // Events that are stored in the audit log table.
    public interface IAuditable
    {
        string Action { get; }
        int? ActorUserId { get; }
        string? EntityType { get; }
        int? EntityId { get; }
    }

    public record PurchaseRequestCreatedEvent(int RequestId, int CreatedByUserId, string? Name) : DomainEvent, IAuditable
    {
        public string Action => "RequestCreated";
        public int? ActorUserId => CreatedByUserId;
        public string? EntityType => "PurchaseRequest";
        public int? EntityId => RequestId;
    }

    public record PurchaseRequestUpdatedEvent(int RequestId, int UpdatedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "RequestUpdated";
        public int? ActorUserId => UpdatedByUserId;
        public string? EntityType => "PurchaseRequest";
        public int? EntityId => RequestId;
    }

    public record PurchaseRequestDeletedEvent(int RequestId, int DeletedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "RequestDeleted";
        public int? ActorUserId => DeletedByUserId;
        public string? EntityType => "PurchaseRequest";
        public int? EntityId => RequestId;
    }

    public record PurchaseRequestCancelledEvent(int RequestId, int CancelledByUserId) : DomainEvent, IAuditable
    {
        public string Action => "RequestCancelled";
        public int? ActorUserId => CancelledByUserId;
        public string? EntityType => "PurchaseRequest";
        public int? EntityId => RequestId;
    }

    public record PurchaseRequestStatusChangedEvent(
        int RequestId, RequestStatus NewStatus, int ActionByUserId, string? Remarks) : DomainEvent, IAuditable
    {
        public string Action => $"Request{NewStatus}";
        public int? ActorUserId => ActionByUserId;
        public string? EntityType => "PurchaseRequest";
        public int? EntityId => RequestId;
    }

    public record UserLoggedInEvent(int UserId, string Email) : DomainEvent, IAuditable
    {
        public string Action => "UserLoggedIn";
        public int? ActorUserId => UserId;
        public string? EntityType => "User";
        public int? EntityId => UserId;
    }

    public record UserLoginFailedEvent(string Email) : DomainEvent, IAuditable
    {
        public string Action => "UserLoginFailed";
        public int? ActorUserId => null;
        public string? EntityType => "User";
        public int? EntityId => null;
    }

    public record UserPasswordChangedEvent(int UserId) : DomainEvent, IAuditable
    {
        public string Action => "UserPasswordChanged";
        public int? ActorUserId => UserId;
        public string? EntityType => "User";
        public int? EntityId => UserId;
    }

    public record AttendanceCheckedInEvent(int AttendanceId, int UserId) : DomainEvent, IAuditable
    {
        public string Action => "AttendanceCheckedIn";
        public int? ActorUserId => UserId;
        public string? EntityType => "Attendance";
        public int? EntityId => AttendanceId;
    }

    public record AttendanceCheckedOutEvent(int AttendanceId, int UserId) : DomainEvent, IAuditable
    {
        public string Action => "AttendanceCheckedOut";
        public int? ActorUserId => UserId;
        public string? EntityType => "Attendance";
        public int? EntityId => AttendanceId;
    }
}

namespace WorkflowAutomation.Application.Events
{
    public record DepartmentCreatedEvent(int DepartmentId, string Name, int CreatedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "DepartmentCreated";
        public int? ActorUserId => CreatedByUserId;
        public string? EntityType => "Department";
        public int? EntityId => DepartmentId;
    }

    public record DepartmentUpdatedEvent(int DepartmentId, string Name, int UpdatedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "DepartmentUpdated";
        public int? ActorUserId => UpdatedByUserId;
        public string? EntityType => "Department";
        public int? EntityId => DepartmentId;
    }

    public record DepartmentDeletedEvent(int DepartmentId, string Name, int DeletedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "DepartmentDeleted";
        public int? ActorUserId => DeletedByUserId;
        public string? EntityType => "Department";
        public int? EntityId => DepartmentId;
    }
}

namespace WorkflowAutomation.Application.Events
{
    public record PolicyUploadedEvent(int DocumentId, string Title, int UploadedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "PolicyUploaded";
        public int? ActorUserId => UploadedByUserId;
        public string? EntityType => "PolicyDocument";
        public int? EntityId => DocumentId;
    }

    public record PolicyReindexedEvent(int DocumentId, bool FileReplaced, int ReindexedByUserId) : DomainEvent, IAuditable
    {
        public string Action => FileReplaced ? "PolicyReplaced" : "PolicyReindexed";
        public int? ActorUserId => ReindexedByUserId;
        public string? EntityType => "PolicyDocument";
        public int? EntityId => DocumentId;
    }

    public record PolicyDeletedEvent(int DocumentId, string Title, int DeletedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "PolicyDeleted";
        public int? ActorUserId => DeletedByUserId;
        public string? EntityType => "PolicyDocument";
        public int? EntityId => DocumentId;
    }
}

namespace WorkflowAutomation.Application.Events
{
    public record LeaveRequestCreatedEvent(int LeaveRequestId, int CreatedByUserId, LeaveType LeaveType, DateTime FromDate, DateTime ToDate) : DomainEvent, IAuditable
    {
        public string Action => "LeaveCreated";
        public int? ActorUserId => CreatedByUserId;
        public string? EntityType => "LeaveRequest";
        public int? EntityId => LeaveRequestId;
    }

    public record LeaveRequestUpdatedEvent(int LeaveRequestId, int UpdatedByUserId) : DomainEvent, IAuditable
    {
        public string Action => "LeaveUpdated";
        public int? ActorUserId => UpdatedByUserId;
        public string? EntityType => "LeaveRequest";
        public int? EntityId => LeaveRequestId;
    }

    public record LeaveRequestCancelledEvent(int LeaveRequestId, int CancelledByUserId) : DomainEvent, IAuditable
    {
        public string Action => "LeaveCancelled";
        public int? ActorUserId => CancelledByUserId;
        public string? EntityType => "LeaveRequest";
        public int? EntityId => LeaveRequestId;
    }

    public record LeaveRequestStatusChangedEvent(int LeaveRequestId, RequestStatus NewStatus, int ActionByUserId, string? Remarks) : DomainEvent, IAuditable
    {
        public string Action => $"Leave{NewStatus}";
        public int? ActorUserId => ActionByUserId;
        public string? EntityType => "LeaveRequest";
        public int? EntityId => LeaveRequestId;
    }
}
