using System.Security.Claims;
using Hrms.Employees.Contracts;
using Hrms.Identity.Domain.Entities;
using Hrms.Identity.Domain.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Hrms.Web.Infrastructure;

/// <summary>
/// One rule for who may hold a session: the account is Active and, when it is linked to an
/// employee, that employee has not left. It applies at sign-in and on every later request,
/// so deactivating a user or ending employment takes effect at once.
/// </summary>
public class HrmsSignInManager : SignInManager<ApplicationUser>
{
    private readonly IEmployeeLookup _employees;

    public HrmsSignInManager(
        UserManager<ApplicationUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
        IOptions<IdentityOptions> optionsAccessor,
        ILogger<SignInManager<ApplicationUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<ApplicationUser> confirmation,
        IEmployeeLookup employees)
        : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
    {
        _employees = employees;
    }

    public override async Task<bool> CanSignInAsync(ApplicationUser user)
        => await base.CanSignInAsync(user) && await IsAllowedAsync(user);

    public override async Task<ApplicationUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal)
    {
        var user = await base.ValidateSecurityStampAsync(principal);
        return user != null && await IsAllowedAsync(user) ? user : null;
    }

    private async Task<bool> IsAllowedAsync(ApplicationUser user)
    {
        if (user.Status != UserStatus.Active) return false;
        if (!user.EmployeeId.HasValue) return true;

        var employee = await _employees.GetBasicInfoAsync(user.EmployeeId.Value);
        return employee?.Status is not ("Resigned" or "Terminated");
    }
}
