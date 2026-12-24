using System.Text.RegularExpressions;
using Hrms.Attendance.Domain.Enums;
using Hrms.Employees.Application.Services;
using Hrms.Employees.Domain.Enums;
using Hrms.Settings.Application.Services;
using Hrms.Shared.Primitives;

namespace Hrms.Web.Infrastructure;

public sealed record DepartmentColor(Guid Id, string Name, string Color, string Default);

public sealed record StatusColor(string Key, string Label, string Color, string Default);

/// <summary>The colours the System Admin picked in Settings, with defaults for the rest.</summary>
public sealed record ChartColors(IReadOnlyList<StatusColor> Statuses, IReadOnlyList<DepartmentColor> Departments)
{
    public const string DepartmentPrefix = "Colors.Department.";
    public const string AttendancePrefix = "Colors.Attendance.";
    private const string Unknown = "#9aa4b2";

    // A value from the database ends up inside a style attribute, so only plain #rrggbb is accepted
    private static readonly Regex Hex = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);
    public static bool IsColor(string? value) => value != null && Hex.IsMatch(value);

    public string Status(string key) => Statuses.FirstOrDefault(s => s.Key == key)?.Color ?? Unknown;

    public string Status(AttendanceStatus status) =>
        Status(status is AttendanceStatus.Holiday or AttendanceStatus.Weekend ? "Off" : status.ToString());

    public string Department(string name) => Departments.FirstOrDefault(d => d.Name == name)?.Color ?? Unknown;

    public string[] ForDepartments(IEnumerable<string> names) => names.Select(Department).ToArray();
}

public sealed class ChartColorService
{
    private static readonly (string Key, string Label, string Color)[] StatusDefaults =
    {
        ("Present", "Present", "#25a194"),
        ("Late", "Late", "#ff7a2c"),
        ("HalfDay", "Half day", "#ab0ce0"),
        ("Absent", "Absent", "#dc2626"),
        ("OnLeave", "On leave", "#04b4ff"),
        ("Off", "Off / Holiday", "#00c31d")
    };

    private static readonly string[] DepartmentDefaults =
    {
        "#25a194", "#ff7a2c", "#ab0ce0", "#2b55ff", "#00c31d", "#04b4ff", "#dc2626",
        "#f5b400", "#e83e8c", "#6f42c1", "#795548", "#607d8b", "#8bc34a", "#1c3f6e"
    };

    private readonly ISettingsService _settings;
    private readonly IDepartmentService _departments;
    private ChartColors? _colors;

    public ChartColorService(ISettingsService settings, IDepartmentService departments)
    {
        _settings = settings;
        _departments = departments;
    }

    public async Task<ChartColors> GetAsync()
    {
        if (_colors != null) return _colors;

        var saved = (await _settings.GetAllSettingsAsync())
            .Where(s => ChartColors.IsColor(s.ValueText))
            .ToDictionary(s => s.SettingKey, s => s.ValueText);

        var statuses = StatusDefaults
            .Select(s => new StatusColor(s.Key, s.Label,
                saved.GetValueOrDefault(ChartColors.AttendancePrefix + s.Key, s.Color), s.Color))
            .ToList();

        var departments = (await _departments.GetDepartmentsAsync())
            .Where(d => d.Status == EntityStatus.Active)
            .OrderBy(d => d.Name)
            .Select((d, i) =>
            {
                var fallback = DepartmentDefaults[i % DepartmentDefaults.Length];
                return new DepartmentColor(d.Id, d.Name,
                    saved.GetValueOrDefault(ChartColors.DepartmentPrefix + d.Id.ToString("N"), fallback), fallback);
            })
            .ToList();

        return _colors = new ChartColors(statuses, departments);
    }
}
