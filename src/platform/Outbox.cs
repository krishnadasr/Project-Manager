using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Platform;

public sealed class OutboxMessage
{
    /// <summary>Message id (UUID v7, so ids sort by time).</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org the event belongs to; handlers run as this org.</summary>
    public Guid? OrgId { get; init; }
    /// <summary>Full .NET type name of the event.</summary>
    public required string Type { get; init; }
    /// <summary>The event as JSON.</summary>
    public required string Payload { get; init; }
    /// <summary>When the event was queued.</summary>
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>When every handler finished; null while pending.</summary>
    public DateTimeOffset? ProcessedAt { get; set; }
    /// <summary>Failed tries so far.</summary>
    public int Attempts { get; set; }
    /// <summary>Error from the last failed try (first 2000 chars).</summary>
    public string? LastError { get; set; }
}

/// <summary>Queues an event in the module's DbContext so it commits in the same transaction as the change.</summary>
public interface IOutbox
{
    /// <summary>Queues an event.</summary>
    /// <param name="message">The event payload.</param>
    void Add<T>(T message) where T : notnull;
}

/// <summary>Handles one event type. Runs in its own scope with the tenant set to the event's org. Must be idempotent.</summary>
public interface IOutboxHandler<in T>
{
    /// <summary>Handles one event.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id; use it to skip replays.</param>
    /// <param name="ct">Cancels the work.</param>
    Task HandleAsync(T message, Guid messageId, CancellationToken ct);
}

/// <summary>Links an event type name to its .NET type.</summary>
/// <param name="TypeName">Full type name stored in the outbox.</param>
/// <param name="MessageType">The .NET type.</param>
public sealed record OutboxRoute(string TypeName, Type MessageType);

public static class OutboxRegistration
{
    /// <summary>Registers a handler for one event type.</summary>
    /// <param name="services">The DI container to add to.</param>
    public static IServiceCollection AddOutboxHandler<TMessage, THandler>(this IServiceCollection services)
        where THandler : class, IOutboxHandler<TMessage>
    {
        services.AddScoped<IOutboxHandler<TMessage>, THandler>();
        services.AddSingleton(new OutboxRoute(typeof(TMessage).FullName!, typeof(TMessage)));
        return services;
    }
}

/// <summary>Runs every handler registered for a message, in a fresh scope "as" the message's org.</summary>
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, IEnumerable<OutboxRoute> routes)
{
    /// <summary>Event type name → .NET type, for deserializing.</summary>
    private readonly Dictionary<string, Type> _types = routes.GroupBy(r => r.TypeName).ToDictionary(g => g.Key, g => g.First().MessageType);

    /// <summary>Deserializes the message and runs its handlers; unknown types are skipped.</summary>
    /// <param name="message">The outbox row to handle.</param>
    /// <param name="ct">Cancels the work.</param>
    public async Task DispatchAsync(OutboxMessage message, CancellationToken ct)
    {
        if (!_types.TryGetValue(message.Type, out var type))
        {
            return; // nobody listens to this event (yet)
        }

        await using var scope = scopes.CreateAsyncScope();
        using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(message.OrgId ?? Guid.Empty);
        var payload = JsonSerializer.Deserialize(message.Payload, type)!;
        var handlerType = typeof(IOutboxHandler<>).MakeGenericType(type);
        var handle = handlerType.GetMethod(nameof(IOutboxHandler<object>.HandleAsync))!;
        foreach (var handler in scope.ServiceProvider.GetServices(handlerType))
        {
            await (Task)handle.Invoke(handler, [payload, message.Id, ct])!;
        }
    }
}

public static class OutboxProcessor
{
    /// <summary>Tries before a message is parked.</summary>
    public const int MaxAttempts = 10;

    /// <summary>
    /// Claims up to <paramref name="batchSize"/> due messages (SKIP LOCKED, so several workers are safe), dispatches each,
    /// and marks it processed. A failing message keeps its lock-free retry count and error; after MaxAttempts it is parked.
    /// </summary>
    /// <param name="db">The module context whose outbox to read.</param>
    /// <param name="dispatch">Runs the handlers for one message.</param>
    /// <param name="batchSize">Most messages to claim.</param>
    /// <param name="ct">Cancels the batch.</param>
    public static async Task<IReadOnlyList<OutboxMessage>> ProcessBatchAsync(
        ModuleDbContext db, Func<OutboxMessage, CancellationToken, Task> dispatch, int batchSize, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Schema is a code constant, never input; the numbers are real parameters.
        var sql = $$"""SELECT * FROM "{{db.Schema}}".outbox_messages WHERE processed_at IS NULL AND attempts < {1} ORDER BY occurred_at LIMIT {0} FOR UPDATE SKIP LOCKED""";
        var messages = await db.OutboxMessages.FromSqlRaw(sql, batchSize, MaxAttempts).ToListAsync(ct);

        var done = new List<OutboxMessage>();
        foreach (var m in messages)
        {
            try
            {
                await dispatch(m, ct);
                m.ProcessedAt = DateTimeOffset.UtcNow;
                done.Add(m);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                m.Attempts++;
                m.LastError = ex.ToString()[..Math.Min(ex.ToString().Length, 2000)];
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return done;
    }

    /// <summary>Processes every module's outbox until empty. Used by tests; the worker loops the same call.</summary>
    /// <param name="services">Root service provider.</param>
    /// <param name="ct">Cancels the drain.</param>
    public static async Task<int> DrainAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var total = 0;
        int handled;
        do
        {
            handled = 0;
            await using var scope = services.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
            foreach (var db in scope.ServiceProvider.GetServices<ModuleDbContext>())
            {
                handled += (await ProcessBatchAsync(db, dispatcher.DispatchAsync, 50, ct)).Count;
            }

            total += handled;
        }
        while (handled > 0);

        return total;
    }
}
