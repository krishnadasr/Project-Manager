using Tickets.Domain;

namespace Tickets.Application;

/// <summary>One row of the combined My Day list (FR-9.1).</summary>
/// <param name="Kind">Ticket (assigned to me), Review (asked of me), Qa (waiting for my test), Mention (unread) or Todo (private).</param>
/// <param name="Id">Item id: ticket, notification or to-do id. Pins and buckets are saved against it.</param>
/// <param name="TicketId">The ticket, for every kind but Todo.</param>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Ticket or to-do title.</param>
/// <param name="ProjectName">Project name.</param>
/// <param name="Status">Status name.</param>
/// <param name="Priority">Priority (Medium for mentions and to-dos).</param>
/// <param name="DueDate">Due date.</param>
/// <param name="Points">Story points.</param>
/// <param name="BlockedReason">Why it is blocked.</param>
/// <param name="BlockedAt">When it was blocked.</param>
/// <param name="Text">Mention excerpt and who wrote it.</param>
/// <param name="DoneStatusId">The ticket project's first Done status (the "Done" action).</param>
/// <param name="Bucket">Today, this week or later.</param>
/// <param name="Pinned">Pinned to the top.</param>
/// <param name="Order">Order among pinned items.</param>
public sealed record MyDayItem(
    string Kind, Guid Id, Guid? TicketId, string? Key, string Title, string? ProjectName, string? Status, Priority Priority, DateOnly? DueDate, decimal? Points,
    string? BlockedReason, DateTimeOffset? BlockedAt, string? Text, Guid? DoneStatusId, MyDayBucket Bucket = MyDayBucket.Later, bool Pinned = false, double? Order = null);

/// <summary>Ranking and buckets for My Day (FR-9.2, 9.3). Pure functions: tested without a database.</summary>
public static class MyDayPlanner
{
    /// <summary>Monday of the week that holds <paramref name="day"/>.</summary>
    /// <param name="day">A date in the user's time zone.</param>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Applies the user's plan rows, then ranks: pinned (in the user's order), blocked, overdue, due today, priority, due date.</summary>
    /// <param name="items">Unranked items.</param>
    /// <param name="plans">The user's plan rows, by item id.</param>
    /// <param name="today">Today in the user's time zone.</param>
    public static List<MyDayItem> Plan(IEnumerable<MyDayItem> items, IReadOnlyDictionary<Guid, MyDayPlan> plans, DateOnly today)
    {
        var week = WeekStart(today);
        return Rank(items.Select(i => plans.GetValueOrDefault(i.Id) is { } p
            // A bucket picked in an earlier week has expired: the item falls back to its default.
            ? i with { Pinned = p.Pinned, Order = p.Order, Bucket = p.Week == week && p.Bucket is { } b ? b : DefaultBucket(i, today) }
            : i with { Bucket = DefaultBucket(i, today) }), today);
    }

    /// <summary>The ranking order of FR-9.2.</summary>
    /// <param name="items">Items with their pins.</param>
    /// <param name="today">Today in the user's time zone.</param>
    public static List<MyDayItem> Rank(IEnumerable<MyDayItem> items, DateOnly today) =>
        [.. items.OrderByDescending(i => i.Pinned)
            .ThenBy(i => i.Pinned ? i.Order ?? double.MaxValue : 0)
            .ThenByDescending(i => i.BlockedReason is not null)
            .ThenByDescending(i => i.DueDate < today)
            .ThenByDescending(i => i.DueDate == today)
            .ThenByDescending(i => i.Priority)
            .ThenBy(i => i.DueDate ?? DateOnly.MaxValue)
            .ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Where an unplanned item goes: asks of me, blocked and due-by-today items today; due this week this week; the rest later.</summary>
    /// <param name="item">The item.</param>
    /// <param name="today">Today in the user's time zone.</param>
    public static MyDayBucket DefaultBucket(MyDayItem item, DateOnly today) =>
        item.Kind is "Review" or "Qa" or "Mention" || item.BlockedReason is not null || item.DueDate <= today ? MyDayBucket.Today
        : item.DueDate <= WeekStart(today).AddDays(6) ? MyDayBucket.ThisWeek
        : MyDayBucket.Later;
}
