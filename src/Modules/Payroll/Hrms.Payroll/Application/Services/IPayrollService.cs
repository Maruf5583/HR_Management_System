using Hrms.Payroll.Domain.Enums;
using Hrms.Shared.Primitives;

namespace Hrms.Payroll.Application.Services;

public record PayslipDto(
    Guid PayslipId,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    DateOnly Month,
    decimal BaseSalary,
    int PerDayDivisor,
    decimal PerDayRate,
    int WorkingDays,
    decimal PresentDays,
    decimal UnpaidLeaveDays,
    int AbsentDays,
    decimal LeaveCut,
    decimal OtherDeductions,
    string? DeductionNote,
    decimal NetPay,
    PayslipStatus Status,
    DateTime? PublishedAtUtc,
    byte[] RowVersion
);

/// <param name="Count">Payslips created or recalculated.</param>
/// <param name="Warnings">Things to check before publishing.</param>
public record PayrollRunResult(int Count, IReadOnlyList<string> Warnings);

public interface IPayrollService
{
    Task<IReadOnlyList<PayslipDto>> GetMonthAsync(DateOnly month, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PayslipDto>> GetPublishedForEmployeeAsync(Guid employeeId, CancellationToken cancellationToken = default);
    Task<PayslipDto?> GetAsync(Guid payslipId, CancellationToken cancellationToken = default);

    /// <summary>Creates the month's payslips. Refused if the month already has any.</summary>
    Task<Result<PayrollRunResult>> GenerateAsync(DateOnly month, CancellationToken cancellationToken = default);

    /// <summary>Works out the drafts again and adds anyone missing. Published payslips are untouched.</summary>
    Task<Result<PayrollRunResult>> RecalculateAsync(DateOnly month, CancellationToken cancellationToken = default);

    Task<Result> UpdateDeductionsAsync(Guid payslipId, decimal amount, string? note, byte[] rowVersion, CancellationToken cancellationToken = default);
    Task<Result<int>> PublishAsync(DateOnly month, CancellationToken cancellationToken = default);
    byte[] ExportRegister(IReadOnlyList<PayslipDto> payslips);
}
