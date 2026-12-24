using Hrms.Payroll.Application.Services;
using Hrms.Payroll.Domain.Enums;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hrms.Web.Areas.Payroll.Controllers;

/// <summary>All of the month's payslips (for totals and counts) and the page being shown.</summary>
public record PayrollMonthViewModel(DateOnly Month, IReadOnlyList<PayslipDto> Payslips, int Page)
{
    public const int PageSize = 50;
    public int PageCount => Math.Max(1, (Payslips.Count + PageSize - 1) / PageSize);
    public IEnumerable<PayslipDto> Rows => Payslips.Skip((Page - 1) * PageSize).Take(PageSize);
}

[Area("Payroll")]
[Authorize]
public class PayslipsController : Controller
{
    private readonly IPayrollService _payroll;
    private readonly ICurrentUser _currentUser;

    public PayslipsController(IPayrollService payroll, ICurrentUser currentUser)
    {
        _payroll = payroll;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Payroll.ViewAll)]
    public async Task<IActionResult> Index(int? year, int? month, int page = 1)
    {
        var selected = MonthOf(year, month);
        var payslips = await _payroll.GetMonthAsync(selected);
        var last = new PayrollMonthViewModel(selected, payslips, 1).PageCount;
        return View(new PayrollMonthViewModel(selected, payslips, Math.Clamp(page, 1, last)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Payroll.Generate)]
    public async Task<IActionResult> Generate(int year, int month)
    {
        var selected = MonthOf(year, month);
        var result = await _payroll.GenerateAsync(selected);
        return Report(selected, result.IsSuccess, result.IsSuccess ? result.Value : null, result.IsSuccess ? null : result.Error.Message);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Payroll.Generate)]
    public async Task<IActionResult> Recalculate(int year, int month)
    {
        var selected = MonthOf(year, month);
        var result = await _payroll.RecalculateAsync(selected);
        return Report(selected, result.IsSuccess, result.IsSuccess ? result.Value : null, result.IsSuccess ? null : result.Error.Message);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Payroll.Generate)]
    public async Task<IActionResult> Deductions(Guid id, decimal amount, string? note, string rowVersion, int year, int month)
    {
        var version = new byte[8];
        if (!Convert.TryFromBase64String(rowVersion ?? string.Empty, version, out _))
        {
            TempData["ErrorMessage"] = "Reload the page and try again.";
        }
        else
        {
            var result = await _payroll.UpdateDeductionsAsync(id, amount, note, version);
            TempData[result.IsSuccess ? "SuccessMessage" : "ErrorMessage"] =
                result.IsSuccess ? "Deduction saved." : result.Error.Message;
        }

        return RedirectToAction(nameof(Index), new { year, month });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Payroll.Publish)]
    public async Task<IActionResult> Publish(int year, int month)
    {
        var selected = MonthOf(year, month);
        var result = await _payroll.PublishAsync(selected);
        TempData[result.IsSuccess ? "SuccessMessage" : "ErrorMessage"] =
            result.IsSuccess ? $"Published {result.Value} payslip(s)." : result.Error.Message;
        return RedirectToAction(nameof(Index), new { year = selected.Year, month = selected.Month });
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Payroll.ViewAll)]
    public async Task<IActionResult> Export(int? year, int? month)
    {
        var selected = MonthOf(year, month);
        var bytes = _payroll.ExportRegister(await _payroll.GetMonthAsync(selected));
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"payroll-{selected:yyyy-MM}.xlsx");
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Payroll.ViewOwn)]
    public async Task<IActionResult> My()
    {
        var payslips = _currentUser.EmployeeId is { } employeeId
            ? await _payroll.GetPublishedForEmployeeAsync(employeeId)
            : Array.Empty<PayslipDto>();
        return View(payslips);
    }

    /// <summary>Printable payslip. Employees reach only their own published ones.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var payslip = await _payroll.GetAsync(id);
        var allowed = payslip != null &&
                      (_currentUser.HasPermission(Permissions.Payroll.ViewAll) ||
                       (_currentUser.HasPermission(Permissions.Payroll.ViewOwn) &&
                        payslip.EmployeeId == _currentUser.EmployeeId &&
                        payslip.Status == PayslipStatus.Published));
        if (!allowed)
        {
            // The same answer whether it is missing or not theirs, so ids cannot be probed.
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return View(payslip);
    }

    private IActionResult Report(DateOnly month, bool success, PayrollRunResult? run, string? error)
    {
        if (success && run != null)
        {
            TempData["SuccessMessage"] = $"{run.Count} payslip(s) calculated for {month:MMMM yyyy}.";
            if (run.Warnings.Count > 0)
            {
                var shown = run.Warnings.Take(8).ToList();
                if (run.Warnings.Count > shown.Count)
                {
                    shown.Add($"... and {run.Warnings.Count - shown.Count} more.");
                }

                TempData["WarningMessage"] = string.Join(" | ", shown);
            }
        }
        else
        {
            TempData["ErrorMessage"] = error;
        }

        return RedirectToAction(nameof(Index), new { year = month.Year, month = month.Month });
    }

    private static DateOnly MonthOf(int? year, int? month)
    {
        var today = SystemClock.Today;
        var y = year is >= 2000 and <= 2100 ? year.Value : today.Year;
        var m = month is >= 1 and <= 12 ? month.Value : today.Month;
        return new DateOnly(y, m, 1);
    }
}
