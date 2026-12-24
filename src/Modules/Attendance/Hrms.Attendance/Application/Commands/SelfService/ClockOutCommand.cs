using Hrms.Attendance.Application.Abstractions;
using Hrms.Attendance.Application.Services;
using Hrms.Attendance.Domain.Enums;
using Hrms.Calendar.Contracts;
using Hrms.Settings.Contracts;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Attendance.Application.Commands.SelfService;

public record ClockOutCommand(Guid EmployeeId);

public interface IClockOutHandler
{
    Task<Result> HandleAsync(ClockOutCommand command, CancellationToken cancellationToken = default);
}

public class ClockOutHandler : IClockOutHandler
{
    private readonly IAttendanceDbContext _context;
    private readonly IClock _clock;

    private readonly ICalendarQuery _calendarQuery;
    private readonly ISettingsReader _settingsReader;

    public ClockOutHandler(IAttendanceDbContext context, IClock clock, ICalendarQuery calendarQuery, ISettingsReader settingsReader)
    {
        _context = context;
        _clock = clock;
        _calendarQuery = calendarQuery;
        _settingsReader = settingsReader;
    }

    public async Task<Result> HandleAsync(ClockOutCommand command, CancellationToken cancellationToken = default)
    {
        var today = await ActiveWorkDate.ResolveAsync(_context, _calendarQuery, _clock, command.EmployeeId, cancellationToken);
        var day = await _context.AttendanceDays
            .FirstOrDefaultAsync(a => a.EmployeeId == command.EmployeeId && a.WorkDate == today, cancellationToken);

        if (day == null || day.CheckInUtc == null)
        {
            return Result.Failure(Error.Validation("You must start work before you can clock out."));
        }

        if (day.CheckOutUtc != null)
        {
            return Result.Failure(Error.Conflict("You have already clocked out for today."));
        }

        var nowUtc = _clock.UtcNow;

        // Auto-end active break if any
        var activeBreak = await _context.AttendanceBreaks
            .FirstOrDefaultAsync(b => b.AttendanceDayId == day.AttendanceDayId && b.BreakEndUtc == null, cancellationToken);

        if (activeBreak != null)
        {
            activeBreak.BreakEndUtc = nowUtc;
            activeBreak.Minutes = (int)Math.Max(0, (nowUtc - activeBreak.BreakStartUtc).TotalMinutes);
        }

        day.CheckOutUtc = nowUtc;

        var breaks = await _context.AttendanceBreaks
            .Where(b => b.AttendanceDayId == day.AttendanceDayId)
            .ToListAsync(cancellationToken);

        int totalBreakMinutes = breaks.Sum(b => b.Minutes);
        int totalElapsed = (int)Math.Max(0, (day.CheckOutUtc.Value - day.CheckInUtc.Value).TotalMinutes);
        int workedMinutes = Math.Max(0, totalElapsed - totalBreakMinutes);

        day.WorkedMinutes = workedMinutes;

        var halfDayHours = await _settingsReader.GetDecimalAsync(SettingKeys.AttendanceHalfDayHours, cancellationToken);
        if (workedMinutes < (int)Math.Round(halfDayHours * 60m) &&
            day.Status is AttendanceStatus.Present or AttendanceStatus.Late)
        {
            day.Status = AttendanceStatus.HalfDay;
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(Error.Conflict("Your attendance changed just now. Reload the page."));
        }

        return Result.Success();
    }
}
