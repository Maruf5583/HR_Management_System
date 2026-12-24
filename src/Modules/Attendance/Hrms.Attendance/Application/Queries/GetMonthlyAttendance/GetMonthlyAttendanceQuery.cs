using Hrms.Attendance.Application.Abstractions;
using Hrms.Attendance.Application.Models;
using Hrms.Attendance.Domain.Enums;
using Hrms.Attendance.Domain.Services;
using Hrms.Calendar.Contracts;
using Hrms.Leave.Contracts;
using Hrms.Shared.Abstractions;
using Hrms.Employees.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Attendance.Application.Queries.GetMonthlyAttendance;

public record GetMonthlyAttendanceQuery(
    int Year,
    int Month,
    string? SearchTerm = null
);

public interface IGetMonthlyAttendanceHandler
{
    Task<MonthlyAttendanceDto> HandleAsync(GetMonthlyAttendanceQuery query, CancellationToken cancellationToken = default);
}

public class GetMonthlyAttendanceHandler : IGetMonthlyAttendanceHandler
{
    private readonly IAttendanceDbContext _context;
    private readonly IEmployeeLookup _employeeLookup;
    private readonly ICalendarQuery _calendarQuery;
    private readonly ILeaveQuery _leaveQuery;
    private readonly IClock _clock;

    public GetMonthlyAttendanceHandler(
        IAttendanceDbContext context,
        IEmployeeLookup employeeLookup,
        ICalendarQuery calendarQuery,
        ILeaveQuery leaveQuery,
        IClock clock)
    {
        _context = context;
        _employeeLookup = employeeLookup;
        _calendarQuery = calendarQuery;
        _leaveQuery = leaveQuery;
        _clock = clock;
    }

    public async Task<MonthlyAttendanceDto> HandleAsync(GetMonthlyAttendanceQuery query, CancellationToken cancellationToken = default)
    {
        var year = query.Year;
        var month = query.Month;
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var firstDay = new DateOnly(year, month, 1);
        var lastDay = new DateOnly(year, month, daysInMonth);

        var activeEmployees = await _employeeLookup.GetActiveEmployeesDropdownAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var search = query.SearchTerm.Trim().ToLowerInvariant();
            activeEmployees = activeEmployees
                .Where(e => e.FullName.ToLowerInvariant().Contains(search) || e.EmployeeCode.ToLowerInvariant().Contains(search))
                .ToList();
        }

        var records = await _context.AttendanceDays
            .AsNoTracking()
            .Where(a => a.WorkDate >= firstDay && a.WorkDate <= lastDay)
            .ToListAsync(cancellationToken);

        var recordsByEmployee = records
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(a => a.WorkDate.Day));

        var today = _clock.TodayLocal;
        var trackedDays = records.Select(r => r.WorkDate.Day).ToHashSet();
        var holidays = new HashSet<int>();
        var weeklyOffs = new HashSet<int>();
        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateOnly(year, month, day);
            if (await _calendarQuery.IsHolidayAsync(date, cancellationToken)) holidays.Add(day);
            if (!await _calendarQuery.IsWorkingDayAsync(date, cancellationToken)) weeklyOffs.Add(day);
        }

        var employeeDtos = new List<MonthlyEmployeeAttendanceDto>();

        foreach (var emp in activeEmployees.OrderBy(e => e.EmployeeCode))
        {
            var dailyMap = new Dictionary<int, AttendanceStatus?>();
            int present = 0, late = 0, halfDay = 0, absent = 0, onLeave = 0, holiday = 0, weekend = 0;

            recordsByEmployee.TryGetValue(emp.EmployeeId, out var empDays);
            var joinDate = (await _employeeLookup.GetBasicInfoAsync(emp.EmployeeId, cancellationToken))?.JoinDate;
            var leaveDates = (await _leaveQuery.GetApprovedLeaveDatesAsync(emp.EmployeeId, firstDay, lastDay, cancellationToken)).ToHashSet();

            for (int day = 1; day <= daysInMonth; day++)
            {
                var date = new DateOnly(year, month, day);
                var record = empDays != null && empDays.TryGetValue(day, out var found) ? found : null;

                // Future days show only what has actually been saved.
                var status = date > today
                    ? record?.Status
                    : AttendanceDayResolver.Resolve(
                        date, today, joinDate, record?.Status,
                        record?.CheckInUtc != null, !string.IsNullOrWhiteSpace(record?.Note),
                        holidays.Contains(day), weeklyOffs.Contains(day), leaveDates.Contains(date),
                        trackedDays.Contains(day));

                dailyMap[day] = status;
                switch (status)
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

            employeeDtos.Add(new MonthlyEmployeeAttendanceDto(
                EmployeeId: emp.EmployeeId,
                EmployeeCode: emp.EmployeeCode,
                FullName: emp.FullName,
                DailyStatuses: dailyMap,
                PresentCount: present,
                LateCount: late,
                HalfDayCount: halfDay,
                AbsentCount: absent,
                OnLeaveCount: onLeave,
                HolidayCount: holiday,
                WeekendCount: weekend
            ));
        }

        return new MonthlyAttendanceDto(
            Year: year,
            Month: month,
            DaysInMonth: daysInMonth,
            Employees: employeeDtos
        );
    }
}
