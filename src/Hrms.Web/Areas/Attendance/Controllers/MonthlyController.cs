using Hrms.Attendance.Application.Models;
using Hrms.Attendance.Application.Queries.GetMonthlyAttendance;
using Hrms.Reports.Application.Abstractions;
using Hrms.Reports.Application.Models;
using Hrms.Web.Infrastructure;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Areas.Attendance.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hrms.Web.Areas.Attendance.Controllers;

[Area("Attendance")]
[Authorize]
public class MonthlyController : Controller
{
    private readonly IGetMonthlyAttendanceHandler _monthlyAttendanceHandler;
    private readonly IClock _clock;
    private readonly IReportsQueryService _reports;
    private readonly ChartColorService _chartColors;

    public MonthlyController(
        IGetMonthlyAttendanceHandler monthlyAttendanceHandler,
        IClock clock,
        IReportsQueryService reports,
        ChartColorService chartColors)
    {
        _monthlyAttendanceHandler = monthlyAttendanceHandler;
        _clock = clock;
        _reports = reports;
        _chartColors = chartColors;
    }

    [Authorize(Policy = Permissions.Attendance.ViewAll)]
    [HttpGet]
    public async Task<IActionResult> Index(int? year, int? month, string? search)
    {
        var today = _clock.TodayLocal;
        int y = year ?? today.Year;
        int m = month ?? today.Month;

        if (m < 1 || m > 12)
        {
            m = today.Month;
        }

        var result = await _monthlyAttendanceHandler.HandleAsync(new GetMonthlyAttendanceQuery(y, m, search));

        var viewModel = new MonthlyAttendanceViewModel
        {
            Year = result.Year,
            Month = result.Month,
            DaysInMonth = result.DaysInMonth,
            SearchTerm = search,
            Employees = result.Employees
        };

        ViewData["Charts"] = await DepartmentChartAsync(result.Employees);

        return View(viewModel);
    }

    // Share of working days attended in each department, for the rows shown in the table
    private async Task<IReadOnlyList<ChartSpec>> DepartmentChartAsync(IReadOnlyList<MonthlyEmployeeAttendanceDto> employees)
    {
        var departmentByCode = (await _reports.GetEmployeeReportAsync(new EmployeeReportFilter(null, null, null, null)))
            .ToDictionary(e => e.EmployeeCode, e => e.DepartmentName);

        var rates = employees
            .GroupBy(e => departmentByCode.GetValueOrDefault(e.EmployeeCode, "Other"))
            .Select(g => new
            {
                Name = g.Key,
                Attended = g.Sum(e => e.PresentCount + e.LateCount + e.HalfDayCount),
                Absent = g.Sum(e => e.AbsentCount)
            })
            .Where(g => g.Attended + g.Absent > 0)
            .OrderBy(g => g.Name)
            .Select(g => new { g.Name, Rate = Math.Round(100m * g.Attended / (g.Attended + g.Absent), 1) })
            .ToList();

        var colors = await _chartColors.GetAsync();

        return new[]
        {
            new ChartSpec("Attendance rate by department (%)", "bar", rates.Select(r => r.Name).ToArray(),
                new[] { new ChartSeries("Attendance %", rates.Select(r => r.Rate).ToArray()) })
            {
                Width = "col-12",
                Height = 300,
                Distributed = true,
                Colors = colors.ForDepartments(rates.Select(r => r.Name))
            }
        };
    }
}
