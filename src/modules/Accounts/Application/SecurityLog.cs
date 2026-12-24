using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Platform;

namespace Accounts.Application;

/// <summary>
/// Platform security log: sign-in failures that belong to no organization, so they never reach an org's audit log.
/// Structured log lines (Application Insights in the cloud); the email is only ever written as a hash.
/// </summary>
/// <param name="log">Log category "Accounts.Application.SecurityLog".</param>
/// <param name="config">Admin:Emails (who is told about a burst).</param>
/// <param name="time">Clock.</param>
public sealed partial class SecurityLog(ILogger<SecurityLog> log, IConfiguration config, TimeProvider time)
{
    /// <summary>Failures from one address inside <see cref="Window"/> that raise the alert.</summary>
    public const int BurstPerAddress = 10;

    /// <summary>Failures from all addresses together inside <see cref="Window"/> that raise the alert (many addresses, few tries each).</summary>
    public const int BurstInTotal = 50;

    /// <summary>How far back failures count towards a burst.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    /// <summary>Quiet time after an alert, so an attack does not use up the email quota.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromHours(1);

    // shortcut: counted per API instance; count in Redis (or by the Application Insights alert alone) when the API runs on more than one.
    private readonly Queue<(DateTimeOffset At, string Address)> Recent = new();
    private DateTimeOffset? lastAlert;

    /// <summary>First 16 hex characters of the SHA-256 of the lower-case email: enough to see repeats, not to read the address.</summary>
    /// <param name="address">The typed email.</param>
    public static string Hash(string? address) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes((address ?? "").Trim().ToLowerInvariant())))[..16];

    /// <summary>Writes one failed sign-in for an email without an account, and alerts the operators on a burst.</summary>
    /// <param name="address">The typed email.</param>
    /// <param name="ip">Client address.</param>
    /// <param name="email">Email sender (scoped, so it comes with the request).</param>
    /// <param name="ct">Cancels the call.</param>
    public async Task UnknownSignInAsync(string? address, IPAddress? ip, IEmailSender email, CancellationToken ct)
    {
        var from = ip?.ToString() ?? "unknown";
        LogUnknown(from, Hash(address));
        var (alert, count, total) = Count(from);
        if (!alert)
        {
            return;
        }
        LogBurst(from, count, total);
        foreach (var to in (config["Admin:Emails"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            await email.SendAsync(to, $"{Brand.Name}: many failed sign-ins",
                $"{total} sign-ins for unknown emails in the last {Window.TotalMinutes:0} minutes, {count} of them from {from}.\n\nThe platform security log has every attempt. The next alert comes after an hour at the earliest.",
                EmailPriority.Critical, ct);
        }
    }

    private (bool Alert, int Count, int Total) Count(string from)
    {
        var now = time.GetUtcNow();
        lock (Recent)
        {
            Recent.Enqueue((now, from));
            // The cap keeps a flood from growing the list; both limits are far below it.
            while (Recent.Count > 1000 || (Recent.TryPeek(out var first) && first.At < now - Window))
            {
                Recent.Dequeue();
            }
            var count = Recent.Count(r => r.Address == from);
            var alert = (count >= BurstPerAddress || Recent.Count >= BurstInTotal) && !(lastAlert > now - Quiet);
            lastAlert = alert ? now : lastAlert;
            return (alert, count, Recent.Count);
        }
    }

    [LoggerMessage(EventId = 4101, EventName = "SignInUnknownEmail", Level = LogLevel.Warning, Message = "Sign-in failed for an unknown email: {EmailHash} from {ClientIp}")]
    private partial void LogUnknown(string clientIp, string emailHash);

    [LoggerMessage(EventId = 4102, EventName = "SignInBurst", Level = LogLevel.Critical, Message = "Burst of failed sign-ins: {Count} from {ClientIp}, {Total} in total")]
    private partial void LogBurst(string clientIp, int count, int total);
}
