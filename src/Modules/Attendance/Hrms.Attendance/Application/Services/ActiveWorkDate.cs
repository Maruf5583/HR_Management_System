using Hrms.Attendance.Application.Abstractions;
using Hrms.Calendar.Contracts;
using Hrms.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Attendance.Application.Services;

/// <summary>
/// Which work date a clock action belongs to right now. A night shift that started yesterday
/// is still yesterday's work after midnight.
/// </summary>
public static class ActiveWorkDate
{
    private static readonly TimeSpan LongestOpenSession = TimeSpan.FromHours(20);

    public static async Task<DateOnly> ResolveAsync(
        IAttendanceDbContext context,
        ICalendarQuery calendarQuery,
        IClock clock,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var today = clock.TodayLocal;
        var yesterday = today.AddDays(-1);
        var nowUtc = clock.UtcNow;

        var records = await context.AttendanceDays
            .AsNoTracking()
            .Where(a => a.EmployeeId == employeeId && (a.WorkDate == today || a.WorkDate == yesterday))
            .ToListAsync(cancellationToken);

        var todayRecord = records.FirstOrDefault(a => a.WorkDate == today);
        var yesterdayRecord = records.FirstOrDefault(a => a.WorkDate == yesterday);

        if (todayRecord?.CheckInUtc != null)
        {
            return today;
        }

        if (yesterdayRecord?.CheckInUtc != null)
        {
            var stillOpen = yesterdayRecord.CheckOutUtc == null &&
                            nowUtc - yesterdayRecord.CheckInUtc.Value <= LongestOpenSession;
            return stillOpen ? yesterday : today;
        }

        // Not clocked in yet, but yesterday's overnight shift has not ended.
        var shift = await calendarQuery.GetShiftForEmployeeAsync(employeeId, yesterday, cancellationToken);
        if (shift != null &&
            (shift.IsNightShift || shift.EndTime < shift.StartTime) &&
            clock.ToLocal(nowUtc) <= today.ToDateTime(TimeOnly.FromTimeSpan(shift.EndTime)))
        {
            return yesterday;
        }

        return today;
    }
}
