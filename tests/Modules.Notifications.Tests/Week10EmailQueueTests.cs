using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notifications.Domain;
using Notifications.Infrastructure;
using Platform;
using TestSupport;

namespace Modules.Notifications.Tests;

/// <summary>Week 10 Task 0.2: the rate-limited email queue (priority + limits main case, 429 backoff edge). More cases in TEST-PLAN.</summary>
public sealed class Week10EmailQueueTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly DateTimeOffset T = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Critical_mail_goes_first_and_the_minute_and_hour_limits_hold_without_dropping_anything()
    {
        var transport = new Transport();
        var queue = await SetUpAsync(transport, perMinute: 2, perHour: 3,
            ("digest@q.dev", EmailPriority.Digest), ("mention@q.dev", EmailPriority.Normal), ("verify@q.dev", EmailPriority.Critical), ("reset@q.dev", EmailPriority.Critical));
        try
        {
            Assert.Equal(2, await RunAtAsync(queue, T));
            Assert.Equal(["verify@q.dev", "reset@q.dev"], transport.Sent);
            Assert.Equal(0, await RunAtAsync(queue, T.AddSeconds(30)));    // minute full
            Assert.Equal(1, await RunAtAsync(queue, T.AddSeconds(61)));    // hour has 1 left
            Assert.Equal("mention@q.dev", transport.Sent[^1]);
            Assert.Equal(0, await RunAtAsync(queue, T.AddMinutes(30)));    // hour full: the digest waits, it is not dropped
            Assert.Equal(EmailStatus.Pending, (await RowsAsync()).Single(e => e.To == "digest@q.dev").Status);
            Assert.Equal(1, await RunAtAsync(queue, T.AddMinutes(61)));
            Assert.All(await RowsAsync(), e => Assert.Equal((EmailStatus.Sent, ""), (e.Status, e.Body))); // sent bodies (links) are cleared
        }
        finally
        {
            app.Clock.Now = null;
        }
    }

    [Fact]
    public async Task A_429_pauses_the_queue_with_backoff_and_retries_the_same_email()
    {
        var transport = new Transport { ThrottleNext = 1 };
        var queue = await SetUpAsync(transport, perMinute: 5, perHour: 10, ("a@q.dev", EmailPriority.Normal), ("b@q.dev", EmailPriority.Normal));
        try
        {
            Assert.Equal(0, await RunAtAsync(queue, T));
            var a = (await RowsAsync()).Single(e => e.To == "a@q.dev");
            Assert.Equal((EmailStatus.Pending, 1, T.AddMinutes(1)), (a.Status, a.Attempts, a.NotBefore));
            Assert.Equal(0, await RunAtAsync(queue, T.AddSeconds(30)));    // paused: b waits too
            Assert.Empty(transport.Sent);
            Assert.Equal(2, await RunAtAsync(queue, T.AddSeconds(61)));
            Assert.Equal(["a@q.dev", "b@q.dev"], transport.Sent);
        }
        finally
        {
            app.Clock.Now = null;
        }
    }

    [Fact]
    public async Task Week11_a_second_replica_sends_nothing_while_another_holds_the_sender_lock()
    {
        var transport = new Transport();
        var queue = await SetUpAsync(transport, perMinute: 5, perHour: 10, ("a@q.dev", EmailPriority.Normal));
        try
        {
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var other = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>(); // "the other replica"
                await using var tx = await other.Database.BeginTransactionAsync();
                Assert.True(await other.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({EmailQueueSender.SenderLock}) AS \"Value\"").SingleAsync());
                Assert.Equal(0, await RunAtAsync(queue, T));
                Assert.Empty(transport.Sent);
            }

            Assert.Equal(1, await RunAtAsync(queue, T)); // lock released with that transaction
        }
        finally
        {
            app.Clock.Now = null;
        }
    }

    private async Task<EmailQueueSender> SetUpAsync(Transport transport, int perMinute, int perHour, params (string To, EmailPriority Priority)[] emails)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        await db.Emails.ExecuteDeleteAsync();
        var i = 0;
        foreach (var (to, priority) in emails)
        {
            db.Emails.Add(new QueuedEmail { To = to, Subject = "s", Body = "link", Priority = priority, CreatedAt = T.AddSeconds(-60 + i++), NotBefore = T });
        }

        await db.SaveChangesAsync();
        return new EmailQueueSender(app.Services.GetRequiredService<IServiceScopeFactory>(), transport,
            Options.Create(new EmailQueueOptions { PerMinute = perMinute, PerHour = perHour }), app.Clock, NullLogger<EmailQueueSender>.Instance);
    }

    private Task<int> RunAtAsync(EmailQueueSender queue, DateTimeOffset at)
    {
        app.Clock.Now = at;
        return queue.RunOnceAsync(CancellationToken.None);
    }

    private async Task<List<QueuedEmail>> RowsAsync()
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Emails.AsNoTracking().ToListAsync();
    }

    /// <summary>Records sends; throws "429" for the next N sends.</summary>
    private sealed class Transport : IEmailSender
    {
        public List<string> Sent { get; } = [];

        public int ThrottleNext { get; set; }

        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            if (ThrottleNext > 0)
            {
                ThrottleNext--;
                throw new EmailThrottledException("429 Too Many Requests");
            }

            Sent.Add(to);
            return Task.CompletedTask;
        }
    }
}
