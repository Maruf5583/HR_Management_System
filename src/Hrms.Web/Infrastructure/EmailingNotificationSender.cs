using Hrms.Identity.Domain.Entities;
using Hrms.Notifications.Contracts;
using Hrms.Notifications.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;

namespace Hrms.Web.Infrastructure;

/// <summary>Shows the in-app notification and, when email is configured, mails the same text.</summary>
public class EmailingNotificationSender : INotificationSender
{
    private readonly NotificationService _inApp;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AccountEmailSender _email;

    public EmailingNotificationSender(NotificationService inApp, UserManager<ApplicationUser> users, AccountEmailSender email)
    {
        _inApp = inApp;
        _users = users;
        _email = email;
    }

    public async Task SendAsync(
        Guid userId,
        string title,
        string message,
        string? linkUrl = null,
        CancellationToken cancellationToken = default)
    {
        await _inApp.SendAsync(userId, title, message, linkUrl, cancellationToken);
        if (!_email.IsConfigured)
        {
            return;
        }

        var user = await _users.FindByIdAsync(userId.ToString());
        if (string.IsNullOrEmpty(user?.Email))
        {
            return;
        }

        // Only links inside this application are put in an email.
        var link = linkUrl is { Length: > 1 } && linkUrl[0] == '/' && linkUrl[1] != '/'
            ? $"\r\n\r\n{_email.PublicBaseUrl}{linkUrl}"
            : string.Empty;
        _email.SendInBackground(user.Email, $"HRMS: {title}", message + link);
    }
}
