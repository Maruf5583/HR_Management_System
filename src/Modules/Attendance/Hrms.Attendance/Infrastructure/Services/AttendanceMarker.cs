using Hrms.Attendance.Application.Abstractions;
using Hrms.Attendance.Contracts;
using Hrms.Attendance.Domain.Entities;
using Hrms.Attendance.Domain.Enums;
using Hrms.Attendance.Domain.Services;
using Hrms.Calendar.Contracts;
using Hrms.Leave.Contracts;
using Hrms.Settings.Contracts;
using Hrms.Shared.Abstractions;

namespace Hrms.Attendance.Infrastructure.Services;

public class AttendanceMarker : IAttendanceMarker
{
    private readonly IAttendanceRepository _attendanceRepository;
    private readonly ICalendarQuery _calendarQuery;
    private readonly ISettingsReader _settingsReader;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    private readonly ILeaveQuery _leaveQuery;

    public AttendanceMarker(
        ILeaveQuery leaveQuery,
        IAttendanceRepository attendanceRepository,
        ICalendarQuery calendarQuery,
        ISettingsReader settingsReader,
        IClock clock,
        ICurrentUser currentUser)
    {
        _leaveQuery = leaveQuery;
        _attendanceRepository = attendanceRepository;
        _calendarQuery = calendarQuery;
        _settingsReader = settingsReader;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task MarkOnLeaveAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        bool isHalfDay,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var userId = _currentUser.UserId;

        for (var date = startDate; date <= endDate; date = date.AddDays(1))
        {
            var isHoliday = await _calendarQuery.IsHolidayAsync(date, cancellationToken);
            var isWorkingDay = await _calendarQuery.IsWorkingDayAsync(date, cancellationToken);

            // Weekends and holidays inside the leave range are excluded
            if (isHoliday || !isWorkingDay)
            {
                continue;
            }

            var record = await _attendanceRepository.GetByEmployeeAndDateAsync(employeeId, date, cancellationToken);
            if (record != null)
            {
                // Recorded check-in/out times are evidence of work and are kept; only the status changes.
                record.Status = isHalfDay ? AttendanceStatus.HalfDay : AttendanceStatus.OnLeave;
                record.LateMinutes = 0;
                if (!isHalfDay && record.CheckInUtc == null)
                {
                    record.ShiftVersionId = null;
                }
                record.UpdatedAtUtc = now;
                record.UpdatedByUserId = userId;
                record.Note = isHalfDay ? "Half day leave" : "On approved leave";
                await _attendanceRepository.UpdateAsync(record, cancellationToken);
            }
            else
            {
                var newRecord = new AttendanceDay
                {
                    AttendanceDayId = Guid.NewGuid(),
                    EmployeeId = employeeId,
                    WorkDate = date,
                    ShiftVersionId = null,
                    CheckInUtc = null,
                    CheckOutUtc = null,
                    LateMinutes = 0,
                    WorkedMinutes = 0,
                    Status = isHalfDay ? AttendanceStatus.HalfDay : AttendanceStatus.OnLeave,
                    Note = isHalfDay ? "Half day leave" : "On approved leave",
                    CreatedAtUtc = now,
                    CreatedByUserId = userId
                };
                await _attendanceRepository.AddAsync(newRecord, cancellationToken);
            }
        }

        await _attendanceRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task RecalculateCalendarDatesAsync(
        IReadOnlyCollection<DateOnly> dates,
        CancellationToken cancellationToken = default)
    {
        var tzId = await _settingsReader.GetStringAsync(SettingKeys.CompanyTimezone, cancellationToken) ?? "Asia/Dhaka";
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        var halfDayHours = await _settingsReader.GetDecimalAsync(SettingKeys.AttendanceHalfDayHours, cancellationToken);
        var holidayPriority = await _settingsReader.GetStringAsync(SettingKeys.AttendanceHolidayPriority, cancellationToken) ?? "Holiday";
        var today = _clock.TodayLocal;

        foreach (var date in dates)
        {
            var records = await _attendanceRepository.GetByDateAsync(date, cancellationToken);
            if (records.Count == 0)
            {
                continue;
            }

            var isHoliday = await _calendarQuery.IsHolidayAsync(date, cancellationToken);
            var isWorkingDay = await _calendarQuery.IsWorkingDayAsync(date, cancellationToken);

            foreach (var record in records)
            {
                var shift = await _calendarQuery.GetShiftForEmployeeAsync(record.EmployeeId, date, cancellationToken);
                var isOnLeave = await _leaveQuery.IsOnLeaveAsync(record.EmployeeId, date, cancellationToken);
                var isHalfDayLeave = isOnLeave && await _leaveQuery.IsHalfDayLeaveAsync(record.EmployeeId, date, cancellationToken);

                var calc = AttendanceStatusCalculator.Calculate(
                    workDate: date,
                    isHoliday: isHoliday,
                    isWeeklyOff: !isWorkingDay,
                    holidayPriority: holidayPriority,
                    isOnLeave: isOnLeave,
                    checkInUtc: record.CheckInUtc,
                    checkOutUtc: record.CheckOutUtc,
                    candidateShiftVersionId: shift?.ShiftVersionId,
                    shiftStartTime: shift?.StartTime,
                    graceMinutes: shift?.GraceMinutes ?? 0,
                    breakMinutes: shift?.BreakMinutes ?? 0,
                    halfDayHours: halfDayHours,
                    timeZone: timeZone,
                    isWorkdayComplete: date < today || record.CheckOutUtc.HasValue,
                    isHalfDayLeave: isHalfDayLeave);

                // An empty placeholder for today or later must not turn into "Absent".
                if (record.CheckInUtc == null && record.CheckOutUtc == null && date >= today &&
                    calc.Status == AttendanceStatus.Absent)
                {
                    _attendanceRepository.Remove(record);
                    continue;
                }

                if (record.Status != calc.Status || record.ShiftVersionId != calc.ShiftVersionId)
                {
                    record.Status = calc.Status;
                    record.ShiftVersionId = calc.ShiftVersionId;
                    record.LateMinutes = calc.LateMinutes;
                    record.WorkedMinutes = calc.WorkedMinutes;
                    record.UpdatedAtUtc = _clock.UtcNow;
                    record.UpdatedByUserId = _currentUser.UserId;
                }
            }
        }

        await _attendanceRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task RecalculateDaysAsync(
        Guid employeeId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var userId = _currentUser.UserId;
        var tzId = await _settingsReader.GetStringAsync(SettingKeys.CompanyTimezone, cancellationToken) ?? "Asia/Dhaka";
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        var halfDayHours = await _settingsReader.GetDecimalAsync(SettingKeys.AttendanceHalfDayHours, cancellationToken);
        var holidayPriority = await _settingsReader.GetStringAsync(SettingKeys.AttendanceHolidayPriority, cancellationToken) ?? "Holiday";
        var today = _clock.TodayLocal;

        for (var date = startDate; date <= endDate; date = date.AddDays(1))
        {
            var record = await _attendanceRepository.GetByEmployeeAndDateAsync(employeeId, date, cancellationToken);
            if (record != null && (record.Status == AttendanceStatus.OnLeave || record.Status == AttendanceStatus.HalfDay))
            {
                // A placeholder the leave created for today or later has nothing to recalculate:
                // removing it stops future days showing as Absent.
                if (record.CheckInUtc == null && record.CheckOutUtc == null && date >= today)
                {
                    _attendanceRepository.Remove(record);
                    continue;
                }

                var isHoliday = await _calendarQuery.IsHolidayAsync(date, cancellationToken);
                var isWorkingDay = await _calendarQuery.IsWorkingDayAsync(date, cancellationToken);
                var shift = await _calendarQuery.GetShiftForEmployeeAsync(employeeId, date, cancellationToken);

                var calc = AttendanceStatusCalculator.Calculate(
                    workDate: date,
                    isHoliday: isHoliday,
                    isWeeklyOff: !isWorkingDay,
                    holidayPriority: holidayPriority,
                    isOnLeave: false,
                    checkInUtc: record.CheckInUtc,
                    checkOutUtc: record.CheckOutUtc,
                    candidateShiftVersionId: shift?.ShiftVersionId,
                    shiftStartTime: shift?.StartTime,
                    graceMinutes: shift?.GraceMinutes ?? 0,
                    breakMinutes: shift?.BreakMinutes ?? 0,
                    halfDayHours: halfDayHours,
                    timeZone: timeZone,
                    isWorkdayComplete: date < today || record.CheckOutUtc.HasValue
                );

                record.Status = calc.Status;
                record.ShiftVersionId = calc.ShiftVersionId;
                record.LateMinutes = calc.LateMinutes;
                record.WorkedMinutes = calc.WorkedMinutes;
                record.Note = "Leave cancelled, recalculated";
                record.UpdatedAtUtc = now;
                record.UpdatedByUserId = userId;
                await _attendanceRepository.UpdateAsync(record, cancellationToken);
            }
        }

        await _attendanceRepository.SaveChangesAsync(cancellationToken);
    }
}
