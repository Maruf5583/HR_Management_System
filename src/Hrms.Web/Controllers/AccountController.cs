using System.Security.Claims;
using System.Text;
using Hrms.Audit.Contracts;
using Hrms.Audit.Contracts.Models;
using Hrms.Identity.Domain.Entities;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Constants;
using Hrms.Web.Infrastructure;
using Hrms.Web.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Hrms.Web.Controllers;

public class AccountController : Controller
{
    // One message for every failed sign-in, so the response does not reveal which accounts exist.
    private const string SignInFailed =
        "Sign-in failed. Check your email and password. After 5 failed attempts an account is locked for 15 minutes; " +
        "if the problem continues, contact your administrator.";

    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditWriter _auditWriter;
    private readonly AccountEmailSender _email;
    private readonly IWebHostEnvironment _environment;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        ICurrentUser currentUser,
        IAuditWriter auditWriter,
        AccountEmailSender email,
        IWebHostEnvironment environment)
    {
        _environment = environment;
        _email = email;
        _signInManager = signInManager;
        _userManager = userManager;
        _currentUser = currentUser;
        _auditWriter = auditWriter;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated ?? false)
        {
            return RedirectToAction("Index", "Home");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user == null)
        {
            // Spend the same time as a real password check
            _userManager.PasswordHasher.HashPassword(new ApplicationUser(), model.Password);
            ModelState.AddModelError(string.Empty, SignInFailed);
            return View(model);
        }

        if (!_environment.IsDevelopment() && PublishedPasswords.Contains(model.Password))
        {
            await AuditAsync("LOGIN_REFUSED_PUBLISHED_PASSWORD", user.Id);
            ModelState.AddModelError(string.Empty, SignInFailed);
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            user,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        // A password that no longer meets the rules (an old default, say) must be replaced now.
        if ((result.Succeeded || result.RequiresTwoFactor) && !await MeetsPasswordRulesAsync(user, model.Password))
        {
            await RequirePasswordChangeAsync(user);
            if (result.Succeeded)
            {
                await _signInManager.RefreshSignInAsync(user);
            }
        }

        if (result.Succeeded)
        {
            user.LastLoginAtUtc = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);
            await AuditAsync("LOGIN", user.Id);

            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return Redirect(model.ReturnUrl);
            }

            return RedirectToAction("Index", "Home");
        }

        if (result.RequiresTwoFactor)
        {
            return RedirectToAction(nameof(LoginTwoFactor), new { returnUrl = model.ReturnUrl, rememberMe = model.RememberMe });
        }

        await AuditAsync(result.IsLockedOut ? "LOGIN_LOCKED_OUT" : "LOGIN_FAILED", user.Id);
        ModelState.AddModelError(string.Empty, SignInFailed);
        return View(model);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> LoginTwoFactor(string? returnUrl = null, bool rememberMe = false)
    {
        // Only reachable after the password step, which set the short-lived two-factor cookie.
        if (await _signInManager.GetTwoFactorAuthenticationUserAsync() == null)
        {
            return RedirectToAction(nameof(Login));
        }

        ViewData["ReturnUrl"] = returnUrl;
        ViewData["RememberMe"] = rememberMe;
        return View();
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> LoginTwoFactor(string? code, string? returnUrl, bool rememberMe)
    {
        var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        var entered = (code ?? string.Empty).Replace(" ", string.Empty);

        // Authenticator codes are six digits; anything else is tried as a recovery code.
        var result = entered.Length == 6 && entered.All(char.IsDigit)
            ? await _signInManager.TwoFactorAuthenticatorSignInAsync(entered, rememberMe, rememberClient: false)
            : await _signInManager.TwoFactorRecoveryCodeSignInAsync(entered);

        if (result.Succeeded)
        {
            user.LastLoginAtUtc = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);
            await AuditAsync("LOGIN", user.Id);

            return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? Redirect(returnUrl)
                : RedirectToAction("Index", "Home");
        }

        await AuditAsync(result.IsLockedOut ? "LOGIN_LOCKED_OUT" : "LOGIN_2FA_FAILED", user.Id);
        ModelState.AddModelError(string.Empty, result.IsLockedOut ? SignInFailed : "That code is not valid.");
        ViewData["ReturnUrl"] = returnUrl;
        ViewData["RememberMe"] = rememberMe;
        return View();
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> TwoFactor()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        return View(await BuildTwoFactorModelAsync(user));
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> EnableTwoFactor(string? code)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        var valid = await _userManager.VerifyTwoFactorTokenAsync(
            user,
            _userManager.Options.Tokens.AuthenticatorTokenProvider,
            (code ?? string.Empty).Replace(" ", string.Empty));
        if (!valid)
        {
            ModelState.AddModelError(string.Empty, "That code is not valid. Check the key and your phone's clock.");
            return View(nameof(TwoFactor), await BuildTwoFactorModelAsync(user));
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 8);
        // The security stamp changed: other sessions end, this one is renewed.
        await _signInManager.RefreshSignInAsync(user);
        await AuditAsync("TWO_FACTOR_ENABLED", user.Id);

        return View(nameof(TwoFactor), new TwoFactorViewModel { IsEnabled = true, RecoveryCodes = codes!.ToList() });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> DisableTwoFactor(string? password)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null)
        {
            return RedirectToAction(nameof(Login));
        }

        var check = await _signInManager.CheckPasswordSignInAsync(user, password ?? string.Empty, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            TempData["ErrorMessage"] = "The password is not correct. Two-factor authentication is still on.";
            return RedirectToAction(nameof(TwoFactor));
        }

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        await _signInManager.RefreshSignInAsync(user);
        await AuditAsync("TWO_FACTOR_DISABLED", user.Id);

        TempData["SuccessMessage"] = "Two-factor authentication is off.";
        return RedirectToAction(nameof(TwoFactor));
    }

    private async Task<TwoFactorViewModel> BuildTwoFactorModelAsync(ApplicationUser user)
    {
        if (await _userManager.GetTwoFactorEnabledAsync(user))
        {
            return new TwoFactorViewModel { IsEnabled = true };
        }

        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            await _signInManager.RefreshSignInAsync(user);
            key = await _userManager.GetAuthenticatorKeyAsync(user);
        }

        var issuer = Uri.EscapeDataString("HRMS");
        return new TwoFactorViewModel
        {
            SharedKey = string.Join(' ', key!.Chunk(4).Select(c => new string(c))).ToLowerInvariant(),
            AuthenticatorUri = $"otpauth://totp/{issuer}:{Uri.EscapeDataString(user.Email!)}?secret={key}&issuer={issuer}&digits=6"
        };
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        if (_currentUser.UserId.HasValue)
        {
            await AuditAsync("LOGOUT", _currentUser.UserId.Value);
        }

        await _signInManager.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword()
    {
        return View(new ChangePasswordViewModel());
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var userId = _currentUser.UserId;
        if (!userId.HasValue)
        {
            return RedirectToAction("Login", "Account");
        }

        var user = await _userManager.FindByIdAsync(userId.Value.ToString());
        if (user == null)
        {
            return RedirectToAction("Login", "Account");
        }

        if (model.NewPassword == model.CurrentPassword)
        {
            ModelState.AddModelError(string.Empty, "The new password must be different from the current one.");
            return View(model);
        }

        // Also updates the security stamp, which signs out other sessions
        var identityResult = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!identityResult.Succeeded)
        {
            foreach (var error in identityResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        await ClearPasswordChangeRequirementAsync(user);
        await _signInManager.RefreshSignInAsync(user);
        await AuditAsync("PASSWORD_CHANGE", user.Id);

        TempData["SuccessMessage"] = "Your password has been changed successfully.";
        return RedirectToAction("MyProfile", "Employees", new { area = "Employees" });
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        return View();
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ForgotPassword()
        => _email.IsConfigured ? View() : NotFound();

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ForgotPassword(string? email)
    {
        if (!_email.IsConfigured)
        {
            return NotFound();
        }

        var minimumDuration = Task.Delay(TimeSpan.FromMilliseconds(800));
        var user = string.IsNullOrWhiteSpace(email) ? null : await _userManager.FindByEmailAsync(email.Trim());
        if (user != null && await _signInManager.CanSignInAsync(user))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var link = $"{_email.PublicBaseUrl}/Account/ResetForgottenPassword?userId={user.Id}&token={encoded}";
            _email.SendInBackground(
                user.Email!,
                "Reset your HRMS password",
                $"Open this link within one hour to set a new password:\r\n\r\n{link}\r\n\r\nIf you did not ask for this, ignore this email.");
            await AuditAsync("PASSWORD_RESET_REQUESTED", user.Id);
        }

        // The same answer in the same time either way, so the page cannot be used to find accounts.
        await minimumDuration;
        ViewData["Sent"] = true;
        return View();
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult ResetForgottenPassword(string? userId, string? token)
    {
        Response.Headers.CacheControl = "no-store";
        return string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(token)
            ? RedirectToAction(nameof(Login))
            : View(new ResetForgottenPasswordViewModel { UserId = userId, Token = token });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ResetForgottenPassword(ResetForgottenPasswordViewModel model)
    {
        const string invalidLink = "This reset link is not valid any more. Ask for a new one.";
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _userManager.FindByIdAsync(model.UserId);
        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(model.Token));
        }
        catch (FormatException)
        {
            token = string.Empty;
        }

        if (user == null || token.Length == 0 || !await _signInManager.CanSignInAsync(user))
        {
            ModelState.AddModelError(string.Empty, invalidLink);
            return View(model);
        }

        // Changes the security stamp: open sessions end and the link cannot be used twice.
        var reset = await _userManager.ResetPasswordAsync(user, token, model.NewPassword);
        if (!reset.Succeeded)
        {
            foreach (var error in reset.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Code == "InvalidToken" ? invalidLink : error.Description);
            }

            return View(model);
        }

        await ClearPasswordChangeRequirementAsync(user);
        await _userManager.SetLockoutEndDateAsync(user, null);
        await AuditAsync("PASSWORD_RESET_BY_EMAIL", user.Id);

        TempData["SuccessMessage"] = "Your password has been changed. Sign in with the new one.";
        return RedirectToAction(nameof(Login));
    }

    private async Task<bool> MeetsPasswordRulesAsync(ApplicationUser user, string password)
    {
        foreach (var validator in _userManager.PasswordValidators)
        {
            if (!(await validator.ValidateAsync(_userManager, user, password)).Succeeded)
            {
                return false;
            }
        }

        return true;
    }

    private async Task RequirePasswordChangeAsync(ApplicationUser user)
    {
        var claims = await _userManager.GetClaimsAsync(user);
        if (claims.All(c => c.Type != AccountClaims.MustChangePassword))
        {
            await _userManager.AddClaimAsync(user, new Claim(AccountClaims.MustChangePassword, "true"));
        }
    }

    private async Task ClearPasswordChangeRequirementAsync(ApplicationUser user)
    {
        var claims = await _userManager.GetClaimsAsync(user);
        await _userManager.RemoveClaimsAsync(user, claims.Where(c => c.Type == AccountClaims.MustChangePassword));
    }

    private Task AuditAsync(string action, Guid userId)
        => _auditWriter.WriteAsync(new AuditLogEntry(
            UserId: userId, Action: action, EntityName: "User", EntityId: userId.ToString()));
}
