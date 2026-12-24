using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>
/// Fills the sample project (FR-13.3): one running sprint, 30 tickets with their history, blockers, reopened work, test runs and time entries,
/// so the dashboard, the health score and the charts work on day one. Nothing goes through the outbox: demo data notifies nobody.
/// </summary>
/// <param name="db">The module database.</param>
/// <param name="projects">Projects module API.</param>
/// <param name="orgs">Orgs module API (the creator's name).</param>
/// <param name="me">Who asked for the sample; gets a few of its tickets.</param>
/// <param name="flow">Fills the insights tables.</param>
/// <param name="health">Computes the first score.</param>
/// <param name="time">The clock.</param>
internal sealed class SampleSeeder(TicketsDbContext db, IProjectsApi projects, IOrgsApi orgs, ICurrentUser me, FlowRecorder flow, HealthCalculator health, TimeProvider time)
{
    // Demo teammates: only names in the demo history, never accounts, so they take no seat.
    private static readonly string[] Cast = ["Maya (sample)", "Leo (sample)", "Ira (sample)"];

    /// <summary>Where a demo ticket is: how many days ago it was created, started and done (null = not yet), and where it stands.</summary>
    private sealed record Demo(TicketType Type, string Title, decimal? Points, double Created, double? Started = null, double? Done = null, string Status = "Done",
        bool Sprint = false, bool Mine = false, string? Blocked = null, double BlockedAgo = 0, bool Reopened = false, int? DueIn = null, Priority Priority = Priority.Medium, string? Label = null);

    /// <summary>Creates the sample project, or returns the one that is there.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Guid> CreateAsync(CancellationToken ct)
    {
        var projectId = await projects.GetOrCreateSampleAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"seed:" + projectId}, 0))", ct);
        // Also true for a sample whose filling failed half way: the transaction left nothing behind, so it is filled now.
        if (await db.Counters.AnyAsync(c => c.ProjectId == projectId, ct))
        {
            return projectId;
        }

        await FillAsync(projectId, ct);
        await db.SaveChangesAsync(ct);
        await flow.CatchUpAsync(projectId, ct);
        await health.RecomputeAsync(projectId, ct);
        await tx.CommitAsync(ct);
        return projectId;
    }

    private async Task FillAsync(Guid projectId, CancellationToken ct)
    {
        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var statuses = (await projects.GetStatusesAsync(projectId, ct)).ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        var (now, today) = (time.GetUtcNow(), rules.Today);
        // The sprint started on the Monday of last week, so there is always a past and a future to see.
        var start = today.AddDays(-7 - (((int)today.DayOfWeek + 6) % 7));
        var startAgo = (double)(today.DayNumber - start.DayNumber);
        var sprint = new Sprint { ProjectId = projectId, Number = 1, Name = "Sprint 1", Goal = "Checkout works end to end", StartDate = start, EndDate = start.AddDays(13), Status = SprintStatus.Active, StartedAt = now.AddDays(-startAgo), CreatedAt = now.AddDays(-startAgo - 2) };
        var beta = new Milestone { ProjectId = projectId, Name = "Beta launch", Description = "Sample milestone", TargetDate = today.AddDays(24), Type = MilestoneType.Milestone, CreatedAt = now.AddDays(-60) };
        db.AddRange(sprint, beta);

        var tickets = new List<(Demo Demo, Ticket Ticket)>();
        var myName = (await orgs.GetMemberAsync(me.UserId, ct))?.Name ?? Cast[0];
        foreach (var d in Tickets(startAgo))
        {
            var n = tickets.Count + 1;
            var t = new Ticket
            {
                ProjectId = projectId, Number = n, Type = d.Type, Title = d.Title, Description = "Sample ticket. Change it, move it, or delete the whole sample project.", Points = d.Points, Hours = d.Points * 3,
                StatusId = statuses[d.Status].Id, SprintId = d.Sprint ? sprint.Id : null, MilestoneId = d.Type != TicketType.Epic && n % 2 == 0 ? beta.Id : null, Rank = n * 1024, Priority = d.Priority,
                AssigneeUserId = d.Mine ? me.UserId : null, ReporterUserId = me.UserId, Labels = d.Label is null ? [] : [d.Label], DueDate = d.DueIn is { } due ? today.AddDays(due) : null,
                Severity = d.Type == TicketType.Bug ? Severity.Major : null, BlockedReason = d.Blocked, BlockedAt = d.Blocked is null ? null : now.AddDays(-d.BlockedAgo),
                CreatedAt = now.AddDays(-d.Created), UpdatedAt = now.AddDays(-(d.Done ?? d.Started ?? d.Created)),
            };
            tickets.Add((d, t));
            History(d, t, n, d.Mine ? myName : Cast[n % Cast.Length], now);
        }

        db.Tickets.AddRange(tickets.Select(x => x.Ticket));
        db.Counters.Add(new TicketCounter { ProjectId = projectId, Last = tickets.Count });

        var inSprint = tickets.Where(x => x.Demo.Sprint).ToList();
        sprint.CommittedPoints = inSprint.Where(x => x.Demo.Created > startAgo).Sum(x => x.Ticket.Points);
        sprint.CommittedHours = inSprint.Where(x => x.Demo.Created > startAgo).Sum(x => x.Ticket.Hours);
        for (var day = start; day <= today; day = day.AddDays(1))
        {
            var ago = today.DayNumber - day.DayNumber;
            var there = inSprint.Where(x => x.Demo.Created >= ago).ToList();
            var open = there.Where(x => x.Demo.Done is not { } done || done < ago).ToList();
            db.SprintDays.Add(new SprintDay
            {
                SprintId = sprint.Id, Day = day, TotalPoints = there.Sum(x => x.Ticket.Points ?? 0), TotalHours = there.Sum(x => x.Ticket.Hours ?? 0),
                RemainingPoints = open.Sum(x => x.Ticket.Points ?? 0), RemainingHours = open.Sum(x => x.Ticket.Hours ?? 0),
            });
        }

        // Time of the demo teammates only: the reader's own timesheet stays empty.
        var ids = Cast.Select(_ => Guid.CreateVersion7()).ToArray();
        db.TimeEntries.AddRange(inSprint.Where(x => x.Demo.Started is not null).SelectMany((x, i) => new[] { 0, 1 }.Select(k => new TimeEntry
        {
            ProjectId = projectId, TicketId = x.Ticket.Id, UserId = ids[i % 3], UserName = Cast[i % 3], Day = today.AddDays(-Math.Max(0, (int)x.Demo.Started! - k)), Minutes = 60 + (i * 25 % 120), Note = k == 0 ? "First pass" : "Follow-up",
        })));
        Qa(projectId, sprint.Id, tickets.First(x => x.Demo.Type == TicketType.Bug).Ticket.Id, now);
    }

    private void History(Demo d, Ticket t, int n, string who, DateTimeOffset now)
    {
        void Log(double ago, string kind, string by, params FieldChange[] changes) =>
            db.Activity.Add(new TicketActivity { Id = Guid.CreateVersion7(now.AddDays(-ago)), TicketId = t.Id, ActorName = by, Kind = kind, Changes = [.. changes], At = now.AddDays(-ago) });
        var status = "To do";
        void Move(double ago, string to, string? by = null)
        {
            Log(ago, "Changed", by ?? who, new FieldChange("Status", status, to));
            status = to;
        }

        Log(d.Created, "Created", Cast[(n + 1) % Cast.Length]);
        if (d.Started is not { } started)
        {
            return;
        }

        Move(started, "In progress");
        var end = d.Done ?? 0.1;
        // Share of the way from start to end at which each step was reached.
        foreach (var (step, share) in new[] { ("In review", 0.45), ("Ready for QA", 0.65), ("In QA", 0.8) })
        {
            if (d.Done is null && !d.Reopened && status.Equals(d.Status, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Move(started - ((started - end) * share), step, step == "In QA" ? Cast[2] : null);
        }

        if (d.Reopened)
        {
            // Done once, then found broken: back to work, and done again when it is a finished one.
            Move(started - ((started - end) * 0.85), "Done", Cast[2]);
            Move(started - ((started - end) * 0.92), "Reopened", Cast[2]);
            if (d.Status != "Reopened")
            {
                Move(started - ((started - end) * 0.95), "In progress");
            }
        }

        if (!status.Equals(d.Status, StringComparison.OrdinalIgnoreCase))
        {
            Move(end, d.Status, Cast[2]);
        }
    }

    private void Qa(Guid projectId, Guid sprintId, Guid bugId, DateTimeOffset now)
    {
        var suite = new TestSuite { ProjectId = projectId, Name = "Checkout" };
        string[] titles = ["Pay with a saved card", "Pay with a new card", "Apply a discount code", "Cancel before paying", "Receipt arrives by email"];
        var cases = titles.Select((title, i) => new TestCase
        {
            ProjectId = projectId, SuiteId = suite.Id, Number = i + 1, Title = title, Steps = ["Open the cart", "Go to checkout", title], Expected = "The order page shows the right total",
        }).ToList();
        var first = new TestRun { ProjectId = projectId, Name = "Smoke test, build 41", SprintId = sprintId, Environment = "Staging", CreatedBy = me.UserId, CreatedAt = now.AddDays(-5), FinishedAt = now.AddDays(-4) };
        var second = new TestRun { ProjectId = projectId, Name = "Smoke test, build 42", SprintId = sprintId, Environment = "Staging", CreatedBy = me.UserId, CreatedAt = now.AddDays(-1) };
        db.Add(suite);
        db.AddRange(cases);
        db.AddRange(first, second);
        TestResultStatus[][] results =
        [
            [TestResultStatus.Passed, TestResultStatus.Passed, TestResultStatus.Failed, TestResultStatus.Passed, TestResultStatus.Passed],
            [TestResultStatus.Passed, TestResultStatus.Passed, TestResultStatus.NotRun, TestResultStatus.NotRun, TestResultStatus.NotRun],
        ];
        foreach (var (run, r) in new[] { (first, 0), (second, 1) })
        {
            db.TestResults.AddRange(cases.Select((c, i) => new TestResult
            {
                RunId = run.Id, CaseId = c.Id, CaseVersion = c.Version, Position = i, Title = c.Title, Steps = c.Steps, Expected = c.Expected, Priority = c.Priority, Status = results[r][i],
                Comment = results[r][i] == TestResultStatus.Failed ? "The discount is taken off twice." : null, BugTicketId = results[r][i] == TestResultStatus.Failed ? bugId : null,
                ByName = results[r][i] == TestResultStatus.NotRun ? null : Cast[2], At = results[r][i] == TestResultStatus.NotRun ? null : run.CreatedAt.AddHours(3),
            }));
        }
    }

    /// <summary>The 30 demo tickets. <paramref name="s"/> = days since the sprint started (7 to 13), so finished work falls inside it.</summary>
    private static Demo[] Tickets(double s) =>
    [
        new(TicketType.Epic, "Mobile checkout", null, 62, 55, Status: "In progress"),
        // Finished before the sprint: the history behind the cycle-time trend.
        new(TicketType.Story, "Sign in with email", 5, 60, 54, 49.5, Label: "frontend"),
        new(TicketType.Task, "Set up the build", 2, 60, 52, 50.8, Label: "backend"),
        new(TicketType.Story, "Product list", 5, 58, 47, 42, Label: "frontend"),
        new(TicketType.Bug, "Images load twice", 2, 46, 44, 42.5, Label: "frontend"),
        new(TicketType.Story, "Product page", 3, 56, 41, 38, Label: "frontend"),
        new(TicketType.Task, "Search index", 3, 50, 38, 35.8, Label: "backend"),
        new(TicketType.Story, "Cart", 8, 52, 36, 27.5, Label: "backend"),
        new(TicketType.Bug, "Cart loses items after sign-in", 3, 33, 31, 28.2, Label: "backend", Reopened: true),
        new(TicketType.Task, "Error pages", 1, 34, 27, 26.2, Label: "frontend"),
        new(TicketType.Story, "Address book", 5, 40, 26, 20.5, Label: "backend"),
        new(TicketType.Task, "Order emails", 2, 32, 21, 19.4, Label: "backend"),
        new(TicketType.Story, "Order history", 3, 30, 20, 16.7, Label: "frontend"),
        // The running sprint.
        new(TicketType.Story, "Pay with a saved card", 5, s + 9, s - 0.5, s - 4.2, Sprint: true, Label: "backend"),
        new(TicketType.Task, "Payment provider test account", 1, s + 8, s - 0.6, s - 1.5, Sprint: true, Label: "backend"),
        new(TicketType.Bug, "Discount is taken off twice", 3, s + 1, s - 2, s - 5.4, Sprint: true, Priority: Priority.High, Label: "backend"),
        new(TicketType.Story, "Order summary", 3, s + 7, s - 1, s - 3.1, Sprint: true, Label: "frontend"),
        new(TicketType.Story, "Pay with a new card", 5, s + 9, s - 3, Status: "In review", Sprint: true, Mine: true, DueIn: 1, Priority: Priority.High, Label: "backend"),
        new(TicketType.Story, "Receipt by email", 3, s + 6, s - 3.5, Status: "Ready for QA", Sprint: true, Label: "backend"),
        new(TicketType.Task, "Track the checkout steps", 2, s + 5, s - 4, Status: "In QA", Sprint: true, Label: "frontend"),
        new(TicketType.Story, "Refunds", 5, s + 6, s - 4.5, Status: "In progress", Sprint: true, Blocked: "Waiting for the payment provider to switch refunds on", BlockedAgo: 4.2, DueIn: -1, Label: "backend"),
        new(TicketType.Bug, "Total is wrong for two currencies", 3, s + 3, s - 2.5, Status: "Reopened", Sprint: true, Mine: true, Reopened: true, Priority: Priority.High, DueIn: 2, Label: "backend"),
        new(TicketType.Task, "Loading states", 2, s + 4, Status: "To do", Sprint: true, Mine: true, DueIn: 4, Label: "frontend"),
        // Added after the sprint started, so scope change shows in the health score.
        new(TicketType.Bug, "Checkout button hidden on small phones", 2, s - 5, Status: "To do", Sprint: true, Blocked: "Needs the new button design", BlockedAgo: 1.3, Priority: Priority.Urgent, DueIn: 0, Label: "frontend"),
        // Backlog.
        new(TicketType.Story, "Gift cards", 8, 25, Status: "To do", Label: "backend"),
        new(TicketType.Story, "Guest checkout", 5, 24, Status: "To do", Blocked: "Legal review of the terms", BlockedAgo: 7.4, Label: "frontend"),
        new(TicketType.Task, "Speed up the cart page", 3, 18, Status: "To do", Label: "frontend"),
        new(TicketType.Story, "Save cart for later", 3, 15, Status: "To do", Label: "backend"),
        new(TicketType.Bug, "Typo on the order page", 1, 6, Status: "To do", Priority: Priority.Low, Label: "frontend"),
        new(TicketType.Task, "Accessibility check of checkout", 2, 4, Status: "To do", Mine: true, Label: "frontend"),
    ];
}
