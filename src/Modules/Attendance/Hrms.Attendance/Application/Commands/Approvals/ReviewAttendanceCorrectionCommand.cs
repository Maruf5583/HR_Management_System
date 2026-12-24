using Hrms.Attendance.Application.Abstractions;
using Hrms.Attendance.Domain.Entities;
using Hrms.Attendance.Domain.Enums;
using Hrms.Attendance.Domain.Services;
using Hrms.Calendar.Contracts;
using Hrms.Identity.Contracts;
using Hrms.Leave.Contracts;
using Hrms.Notifications.Contracts;
using Hrms.Settings.Contracts;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Attendance.Application.Commands.Approvals;

public record ReviewAttendanceCorrectionCommand(
    Guid RequestId,
    Guid ReviewedByUserId,
    bool Approve,
    string? Remarks
);

public interface IReviewAttendanceCorrectionHandler
{
    Task<Result> HandleAsync(ReviewAttendanceCorrectionCommand command, CancellationToken cancellationToken = default);
}

public class ReviewAttendanceCorrectionHandler : IReviewAttendanceCorrectionHandler
{
    private readonly IAttendanceDbContext _context;
    private readonly ICalendarQuery _calendarQuery;
    private readonly IIdentityService _identityService;
    private readonly INotificationSender _notificationSender;
    private readonly IClock _clock;

    private readonly ILeaveQuery _leaveQuery;
    private readonly ISettingsReader _settingsReader;

    public ReviewAttendanceCorrectionHandler(
        ILeaveQuery leaveQuery,
        ISettingsReader settingsReader,
        IAttendanceDbContext context,
        ICalendarQuery calendarQuery,
        IIdentityService identityService,
        INotificationSender notificationSender,
        IClock clock)
    {
        _leaveQuery = leaveQuery;
        _settingsReader = settingsReader;
        _context = context;
        _calendarQuery = calendarQuery;
        _identityService = identityService;
        _notificationSender = notificationSender;
        _clock = clock;
    }

    public async Task<Result> HandleAsync(ReviewAttendanceCorrectionCommand command, CancellationToken cancellationToken = default)
    {
        var request = await _context.AttendanceRequests
            .FirstOrDefaultAsync(r => r.AttendanceRequestId == command.RequestId, cancellationToken);

        if (request == null)
        {
            return Result.Failure(Error.NotFound("Attendance request not found."));
        }

        if (request.Status != AttendanceRequestStatus.Pending)
        {
            return Result.Failure(Error.Conflict("This request has already been processed."));
        }

        var employeeUserId = await _identityService.GetUserIdByEmployeeIdAsync(request.EmployeeId, cancellationToken);
        if (employeeUserId.HasValue && employeeUserId.Value == command.ReviewedByUserId)
        {
            return Result.Failure(Error.Validation("You cannot approve or reject your own attendance regularization request. An independent HR manager or Administrator must review it."));
        }

        if (command.Remarks?.Length > 500)
        {
            return Result.Failure(Error.Validation("Remarks cannot exceed 500 characters."));
        }

        request.ReviewedByUserId = command.ReviewedByUserId;
        request.ReviewedAtUtc = _clock.UtcNow;
        request.ReviewRemarks = command.Remarks?.Trim();

        if (command.Approve)
        {
            request.Status = AttendanceRequestStatus.Approved;

            var shift = await _calendarQuery.GetShiftForEmployeeAsync(request.EmployeeId, request.WorkDate, cancellationToken);
            var day = await _context.AttendanceDays
                .FirstOrDefaultAsync(a => a.EmployeeId == request.EmployeeId && a.WorkDate == request.WorkDate, cancellationToken);

            // A correction that only supplies the check-in must not erase a recorded check-out.
            var checkOutUtc = request.RequestedCheckOutUtc
                ?? (day?.CheckOutUtc >= request.RequestedCheckInUtc ? day.CheckOutUtc : null);

            var isHoliday = await _calendarQuery.IsHolidayAsync(request.WorkDate, cancellationToken);
            var isWorkingDay = await _calendarQuery.IsWorkingDayAsync(request.WorkDate, cancellationToken);
            var isOnLeave = await _leaveQuery.IsOnLeaveAsync(request.EmployeeId, request.WorkDate, cancellationToken);
            var isHalfDayLeave = isOnLeave && await _leaveQuery.IsHalfDayLeaveAsync(request.EmployeeId, request.WorkDate, cancellationToken);
            var tzId = await _settingsReader.GetStringAsync(SettingKeys.CompanyTimezone, cancellationToken) ?? "Asia/Dhaka";

            // Same rules as the daily sheet, so approval cannot turn a holiday, weekend or leave into Present.
            var calc = AttendanceStatusCalculator.Calculate(
                workDate: request.WorkDate,
                isHoliday: isHoliday,
                isWeeklyOff: !isWorkingDay,
                holidayPriority: await _settingsReader.GetStringAsync(SettingKeys.AttendanceHolidayPriority, cancellationToken) ?? "Holiday",
                isOnLeave: isOnLeave,
                checkInUtc: request.RequestedCheckInUtc,
                checkOutUtc: checkOutUtc,
                candidateShiftVersionId: shift?.ShiftVersionId,
                shiftStartTime: shift?.StartTime,
                graceMinutes: shift?.GraceMinutes ?? 0,
                breakMinutes: shift?.BreakMinutes ?? 0,
                halfDayHours: await _settingsReader.GetDecimalAsync(SettingKeys.AttendanceHalfDayHours, cancellationToken),
                timeZone: TimeZoneInfo.FindSystemTimeZoneById(tzId),
                isWorkdayComplete: request.WorkDate < _clock.TodayLocal || checkOutUtc.HasValue,
                isHalfDayLeave: isHalfDayLeave);

            var note = $"Regularized: {request.Reason}";
            if (note.Length > 500)
            {
                note = note[..500];
            }

            if (day == null)
            {
                day = new AttendanceDay
                {
                    AttendanceDayId = Guid.NewGuid(),
                    EmployeeId = request.EmployeeId,
                    WorkDate = request.WorkDate
                };
                _context.AttendanceDays.Add(day);
            }

            day.ShiftVersionId = calc.ShiftVersionId;
            day.CheckInUtc = request.RequestedCheckInUtc;
            day.CheckOutUtc = checkOutUtc;
            day.LateMinutes = calc.LateMinutes;
            day.WorkedMinutes = calc.WorkedMinutes;
            day.Status = calc.Status;
            day.Note = note;

            if (employeeUserId.HasValue)
            {
                await _notificationSender.SendAsync(
                    employeeUserId.Value,
                    "Attendance Request Approved",
                    $"Your attendance correction request for {request.WorkDate:dd MMM yyyy} has been approved.",
                    "/Attendance/MyAttendance?tab=fix-attendance",
                    cancellationToken);
            }
        }
        else
        {
            request.Status = AttendanceRequestStatus.Rejected;

            if (employeeUserId.HasValue)
            {
                var reasonText = string.IsNullOrWhiteSpace(command.Remarks) ? "No remarks provided" : command.Remarks.Trim();
                await _notificationSender.SendAsync(
                    employeeUserId.Value,
                    "Attendance Request Rejected",
                    $"Your attendance correction request for {request.WorkDate:dd MMM yyyy} was rejected. Note: {reasonText}",
                    "/Attendance/MyAttendance?tab=fix-attendance",
                    cancellationToken);
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
