using Hrms.Reports.Application.Models;

namespace Hrms.Web.Models;

public class HomeDashboardViewModel
{
    public bool IsManagementDashboard { get; set; }
    public DashboardSummaryDto? ManagementDashboard { get; set; }
    public EmployeeDashboardDto? EmployeeDashboard { get; set; }
    public PayrollStatusWidget? PayrollStatus { get; set; }
    public Hrms.Payroll.Application.Services.PayslipDto? LatestPayslip { get; set; }
    public bool CanSwitchDashboard => ManagementDashboard != null && EmployeeDashboard != null;
}
