namespace Hrms.Shared.Constants;

public static class AccountClaims
{
    /// <summary>User claim that keeps someone on the change-password page until they choose their own.</summary>
    public const string MustChangePassword = "hrms:must_change_password";
}
