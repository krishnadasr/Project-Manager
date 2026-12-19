using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Tickets.Application;
using Tickets.Infrastructure;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Milestone 2: the deferred Week 2 and Week 5 dashboard, My Day and health-history cases from TEST-PLAN.md.</summary>
public sealed class DashboardBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Blockers_by_age_buckets_split_at_1_3_and_7_days()
    {
        var (pm, projectId) = await ProjectAsync("age");
        var ages = new[] { 0.5, 1.01, 3.01, 7.01, 8 };
        foreach (var days in ages)
        {
            var id = (await (await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = $"B{days}" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { blockedReason = "waiting" });
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<TicketsDbContext>().Tickets.IgnoreQueryFilters().Where(t => t.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.BlockedAt, DateTimeOffset.UtcNow.AddDays(-days)));
        }

        var d = await pm.GetFromJsonAsync<JsonElement>($"/api/dashboard?scope=Project&projectId={projectId}");

        Assert.Equal([1, 1, 1, 2], d.GetProperty("blockedAges").EnumerateArray().Select(b => b.GetProperty("count").GetInt32()));
    }

    [Fact]
    public async Task Health_history_keeps_one_row_per_project_per_day()
    {
        var (pm, projectId) = await ProjectAsync("hist");
        for (var i = 0; i < 6; i++)
        {
            await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = $"T{i}" });
        }

        await app.DrainOutboxAsync();
        await pm.GetAsync($"/api/projects/{projectId}/health");
        await HealthNightly.RunAsync(app.Services);
        await HealthNightly.RunAsync(app.Services);

        await using var scope = app.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<TicketsDbContext>().ProjectHealth.IgnoreQueryFilters().Where(h => h.ProjectId == projectId).ToListAsync();
        Assert.Single(rows);
        Assert.Equal(100, rows[0].Score);
    }

    [Fact]
    public async Task Portfolio_counts_only_projects_the_user_can_open()
    {
        var (owner, open) = await ProjectAsync("pf");
        var hidden = await TestApp.CreateProjectAsync(owner, "Secret", "PFS", visibility: "Members");
        await owner.PostAsJsonAsync($"/api/projects/{open}/tickets", new { type = "Task", title = "Seen" });
        await owner.PostAsJsonAsync($"/api/projects/{hidden}/tickets", new { type = "Task", title = "Unseen" });
        var mem = await app.InviteAndJoinAsync(owner, "Mem Pf", "mem@pf.db.dev", OrgRole.Member);

        var mine = await mem.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Portfolio");
        var all = await owner.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Portfolio");

        Assert.Equal(1, mine.GetProperty("open").GetInt32());
        Assert.Equal(2, all.GetProperty("open").GetInt32());
    }

    [Fact]
    public async Task My_Day_today_is_clamped_to_one_day_either_side_of_UTC()
    {
        var (pm, projectId) = await ProjectAsync("clp");
        var me = (await pm.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var utc = DateOnly.FromDateTime(DateTime.UtcNow);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Due", assigneeUserId = me, dueDate = utc.AddDays(5) });

        var far = await pm.GetFromJsonAsync<JsonElement>($"/api/pulse?today={utc.AddDays(5):yyyy-MM-dd}");

        Assert.Equal(0, far.GetProperty("dueToday").GetInt32()); // a browser 5 days ahead is ignored: today stays the UTC date
    }

    private async Task<(HttpClient Pm, Guid ProjectId)> ProjectAsync(string tag)
    {
        var pm = await app.SignUpAsync("Dee Dash", $"dee@{tag}.db.dev", $"Dash {tag}");
        return (pm, await TestApp.CreateProjectAsync(pm, "Dashed", tag.ToUpperInvariant()));
    }
}
