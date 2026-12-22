using Orgs.Application;
using Platform;
using Projects.Domain;

namespace Tickets.Domain;

/// <summary>Capacity maths (FR-6.2). Pure, so it is unit-tested directly.</summary>
public static class Capacity
{
    /// <summary>Focus factor when no single project decides it (the project default).</summary>
    public const decimal DefaultFocus = 0.8m;

    /// <summary>Working days a person has in the period: holidays and full-day leave count 0, half-day leave counts 0.5.</summary>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="workingDays">Working weekdays.</param>
    /// <param name="holidays">Days off for everyone.</param>
    /// <param name="leave">This person's leave.</param>
    public static decimal Days(DateOnly from, DateOnly to, IReadOnlyCollection<DayOfWeek> workingDays, IReadOnlyCollection<DateOnly> holidays, IReadOnlyCollection<Leave> leave) =>
        SprintCalendar.WorkingDates(from, to, workingDays, holidays)
            .Sum(d => leave.Where(l => l.Start <= d && l.End >= d).Select(l => l.HalfDay ? 0.5m : 0m).DefaultIfEmpty(1m).Min());

    /// <summary>Available hours = days × (weekly hours ÷ working days per week) × focus factor.</summary>
    /// <param name="days">From <see cref="Days"/>.</param>
    /// <param name="weeklyHours">The person's weekly capacity.</param>
    /// <param name="daysPerWeek">Working days in a week.</param>
    /// <param name="focus">Focus factor (0 to 1).</param>
    public static decimal Hours(decimal days, decimal weeklyHours, int daysPerWeek, decimal focus) =>
        daysPerWeek == 0 ? 0 : Math.Round(days * weeklyHours / daysPerWeek * focus, 1);

    /// <summary>Planned as a share of available, in percent with one decimal; null when there is work but no time at all.</summary>
    /// <param name="planned">Planned hours.</param>
    /// <param name="available">Available hours.</param>
    public static decimal? Percent(decimal planned, decimal available) =>
        available > 0 ? Math.Round(planned / available * 100, 1) : planned > 0 ? null : 0;
}

/// <summary>How assignee suggestions are scored (config section "Suggestions", FR-6.3).</summary>
public sealed class SuggestionWeights
{
    /// <summary>Weight of free hours (the freest person gets all of it).</summary>
    public double Free { get; set; } = 0.5;
    /// <summary>Weight of a skill that matches a label or a word of the title.</summary>
    public double Skill { get; set; } = 0.3;
    /// <summary>Weight of similar tickets closed lately (5 or more get all of it).</summary>
    public double Similar { get; set; } = 0.2;
    /// <summary>How far back closed tickets count, in days.</summary>
    public int SimilarDays { get; set; } = 90;
    /// <summary>Most suggestions shown.</summary>
    public int Max { get; set; } = 3;
}

/// <summary>One CSV import (FR-12.3): undo works for 24 hours; the newest one's mapping is offered for the next file.</summary>
public sealed class ImportJob : IOrgScoped
{
    /// <summary>How long an import can be undone.</summary>
    public static readonly TimeSpan UndoFor = TimeSpan.FromHours(24);

    /// <summary>Import id; tickets it created carry it.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Who imported.</summary>
    public Guid UserId { get; init; }
    /// <summary>When.</summary>
    public DateTimeOffset At { get; init; }
    /// <summary>File name as uploaded.</summary>
    public required string FileName { get; init; }
    /// <summary>Tickets created.</summary>
    public int Count { get; init; }
    /// <summary>Column header → field, as JSON.</summary>
    public required string Mapping { get; init; }
    /// <summary>When it was undone; null = not undone.</summary>
    public DateTimeOffset? UndoneAt { get; set; }
}

/// <summary>Tickets were deleted (import undo): other modules drop what hangs on them.</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="TicketIds">The tickets.</param>
public sealed record TicketsDeleted(Guid ProjectId, List<Guid> TicketIds);
