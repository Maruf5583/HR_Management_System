using ClosedXML.Excel;
using Hrms.Attendance.Contracts;
using Hrms.Calendar.Contracts;
using Hrms.Employees.Contracts;
using Hrms.Identity.Contracts;
using Hrms.Leave.Contracts;
using Hrms.Notifications.Contracts;
using Hrms.Payroll.Application.Abstractions;
using Hrms.Payroll.Application.Services;
using Hrms.Payroll.Domain.Entities;
using Hrms.Payroll.Domain.Enums;
using Hrms.Payroll.Domain.Services;
using Hrms.Settings.Contracts;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Payroll.Infrastructure.Services;

public class PayrollService : IPayrollService
{
    private readonly IPayrollDbContext _context;
    private readonly IEmployeeLookup _employees;
    private readonly ICalendarQuery _calendar;
    private readonly ILeaveQuery _leave;
    private readonly IAttendanceQuery _attendance;
    private readonly ISettingsReader _settings;
    private readonly IIdentityService _identity;
    private readonly INotificationSender _notifications;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public PayrollService(
        IPayrollDbContext context,
        IEmployeeLookup employees,
        ICalendarQuery calendar,
        ILeaveQuery leave,
        IAttendanceQuery attendance,
        ISettingsReader settings,
        IIdentityService identity,
        INotificationSender notifications,
        ICurrentUser currentUser,
        IClock clock)
    {
        _context = context;
        _employees = employees;
        _calendar = calendar;
        _leave = leave;
        _attendance = attendance;
        _settings = settings;
        _identity = identity;
        _notifications = notifications;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<IReadOnlyList<PayslipDto>> GetMonthAsync(DateOnly month, CancellationToken cancellationToken = default)
    {
        var first = FirstOfMonth(month);
        var payslips = await _context.Payslips.AsNoTracking().Where(p => p.Month == first).ToListAsync(cancellationToken);
        return (await ToDtosAsync(payslips, cancellationToken)).OrderBy(p => p.EmployeeCode).ToList();
    }

    public async Task<IReadOnlyList<PayslipDto>> GetPublishedForEmployeeAsync(Guid employeeId, CancellationToken cancellationToken = default)
    {
        var payslips = await _context.Payslips.AsNoTracking()
            .Where(p => p.EmployeeId == employeeId && p.Status == PayslipStatus.Published)
            .OrderByDescending(p => p.Month)
            .ToListAsync(cancellationToken);
        return await ToDtosAsync(payslips, cancellationToken);
    }

    public async Task<PayslipDto?> GetAsync(Guid payslipId, CancellationToken cancellationToken = default)
    {
        var payslip = await _context.Payslips.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PayslipId == payslipId, cancellationToken);
        return payslip == null ? null : (await ToDtosAsync(new[] { payslip }, cancellationToken))[0];
    }

    public async Task<Result<PayrollRunResult>> GenerateAsync(DateOnly month, CancellationToken cancellationToken = default)
    {
        var first = FirstOfMonth(month);
        if (await _context.Payslips.AnyAsync(p => p.Month == first, cancellationToken))
        {
            return Result<PayrollRunResult>.Failure("Payroll for this month is already generated. Use Recalculate drafts instead.");
        }

        return await RunAsync(first, cancellationToken);
    }

    public async Task<Result<PayrollRunResult>> RecalculateAsync(DateOnly month, CancellationToken cancellationToken = default)
    {
        var first = FirstOfMonth(month);
        if (!await _context.Payslips.AnyAsync(p => p.Month == first, cancellationToken))
        {
            return Result<PayrollRunResult>.Failure("Generate this month's payroll first.");
        }

        return await RunAsync(first, cancellationToken);
    }

    private async Task<Result<PayrollRunResult>> RunAsync(DateOnly first, CancellationToken cancellationToken)
    {
        var today = _clock.TodayLocal;
        if (first > FirstOfMonth(today))
        {
            return Result<PayrollRunResult>.Failure("Payroll cannot be generated for a future month.");
        }

        var last = first.AddMonths(1).AddDays(-1);
        var divisor = (int)await _settings.GetDecimalAsync(SettingKeys.PayrollPerDayDivisor, cancellationToken);
        if (divisor <= 0)
        {
            return Result<PayrollRunResult>.Failure("Set a per-day divisor greater than zero in Settings.");
        }

        var workingDays = new List<DateOnly>();
        for (var date = first; date <= last; date = date.AddDays(1))
        {
            if (!await _calendar.IsHolidayAsync(date, cancellationToken) &&
                await _calendar.IsWorkingDayAsync(date, cancellationToken))
            {
                workingDays.Add(date);
            }
        }

        var existing = await _context.Payslips
            .Where(p => p.Month == first)
            .ToDictionaryAsync(p => p.EmployeeId, cancellationToken);

        var warnings = new List<string>();
        if (last >= today)
        {
            warnings.Add("This month has not ended yet: recalculate after the last working day.");
        }

        var count = 0;
        foreach (var person in await _employees.GetAllEmployeesAsync(cancellationToken))
        {
            existing.TryGetValue(person.EmployeeId, out var payslip);
            if (payslip?.Status == PayslipStatus.Published)
            {
                continue;
            }

            var info = await _employees.GetBasicInfoAsync(person.EmployeeId, cancellationToken);
            if (info == null || info.JoinDate > last || (info.ExitDate.HasValue && info.ExitDate.Value < first))
            {
                continue;
            }

            var summary = await _attendance.GetMonthlySummaryAsync(person.EmployeeId, first, cancellationToken);
            var unpaidLeave = await _leave.GetUnpaidLeaveDaysAsync(person.EmployeeId, first, cancellationToken);
            var label = $"{info.EmployeeCode} {info.FullName}";

            // Days with no record at all are never deducted; HR is asked to look at them.
            var recorded = await _attendance.GetRecordedDatesAsync(person.EmployeeId, first, last, cancellationToken);
            var missing = workingDays.Count(d => d < today && d >= info.JoinDate &&
                                                 (info.ExitDate == null || d <= info.ExitDate.Value) &&
                                                 !recorded.Contains(d));
            if (missing > 0)
            {
                warnings.Add($"{label}: {missing} working day(s) have no attendance record and were not deducted.");
            }

            if (info.JoinDate > first || (info.ExitDate.HasValue && info.ExitDate.Value < last))
            {
                warnings.Add($"{label}: joined or left during this month. Add a deduction if the salary should be pro-rated.");
            }

            if (info.GradeSalary <= 0)
            {
                warnings.Add($"{label}: the grade has no salary.");
            }

            if (payslip == null)
            {
                payslip = new Payslip { PayslipId = Guid.NewGuid(), EmployeeId = person.EmployeeId, Month = first };
                _context.Payslips.Add(payslip);
            }

            var amounts = PayslipCalculator.Calculate(
                info.GradeSalary, divisor, unpaidLeave, summary.AbsentDays, payslip.OtherDeductions);

            payslip.BaseSalary = info.GradeSalary;
            payslip.PerDayDivisor = divisor;
            payslip.PerDayRate = amounts.PerDayRate;
            payslip.WorkingDays = workingDays.Count;
            payslip.PresentDays = summary.PresentDays + summary.LateDays + summary.HalfDays;
            payslip.UnpaidLeaveDays = unpaidLeave;
            payslip.AbsentDays = summary.AbsentDays;
            payslip.LeaveCut = amounts.LeaveCut;
            payslip.NetPay = amounts.NetPay;
            count++;
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique (EmployeeId, Month) key or a row version stopped a second run.
            return Result<PayrollRunResult>.Failure("Someone else changed this payroll at the same time. Reload and try again.");
        }

        return Result<PayrollRunResult>.Success(new PayrollRunResult(count, warnings));
    }

    public async Task<Result> UpdateDeductionsAsync(
        Guid payslipId,
        decimal amount,
        string? note,
        byte[] rowVersion,
        CancellationToken cancellationToken = default)
    {
        var payslip = await _context.Payslips.FirstOrDefaultAsync(p => p.PayslipId == payslipId, cancellationToken);
        if (payslip == null)
        {
            return Result.Failure("Payslip not found.");
        }

        if (payslip.Status != PayslipStatus.Draft)
        {
            return Result.Failure("A published payslip cannot be changed.");
        }

        if (_currentUser.IsActingOnSelf(payslip.EmployeeId))
        {
            return Result.Failure("You cannot change the deductions on your own payslip.");
        }

        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (amount < 0 || amount > payslip.BaseSalary - payslip.LeaveCut)
        {
            return Result.Failure("The deduction must be between zero and the salary left after the leave cut.");
        }

        if (amount > 0 && note == null)
        {
            return Result.Failure("Write a note explaining the deduction.");
        }

        if (note?.Length > 500)
        {
            return Result.Failure("The note cannot be longer than 500 characters.");
        }

        var amounts = PayslipCalculator.Calculate(
            payslip.BaseSalary, payslip.PerDayDivisor, payslip.UnpaidLeaveDays, payslip.AbsentDays, amount);

        payslip.OtherDeductions = Math.Round(amount, 2);
        payslip.DeductionNote = note;
        payslip.NetPay = amounts.NetPay;

        ((DbContext)_context).Entry(payslip).Property(p => p.RowVersion).OriginalValue = rowVersion;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("Someone else changed this payslip. Reload and try again.");
        }

        return Result.Success();
    }

    public async Task<Result<int>> PublishAsync(DateOnly month, CancellationToken cancellationToken = default)
    {
        var first = FirstOfMonth(month);
        var drafts = await _context.Payslips
            .Where(p => p.Month == first && p.Status == PayslipStatus.Draft)
            .ToListAsync(cancellationToken);
        if (drafts.Count == 0)
        {
            return Result<int>.Failure("There are no draft payslips to publish for this month.");
        }

        foreach (var payslip in drafts)
        {
            payslip.Status = PayslipStatus.Published;
            payslip.PublishedAtUtc = _clock.UtcNow;
            payslip.PublishedByUserId = _currentUser.UserId;
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<int>.Failure("A payslip changed while publishing. Reload and try again.");
        }

        foreach (var payslip in drafts)
        {
            var userId = await _identity.GetUserIdByEmployeeIdAsync(payslip.EmployeeId, cancellationToken);
            if (userId.HasValue)
            {
                await _notifications.SendAsync(
                    userId.Value,
                    "Payslip published",
                    $"Your payslip for {first:MMMM yyyy} is ready.",
                    "/Payroll/Payslips/My",
                    cancellationToken);
            }
        }

        return Result<int>.Success(drafts.Count);
    }

    public byte[] ExportRegister(IReadOnlyList<PayslipDto> payslips)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Payroll register");

        string[] headers =
        {
            "Code", "Employee", "Month", "Base salary", "Divisor", "Per day", "Working days", "Present",
            "Unpaid leave", "Absent", "Leave cut", "Other deductions", "Note", "Net pay", "Status"
        };
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cell(1, column + 1).Value = headers[column];
        }

        sheet.Row(1).Style.Font.Bold = true;

        var row = 2;
        foreach (var p in payslips)
        {
            sheet.Cell(row, 1).Value = p.EmployeeCode;
            sheet.Cell(row, 2).Value = p.EmployeeName;
            sheet.Cell(row, 3).Value = p.Month.ToString("yyyy-MM");
            sheet.Cell(row, 4).Value = p.BaseSalary;
            sheet.Cell(row, 5).Value = p.PerDayDivisor;
            sheet.Cell(row, 6).Value = p.PerDayRate;
            sheet.Cell(row, 7).Value = p.WorkingDays;
            sheet.Cell(row, 8).Value = p.PresentDays;
            sheet.Cell(row, 9).Value = p.UnpaidLeaveDays;
            sheet.Cell(row, 10).Value = p.AbsentDays;
            sheet.Cell(row, 11).Value = p.LeaveCut;
            sheet.Cell(row, 12).Value = p.OtherDeductions;
            sheet.Cell(row, 13).Value = p.DeductionNote ?? string.Empty;
            sheet.Cell(row, 14).Value = p.NetPay;
            sheet.Cell(row, 15).Value = p.Status.ToString();
            row++;
        }

        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private async Task<IReadOnlyList<PayslipDto>> ToDtosAsync(
        IReadOnlyList<Payslip> payslips,
        CancellationToken cancellationToken)
    {
        var names = (await _employees.GetAllEmployeesAsync(cancellationToken)).ToDictionary(e => e.EmployeeId);
        return payslips.Select(p =>
        {
            names.TryGetValue(p.EmployeeId, out var person);
            return new PayslipDto(
                p.PayslipId, p.EmployeeId, person?.EmployeeCode ?? "", person?.FullName ?? "Unknown Employee",
                p.Month, p.BaseSalary, p.PerDayDivisor, p.PerDayRate, p.WorkingDays, p.PresentDays,
                p.UnpaidLeaveDays, p.AbsentDays, p.LeaveCut, p.OtherDeductions, p.DeductionNote, p.NetPay,
                p.Status, p.PublishedAtUtc, p.RowVersion);
        }).ToList();
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);
}
