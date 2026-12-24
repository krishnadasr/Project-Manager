using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Application;
using TestSupport;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Modules.Tickets.Tests;

/// <summary>Week 13 task 1: lead and cycle time, nearest-rank percentiles, deep dive with its drill-down, layouts (FR-7.1, 8.1, 8.3-8.5).</summary>
public sealed class Week13InsightsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public void Percentiles_use_the_nearest_rank()
    {
        decimal[] days = [13, 1, 5, 2, 8, 2, 3];
        Assert.Equal(3.0m, FlowTimes.Percentile(days, 50));
        Assert.Equal(8.0m, FlowTimes.Percentile(days, 85));
        Assert.Equal(13m, FlowTimes.Percentile(days, 100));
        Assert.Equal(4m, FlowTimes.Percentile([4], 85));
        Assert.Null(FlowTimes.Percentile([], 50));
    }

    [Fact]
    public async Task Created_Monday_started_Wednesday_done_Thursday_evening_is_3_5_days_lead_and_1_5_days_cycle()
    {
        var pm = await app.SignUpAsync("Lea Lead", "lea@w13.dev", "Lead Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Times", "TM");
        var monday = LastMonday().AddHours(9);
        var id = await FinishedAsync(pm, projectId, "Timed", monday, monday.AddDays(2), monday.AddDays(3).AddHours(12));

        var times = await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{id}/times");
        Assert.Equal(3.5m, times.GetProperty("leadDays").GetDecimal());
        Assert.Equal(1.5m, times.GetProperty("cycleDays").GetDecimal());
        Assert.Equal([("To do", 2.0m), ("In progress", 1.5m)], times.GetProperty("statuses").EnumerateArray().Select(s => (s.GetProperty("status").GetString()!, s.GetProperty("days").GetDecimal())));
        foreach (var (metric, days) in new[] { ("Lead", 3.5m), ("Cycle", 1.5m) })
        {
            var table = await pm.GetFromJsonAsync<JsonElement>($"/api/insights/table?metric={metric}&by=Project");
            Assert.Equal(days, table.GetProperty("rows")[0].GetProperty("median").GetDecimal());
        }

        // Reopened and finished again: the first finish counts.
        await MoveAsync(projectId, id, ("Done", "Reopened", monday.AddDays(4)), ("Reopened", "In progress", monday.AddDays(4)), ("In progress", "Done", monday.AddDays(5)));
        var again = await pm.GetFromJsonAsync<JsonElement>("/api/insights/table?metric=Lead&by=Type");
        Assert.Equal(3.5m, again.GetProperty("rows")[0].GetProperty("median").GetDecimal());
    }

    [Fact]
    public async Task Deep_dive_groups_drill_down_to_the_same_tickets_and_export_formula_safe()
    {
        var pm = await app.SignUpAsync("Dee Dive", "dee@w13.dev", "Dive Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Deep", "DP");
        var end = LastMonday().AddHours(12);
        foreach (var days in new[] { 1, 2, 2, 3, 5, 8, 13 })
        {
            await FinishedAsync(pm, projectId, $"{days} days", end.AddDays(-days - 1), end.AddDays(-days), end, days < 3 ? "=cmd|' /C calc'!A1" : "backend");
        }

        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Still open" });
        await app.DrainOutboxAsync();

        var table = await pm.GetFromJsonAsync<JsonElement>("/api/insights/table?metric=Cycle&by=Project");
        var row = table.GetProperty("rows")[0];
        Assert.Equal((7, 3.0m, 8.0m), (row.GetProperty("tickets").GetInt32(), row.GetProperty("median").GetDecimal(), row.GetProperty("p85").GetDecimal()));

        var byLabel = (await pm.GetFromJsonAsync<JsonElement>("/api/insights/table?metric=Cycle&by=Label")).GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, byLabel.Count);
        foreach (var r in byLabel)
        {
            var list = await pm.GetFromJsonAsync<JsonElement>($"/api/insights/tickets?metric=Cycle&by=Label&value={Uri.EscapeDataString(r.GetProperty("value").GetString()!)}");
            Assert.Equal(r.GetProperty("tickets").GetInt32(), list.GetProperty("total").GetInt32());
        }

        var csv = await pm.GetStringAsync("/api/insights/table.csv?metric=Cycle&by=Label");
        Assert.Contains("\"'=cmd|", csv);
        Assert.DoesNotContain("\"=cmd", csv);

        // The trend's week and the lead-time bars open the same tickets.
        var trend = await pm.GetFromJsonAsync<JsonElement>("/api/insights/cycle");
        var week = trend.GetProperty("weeks").EnumerateArray().Single(w => w.GetProperty("count").GetInt32() > 0);
        Assert.Equal((7, 3.0m, 8.0m), (week.GetProperty("count").GetInt32(), week.GetProperty("median").GetDecimal(), week.GetProperty("p85").GetDecimal()));
        Assert.Equal(12, trend.GetProperty("weeks").GetArrayLength());
        foreach (var b in trend.GetProperty("lead").EnumerateArray())
        {
            var to = b.GetProperty("to");
            var url = $"/api/insights/tickets?metric=Lead&from={trend.GetProperty("from").GetString()}&over={b.GetProperty("from")}{(to.ValueKind == JsonValueKind.Null ? "" : $"&upTo={to}")}";
            Assert.Equal(b.GetProperty("count").GetInt32(), (await pm.GetFromJsonAsync<JsonElement>(url)).GetProperty("total").GetInt32());
        }

        var open = await pm.GetFromJsonAsync<JsonElement>("/api/insights/tickets?metric=Open");
        Assert.Equal((await pm.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("open").GetInt32(), open.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_hourly_job_fills_in_what_is_missing_and_the_flow_of_past_days()
    {
        var pm = await app.SignUpAsync("Flo Flow", "flo@w13.dev", "Flow Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Flow", "FL");
        var monday = LastMonday().AddHours(9);
        await FinishedAsync(pm, projectId, "Old", monday, monday.AddDays(1), monday.AddDays(2));
        await AsOrgAsync(projectId, (_, db) => db.TicketFlow.ExecuteDeleteAsync());

        foreach (var job in app.Services.GetServices<IHourlyJob>())
        {
            await job.RunAsync(DateTimeOffset.UtcNow, default);
        }

        var flow = await pm.GetFromJsonAsync<JsonElement>($"/api/insights/flow?projectId={projectId}");
        Assert.Equal(1, flow.GetProperty("tickets").GetInt32());
        var days = flow.GetProperty("days").EnumerateArray().Take(3).Select(d => (d.GetProperty("toDo").GetInt32(), d.GetProperty("inProgress").GetInt32(), d.GetProperty("done").GetInt32()));
        Assert.Equal([(1, 0, 0), (0, 1, 0), (0, 0, 1)], days);
    }

    [Fact]
    public async Task A_dashboard_layout_is_saved_per_person_and_scope_and_can_be_reset()
    {
        var ann = await app.SignUpAsync("Ann Layout", "ann@w13.dev", "Layout Co");
        var bob = await app.InviteAndJoinAsync(ann, "Bob Layout", "bob@w13.dev", OrgRole.Member);
        var body = new { widgets = new[] { new { id = "cycle-trend", width = 2 }, new { id = "status", width = 1 } } };
        Assert.Equal(HttpStatusCode.NoContent, (await ann.PutAsJsonAsync("/api/dashboard/layout?scope=Portfolio", body)).StatusCode);

        async Task<JsonValueKind> Kind(HttpClient c, string scope) => (await c.GetFromJsonAsync<JsonElement>($"/api/dashboard/layout?scope={scope}")).GetProperty("widgets").ValueKind;
        Assert.Equal(JsonValueKind.Array, await Kind(ann, "Portfolio"));
        Assert.Equal(JsonValueKind.Null, await Kind(ann, "Mine"));
        Assert.Equal(JsonValueKind.Null, await Kind(bob, "Portfolio"));

        Assert.Equal(HttpStatusCode.BadRequest, (await ann.PutAsJsonAsync("/api/dashboard/layout", new { widgets = new[] { new { id = "status", width = 9 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ann.DeleteAsync("/api/dashboard/layout?scope=Portfolio")).StatusCode);
        Assert.Equal(JsonValueKind.Null, await Kind(ann, "Portfolio"));
    }

    private static DateTimeOffset LastMonday()
    {
        var today = DateTimeOffset.UtcNow.Date;
        return new DateTimeOffset(today.AddDays(-7 - (((int)today.DayOfWeek + 6) % 7)), TimeSpan.Zero);
    }

    private async Task<Guid> FinishedAsync(HttpClient pm, Guid projectId, string title, DateTimeOffset created, DateTimeOffset started, DateTimeOffset done, string? label = null)
    {
        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, labels = label is null ? Array.Empty<string>() : [label] });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await app.DrainOutboxAsync();
        await AsOrgAsync(projectId, (_, db) => db.Tickets.Where(t => t.Id == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedAt, created)));
        await MoveAsync(projectId, id, ("To do", "In progress", started), ("In progress", "Done", done));
        return id;
    }

    private async Task MoveAsync(Guid projectId, Guid ticketId, params (string From, string To, DateTimeOffset At)[] moves)
    {
        await AsOrgAsync(projectId, async (sp, db) =>
        {
            var last = (await sp.GetRequiredService<IProjectsApi>().GetStatusesAsync(projectId)).Single(s => s.Name == moves[^1].To).Id;
            await db.Tickets.Where(t => t.Id == ticketId).ExecuteUpdateAsync(s => s.SetProperty(t => t.StatusId, last));
            foreach (var (from, to, at) in moves)
            {
                db.Outbox.Add(new TicketChanged(ticketId, "Test", at, [new FieldChange("Status", from, to)]));
            }

            await db.SaveChangesAsync();
        });
        await app.DrainOutboxAsync();
    }

    private async Task AsOrgAsync(Guid projectId, Func<IServiceProvider, TicketsDbContext, Task> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var projects = scope.ServiceProvider.GetRequiredService<Projects.Infrastructure.ProjectsDbContext>();
        var orgId = await projects.Projects.IgnoreQueryFilters().Where(p => p.Id == projectId).Select(p => p.OrgId).SingleAsync();
        using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
        await work(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<TicketsDbContext>());
    }
}
