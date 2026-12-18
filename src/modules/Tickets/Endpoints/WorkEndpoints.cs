using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Platform;
using Tickets.Application;

namespace Tickets.Endpoints;

/// <summary>My Day and the Pulse strip. `today` is the browser's local date (falls back to UTC).</summary>
public static class WorkEndpoints
{
    public static void MapWorkEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));

        group.MapGet("/my-day", async (DateOnly? today, WorkQueries q, CancellationToken ct) => Results.Ok(await q.MyDayAsync(Today(today), ct)));
        group.MapGet("/pulse", async (DateOnly? today, WorkQueries q, CancellationToken ct) => Results.Ok(await q.PulseAsync(Today(today), ct)));
    }

    /// <summary>Browsers are at most a day either side of UTC; anything further is ignored.</summary>
    internal static DateOnly Today(DateOnly? local)
    {
        var utc = DateOnly.FromDateTime(DateTime.UtcNow);
        return local is { } d && Math.Abs(d.DayNumber - utc.DayNumber) <= 1 ? d : utc;
    }
}
