using Hrms.Assets.Application.Models;
using Hrms.Reports.Application.Models;
using Hrms.Web.Infrastructure;

namespace Hrms.Web.Areas.Employees.Models;

/// <summary>The figures and the attendance chart around the employee's own profile.</summary>
public sealed record ProfileInsights(
    EmployeeDashboardDto? Dashboard,
    IReadOnlyList<MyAssetDto> Assets,
    IReadOnlyList<ChartSpec> Charts)
{
    public static ProfileInsights Build(
        EmployeeDashboardDto? dashboard,
        IReadOnlyList<EmployeeMonthAttendanceDto> months,
        IReadOnlyList<MyAssetDto> assets,
        ChartColors colors)
    {
        var attendance = new ChartSpec("Monthly attendance (days)", "bar",
            months.Select(m => m.Month.ToString("MMM yy")).ToArray(),
            new[]
            {
                new ChartSeries("Present", months.Select(m => (decimal)(m.Present + m.Late + m.HalfDay)).ToArray(), colors.Status("Present")),
                new ChartSeries("Absent", months.Select(m => (decimal)m.Absent).ToArray(), colors.Status("Absent"))
            }) { Width = "col-12", Height = 270, Note = "Last 6 months" };

        return new ProfileInsights(dashboard, assets, new[] { attendance });
    }
}
