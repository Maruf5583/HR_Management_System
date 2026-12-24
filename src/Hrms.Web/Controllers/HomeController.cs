using Hrms.Payroll.Application.Services;
using Hrms.Payroll.Domain.Enums;
using Hrms.Reports.Application.Abstractions;
using Hrms.Reports.Application.Models;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hrms.Web.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly IReportsQueryService _reportsQueryService;
    private readonly ICurrentUser _currentUser;
    private readonly IPayrollService _payroll;
    private readonly IClock _clock;

    public HomeController(
        IReportsQueryService reportsQueryService,
        ICurrentUser currentUser,
        IPayrollService payroll,
        IClock clock)
    {
        _payroll = payroll;
        _clock = clock;
        _reportsQueryService = reportsQueryService;
        _currentUser = currentUser;
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();

    [HttpGet]
    public async Task<IActionResult> Index(string? view = null, int? year = null, int? month = null)
    {
        if (!User.Identity?.IsAuthenticated ?? true)
        {
            return RedirectToAction("Login", "Account");
        }

        var vm = new HomeDashboardViewModel();

        // Anyone allowed to see reports gets the management dashboard, custom roles included.
        var isManagementRole = _currentUser.HasPermission(Permissions.Reports.View);
        var hasEmployeeProfile = _currentUser.EmployeeId.HasValue;

        if (isManagementRole)
        {
            vm.ManagementDashboard = await _reportsQueryService.GetDashboardSummaryAsync();
        }

        if (hasEmployeeProfile)
        {
            vm.EmployeeDashboard = await _reportsQueryService.GetEmployeeDashboardAsync(_currentUser.EmployeeId!.Value, year, month);
        }

        if (isManagementRole)
        {
            vm.IsManagementDashboard = view != "employee";
        }
        else
        {
            vm.IsManagementDashboard = false;
        }

        if (vm.IsManagementDashboard && _currentUser.HasPermission(Permissions.Payroll.ViewAll))
        {
            var thisMonth = new DateOnly(_clock.TodayLocal.Year, _clock.TodayLocal.Month, 1);
            var payslips = await _payroll.GetMonthAsync(thisMonth);
            vm.PayrollStatus = new PayrollStatusWidget(
                thisMonth,
                payslips.Count(p => p.Status == PayslipStatus.Draft),
                payslips.Count(p => p.Status == PayslipStatus.Published));
        }

        if (!vm.IsManagementDashboard && hasEmployeeProfile && _currentUser.HasPermission(Permissions.Payroll.ViewOwn))
        {
            vm.LatestPayslip = (await _payroll.GetPublishedForEmployeeAsync(_currentUser.EmployeeId!.Value)).FirstOrDefault();
        }

        return View(vm);
    }
}
