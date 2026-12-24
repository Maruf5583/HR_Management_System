using Hrms.Identity.Contracts;
using Hrms.Identity.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hrms.Identity.Infrastructure.Services;

public class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _userManager;

    public IdentityService(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user != null;
    }

    public async Task<string?> GetUserEmailAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user?.Email;
    }

    public async Task<Guid?> GetUserIdByEmployeeIdAsync(Guid employeeId, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.EmployeeId == employeeId, cancellationToken);
        return user?.Id;
    }

    public async Task<bool> IsAdminEmployeeAsync(Guid employeeId, CancellationToken cancellationToken = default)
    {
        var users = await _userManager.Users
            .Where(u => u.EmployeeId == employeeId)
            .ToListAsync(cancellationToken);

        foreach (var user in users)
        {
            if (await _userManager.IsInRoleAsync(user, Domain.Entities.ApplicationRole.AdminRoleName))
            {
                return true;
            }
        }

        return false;
    }
}
