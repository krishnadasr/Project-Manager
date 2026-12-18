using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Domain;
using TestSupport;

namespace Platform.Tests;

public sealed class OutboxTests(TestDb db) : IClassFixture<TestDb>
{
    private readonly TestTenant _org = new() { OrgId = Guid.CreateVersion7() };

    [Fact]
    public async Task Outbox_message_commits_with_the_change()
    {
        await using (var ctx = db.Projects(_org))
        {
            var p = new Project { Key = "OUT", Name = "Outbox" };
            ctx.Projects.Add(p);
            ctx.Outbox.Add(new ProjectCreated(p.Id, _org.OrgId, p.Key));
            await ctx.SaveChangesAsync();
        }

        await using var check = db.Projects(_org);
        Assert.True(await check.Projects.AnyAsync(x => x.Key == "OUT"));
        Assert.Contains(await check.OutboxMessages.ToListAsync(), m => m.Payload.Contains("\"OUT\""));
    }

    [Fact]
    public async Task Rolled_back_change_leaves_no_outbox_message()
    {
        await using (var ctx = db.Projects(_org))
        {
            await using var tx = await ctx.Database.BeginTransactionAsync();
            var p = new Project { Key = "RBK", Name = "Rollback" };
            ctx.Projects.Add(p);
            ctx.Outbox.Add(new ProjectCreated(p.Id, _org.OrgId, p.Key));
            await ctx.SaveChangesAsync();
            await tx.RollbackAsync();
        }

        await using var check = db.Projects(_org);
        Assert.False(await check.Projects.AnyAsync(x => x.Key == "RBK"));
        Assert.DoesNotContain(await check.OutboxMessages.ToListAsync(), m => m.Payload.Contains("\"RBK\""));
    }

    [Fact]
    public async Task Processor_marks_messages_processed_once()
    {
        await using (var ctx = db.Projects(_org))
        {
            ctx.Outbox.Add(new ProjectCreated(Guid.CreateVersion7(), _org.OrgId, "PRC"));
            await ctx.SaveChangesAsync();
        }

        await using var worker = db.Projects(new TenantContext());
        var first = await OutboxProcessor.ProcessBatchAsync(worker, (_, _) => Task.CompletedTask, 100, CancellationToken.None);
        var second = await OutboxProcessor.ProcessBatchAsync(worker, (_, _) => Task.CompletedTask, 100, CancellationToken.None);

        Assert.Contains(first, m => m.Payload.Contains("\"PRC\""));
        Assert.DoesNotContain(second, m => m.Payload.Contains("\"PRC\""));
    }
}
