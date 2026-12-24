using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;

namespace Hrms.Web.Infrastructure;

/// <summary>A page that shows as a tab at the top of its section.</summary>
public sealed record NavPage(
    string Label,
    string Area,
    string Controller,
    string Action,
    string[] AnyPermission,
    string[]? OnlyActions = null,
    string[]? ExceptActions = null,
    NavBadge Badge = NavBadge.None)
{
    public bool Matches(string area, string controller, string action) =>
        Same(Area, area) && Same(Controller, controller)
        && (OnlyActions == null || OnlyActions.Any(a => Same(a, action)))
        && (ExceptActions == null || !ExceptActions.Any(a => Same(a, action)));

    private static bool Same(string x, string y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
}

public enum NavBadge { None, LeaveRequests, AttendanceRequests, BankDetails, AssetRequests }

/// <summary>One sidebar entry. Its pages are reached through tabs, never through a dropdown.</summary>
public sealed record NavItem(string Label, string Icon, IReadOnlyList<NavPage> Pages);

public sealed record NavSection(string Title, IReadOnlyList<NavItem> Items);

public static class AppNavigation
{
    private const string AdminRole = "Admin";

    /// <summary>The system administrator has no personal workspace (profile, own attendance, own leave).</summary>
    public static bool HasSelfService(ICurrentUser user) => !user.IsInRole(AdminRole);

    public static IReadOnlyList<NavSection> For(ICurrentUser user)
    {
        var selfService = HasSelfService(user);

        return Sections(selfService)
            .Select(section => section with
            {
                Items = section.Items
                    .Select(item => item with
                    {
                        Pages = item.Pages.Where(p => p.AnyPermission.Length == 0 || p.AnyPermission.Any(user.HasPermission)).ToList()
                    })
                    .Where(item => item.Pages.Count > 0)
                    .ToList()
            })
            .Where(section => section.Items.Count > 0)
            .ToList();
    }

    private static IEnumerable<NavSection> Sections(bool selfService)
    {
        yield return new NavSection("", new[]
        {
            new NavItem("Dashboard", "bi-grid-1x2", new[] { new NavPage("Dashboard", "", "Home", "Index", Array.Empty<string>()) })
        });

        if (selfService)
        {
            yield return new NavSection("My Workspace", new[]
            {
                Single("My Profile", "bi-person", "Employees", "Employees", "MyProfile", Permissions.Employees.ViewOwn, only: new[] { "MyProfile" }),
                Single("My Attendance", "bi-clock-history", "Attendance", "MyAttendance", "Index", Permissions.Attendance.ViewOwn),
                Single("My Leave", "bi-calendar2-check", "Leave", "MyLeave", "Index", Permissions.Leave.ViewOwn),
                Single("My Assets", "bi-laptop", "Assets", "Assets", "My", Permissions.Assets.ViewOwn, only: new[] { "My" })
            });
        }

        var people = new List<NavItem>
        {
            Single("Employees", "bi-people", "Employees", "Employees", "Index", Permissions.Employees.View, except: new[] { "MyProfile" }),
            new("Organization", "bi-diagram-3", new[]
            {
                Page("Departments", "Employees", "Departments", "Index", Permissions.Employees.Manage),
                Page("Designations", "Employees", "Designations", "Index", Permissions.Employees.Manage),
                Page("Grades & Salary", "Employees", "Grades", "Index", Permissions.Employees.Manage)
            }),
            new("Assets", "bi-box-seam", new[]
            {
                new NavPage("Inventory", "Assets", "Assets", "Index", new[] { Permissions.Assets.Manage }, ExceptActions: new[] { "My", "Requests" }),
                Page("Categories", "Assets", "AssetCategories", "Index", Permissions.Assets.Manage)
            })
        };
        yield return new NavSection("Management", people);

        yield return new NavSection("Time & Leave", new[]
        {
            new NavItem("Attendance", "bi-calendar-check", new[]
            {
                Page("Daily Sheet", "Attendance", "DailySheet", "Index", Permissions.Attendance.ViewAll),
                Page("Monthly Summary", "Attendance", "Monthly", "Index", Permissions.Attendance.ViewAll)
            }),
            new NavItem("Leave", "bi-calendar2-week", new[]
            {
                Page("Leave Records", "Leave", "LeaveRecords", "Index", Permissions.Leave.ViewAll),
                Page("Balances", "Leave", "LeaveBalances", "Index", Permissions.Leave.ViewAll),
                Page("Leave Types", "Leave", "LeaveTypes", "Index", Permissions.Leave.Manage)
            }),
            new NavItem("Schedule", "bi-clock", new[]
            {
                Page("Shifts", "Calendar", "Shifts", "Index", Permissions.Shifts.Manage),
                Page("Assignments", "Calendar", "ShiftAssignments", "Index", Permissions.Shifts.Manage),
                Page("Holidays", "Calendar", "Holidays", "Index", Permissions.Holidays.View),
                Page("Working Days", "Calendar", "WorkingDays", "Index", Permissions.Holidays.Manage)
            })
        });

        yield return new NavSection("Workflow", new[]
        {
            new NavItem("Approvals", "bi-check2-square", new[]
            {
                Page("Leave", "Leave", "Approvals", "Index", Permissions.Leave.Approve) with { Badge = NavBadge.LeaveRequests },
                Page("Attendance", "Attendance", "Approvals", "Index", Permissions.Attendance.Manage) with { Badge = NavBadge.AttendanceRequests },
                Page("Bank Details", "Employees", "BankApprovals", "Index", Permissions.Employees.Manage) with { Badge = NavBadge.BankDetails },
                new NavPage("Asset Requests", "Assets", "Assets", "Requests", new[] { Permissions.Assets.Manage }, OnlyActions: new[] { "Requests" }, Badge: NavBadge.AssetRequests)
            }),
            new NavItem("Reports", "bi-bar-chart", new[]
            {
                new NavPage("Attendance", "Reports", "Reports", "Attendance", new[] { Permissions.Reports.View }, OnlyActions: new[] { "Attendance", "Index" }),
                new NavPage("Leave", "Reports", "Reports", "Leave", new[] { Permissions.Reports.View }, OnlyActions: new[] { "Leave" }),
                new NavPage("Employees & Salary", "Reports", "Reports", "Employees", new[] { Permissions.Reports.View }, OnlyActions: new[] { "Employees" }),
                new NavPage("Assets", "Reports", "Reports", "Assets", new[] { Permissions.Reports.View }, OnlyActions: new[] { "Assets" })
            })
        });

        yield return new NavSection("Administration", new[]
        {
            new NavItem("Users & Roles", "bi-person-gear", new[]
            {
                Page("Users", "", "Users", "Index", Permissions.Users.Manage),
                Page("Roles & Permissions", "", "Roles", "Index", Permissions.Roles.Manage)
            }),
            Single("Audit Log", "bi-journal-text", "Audit", "Audit", "Index", Permissions.Audit.View),
            Single("Settings", "bi-gear", "Settings", "Settings", "Index", Permissions.Settings.Manage)
        });
    }

    private static NavPage Page(string label, string area, string controller, string action, string permission) =>
        new(label, area, controller, action, new[] { permission });

    private static NavItem Single(string label, string icon, string area, string controller, string action, string permission,
        string[]? only = null, string[]? except = null) =>
        new(label, icon, new[] { new NavPage(label, area, controller, action, new[] { permission }, only, except) });
}
