namespace Hrms.Leave.Contracts;

public interface ILeaveBalanceInitializer
{
    /// <summary>Creates this leave year's balance rows for an employee, for every active leave type.</summary>
    Task EnsureBalancesAsync(Guid employeeId, CancellationToken cancellationToken = default);
}
