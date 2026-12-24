using Hrms.Attendance.Application.Abstractions;
using Hrms.Attendance.Application.Models;
using Hrms.Attendance.Domain.Enums;
using Hrms.Attendance.Domain.Services;
using Hrms.Employees.Contracts;
using Hrms.Leave.Contracts;
using Hrms.Calendar.Contracts;
using Hrms.Settings.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Attendance.Application.Queries.GetEmployeeAttendance;

public record GetEmployeeAttendanceQuery(
    Guid EmployeeId,
    int Year,
    int Month
);

public interface IGetEmployeeAttendanceHandler
{
    Task<EmployeeMonthlyReportDto> HandleAsync(GetEmployeeAttendanceQuery query, CancellationToken cancellationToken = default);
}

public class GetEmployeeAttendanceHandler : IGetEmployeeAttendanceHandler
{
    private readonly IAttendanceDbContext _context;
    private readonly ICalendarQuery _calendarQuery;
    private readonly ISettingsReader _settingsReader;
    private readonly IEmployeeLookup _employeeLookup;
    private readonly ILeaveQuery _leaveQuery;

    public GetEmployeeAttendanceHandler(
        IAttendanceDbContext context,
        ICalendarQuery calendarQuery,
        ISettingsReader settingsReader,
        IEmployeeLookup employeeLookup,
        ILeaveQuery leaveQuery)
    {
        _context = context;
        _calendarQuery = calendarQuery;
        _settingsReader = settingsReader;
        _employeeLookup = employeeLookup;
        _leaveQuery = leaveQuery;
    }

    public async Task<EmployeeMonthlyReportDto> HandleAsync(GetEmployeeAttendanceQuery query, CancellationToken cancellationToken = default)
    {
        var year = query.Year;
        var month = query.Month;
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var firstDay = new DateOnly(year, month, 1);
        var lastDay = new DateOnly(year, month, daysInMonth);

        var tzId = await _settingsReader.GetStringAsync(SettingKeys.CompanyTimezone, cancellationToken) ?? "Asia/Dhaka";
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        var todayLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, timeZone));

        var records = await _context.AttendanceDays
            .AsNoTracking()
            .Where(a => a.EmployeeId == query.EmployeeId && a.WorkDate >= firstDay && a.WorkDate <= lastDay)
            .ToDictionaryAsync(a => a.WorkDate, cancellationToken);

        var joinDate = (await _employeeLookup.GetBasicInfoAsync(query.EmployeeId, cancellationToken))?.JoinDate;
        var leaveDates = (await _leaveQuery.GetApprovedLeaveDatesAsync(query.EmployeeId, firstDay, lastDay, cancellationToken)).ToHashSet();
        var trackedDays = (await _context.AttendanceDays
            .AsNoTracking()
            .Where(a => a.WorkDate >= firstDay && a.WorkDate <= lastDay)
            .Select(a => a.WorkDate)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var dayDtos = new List<EmployeeAttendanceDayDto>();
        int present = 0, late = 0, halfDay = 0, absent = 0, onLeave = 0, holiday = 0, weekend = 0;

        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(year, month, day);
            var shift = await _calendarQuery.GetShiftForEmployeeAsync(query.EmployeeId, date, cancellationToken);

            records.TryGetValue(date, out var record);
            bool isUpcoming = date > todayLocal;
            var resolved = AttendanceDayResolver.Resolve(
                date, todayLocal, joinDate, record?.Status,
                record?.CheckInUtc != null, !string.IsNullOrWhiteSpace(record?.Note),
                await _calendarQuery.IsHolidayAsync(date, cancellationToken),
                !await _calendarQuery.IsWorkingDayAsync(date, cancellationToken),
                leaveDates.Contains(date),
                trackedDays.Contains(date));

            if (!isUpcoming)
            {
                switch (resolved)
                {
                    case AttendanceStatus.Present: present++; break;
                    case AttendanceStatus.Late: late++; break;
                    case AttendanceStatus.HalfDay: halfDay++; break;
                    case AttendanceStatus.Absent: absent++; break;
                    case AttendanceStatus.OnLeave: onLeave++; break;
                    case AttendanceStatus.Holiday: holiday++; break;
                    case AttendanceStatus.Weekend: weekend++; break;
                }
            }

            TimeOnly? inLocal = record?.CheckInUtc is { } checkIn
                ? TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(checkIn, timeZone))
                : null;
            TimeOnly? outLocal = record?.CheckOutUtc is { } checkOut
                ? TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(checkOut, timeZone))
                : null;

            // A day with nothing to report is drawn as "-", the same as an upcoming one.
            dayDtos.Add(new EmployeeAttendanceDayDto(
                WorkDate: date,
                DayOfWeek: date.DayOfWeek.ToString(),
                CheckInTime: inLocal,
                CheckOutTime: outLocal,
                LateMinutes: record?.LateMinutes ?? 0,
                WorkedMinutes: record?.WorkedMinutes ?? 0,
                Status: resolved ?? AttendanceStatus.Absent,
                Note: record?.Note,
                ShiftName: shift?.ShiftName,
                IsUpcoming: isUpcoming || resolved == null
            ));
        }

        return new EmployeeMonthlyReportDto(
            EmployeeId: query.EmployeeId,
            Year: year,
            Month: month,
            PresentDays: present,
            LateDays: late,
            HalfDays: halfDay,
            AbsentDays: absent,
            OnLeaveDays: onLeave,
            HolidayDays: holiday,
            WeekendDays: weekend,
            Days: dayDtos
        );
    }
}
