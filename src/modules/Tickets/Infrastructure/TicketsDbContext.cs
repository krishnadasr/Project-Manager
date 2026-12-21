using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Platform;
using Tickets.Domain;

namespace Tickets.Infrastructure;

public sealed class TicketsDbContext(DbContextOptions<TicketsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    /// <summary>PostgreSQL schema of this module.</summary>
    public const string SchemaName = "tickets";

    /// <summary>This module's schema.</summary>
    public override string Schema => SchemaName;

    /// <summary>Tickets table.</summary>
    public DbSet<Ticket> Tickets => Set<Ticket>();
    /// <summary>Last ticket number per project.</summary>
    public DbSet<TicketCounter> Counters => Set<TicketCounter>();
    /// <summary>Ticket history.</summary>
    public DbSet<TicketActivity> Activity => Set<TicketActivity>();
    /// <summary>Sprints.</summary>
    public DbSet<Sprint> Sprints => Set<Sprint>();
    /// <summary>Remaining work per active-sprint day (burndown).</summary>
    public DbSet<SprintDay> SprintDays => Set<SprintDay>();
    /// <summary>Project health score per day (FR-7.4).</summary>
    public DbSet<ProjectHealth> ProjectHealth => Set<ProjectHealth>();
    /// <summary>Logged time.</summary>
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    /// <summary>Running timers (one per user).</summary>
    public DbSet<RunningTimer> Timers => Set<RunningTimer>();
    /// <summary>Ticket links, one row per side.</summary>
    public DbSet<TicketLink> Links => Set<TicketLink>();
    /// <summary>Checklist items.</summary>
    public DbSet<ChecklistItem> Checklist => Set<ChecklistItem>();
    /// <summary>Ticket watchers.</summary>
    public DbSet<TicketWatcher> Watchers => Set<TicketWatcher>();
    /// <summary>Old keys of moved tickets.</summary>
    public DbSet<TicketKeyAlias> KeyAliases => Set<TicketKeyAlias>();
    /// <summary>Milestones and releases.</summary>
    public DbSet<Milestone> Milestones => Set<Milestone>();
    /// <summary>Private to-dos (always filter by user).</summary>
    public DbSet<Todo> Todos => Set<Todo>();
    /// <summary>My Day pins, order and buckets per user.</summary>
    public DbSet<MyDayPlan> MyDayPlans => Set<MyDayPlan>();
    /// <summary>Test case folders (FR-14.1).</summary>
    public DbSet<TestSuite> TestSuites => Set<TestSuite>();
    /// <summary>Test cases (FR-14.1).</summary>
    public DbSet<TestCase> TestCases => Set<TestCase>();
    /// <summary>Test runs (FR-14.2).</summary>
    public DbSet<TestRun> TestRuns => Set<TestRun>();
    /// <summary>Case results inside runs (FR-14.2).</summary>
    public DbSet<TestResult> TestResults => Set<TestResult>();
    /// <summary>Async standup updates (FR-9.4).</summary>
    public DbSet<StandupUpdate> Standups => Set<StandupUpdate>();
    /// <summary>Due reminders already sent (FR-10.2).</summary>
    public DbSet<TicketReminder> Reminders => Set<TicketReminder>();

    /// <summary>Adds the user as a watcher unless they already watch (no-op then). Runs at once, not on SaveChanges.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    public Task WatchAsync(Guid ticketId, Guid userId, CancellationToken ct) =>
        Database.ExecuteSqlRawAsync(
            "INSERT INTO tickets.watchers (ticket_id, user_id, org_id, reviewer) VALUES ({0}, {1}, {2}, false) ON CONFLICT DO NOTHING",
            [ticketId, userId, CurrentOrgId], ct);

    /// <summary>Next number for the project. Row lock on the counter serialises concurrent creates; call inside the create transaction.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<int> NextNumberAsync(Guid projectId, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO tickets.ticket_counters (project_id, org_id, last) VALUES ({0}, {1}, 1)
            ON CONFLICT (project_id) DO UPDATE SET last = ticket_counters.last + 1
            RETURNING last AS "Value"
            """;
        return (await Database.SqlQueryRaw<int>(sql, projectId, CurrentOrgId).ToListAsync(ct)).Single();
    }

    /// <summary>Maps tickets, per-project number counters and activity.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ticket>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(20000);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Steps).HasMaxLength(4000);
            e.Property(x => x.Expected).HasMaxLength(2000);
            e.Property(x => x.Actual).HasMaxLength(2000);
            e.Property(x => x.Environment).HasMaxLength(500);
            e.Property(x => x.Points).HasPrecision(6, 1);
            e.Property(x => x.Hours).HasPrecision(7, 2);
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            e.HasIndex(x => x.ParentId);
            e.HasIndex(x => x.AssigneeUserId);
            e.HasIndex(x => new { x.ProjectId, x.SprintId });
            e.HasIndex(x => x.MilestoneId);
            e.Property(x => x.Fields).HasColumnType("jsonb");
            e.HasIndex(x => x.Fields).HasMethod("gin");
        });
        modelBuilder.Entity<Sprint>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Goal).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CommittedPoints).HasPrecision(9, 1);
            e.Property(x => x.CommittedHours).HasPrecision(10, 2);
            e.Property(x => x.DonePoints).HasPrecision(9, 1);
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            // One active sprint per project (v1), also under concurrent Start clicks.
            e.HasIndex(x => x.ProjectId).IsUnique().HasFilter("status = 'Active'").HasDatabaseName("ix_sprints_one_active");
        });
        modelBuilder.Entity<SprintDay>(e =>
        {
            e.ToTable("sprint_days");
            e.HasKey(x => new { x.SprintId, x.Day });
            e.Property(x => x.RemainingPoints).HasPrecision(9, 1);
            e.Property(x => x.RemainingHours).HasPrecision(10, 2);
            e.Property(x => x.TotalPoints).HasPrecision(9, 1);
            e.Property(x => x.TotalHours).HasPrecision(10, 2);
        });
        modelBuilder.Entity<TimeEntry>(e =>
        {
            e.ToTable("time_entries");
            e.Property(x => x.UserName).HasMaxLength(100);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.Day });
            e.HasIndex(x => x.TicketId);
        });
        modelBuilder.Entity<RunningTimer>(e =>
        {
            e.ToTable("timers");
            // One running timer per user per org.
            e.HasKey(x => new { x.OrgId, x.UserId });
        });
        modelBuilder.Entity<ProjectHealth>(e =>
        {
            e.ToTable("project_health");
            e.HasKey(x => new { x.ProjectId, x.Day });
            e.Property(x => x.Band).HasMaxLength(20);
            // Replaced whole on every recompute, so a plain JSON conversion is enough.
            e.Property(x => x.Lines).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<List<Application.HealthLine>>(s, (JsonSerializerOptions?)null) ?? new List<Application.HealthLine>());
        });
        modelBuilder.Entity<TicketLink>(e =>
        {
            e.ToTable("links");
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.TicketId, x.OtherTicketId, x.Type }).IsUnique();
        });
        modelBuilder.Entity<ChecklistItem>(e =>
        {
            e.ToTable("checklist_items");
            e.Property(x => x.Text).HasMaxLength(300);
            e.HasIndex(x => x.TicketId);
        });
        modelBuilder.Entity<TicketWatcher>(e =>
        {
            e.ToTable("watchers");
            e.HasKey(x => new { x.TicketId, x.UserId });
            e.HasIndex(x => x.UserId);
        });
        modelBuilder.Entity<TicketKeyAlias>(e =>
        {
            e.ToTable("key_aliases");
            e.HasKey(x => new { x.ProjectId, x.Number });
        });
        modelBuilder.Entity<Milestone>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.VersionTag).HasMaxLength(40);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.ProjectId);
        });
        modelBuilder.Entity<Todo>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(300);
            e.HasIndex(x => x.UserId);
        });
        modelBuilder.Entity<MyDayPlan>(e =>
        {
            e.ToTable("my_day_plans");
            e.HasKey(x => new { x.UserId, x.ItemId });
            e.Property(x => x.Bucket).HasConversion<string>().HasMaxLength(20);
        });
        modelBuilder.Entity<TestSuite>(e =>
        {
            e.ToTable("test_suites");
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.ProjectId);
        });
        modelBuilder.Entity<TestCase>(e =>
        {
            e.ToTable("test_cases");
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Preconditions).HasMaxLength(2000);
            e.Property(x => x.Expected).HasMaxLength(2000);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
        });
        modelBuilder.Entity<TestRun>(e =>
        {
            e.ToTable("test_runs");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Environment).HasMaxLength(500);
            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => x.MilestoneId);
        });
        modelBuilder.Entity<TestResult>(e =>
        {
            e.ToTable("test_results");
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Preconditions).HasMaxLength(2000);
            e.Property(x => x.Expected).HasMaxLength(2000);
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Property(x => x.ByName).HasMaxLength(100);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.RunId);
        });
        modelBuilder.Entity<StandupUpdate>(e =>
        {
            e.ToTable("standups");
            e.Property(x => x.UserName).HasMaxLength(100);
            e.Property(x => x.Done).HasMaxLength(4000);
            e.Property(x => x.Next).HasMaxLength(4000);
            e.Property(x => x.Blockers).HasMaxLength(2000);
            e.HasIndex(x => new { x.UserId, x.Day }).IsUnique();
            e.HasIndex(x => x.Day);
        });
        modelBuilder.Entity<TicketReminder>(e =>
        {
            e.ToTable("reminders");
            e.HasKey(x => new { x.TicketId, x.Kind, x.DueDate });
            e.Property(x => x.Kind).HasMaxLength(20);
        });
        modelBuilder.Entity<TicketCounter>(e =>
        {
            e.ToTable("ticket_counters");
            e.HasKey(x => x.ProjectId);
        });
        modelBuilder.Entity<TicketActivity>(e =>
        {
            e.ToTable("activity");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.ActorName).HasMaxLength(100);
            // Insert-only, so a plain JSON conversion is enough (no change tracking needed).
            e.Property(x => x.Changes).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<List<FieldChange>>(s, (JsonSerializerOptions?)null) ?? new List<FieldChange>());
            e.HasIndex(x => new { x.TicketId, x.At });
        });
    }
}
