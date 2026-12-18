using Microsoft.EntityFrameworkCore;

namespace Platform;

public sealed class OutboxMessage
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAt { get; set; }
}

/// <summary>Queues an event in the module's DbContext so it commits in the same transaction as the change.</summary>
public interface IOutbox
{
    void Add<T>(T message) where T : notnull;
}

public static class OutboxProcessor
{
    /// <summary>Claims up to <paramref name="batchSize"/> unprocessed messages (SKIP LOCKED, so several workers are safe) and marks them processed.</summary>
    public static async Task<IReadOnlyList<OutboxMessage>> ProcessBatchAsync(ModuleDbContext db, int batchSize, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Schema is a code constant, never input; the batch size is a real parameter.
        var sql = $$"""SELECT * FROM "{{db.Schema}}".outbox_messages WHERE processed_at IS NULL ORDER BY occurred_at LIMIT {0} FOR UPDATE SKIP LOCKED""";
        var messages = await db.OutboxMessages.FromSqlRaw(sql, batchSize).ToListAsync(ct);

        // shortcut: no handlers yet, messages are only marked processed; Week 2 adds dispatch to handlers.
        var now = DateTimeOffset.UtcNow;
        foreach (var m in messages)
        {
            m.ProcessedAt = now;
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return messages;
    }
}
