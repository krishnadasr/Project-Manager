using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Platform;

/// <summary>Sends one plain-text email.</summary>
public interface IEmailSender
{
    /// <summary>Sends an email.</summary>
    /// <param name="to">Recipient address.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body (links included as text).</param>
    /// <param name="ct">Cancels the send.</param>
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>
/// Development sender: writes the email (with its links) to the log, and to <c>Email:DropFolder</c> when set (E2E reads links there).
/// shortcut: no real provider until the owner picks one (Azure Communication Services or Postmark); swap the registration then.
/// </summary>
public sealed partial class LogEmailSender(ILogger<LogEmailSender> log, IConfiguration config) : IEmailSender
{
    /// <summary>Logs the email, and writes it to the drop folder when one is configured.</summary>
    /// <param name="to">Recipient address.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body.</param>
    /// <param name="ct">Cancels the file write.</param>
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        LogEmail(to, subject, body);
        if (config["Email:DropFolder"] is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.txt"), $"To: {to}\nSubject: {subject}\n\n{body}", ct);
        }
    }

    /// <summary>Writes the email to the log (source-generated).</summary>
    /// <param name="to">Recipient address.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body.</param>
    [LoggerMessage(LogLevel.Warning, "DEV EMAIL to {To}: {Subject}\n{Body}")]
    private partial void LogEmail(string to, string subject, string body);
}

/// <summary>
/// Sends through any SMTP provider (Brevo, Gmail app password, Postmark, Azure Communication Services SMTP…) with the built-in client.
/// Config: <c>Email:Smtp:Host</c>, <c>Port</c> (587, STARTTLS), <c>Username</c>, <c>Password</c>, <c>From</c> (address), <c>FromName</c> (optional).
/// </summary>
public sealed class SmtpEmailSender(IConfiguration config) : IEmailSender
{
    /// <summary>Sends one plain-text email; a new client per send because <see cref="System.Net.Mail.SmtpClient"/> isn't thread-safe.</summary>
    /// <param name="to">Recipient address.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body.</param>
    /// <param name="ct">Cancels the send.</param>
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var s = config.GetSection("Email:Smtp");
        using var client = new System.Net.Mail.SmtpClient(s["Host"], s.GetValue("Port", 587))
        {
            EnableSsl = true,
            Credentials = new System.Net.NetworkCredential(s["Username"], s["Password"]),
        };
        using var message = new System.Net.Mail.MailMessage(new System.Net.Mail.MailAddress(s["From"]!, s["FromName"] ?? Brand.Name), new System.Net.Mail.MailAddress(to))
        {
            Subject = subject,
            Body = body,
        };
        await client.SendMailAsync(message, ct);
    }
}
