using Hrms.Identity.Domain.Entities;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Primitives;
using Microsoft.AspNetCore.Identity;

namespace Hrms.Identity.Infrastructure.Services;

/// <summary>
/// users.manage and roles.manage can be given to a custom role. These checks stop such a role
/// from reaching more than it already has. Members of the Admin role are not limited, and
/// neither is code that runs without a signed-in user (the seeder).
/// </summary>
internal static class PrivilegeGuard
{
    public const string PermissionClaimType = "permission";

    public static bool IsUnrestricted(ICurrentUser? actor)
        => actor is not { IsAuthenticated: true } || actor.IsInRole(ApplicationRole.AdminRoleName);

    /// <summary>The actor may hand out or take over a role only if the actor holds everything in it.</summary>
    public static async Task<Result> CanUseRoleAsync(
        ICurrentUser? actor, RoleManager<ApplicationRole> roles, string roleName)
    {
        if (IsUnrestricted(actor)) return Result.Success();

        if (string.Equals(roleName, ApplicationRole.AdminRoleName, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure("Only an Admin can manage Admin accounts.");
        }

        var role = await roles.FindByNameAsync(roleName);
        if (role == null) return Result.Success();

        var claims = await roles.GetClaimsAsync(role);
        return claims.Where(c => c.Type == PermissionClaimType).All(c => actor!.HasPermission(c.Value))
            ? Result.Success()
            : Result.Failure($"The role '{roleName}' has permissions that you do not have, so you cannot manage it.");
    }

    public static Result CanChangePermissions(ICurrentUser? actor, IEnumerable<string> changed)
    {
        if (IsUnrestricted(actor)) return Result.Success();

        return changed.All(actor!.HasPermission)
            ? Result.Success()
            : Result.Failure("You can only grant or remove permissions that you have yourself.");
    }
}
