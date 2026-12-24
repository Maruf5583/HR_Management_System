using Hrms.Payroll.Domain.Enums;
using Hrms.Shared.Primitives;

namespace Hrms.Payroll.Domain.Entities;

/// <summary>
/// One employee's pay for one month. Salary, divisor and rate are copied in, so later grade or
/// setting changes never alter an old payslip.
/// </summary>
public class Payslip : AuditableEntity
{
    public Guid PayslipId { get; set; }
    public Guid EmployeeId { get; set; }

    /// <summary>Always the first day of the month.</summary>
    public DateOnly Month { get; set; }

    public decimal BaseSalary { get; set; }
    public int PerDayDivisor { get; set; }
    public decimal PerDayRate { get; set; }
    public int WorkingDays { get; set; }
    public decimal PresentDays { get; set; }
    public decimal UnpaidLeaveDays { get; set; }
    public int AbsentDays { get; set; }
    public decimal LeaveCut { get; set; }
    public decimal OtherDeductions { get; set; }
    public string? DeductionNote { get; set; }
    public decimal NetPay { get; set; }
    public PayslipStatus Status { get; set; } = PayslipStatus.Draft;
    public DateTime? PublishedAtUtc { get; set; }
    public Guid? PublishedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
