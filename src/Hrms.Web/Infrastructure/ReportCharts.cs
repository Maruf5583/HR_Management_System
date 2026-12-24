using Hrms.Attendance.Domain.Enums;
using Hrms.Reports.Application.Models;

namespace Hrms.Web.Infrastructure;

/// <summary>Charts for the report pages, built from the same filtered rows as the tables below them.</summary>
public static class ReportCharts
{
    private const string Teal = "#25a194";
    private const string Orange = "#ff7a2c";
    private const string Purple = "#ab0ce0";
    private const string Blue = "#04b4ff";
    private const string Green = "#00c31d";
    private const string Red = "#dc2626";
    private const string Navy = "#2b55ff";
    private const string Grey = "#9aa4b2";

    public static IReadOnlyList<ChartSpec> Attendance(AttendanceReportSummaryDto summary, ChartColors colors)
    {
        var days = summary.Items.GroupBy(x => x.WorkDate).OrderBy(g => g.Key).TakeLast(31).ToList();
        var departments = summary.Items.GroupBy(x => x.DepartmentName).OrderBy(g => g.Key).ToList();

        decimal[] CountBy<TKey>(IEnumerable<IGrouping<TKey, AttendanceReportItemDto>> groups, AttendanceStatus status) =>
            groups.Select(g => (decimal)g.Count(x => x.Status == status)).ToArray();

        return new[]
        {
            Donut("Attendance by status", "Records",
                new[] { "Present", "Late", "Half Day", "Absent", "On Leave", "Holiday", "Weekend" },
                new decimal[] { summary.PresentCount, summary.LateCount, summary.HalfDayCount, summary.AbsentCount, summary.OnLeaveCount, summary.HolidayCount, summary.WeekendCount },
                new[] { colors.Status("Present"), colors.Status("Late"), colors.Status("HalfDay"), colors.Status("Absent"), colors.Status("OnLeave"), colors.Status("Off"), Grey }) with { Width = "col-xl-4" },
            new ChartSpec("Daily attendance", "stacked", days.Select(g => g.Key.ToString("dd MMM")).ToArray(), new[]
            {
                new ChartSeries("Present", CountBy(days, AttendanceStatus.Present), colors.Status("Present")),
                new ChartSeries("Late", CountBy(days, AttendanceStatus.Late), colors.Status("Late")),
                new ChartSeries("Absent", CountBy(days, AttendanceStatus.Absent), colors.Status("Absent")),
                new ChartSeries("On Leave", CountBy(days, AttendanceStatus.OnLeave), colors.Status("OnLeave"))
            }) { Width = "col-xl-8", Note = "Up to the last 31 days in range" },
            new ChartSpec("Attendance by department", "bar", departments.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Present", CountBy(departments, AttendanceStatus.Present), colors.Status("Present")),
                new ChartSeries("Late", CountBy(departments, AttendanceStatus.Late), colors.Status("Late")),
                new ChartSeries("Absent", CountBy(departments, AttendanceStatus.Absent), colors.Status("Absent"))
            }) { Width = "col-12" }
        };
    }

    public static IReadOnlyList<ChartSpec> LeaveBalances(IReadOnlyList<LeaveBalanceReportItemDto> items, ChartColors colors)
    {
        var types = items.GroupBy(x => x.LeaveTypeName).OrderBy(g => g.Key).ToList();
        var departments = items.GroupBy(x => x.DepartmentName).OrderBy(g => g.Key).ToList();

        return new[]
        {
            new ChartSpec("Used and remaining by leave type", "stacked", types.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Used", types.Select(g => g.Sum(x => x.Used)).ToArray(), Orange),
                new ChartSeries("Remaining", types.Select(g => g.Sum(x => x.Remaining)).ToArray(), Teal)
            }) { Note = "Days" },
            new ChartSpec("Leave used by department", "hbar", departments.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Days used", departments.Select(g => g.Sum(x => x.Used)).ToArray(), Teal)
            }) { Distributed = true, Colors = colors.ForDepartments(departments.Select(g => g.Key)) }
        };
    }

    public static IReadOnlyList<ChartSpec> LeaveRecords(IReadOnlyList<LeaveRecordReportItemDto> items)
    {
        var statuses = items.GroupBy(x => x.Status).OrderBy(g => g.Key).ToList();
        var months = items.GroupBy(x => new DateOnly(x.StartDate.Year, x.StartDate.Month, 1)).OrderBy(g => g.Key).TakeLast(12).ToList();
        var types = items.GroupBy(x => x.LeaveTypeName).OrderBy(g => g.Key).ToList();

        return new[]
        {
            Donut("Requests by status", "Requests",
                statuses.Select(g => g.Key.ToString()).ToArray(),
                statuses.Select(g => (decimal)g.Count()).ToArray(), null) with { Width = "col-xl-4" },
            new ChartSpec("Leave days by month", "bar", months.Select(g => g.Key.ToString("MMM yy")).ToArray(), new[]
            {
                new ChartSeries("Days", months.Select(g => g.Sum(x => x.TotalDays)).ToArray(), Teal)
            }) { Width = "col-xl-4" },
            new ChartSpec("Leave days by type", "hbar", types.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Days", types.Select(g => g.Sum(x => x.TotalDays)).ToArray(), Orange)
            }) { Width = "col-xl-4" }
        };
    }

    public static IReadOnlyList<ChartSpec> Employees(IReadOnlyList<EmployeeReportItemDto> items, ChartColors colors)
    {
        var departments = items.GroupBy(x => x.DepartmentName).OrderByDescending(g => g.Count()).ToList();
        var grades = items.GroupBy(x => x.GradeCode).OrderBy(g => g.Key).ToList();
        var types = items.GroupBy(x => x.EmploymentType).OrderBy(g => g.Key).ToList();

        return new[]
        {
            new ChartSpec("Headcount by department", "bar", departments.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Employees", departments.Select(g => (decimal)g.Count()).ToArray(), Teal)
            }) { Distributed = true, Colors = colors.ForDepartments(departments.Select(g => g.Key)), Width = "col-xl-8" },
            Donut("Employment type", "Employees",
                types.Select(g => g.Key.ToString()).ToArray(),
                types.Select(g => (decimal)g.Count()).ToArray(), null) with { Width = "col-xl-4" },
            new ChartSpec("Monthly salary by department", "hbar", departments.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Salary", departments.Select(g => g.Sum(x => x.Salary)).ToArray(), Navy)
            }) { Distributed = true, Colors = colors.ForDepartments(departments.Select(g => g.Key)), Money = true, Note = "Grade salary of listed employees" },
            new ChartSpec("Monthly salary by grade", "bar", grades.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Salary", grades.Select(g => g.Sum(x => x.Salary)).ToArray(), Purple)
            }) { Money = true, Note = "Grade salary of listed employees" }
        };
    }

    public static IReadOnlyList<ChartSpec> Assets(IReadOnlyList<AssetReportItemDto> items, ChartColors colors)
    {
        var statuses = items.GroupBy(x => x.Status).OrderBy(g => g.Key).ToList();
        var categories = items.GroupBy(x => x.Category).OrderByDescending(g => g.Count()).ToList();
        var departments = items.Where(x => !string.IsNullOrEmpty(x.AssignedToDepartment))
            .GroupBy(x => x.AssignedToDepartment!).OrderByDescending(g => g.Count()).ToList();

        return new[]
        {
            Donut("Assets by status", "Assets",
                statuses.Select(g => g.Key.ToString()).ToArray(),
                statuses.Select(g => (decimal)g.Count()).ToArray(), null) with { Width = "col-xl-4" },
            new ChartSpec("Assets by category", "bar", categories.Select(g => g.Key.ToString()).ToArray(), new[]
            {
                new ChartSeries("Assets", categories.Select(g => (decimal)g.Count()).ToArray(), Teal)
            }) { Width = "col-xl-4" },
            new ChartSpec("Assigned assets by department", "hbar", departments.Select(g => g.Key).ToArray(), new[]
            {
                new ChartSeries("Assets", departments.Select(g => (decimal)g.Count()).ToArray(), Orange)
            }) { Distributed = true, Colors = colors.ForDepartments(departments.Select(g => g.Key)), Width = "col-xl-4" }
        };
    }

    public static ChartSpec Donut(string title, string totalLabel, string[] labels, decimal[] values, string[]? colors) =>
        new(title, "donut", labels, new[] { new ChartSeries(totalLabel, values) }) { Colors = colors };
}
