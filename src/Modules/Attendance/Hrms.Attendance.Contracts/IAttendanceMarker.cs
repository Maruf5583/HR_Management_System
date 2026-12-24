namespace Hrms.Attendance.Contracts;

public interface IAttendanceMarker
{
    Task MarkOnLeaveAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        bool isHalfDay,
        CancellationToken cancellationToken = default);

    /// <summary>Works out every employee's row again for dates whose holiday or weekly off state changed.</summary>
    Task RecalculateCalendarDatesAsync(IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken = default);

    Task RecalculateDaysAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default);
}
