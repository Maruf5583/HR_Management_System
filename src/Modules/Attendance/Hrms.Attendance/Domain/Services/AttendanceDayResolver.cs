using Hrms.Attendance.Domain.Enums;

namespace Hrms.Attendance.Domain.Services;

/// <summary>
/// The one rule for what a day shows. Every screen (own calendar, team grid, monthly sheet,
/// profile chart) uses it, so the same employee never looks present on one and absent on another.
/// </summary>
public static class AttendanceDayResolver
{
    /// <returns>Null when there is nothing to say yet: a future day, today before check-in,
    /// a day before the employee joined, or a day nobody's attendance was recorded.</returns>
    public static AttendanceStatus? Resolve(
        DateOnly date,
        DateOnly today,
        DateOnly? joinDate,
        AttendanceStatus? recorded,
        bool hasCheckIn,
        bool hasNote,
        bool isHoliday,
        bool isWeeklyOff,
        bool isOnLeave,
        bool dayWasTracked)
    {
        if (recorded is { } status && (status != AttendanceStatus.Absent || hasCheckIn))
        {
            return status;
        }

        if (recorded == null && joinDate.HasValue && date < joinDate.Value) return null;

        // A holiday or leave approved after the sheet was saved wins over a stored "Absent".
        if (isHoliday) return AttendanceStatus.Holiday;
        if (isWeeklyOff) return AttendanceStatus.Weekend;
        if (isOnLeave) return AttendanceStatus.OnLeave;

        if (recorded == AttendanceStatus.Absent)
        {
            // Today is not over, unless someone deliberately noted the absence.
            return date >= today && !hasNote ? null : AttendanceStatus.Absent;
        }

        return date < today && dayWasTracked ? AttendanceStatus.Absent : null;
    }
}
