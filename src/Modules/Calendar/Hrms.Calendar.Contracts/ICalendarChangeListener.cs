namespace Hrms.Calendar.Contracts;

/// <summary>
/// Told when holidays or weekly off days change, so that stored leave totals and attendance
/// rows for those dates can be worked out again.
/// </summary>
public interface ICalendarChangeListener
{
    /// <param name="dates">Today and future dates whose working/holiday state may have changed.</param>
    Task DatesChangedAsync(IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken = default);
}
