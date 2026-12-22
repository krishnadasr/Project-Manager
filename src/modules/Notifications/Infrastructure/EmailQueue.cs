using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Notifications.Domain;
using Platform;

namespace Notifications.Infrastructure;

/// <summary>
/// Email:Queue config. Defaults fit the Azure-managed ACS domain (5/min, 10/h, can't be raised); raise them with a custom domain.
/// </summary>
public sealed class EmailQueueOptions
{
    /// <summary>Most emails handed to the provider in any 60 seconds.</summary>
    public int PerMinute { get; set; } = 5;
    /// <summary>Most emails in any 60 minutes.</summary>
    public int PerHour { get; set; } = 10;
    /// <summary>Tries before an email is marked Failed (kept, shown to the operator).</summary>
    public int MaxAttempts { get; set; } = 8;
    /// <summary>Seconds between queue passes.</summary>
    public int PollSeconds { get; set; } = 10;
}

/// <summary><see cref="IEmailSender"/> for the app: every email becomes a queue row; <see cref="EmailQueueSender"/> sends it.</summary>
internal sealed class QueuedEmailSender(NotificationsDbContext db, TimeProvider time) : IEmailSender
{
    /// <summary>Queues at normal priority.</summary>
    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default) => SendAsync(to, subject, body, EmailPriority.Normal, ct);

    /// <summary>Queues the email. Digests start at a random minute of the hour so a 08:00 batch doesn't crowd out instant mail.</summary>
    public async Task SendAsync(string to, string subject, string body, EmailPriority priority, CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        db.Emails.Add(new QueuedEmail
        {
            To = to, OrgId = db.CurrentOrgId == Guid.Empty ? null : db.CurrentOrgId, Subject = subject.Length > 300 ? subject[..300] : subject, Body = body, Priority = priority, CreatedAt = now,
            NotBefore = priority == EmailPriority.Digest ? now.AddMinutes(Random.Shared.Next(60)) : now,
        });
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Queue numbers for the operator inbox.</summary>
internal sealed class EmailQueueStatsReader(NotificationsDbContext db, TimeProvider time) : IEmailQueueStats
{
    /// <summary>Pending, failed, sent in the last hour, oldest pending.</summary>
    public async Task<EmailQueueStats> GetAsync(CancellationToken ct)
    {
        var hourAgo = time.GetUtcNow().AddHours(-1);
        return new EmailQueueStats(
            await db.Emails.CountAsync(e => e.Status == EmailStatus.Pending, ct),
            await db.Emails.CountAsync(e => e.Status == EmailStatus.Failed, ct),
            await db.Emails.CountAsync(e => e.SentAt > hourAgo, ct),
            await db.Emails.Where(e => e.Status == EmailStatus.Pending).MinAsync(e => (DateTimeOffset?)e.CreatedAt, ct));
    }
}

/// <summary>
/// Sends queued email within the provider's limits: critical first (verify, reset, invite), then instant notifications, then digests.
/// Throttled (429 / SMTP 4xx) → the email and the whole queue wait with exponential backoff. Other errors retry the email the same way,
/// then mark it Failed. Nothing is deleted except sent rows after 7 days.
/// shortcut: limits are counted from the table, and two workers could both send the last slot of a minute; one worker in beta, add a lease when scaling out.
/// </summary>
public sealed partial class EmailQueueSender(
    IServiceScopeFactory scopes, [FromKeyedServices(PlatformServices.EmailTransport)] IEmailSender transport,
    IOptions<EmailQueueOptions> options, TimeProvider time, ILogger<EmailQueueSender> log) : BackgroundService
{
    /// <summary>PostgreSQL advisory lock key: only the replica holding it sends in a pass (released with the transaction).</summary>
    public const long SenderLock = 0x454D41494C51; // "EMAILQ"

    private DateTimeOffset _pausedUntil;

    /// <summary>Delay before try n+1: 1, 2, 4 … minutes, at most an hour.</summary>
    /// <param name="attempts">Failed tries so far (≥ 1).</param>
    public static TimeSpan Backoff(int attempts) => TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, attempts - 1)));

    /// <summary>True for "try later" answers: our own 429 exception or SMTP 421/450/451/452.</summary>
    /// <param name="ex">The send error.</param>
    public static bool IsThrottled(Exception ex) => ex is EmailThrottledException
        || ex is SmtpException { StatusCode: SmtpStatusCode.ServiceNotAvailable or SmtpStatusCode.MailboxBusy or SmtpStatusCode.LocalErrorInProcessing or SmtpStatusCode.InsufficientStorage };

    /// <summary>Polls until the host stops.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogPassFailed(ex);
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)), time, stoppingToken);
        }
    }

    /// <summary>One pass: sends as many due emails as the minute and hour budgets allow. Returns how many were sent.</summary>
    /// <param name="ct">Cancels the pass.</param>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        if (now < _pausedUntil)
        {
            return 0;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({SenderLock}) AS \"Value\"").SingleAsync(ct))
        {
            return 0; // another replica is the sender this pass: one sender keeps the rate limits right
        }

        var o = options.Value;
        var (minuteAgo, hourAgo) = (now.AddMinutes(-1), now.AddHours(-1));
        var budget = Math.Min(o.PerMinute - await db.Emails.CountAsync(e => e.SentAt > minuteAgo, ct), o.PerHour - await db.Emails.CountAsync(e => e.SentAt > hourAgo, ct));
        if (budget <= 0)
        {
            return 0;
        }

        var due = await db.Emails.Where(e => e.Status == EmailStatus.Pending && e.NotBefore <= now)
            .OrderBy(e => e.Priority).ThenBy(e => e.CreatedAt).Take(budget).ToListAsync(ct);
        var sent = 0;
        foreach (var e in due)
        {
            try
            {
                await transport.SendAsync(e.To, e.Subject, e.Body, ct);
                (e.Status, e.SentAt, e.Body, e.Error) = (EmailStatus.Sent, now, "", null);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                e.Attempts++;
                e.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                e.NotBefore = now + Backoff(e.Attempts);
                if (IsThrottled(ex))
                {
                    _pausedUntil = e.NotBefore; // the provider is full: hold everything, not only this email
                    LogThrottled(e.Attempts, e.NotBefore);
                    break;
                }

                if (e.Attempts >= o.MaxAttempts)
                {
                    e.Status = EmailStatus.Failed;
                    LogGaveUp(e.Id, e.Attempts, ex);
                }
            }
        }

        await db.SaveChangesAsync(ct);
        var weekAgo = now.AddDays(-7);
        await db.Emails.Where(e => e.Status == EmailStatus.Sent && e.SentAt < weekAgo).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct); // releases the advisory lock
        return sent;
    }

    [LoggerMessage(LogLevel.Error, "Email queue pass failed")]
    private partial void LogPassFailed(Exception ex);

    [LoggerMessage(LogLevel.Warning, "Email provider throttled (try {Attempts}); queue paused until {Until}")]
    private partial void LogThrottled(int attempts, DateTimeOffset until);

    [LoggerMessage(LogLevel.Error, "Email {Id} failed after {Attempts} tries; kept as Failed")]
    private partial void LogGaveUp(Guid id, int attempts, Exception ex);
}
