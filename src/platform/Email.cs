using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Platform;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>
/// Development sender: writes the email (with its links) to the log, and to <c>Email:DropFolder</c> when set (E2E reads links there).
/// shortcut: no real provider until the owner picks one (Azure Communication Services or Postmark); swap the registration then.
/// </summary>
public sealed partial class LogEmailSender(ILogger<LogEmailSender> log, IConfiguration config) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        LogEmail(to, subject, body);
        if (config["Email:DropFolder"] is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.txt"), $"To: {to}\nSubject: {subject}\n\n{body}", ct);
        }
    }

    [LoggerMessage(LogLevel.Warning, "DEV EMAIL to {To}: {Subject}\n{Body}")]
    private partial void LogEmail(string to, string subject, string body);
}
