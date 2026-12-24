namespace Hrms.Leave.Contracts;

public record LeaveDocumentRef(Guid EmployeeId, string AttachmentKey);

public interface ILeaveQuery
{
    Task<LeaveDocumentRef?> GetDocumentAsync(Guid leaveRecordId, CancellationToken cancellationToken = default);

    Task<bool> IsOnLeaveAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>True when the approved leave covering this date is a half day.</summary>
    Task<bool> IsHalfDayLeaveAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DateOnly>> GetApprovedLeaveDatesAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default);

    Task<decimal> GetUnpaidLeaveDaysAsync(
        Guid employeeId,
        DateOnly monthStart,
        CancellationToken cancellationToken = default);
}
