using Hrms.Payroll.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Payroll.Application.Abstractions;

public interface IPayrollDbContext
{
    DbSet<Payslip> Payslips { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
