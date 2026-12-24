using Hrms.Persistence;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Web.Controllers;

/// <summary>Top bar search. Every group is limited to what the signed-in user may already open.</summary>
[Authorize]
public class SearchController : Controller
{
    private const int PerGroup = 5;

    private readonly HrmsDbContext _context;
    private readonly ICurrentUser _currentUser;

    public SearchController(HrmsDbContext context, ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public sealed record Hit(string Group, string Title, string Detail, string Icon, string Url);

    [HttpGet]
    public async Task<IActionResult> Query(string? q, CancellationToken cancellationToken)
    {
        var term = q?.Trim() ?? string.Empty;
        if (term.Length < 2) return Json(Array.Empty<Hit>());
        if (term.Length > 60) term = term[..60];

        var hits = new List<Hit>();

        hits.AddRange(AppNavigation.For(_currentUser)
            .SelectMany(s => s.Items)
            .SelectMany(item => item.Pages.Select(page => (item, page)))
            .Where(x => x.page.Label.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || x.item.Label.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Take(PerGroup)
            .Select(x => new Hit("Pages", x.page.Label, x.item.Label, x.item.Icon,
                Url.Action(x.page.Action, x.page.Controller, new { area = x.page.Area }) ?? "/")));

        if (_currentUser.HasPermission(Permissions.Employees.View))
        {
            var employees = await _context.Employees.AsNoTracking()
                .Where(e => (e.FirstName + " " + e.LastName).Contains(term)
                            || e.EmployeeCode.Contains(term)
                            || (e.Email != null && e.Email.Contains(term)))
                .OrderBy(e => e.FirstName)
                .Take(PerGroup)
                .Select(e => new { e.EmployeeId, e.EmployeeCode, Name = e.FirstName + " " + e.LastName, e.Status })
                .ToListAsync(cancellationToken);

            hits.AddRange(employees.Select(e => new Hit("Employees", e.Name, $"{e.EmployeeCode} · {e.Status}", "bi-person",
                Url.Action("Details", "Employees", new { area = "Employees", id = e.EmployeeId }) ?? "/")));
        }

        if (_currentUser.HasPermission(Permissions.Employees.View))
        {
            var departments = await _context.Departments.AsNoTracking()
                .Where(d => d.Name.Contains(term))
                .OrderBy(d => d.Name)
                .Take(PerGroup)
                .Select(d => new { d.DepartmentId, d.Name })
                .ToListAsync(cancellationToken);

            hits.AddRange(departments.Select(d => new Hit("Departments", d.Name, "View employees", "bi-diagram-3",
                Url.Action("Index", "Employees", new { area = "Employees", departmentId = d.DepartmentId }) ?? "/")));
        }

        if (_currentUser.HasPermission(Permissions.Assets.Manage))
        {
            var assets = await _context.Assets.AsNoTracking()
                .Where(a => a.Name.Contains(term) || a.AssetTag.Contains(term)
                            || (a.SerialNumber != null && a.SerialNumber.Contains(term)))
                .OrderBy(a => a.Name)
                .Take(PerGroup)
                .Select(a => new { a.AssetId, a.Name, a.AssetTag, a.Status })
                .ToListAsync(cancellationToken);

            hits.AddRange(assets.Select(a => new Hit("Assets", a.Name, $"{a.AssetTag} · {a.Status}", "bi-laptop",
                Url.Action("Details", "Assets", new { area = "Assets", id = a.AssetId }) ?? "/")));
        }

        return Json(hits);
    }
}
