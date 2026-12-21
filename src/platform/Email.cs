using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Platform;

/// <summary>Send order in the email queue: lower goes first.</summary>
public enum EmailPriority
{
    /// <summary>Verify, reset, invite: the user is waiting for it.</summary>
    Critical = 0,
    /// <summary>Mentions, assignments and other instant notifications.</summary>
    Normal = 1,
    /// <summary>Daily digests, spread across the hour.</summary>
    Digest = 2,
}

/// <summary>Sends one plain-text email. In the API and worker this queues it (rate-limited, see Notifications' EmailQueue).</summary>
public interface IEmailSender
{
    /// <summary>Sends an email.</summary>
    /// <param name="to">Recipient address.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body (links included as text).</param>
    /// <param name="ct">Cancels the send.</param>
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);

    /// <summary>Sends an email with a queue priority (senders without a queue ignore it).</summary>
    /// <param name="to">Recipient address.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body.</param>
    /// <param name="priority">Queue order.</param>
    /// <param name="ct">Cancels the send.</param>
    Task SendAsync(string to, string subject, string body, EmailPriority priority, CancellationToken ct = default) => SendAsync(to, subject, body, ct);
}

/// <summary>The provider refused for now (HTTP 429, SMTP 421/450/451/452): retry later.</summary>
/// <param name="message">Provider text.</param>
public sealed class EmailThrottledException(string message) : Exception(message);

/// <summary>Email queue numbers for the product operator.</summary>
/// <param name="Pending">Waiting to send (incl. retries).</param>
/// <param name="Failed">Gave up after every retry; kept, never dropped.</param>
/// <param name="SentLastHour">Sent in the last 60 minutes.</param>
/// <param name="OldestPendingAt">When the oldest waiting email was queued.</param>
public sealed record EmailQueueStats(int Pending, int Failed, int SentLastHour, DateTimeOffset? OldestPendingAt);

/// <summary>Reads the email queue (operator view).</summary>
public interface IEmailQueueStats
{
    /// <summary>Current numbers.</summary>
    /// <param name="ct">Cancels the read.</param>
    Task<EmailQueueStats> GetAsync(CancellationToken ct);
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
