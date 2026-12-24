namespace Hrms.Shared.Abstractions;

public static class CurrentUserExtensions
{
    public const string SelfApprovalMessage =
        "You cannot approve or change your own record. Ask another HR user or an Admin.";

    /// <summary>
    /// True when the signed-in user would be deciding about their own record.
    /// The Admin role is exempt, because nobody is above it; its actions are audited.
    /// </summary>
    public static bool IsActingOnSelf(this ICurrentUser? user, Guid employeeId)
        => user is { EmployeeId: { } own } && own == employeeId && !user.IsInRole("Admin");
}
