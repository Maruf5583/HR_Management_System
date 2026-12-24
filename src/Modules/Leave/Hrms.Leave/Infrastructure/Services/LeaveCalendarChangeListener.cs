using Hrms.Attendance.Contracts;
using Hrms.Calendar.Contracts;
using Hrms.Leave.Application.Abstractions;
using Hrms.Leave.Application.Services;
using Hrms.Leave.Domain.Enums;
using Hrms.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Leave.Infrastructure.Services;

/// <summary>A new or removed holiday (or weekly off) changes leave day counts and attendance.</summary>
public class LeaveCalendarChangeListener : ICalendarChangeListener
{
    private readonly ILeaveDbContext _context;
    private readonly ILeaveDaysCalculator _daysCalculator;
    private readonly ILeaveYearHelper _yearHelper;
    private readonly ILeaveBalanceRepository _balances;
    private readonly IAttendanceMarker _attendanceMarker;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public LeaveCalendarChangeListener(
        ILeaveDbContext context,
        ILeaveDaysCalculator daysCalculator,
        ILeaveYearHelper yearHelper,
        ILeaveBalanceRepository balances,
        IAttendanceMarker attendanceMarker,
        ICurrentUser currentUser,
        IClock clock)
    {
        _context = context;
        _daysCalculator = daysCalculator;
        _yearHelper = yearHelper;
        _balances = balances;
        _attendanceMarker = attendanceMarker;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task DatesChangedAsync(IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken = default)
    {
        if (dates.Count == 0)
        {
            return;
        }

        var from = dates.Min();
        var to = dates.Max();

        var records = await _context.LeaveRecords
            .Where(r => (r.Status == LeaveRecordStatus.Approved || r.Status == LeaveRecordStatus.Pending) &&
                        r.StartDate <= to && r.EndDate >= from)
            .ToListAsync(cancellationToken);
        var affected = records.Where(r => dates.Any(d => d >= r.StartDate && d <= r.EndDate)).ToList();

        foreach (var record in affected)
        {
            var total = await _daysCalculator.CalculateTotalDaysAsync(record.StartDate, record.EndDate, record.IsHalfDay, cancellationToken);
            var difference = total - record.TotalDays;
            if (difference == 0m)
            {
                continue;
            }

            record.TotalDays = total;
            record.UpdatedAtUtc = _clock.UtcNow;
            record.UpdatedByUserId = _currentUser.UserId;

            if (record.Status == LeaveRecordStatus.Approved)
            {
                var year = await _yearHelper.GetLeaveYearAsync(record.StartDate, cancellationToken);
                var balance = await _balances.GetByEmployeeTypeYearAsync(record.EmployeeId, record.LeaveTypeId, year, cancellationToken);
                if (balance != null)
                {
                    balance.Used = Math.Max(0m, balance.Used + difference);
                    balance.UpdatedAtUtc = _clock.UtcNow;
                    balance.UpdatedByUserId = _currentUser.UserId;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        await _attendanceMarker.RecalculateCalendarDatesAsync(dates, cancellationToken);

        // Days that have become working days inside an approved leave need their leave row.
        foreach (var record in affected.Where(r => r.Status == LeaveRecordStatus.Approved))
        {
            foreach (var date in dates.Where(d => d >= record.StartDate && d <= record.EndDate))
            {
                await _attendanceMarker.MarkOnLeaveAsync(record.EmployeeId, date, date, record.IsHalfDay, cancellationToken);
            }
        }
    }
}
