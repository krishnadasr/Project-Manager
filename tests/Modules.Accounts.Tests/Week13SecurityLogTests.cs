using System.Net;
using System.Net.Http.Json;
using Accounts.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TestSupport;

namespace Accounts.Tests;

/// <summary>Week 13 task 0: failed sign-ins for unknown emails go to the platform log (hashed), and a burst is alerted once.</summary>
public class Week13SecurityLogTests(TestApp app) : IClassFixture<TestApp>
{
    private sealed class Capture : ILogger<SecurityLog>
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add((logLevel, formatter(state, exception)));
    }

    [Fact]
    public async Task Unknown_emails_are_logged_as_a_hash_and_a_burst_alerts_the_operator_once()
    {
        var log = new Capture();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<ILogger<SecurityLog>>(log)));
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

        for (var i = 0; i < SecurityLog.BurstPerAddress + 3; i++)
        {
            var res = await client.PostAsJsonAsync("/api/auth/signin", new { email = "Nobody@Nowhere.test", password = "whatever it is" });
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        Assert.Equal(SecurityLog.BurstPerAddress + 3, log.Lines.Count(l => l.Level == LogLevel.Warning && l.Text.Contains(SecurityLog.Hash("nobody@nowhere.test"))));
        Assert.DoesNotContain(log.Lines, l => l.Text.Contains("nowhere", StringComparison.OrdinalIgnoreCase));
        Assert.Single(log.Lines, l => l.Level == LogLevel.Critical);
        Assert.Single(app.Emails.To(TestApp.OperatorEmail), e => e.Subject.Contains("failed sign-ins"));
    }
}
