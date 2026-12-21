using Platform;

namespace Tickets.Domain;

/// <summary>Result of one case in a run (FR-14.2).</summary>
public enum TestResultStatus
{
    /// <summary>Not run yet.</summary>
    NotRun,
    /// <summary>Passed.</summary>
    Passed,
    /// <summary>Failed.</summary>
    Failed,
    /// <summary>Could not be run (something else is broken).</summary>
    Blocked,
    /// <summary>Left out of this run on purpose.</summary>
    Skipped,
}

/// <summary>Release readiness verdict (FR-14.5).</summary>
public enum ReadinessVerdict
{
    /// <summary>Good to ship.</summary>
    Ready,
    /// <summary>Shippable with care.</summary>
    AtRisk,
    /// <summary>Don't ship.</summary>
    NotReady,
}

/// <summary>A folder of test cases in a project.</summary>
public sealed class TestSuite : IOrgScoped
{
    /// <summary>Suite id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Folder name.</summary>
    public required string Name { get; set; }
}

/// <summary>A reusable test case (FR-14.1). Editing bumps <see cref="Version"/>; runs keep a copy of the version they used.</summary>
public sealed class TestCase : IOrgScoped
{
    /// <summary>Case id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Its suite (folder); null = no folder.</summary>
    public Guid? SuiteId { get; set; }
    /// <summary>Per-project number, shown as TC-n.</summary>
    public int Number { get; set; }
    /// <summary>Starts at 1; +1 on every content edit.</summary>
    public int Version { get; set; } = 1;
    /// <summary>What it checks.</summary>
    public required string Title { get; set; }
    /// <summary>What must be true before starting.</summary>
    public string? Preconditions { get; set; }
    /// <summary>Ordered steps.</summary>
    public List<string> Steps { get; set; } = [];
    /// <summary>Expected result.</summary>
    public string? Expected { get; set; }
    /// <summary>How important it is (becomes the bug severity on failure).</summary>
    public Priority Priority { get; set; } = Priority.Medium;
    /// <summary>Tags (lower case).</summary>
    public List<string> Tags { get; set; } = [];
    /// <summary>Stories it covers.</summary>
    public List<Guid> StoryIds { get; set; } = [];
    /// <summary>Last edit.</summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Removed from the library; old runs still show their copy.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}

/// <summary>A test run for a sprint or a release (FR-14.2).</summary>
public sealed class TestRun : IOrgScoped
{
    /// <summary>Run id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Run name.</summary>
    public required string Name { get; set; }
    /// <summary>The sprint it tests.</summary>
    public Guid? SprintId { get; set; }
    /// <summary>The release (milestone) it tests.</summary>
    public Guid? MilestoneId { get; set; }
    /// <summary>Where it runs (browser, device, build); copied into bugs.</summary>
    public string? Environment { get; set; }
    /// <summary>Who runs it.</summary>
    public Guid? AssigneeUserId { get; set; }
    /// <summary>Who created it.</summary>
    public Guid CreatedBy { get; init; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>Set by "Finish run": results are locked; Not run stays Not run.</summary>
    public DateTimeOffset? FinishedAt { get; set; }
}

/// <summary>One case in a run, with a copy of the case as it was when the run was made.</summary>
public sealed class TestResult : IOrgScoped
{
    /// <summary>Result id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The run.</summary>
    public Guid RunId { get; init; }
    /// <summary>The case.</summary>
    public Guid CaseId { get; init; }
    /// <summary>Case version used.</summary>
    public int CaseVersion { get; init; }
    /// <summary>Order in the run.</summary>
    public int Position { get; init; }
    /// <summary>Case title (copy).</summary>
    public required string Title { get; init; }
    /// <summary>Preconditions (copy).</summary>
    public string? Preconditions { get; init; }
    /// <summary>Steps (copy).</summary>
    public List<string> Steps { get; init; } = [];
    /// <summary>Expected result (copy).</summary>
    public string? Expected { get; init; }
    /// <summary>Case priority (copy).</summary>
    public Priority Priority { get; init; }
    /// <summary>Linked stories (copy).</summary>
    public List<Guid> StoryIds { get; init; } = [];
    /// <summary>Outcome.</summary>
    public TestResultStatus Status { get; set; }
    /// <summary>Tester's note (the actual result on failure).</summary>
    public string? Comment { get; set; }
    /// <summary>Who set the outcome.</summary>
    public Guid? ByUserId { get; set; }
    /// <summary>Their name.</summary>
    public string? ByName { get; set; }
    /// <summary>When.</summary>
    public DateTimeOffset? At { get; set; }
    /// <summary>Drive files (screenshots, logs) attached to the result.</summary>
    public List<Guid> FileIds { get; set; } = [];
    /// <summary>The bug filed from this failure.</summary>
    public Guid? BugTicketId { get; set; }
}

/// <summary>Readiness limits, from configuration section <c>Qa:Readiness</c> (FR-14.5).</summary>
public sealed class ReadinessThresholds
{
    /// <summary>Not ready below this pass rate (%).</summary>
    public decimal NotReadyBelow { get; set; } = 80;
    /// <summary>At risk below this pass rate (%).</summary>
    public decimal AtRiskBelow { get; set; } = 95;
}

/// <summary>Run progress counts.</summary>
/// <param name="Total">Cases in the run.</param>
/// <param name="NotRun">Not run yet.</param>
/// <param name="Passed">Passed.</param>
/// <param name="Failed">Failed.</param>
/// <param name="Blocked">Blocked.</param>
/// <param name="Skipped">Skipped.</param>
/// <param name="PassRate">Passed ÷ (total − skipped) in %, one decimal; null when nothing counts.</param>
public sealed record RunProgress(int Total, int NotRun, int Passed, int Failed, int Blocked, int Skipped, decimal? PassRate);

/// <summary>QA numbers (core logic, unit-tested).</summary>
public static class QaMath
{
    /// <summary>Counts a run's results. Pass rate = passed ÷ (total − skipped); "not run" stays in the denominator.</summary>
    /// <param name="statuses">Each result's status.</param>
    public static RunProgress Progress(IReadOnlyCollection<TestResultStatus> statuses)
    {
        int Count(TestResultStatus s) => statuses.Count(x => x == s);
        var (passed, skipped) = (Count(TestResultStatus.Passed), Count(TestResultStatus.Skipped));
        var counted = statuses.Count - skipped;
        return new RunProgress(statuses.Count, Count(TestResultStatus.NotRun), passed, Count(TestResultStatus.Failed), Count(TestResultStatus.Blocked), skipped,
            counted == 0 ? null : Math.Round(passed * 100m / counted, 1, MidpointRounding.AwayFromZero));
    }

    /// <summary>Not ready: any open Critical bug, no run, or pass rate below the first limit. At risk: below the second limit or any open High bug.</summary>
    /// <param name="openCritical">Open bugs of Critical or Blocker severity.</param>
    /// <param name="openHigh">Open bugs of Major severity.</param>
    /// <param name="passRate">Latest run's pass rate; null when there is no run.</param>
    /// <param name="limits">Thresholds from config.</param>
    public static ReadinessVerdict Verdict(int openCritical, int openHigh, decimal? passRate, ReadinessThresholds limits) =>
        openCritical > 0 || passRate is null || passRate < limits.NotReadyBelow ? ReadinessVerdict.NotReady
        : passRate < limits.AtRiskBelow || openHigh > 0 ? ReadinessVerdict.AtRisk
        : ReadinessVerdict.Ready;

    /// <summary>Bug severity for a failed case of this priority.</summary>
    /// <param name="priority">Case priority.</param>
    public static Severity SeverityFor(Priority priority) => priority switch
    {
        Priority.Urgent => Severity.Critical,
        Priority.High => Severity.Major,
        _ => Severity.Minor,
    };
}

/// <summary>FR-7.2 escalation clock (core logic, unit-tested).</summary>
public static class Escalation
{
    /// <summary>
    /// The instant a ticket blocked at <paramref name="blockedAt"/> reaches <paramref name="workingDays"/> working days blocked:
    /// the same local time of day, that many working days (weekdays in <paramref name="week"/>, not holidays) later, in the project's time zone.
    /// </summary>
    /// <param name="blockedAt">When it was blocked.</param>
    /// <param name="workingDays">Working days to add.</param>
    /// <param name="week">The project's working weekdays.</param>
    /// <param name="holidays">The project's holidays.</param>
    /// <param name="timeZone">The project's IANA time zone.</param>
    public static DateTimeOffset At(DateTimeOffset blockedAt, int workingDays, IReadOnlyCollection<DayOfWeek> week, IReadOnlyCollection<DateOnly> holidays, string timeZone)
    {
        var tz = TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var z) ? z : TimeZoneInfo.Utc;
        var local = TimeZoneInfo.ConvertTime(blockedAt, tz).DateTime;
        var day = DateOnly.FromDateTime(local);
        // shortcut: a project with no working days would never escalate; count every day then.
        for (var counted = 0; counted < workingDays;)
        {
            day = day.AddDays(1);
            if ((week.Count == 0 || week.Contains(day.DayOfWeek)) && !holidays.Contains(day))
            {
                counted++;
            }
        }

        var target = day.ToDateTime(TimeOnly.FromDateTime(local), DateTimeKind.Unspecified);
        // A local time skipped by a DST jump moves forward an hour.
        if (tz.IsInvalidTime(target))
        {
            target = target.AddHours(1);
        }

        return new DateTimeOffset(target, tz.GetUtcOffset(target));
    }

    /// <summary>The level a ticket should be at now: 0, 1 (N working days) or 2 (2N).</summary>
    /// <param name="blockedAt">When it was blocked.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="n">Working days for level 1.</param>
    /// <param name="week">Working weekdays.</param>
    /// <param name="holidays">Holidays.</param>
    /// <param name="timeZone">Project time zone.</param>
    public static int LevelAt(DateTimeOffset blockedAt, DateTimeOffset now, int n, IReadOnlyCollection<DayOfWeek> week, IReadOnlyCollection<DateOnly> holidays, string timeZone) =>
        now >= At(blockedAt, 2 * n, week, holidays, timeZone) ? 2
        : now >= At(blockedAt, n, week, holidays, timeZone) ? 1
        : 0;
}

/// <summary>An async standup update (FR-9.4): one per user per day, visible to the user's project teams.</summary>
public sealed class StandupUpdate : IOrgScoped
{
    /// <summary>Update id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Who wrote it.</summary>
    public Guid UserId { get; init; }
    /// <summary>Their name.</summary>
    public required string UserName { get; set; }
    /// <summary>The day it covers (the writer's local date).</summary>
    public DateOnly Day { get; init; }
    /// <summary>Done today.</summary>
    public string? Done { get; set; }
    /// <summary>Next.</summary>
    public string? Next { get; set; }
    /// <summary>Blockers.</summary>
    public string? Blockers { get; set; }
    /// <summary>When it was posted (last edit).</summary>
    public DateTimeOffset PostedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>A due-date reminder that was sent; the key makes each one fire once per due date.</summary>
public sealed class TicketReminder : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>"DueSoon" or "Overdue".</summary>
    public required string Kind { get; init; }
    /// <summary>The due date it was for (a new date reminds again).</summary>
    public DateOnly DueDate { get; init; }
}

/// <summary>A blocked ticket reached an escalation level (FR-7.2). Recipients are worked out by Tickets.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="Level">1 or 2.</param>
/// <param name="Recipients">Team Leads (level 1, or PMs if none) or PMs (level 2).</param>
/// <param name="Reason">Blocked reason.</param>
/// <param name="At">When it happened.</param>
public sealed record TicketEscalated(Guid TicketId, string Key, string Title, int Level, List<Guid> Recipients, string Reason, DateTimeOffset At);

/// <summary>A due-date reminder for the assignee.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="AssigneeUserId">Who gets it.</param>
/// <param name="Overdue">True = overdue, false = due soon.</param>
/// <param name="DueDate">The due date.</param>
/// <param name="At">When it happened.</param>
public sealed record TicketDueReminder(Guid TicketId, string Key, string Title, Guid AssigneeUserId, bool Overdue, DateOnly DueDate, DateTimeOffset At);

/// <summary>A ticket's status changed: watchers and the assignee hear about it (one notification each).</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="From">Old status.</param>
/// <param name="To">New status.</param>
/// <param name="Recipients">Watchers and assignee, without the actor.</param>
/// <param name="ActorName">Who did it.</param>
/// <param name="At">When it happened.</param>
public sealed record TicketStatusChanged(Guid TicketId, string Key, string Title, string From, string To, List<Guid> Recipients, string ActorName, DateTimeOffset At);

/// <summary>QA failed a ticket: its assignee hears about it.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="AssigneeUserId">Assignee.</param>
/// <param name="Note">What failed.</param>
/// <param name="ActorName">Who failed it.</param>
/// <param name="At">When it happened.</param>
public sealed record QaFailed(Guid TicketId, string Key, string Title, Guid AssigneeUserId, string Note, string ActorName, DateTimeOffset At);

/// <summary>A test run was assigned to someone.</summary>
/// <param name="RunId">The run.</param>
/// <param name="ProjectId">The project.</param>
/// <param name="ProjectKey">Project key.</param>
/// <param name="Name">Run name.</param>
/// <param name="AssigneeUserId">Who runs it.</param>
/// <param name="ActorName">Who assigned it.</param>
/// <param name="At">When it happened.</param>
public sealed record TestRunAssigned(Guid RunId, Guid ProjectId, string ProjectKey, string Name, Guid AssigneeUserId, string ActorName, DateTimeOffset At);

/// <summary>Someone posted their standup; their Team Leads and PMs may get it in the next digest.</summary>
/// <param name="UpdateId">The update.</param>
/// <param name="UserName">Who posted.</param>
/// <param name="Day">The day it covers.</param>
/// <param name="Summary">Short text for the digest.</param>
/// <param name="Leads">Team Leads and PMs of the poster's projects.</param>
/// <param name="At">When it happened.</param>
public sealed record StandupPosted(Guid UpdateId, string UserName, DateOnly Day, string Summary, List<Guid> Leads, DateTimeOffset At);
