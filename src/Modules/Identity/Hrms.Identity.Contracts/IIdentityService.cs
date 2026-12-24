namespace Hrms.Identity.Contracts;

public interface IIdentityService
{
    Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<string?> GetUserEmailAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Guid?> GetUserIdByEmployeeIdAsync(Guid employeeId, CancellationToken cancellationToken = default);

    /// <summary>True when a user account linked to this employee holds the Admin role.</summary>
    Task<bool> IsAdminEmployeeAsync(Guid employeeId, CancellationToken cancellationToken = default);
}
