using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Projects.Domain;
using TestSupport;

namespace Platform.Tests;

/// <summary>Milestone 2: the deferred Week 1 tenant-guard, outbox and architecture cases from TEST-PLAN.md.</summary>
public sealed class PlatformBacklogTests(TestDb db) : IClassFixture<TestDb>
{
    private readonly TestTenant _org = new() { OrgId = Guid.CreateVersion7() };

    [Fact]
    public async Task Changing_OrgId_in_memory_blocks_the_update()
    {
        await using (var ctx = db.Projects(_org))
        {
            ctx.Projects.Add(new Project { Key = "GRD", Name = "Guarded" });
            await ctx.SaveChangesAsync();
        }

        await using var edit = db.Projects(_org);
        var p = await edit.Projects.SingleAsync(x => x.Key == "GRD");
        p.OrgId = Guid.CreateVersion7();
        p.Name = "Stolen";

        await Assert.ThrowsAnyAsync<Exception>(() => edit.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_workers_never_process_the_same_message_and_each_batch_is_at_most_50()
    {
        await using (var ctx = db.Projects(_org))
        {
            for (var i = 0; i < 120; i++)
            {
                ctx.Outbox.Add(new ProjectCreated(Guid.CreateVersion7(), _org.OrgId, $"W{i}"));
            }

            await ctx.SaveChangesAsync();
        }

        var seen = new ConcurrentBag<Guid>();
        var batches = new ConcurrentBag<int>();
        async Task Worker()
        {
            await using var ctx = db.Projects(new TenantContext());
            IReadOnlyList<OutboxMessage> done;
            do
            {
                done = await OutboxProcessor.ProcessBatchAsync(ctx, async (m, ct) => { seen.Add(m.Id); await Task.Delay(2, ct); }, 50, CancellationToken.None);
                batches.Add(done.Count);
            }
            while (done.Count > 0);
        }

        await Task.WhenAll(Worker(), Worker());

        Assert.True(seen.Count >= 120);
        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.All(batches, n => Assert.InRange(n, 0, 50));
    }

    [Fact]
    public void Every_outbox_event_type_round_trips_through_JSON()
    {
        using var app = new TestApp();
        foreach (var route in app.Services.GetServices<OutboxRoute>())
        {
            var sample = RuntimeHelpers.GetUninitializedObject(route.MessageType);
            var json = JsonSerializer.Serialize(sample, route.MessageType);
            var back = JsonSerializer.Deserialize(json, route.MessageType);
            Assert.Equal(json, JsonSerializer.Serialize(back, route.MessageType));
            Assert.Equal(route.TypeName, route.MessageType.FullName);
        }
    }

    [Fact]
    public void Every_module_DbContext_inherits_ModuleDbContext()
    {
        using var app = new TestApp();
        var contexts = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name is "Projects" or "Tickets" or "Comments" or "Files" or "Notifications" or "Orgs")
            .SelectMany(a => a.GetTypes()).Where(t => typeof(DbContext).IsAssignableFrom(t) && !t.IsAbstract).ToList();

        Assert.NotEmpty(contexts);
        Assert.All(contexts, t => Assert.True(typeof(ModuleDbContext).IsAssignableFrom(t), t.FullName));
    }

    [Fact]
    public void IgnoreQueryFilters_is_used_only_in_reviewed_system_code()
    {
        string[] reviewed = ["FileCleanup.cs", "OrgsService.cs", "HealthCalculator.cs"]; // cleanup pass, invite-token lookup, hourly health pass
        var src = Path.Combine(RepoRoot(), "src");
        var users = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && File.ReadAllText(f).Contains("IgnoreQueryFilters"))
            .Select(Path.GetFileName).ToList();

        Assert.All(users, f => Assert.Contains(f, reviewed));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "ProjectManager.slnx")))
        {
            dir = dir.Parent;
        }

        return dir.FullName;
    }
}
