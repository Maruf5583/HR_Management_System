using ClosedXML.Excel;
using Hrms.Attendance.Application.Models;
using Hrms.Attendance.Domain.Enums;

namespace Hrms.Web.Infrastructure;

/// <summary>The monthly attendance grid as a spreadsheet: one row per employee, one column per day.</summary>
public static class MonthlyAttendanceExport
{
    public static byte[] Create(MonthlyAttendanceDto report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add($"{report.Year}-{report.Month:00}");

        var headers = new List<string> { "Code", "Employee" };
        headers.AddRange(Enumerable.Range(1, report.DaysInMonth).Select(d => d.ToString()));
        headers.AddRange(new[] { "Present", "Late", "Half day", "Absent", "On leave", "Holidays", "Weekends" });
        for (var i = 0; i < headers.Count; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
        }

        sheet.Row(1).Style.Font.Bold = true;

        var row = 2;
        foreach (var employee in report.Employees)
        {
            sheet.Cell(row, 1).Value = employee.EmployeeCode;
            sheet.Cell(row, 2).Value = employee.FullName;

            for (var day = 1; day <= report.DaysInMonth; day++)
            {
                sheet.Cell(row, day + 2).Value = Code(employee.DailyStatuses.GetValueOrDefault(day));
            }

            var column = report.DaysInMonth + 3;
            foreach (var total in new[]
                     {
                         employee.PresentCount, employee.LateCount, employee.HalfDayCount, employee.AbsentCount,
                         employee.OnLeaveCount, employee.HolidayCount, employee.WeekendCount
                     })
            {
                sheet.Cell(row, column++).Value = total;
            }

            row++;
        }

        sheet.SheetView.Freeze(1, 2);
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static string Code(AttendanceStatus? status) => status switch
    {
        AttendanceStatus.Present => "P",
        AttendanceStatus.Late => "L",
        AttendanceStatus.HalfDay => "HD",
        AttendanceStatus.Absent => "A",
        AttendanceStatus.OnLeave => "LV",
        AttendanceStatus.Holiday => "H",
        AttendanceStatus.Weekend => "W",
        _ => "-"
    };
}
