using FluentValidation;
using Hrms.Attendance.Application.Abstractions;
using Hrms.Attendance.Application.Models;
using Hrms.Attendance.Domain.Entities;
using Hrms.Attendance.Domain.Enums;
using Hrms.Attendance.Domain.Services;
using Hrms.Calendar.Contracts;
using Hrms.Employees.Contracts;
using Hrms.Leave.Contracts;
using Hrms.Settings.Contracts;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Attendance.Application.Commands.SaveDailySheet;

public record SaveDailySheetCommand(
    DateOnly WorkDate,
    IReadOnlyList<DailySheetItemInput> Items
);

public class SaveDailySheetCommandValidator : AbstractValidator<SaveDailySheetCommand>
{
    public SaveDailySheetCommandValidator()
    {
        RuleFor(x => x.WorkDate).NotEmpty();
        RuleFor(x => x.Items).NotNull();
    }
}

public interface ISaveDailySheetHandler
{
    Task<Result<DailySheetSaveResult>> HandleAsync(SaveDailySheetCommand command, CancellationToken cancellationToken = default);
}

public class SaveDailySheetHandler : ISaveDailySheetHandler
{
    private readonly IAttendanceDbContext _context;
    private readonly ICalendarQuery _calendarQuery;
    private readonly ILeaveQuery _leaveQuery;
    private readonly ISettingsReader _settingsReader;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    private readonly IEmployeeLookup _employeeLookup;

    public SaveDailySheetHandler(
        IEmployeeLookup employeeLookup,
        IAttendanceDbContext context,
        ICalendarQuery calendarQuery,
        ILeaveQuery leaveQuery,
        ISettingsReader settingsReader,
        IClock clock,
        ICurrentUser currentUser)
    {
        _employeeLookup = employeeLookup;
        _context = context;
        _calendarQuery = calendarQuery;
        _leaveQuery = leaveQuery;
        _settingsReader = settingsReader;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<Result<DailySheetSaveResult>> HandleAsync(SaveDailySheetCommand command, CancellationToken cancellationToken = default)
    {
        var workDate = command.WorkDate;
        var now = _clock.UtcNow;
        var userId = _currentUser.UserId;

        var tzId = await _settingsReader.GetStringAsync(SettingKeys.CompanyTimezone, cancellationToken) ?? "Asia/Dhaka";
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        var todayLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, timeZone));

        if (workDate > todayLocal)
        {
            return Result<DailySheetSaveResult>.Failure(Error.Validation("Attendance cannot be recorded for a future date."));
        }

        var holidayPriority = await _settingsReader.GetStringAsync(SettingKeys.AttendanceHolidayPriority, cancellationToken) ?? "Holiday";
        var halfDayHours = await _settingsReader.GetDecimalAsync(SettingKeys.AttendanceHalfDayHours, cancellationToken);
        var isHoliday = await _calendarQuery.IsHolidayAsync(workDate, cancellationToken);
        var isWeeklyOff = !await _calendarQuery.IsWorkingDayAsync(workDate, cancellationToken);

        var existingRecords = await _context.AttendanceDays
            .Where(a => a.WorkDate == workDate)
            .ToDictionaryAsync(a => a.EmployeeId, cancellationToken);

        var saved = 0;
        var skipped = new List<string>();

        foreach (var item in command.Items)
        {
            // Own attendance is left alone (the row is read-only on the sheet).
            if (_currentUser.IsActingOnSelf(item.EmployeeId))
            {
                continue;
            }

            var employee = await _employeeLookup.GetBasicInfoAsync(item.EmployeeId, cancellationToken);
            if (employee == null || employee.JoinDate > workDate || employee.ExitDate < workDate)
            {
                continue;
            }

            existingRecords.TryGetValue(item.EmployeeId, out var record);

            // Holiday, weekend and leave rows are read-only on the sheet and post no times:
            // saving must not wipe what is stored.
            if (record?.Status is AttendanceStatus.Holiday or AttendanceStatus.Weekend or AttendanceStatus.OnLeave)
            {
                continue;
            }

            var note = string.IsNullOrWhiteSpace(item.Note) ? null : item.Note.Trim();
            var timesChanged = !SameMinute(record?.CheckInUtc, item.CheckInTime, timeZone) ||
                               !SameMinute(record?.CheckOutUtc, item.CheckOutTime, timeZone);
            var noteChanged = note != null && !string.Equals(note, record?.Note, StringComparison.Ordinal);

            if (record != null)
            {
                if (!timesChanged && !noteChanged)
                {
                    continue;
                }

                if (item.RowVersion == null || !record.RowVersion.SequenceEqual(item.RowVersion))
                {
                    skipped.Add($"{employee.FullName}: changed by someone else, reload and try again.");
                    continue;
                }

                if (!timesChanged)
                {
                    record.Note = note;
                    record.UpdatedAtUtc = now;
                    record.UpdatedByUserId = userId;
                    saved++;
                    continue;
                }

                if ((record.CheckInUtc != null || record.CheckOutUtc != null) && !noteChanged)
                {
                    skipped.Add($"{employee.FullName}: write a note explaining why the recorded time changed.");
                    continue;
                }
            }

            if (note?.Length > 500)
            {
                skipped.Add($"{employee.FullName}: note is longer than 500 characters.");
                continue;
            }

            if (!item.CheckInTime.HasValue && item.CheckOutTime.HasValue)
            {
                skipped.Add($"{employee.FullName}: check-out needs a check-in.");
                continue;
            }

            var shift = await _calendarQuery.GetShiftForEmployeeAsync(item.EmployeeId, workDate, cancellationToken);
            var isNightShift = shift != null && (shift.IsNightShift || shift.EndTime < shift.StartTime);

            DateTime? inUtc = null;
            DateTime? outUtc = null;

            if (item.CheckInTime.HasValue)
            {
                var checkInLocal = workDate.ToDateTime(item.CheckInTime.Value);
                inUtc = TimeZoneInfo.ConvertTimeToUtc(checkInLocal, timeZone);

                if (item.CheckOutTime.HasValue)
                {
                    var checkOutLocal = workDate.ToDateTime(item.CheckOutTime.Value);
                    if (checkOutLocal < checkInLocal)
                    {
                        if (!isNightShift)
                        {
                            skipped.Add($"{employee.FullName}: check-out is earlier than check-in.");
                            continue;
                        }
                        checkOutLocal = checkOutLocal.AddDays(1);
                    }
                    outUtc = TimeZoneInfo.ConvertTimeToUtc(checkOutLocal, timeZone);
                }
            }

            var isOnLeave = await _leaveQuery.IsOnLeaveAsync(item.EmployeeId, workDate, cancellationToken);
            var isHalfDayLeave = isOnLeave && await _leaveQuery.IsHalfDayLeaveAsync(item.EmployeeId, workDate, cancellationToken);

            var calc = AttendanceStatusCalculator.Calculate(
                workDate: workDate,
                isHoliday: isHoliday,
                isWeeklyOff: isWeeklyOff,
                holidayPriority: holidayPriority,
                isOnLeave: isOnLeave,
                checkInUtc: inUtc,
                checkOutUtc: outUtc,
                candidateShiftVersionId: shift?.ShiftVersionId,
                shiftStartTime: shift?.StartTime,
                graceMinutes: shift?.GraceMinutes ?? 0,
                breakMinutes: shift?.BreakMinutes ?? 0,
                halfDayHours: halfDayHours,
                timeZone: timeZone,
                // HalfDay penalty applies only on completed workdays (past date or checkout supplied).
                isWorkdayComplete: workDate < todayLocal || outUtc.HasValue,
                isHalfDayLeave: isHalfDayLeave
            );

            if (record == null)
            {
                // Today is not over: someone who has not arrived yet is not Absent.
                if (workDate == todayLocal && inUtc == null && note == null && calc.Status == AttendanceStatus.Absent)
                {
                    continue;
                }

                record = new AttendanceDay
                {
                    AttendanceDayId = Guid.NewGuid(),
                    EmployeeId = item.EmployeeId,
                    WorkDate = workDate,
                    CreatedAtUtc = now,
                    CreatedByUserId = userId
                };
                await _context.AttendanceDays.AddAsync(record, cancellationToken);
            }
            else
            {
                record.UpdatedAtUtc = now;
                record.UpdatedByUserId = userId;
            }

            record.ShiftVersionId = calc.ShiftVersionId;
            record.CheckInUtc = inUtc;
            record.CheckOutUtc = outUtc;
            record.LateMinutes = calc.LateMinutes;
            record.WorkedMinutes = calc.WorkedMinutes;
            record.Status = calc.Status;
            if (note != null)
            {
                record.Note = note;
            }
            saved++;
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Result<DailySheetSaveResult>.Failure(Error.Conflict("Attendance changed while saving. Reload the sheet and try again."));
        }

        return Result<DailySheetSaveResult>.Success(new DailySheetSaveResult(saved, skipped));
    }

    /// <summary>The sheet shows minutes only, so stored seconds must not count as a change.</summary>
    private static bool SameMinute(DateTime? storedUtc, TimeOnly? posted, TimeZoneInfo timeZone)
    {
        if (!storedUtc.HasValue || !posted.HasValue)
        {
            return !storedUtc.HasValue && !posted.HasValue;
        }

        var local = TimeZoneInfo.ConvertTimeFromUtc(storedUtc.Value, timeZone);
        return local.Hour == posted.Value.Hour && local.Minute == posted.Value.Minute;
    }
}
