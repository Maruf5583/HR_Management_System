using System.Net;
using System.Net.Mail;

namespace Hrms.Web.Infrastructure;

/// <summary>
/// Sends account emails when an SMTP server (or, for testing, a pickup folder) is configured.
/// Settings: Email:From, Email:SmtpHost, Email:Port, Email:UseSsl, Email:Username, Email:Password,
/// Email:PickupDirectory and App:PublicBaseUrl. Keep the password in user secrets or the environment.
/// </summary>
public class AccountEmailSender
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<AccountEmailSender> _logger;

    public AccountEmailSender(IConfiguration configuration, ILogger<AccountEmailSender> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    /// <summary>
    /// Links in emails use this address, never the request's Host header, which the sender of the
    /// request controls.
    /// </summary>
    public string? PublicBaseUrl => _configuration["App:PublicBaseUrl"]?.TrimEnd('/');

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicBaseUrl) &&
        !string.IsNullOrWhiteSpace(_configuration["Email:From"]) &&
        (!string.IsNullOrWhiteSpace(_configuration["Email:SmtpHost"]) ||
         !string.IsNullOrWhiteSpace(_configuration["Email:PickupDirectory"]));

    /// <summary>Sends without making the request wait, so response time does not reveal whether an account exists.</summary>
    public void SendInBackground(string to, string subject, string body)
        => _ = Task.Run(() => SendAsync(to, subject, body));

    private async Task SendAsync(string to, string subject, string body)
    {
        try
        {
            using var client = new SmtpClient();
            var pickup = _configuration["Email:PickupDirectory"];
            if (!string.IsNullOrWhiteSpace(pickup))
            {
                client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
                client.PickupDirectoryLocation = Path.GetFullPath(pickup);
                Directory.CreateDirectory(client.PickupDirectoryLocation);
            }
            else
            {
                client.Host = _configuration["Email:SmtpHost"]!;
                client.Port = _configuration.GetValue("Email:Port", 587);
                client.EnableSsl = _configuration.GetValue("Email:UseSsl", true);
                var username = _configuration["Email:Username"];
                if (!string.IsNullOrWhiteSpace(username))
                {
                    client.Credentials = new NetworkCredential(username, _configuration["Email:Password"]);
                }
            }

            using var message = new MailMessage(_configuration["Email:From"]!, to, subject, body);
            await client.SendMailAsync(message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not send an account email.");
        }
    }
}
