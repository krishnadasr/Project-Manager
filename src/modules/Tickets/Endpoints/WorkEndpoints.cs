using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Platform;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Tickets.Endpoints;

/// <summary>A My Day item's plan; null leaves a value as it is.</summary>
/// <param name="Pinned">Pin or unpin.</param>
/// <param name="Order">Order among pinned items.</param>
/// <param name="Bucket">Bucket for this week.</param>
public sealed record PlanRequest(bool? Pinned, double? Order, MyDayBucket? Bucket);

/// <summary>My Day, private to-dos, the Pulse strip and the Super Dashboard. `today` is the browser's local date (falls back to UTC).</summary>
public static class WorkEndpoints
{
    /// <summary>Maps GET /api/my-day, /api/pulse and /api/dashboard (signed-in users only).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapWorkEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));

        group.MapGet("/my-day", async (DateOnly? today, WorkQueries q, CancellationToken ct) => Results.Ok(await q.MyDayAsync(Today(today), ct)));
        // Per-user row keyed by item id: another user's id only plans for the caller, so there is nothing to probe.
        group.MapPut("/my-day/items/{itemId:guid}", async (Guid itemId, DateOnly? today, PlanRequest req, WorkQueries q, CancellationToken ct) =>
        {
            if (req.Order is { } o && !double.IsFinite(o))
            {
                return TicketEndpoints.Invalid("order", "Order must be a number.");
            }

            await q.PlanAsync(itemId, req.Pinned, req.Order, req.Bucket, Today(today), ct);
            return Results.NoContent();
        });

        // Private to-dos (FR-9.5): every query filters by the caller, so nobody else (manager, admin, dashboard) can read one.
        group.MapGet("/todos", async (TicketsDbContext db, ICurrentUser me, CancellationToken ct) =>
            Results.Ok(await db.Todos.Where(x => x.UserId == me.UserId && x.DoneAt == null).OrderBy(x => x.CreatedAt).Take(200)
                .Select(x => new { x.Id, x.Title, x.DueDate, x.CreatedAt }).ToListAsync(ct)));
        group.MapPost("/todos", async (JsonObject body, TicketsDbContext db, ICurrentUser me, IOptions<JsonOptions> json, CancellationToken ct) =>
        {
            var todo = new Todo { UserId = me.UserId, Title = "" };
            if (ApplyTodo(todo, body, json.Value.SerializerOptions) is { } error)
            {
                return error;
            }

            db.Todos.Add(todo);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/todos/{todo.Id}", new { todo.Id, todo.Title, todo.DueDate });
        });
        group.MapPatch("/todos/{todoId:guid}", async (Guid todoId, JsonObject body, TicketsDbContext db, ICurrentUser me, IOptions<JsonOptions> json, CancellationToken ct) =>
        {
            var todo = await db.Todos.FirstOrDefaultAsync(x => x.Id == todoId && x.UserId == me.UserId, ct);
            if (todo is null)
            {
                return PermissionFilters.NotFound();
            }

            if (ApplyTodo(todo, body, json.Value.SerializerOptions) is { } error)
            {
                return error;
            }

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        group.MapDelete("/todos/{todoId:guid}", async (Guid todoId, TicketsDbContext db, ICurrentUser me, CancellationToken ct) =>
            await db.Todos.Where(x => x.Id == todoId && x.UserId == me.UserId).ExecuteDeleteAsync(ct) == 0 ? PermissionFilters.NotFound() : Results.NoContent());
        group.MapGet("/pulse", async (DateOnly? today, WorkQueries q, CancellationToken ct) => Results.Ok(await q.PulseAsync(Today(today), ct)));
        group.MapGet("/dashboard", async (DashboardScope? scope, Guid? projectId, DateOnly? today, DashboardQueries q, CancellationToken ct) =>
            await q.GetAsync(scope ?? DashboardScope.Portfolio, projectId, Today(today), ct) is { } d ? Results.Ok(d) : PermissionFilters.NotFound());
    }

    /// <summary>Applies the fields present in the body (title, dueDate, done) to a to-do; returns the problem, or null.</summary>
    /// <param name="todo">The to-do.</param>
    /// <param name="body">Raw JSON body (a missing field differs from null).</param>
    /// <param name="opts">App JSON settings.</param>
    private static IResult? ApplyTodo(Todo todo, JsonObject body, JsonSerializerOptions opts)
    {
        try
        {
            if (body.ContainsKey("title") || todo.Title.Length == 0)
            {
                if (TicketEndpoints.Blank(body["title"]?.Deserialize<string>(opts)) is not { Length: <= 300 } title)
                {
                    return TicketEndpoints.Invalid("title", "Write the to-do (up to 300 characters).");
                }

                todo.Title = title;
            }

            if (body.ContainsKey("dueDate"))
            {
                todo.DueDate = body["dueDate"]?.Deserialize<DateOnly?>(opts);
            }

            if (body.ContainsKey("done"))
            {
                todo.DoneAt = body["done"]?.Deserialize<bool>(opts) == true ? todo.DoneAt ?? DateTimeOffset.UtcNow : null;
            }
        }
        catch (JsonException)
        {
            return Results.Problem(statusCode: 400, title: "Some values are not in the right format.");
        }

        return null;
    }

    /// <summary>Browsers are at most a day either side of UTC; anything further is ignored.</summary>
    /// <param name="local">The browser's local date, if sent.</param>
    internal static DateOnly Today(DateOnly? local)
    {
        var utc = DateOnly.FromDateTime(DateTime.UtcNow);
        return local is { } d && Math.Abs(d.DayNumber - utc.DayNumber) <= 1 ? d : utc;
    }
}
