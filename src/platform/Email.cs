using Microsoft.Extensions.Logging;

namespace Platform;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>
/// Development sender: writes the email (with its links) to the log.
/// shortcut: no real provider until the owner picks one (Azure Communication Services or Postmark); swap the registration then.
/// </summary>
public sealed partial class LogEmailSender(ILogger<LogEmailSender> log) : IEmailSender
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        LogEmail(to, subject, body);
        return Task.CompletedTask;
    }

    [LoggerMessage(LogLevel.Warning, "DEV EMAIL to {To}: {Subject}\n{Body}")]
    private partial void LogEmail(string to, string subject, string body);
}
