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

    /// <summary>First start, first finish and time per status of each ticket.</summary>
    public DbSet<TicketFlow> TicketFlow => Set<TicketFlow>();

    /// <summary>Tickets per status category at the end of each day.</summary>
    public DbSet<FlowDay> FlowDays => Set<FlowDay>();

    /// <summary>Saved dashboard layouts.</summary>
    public DbSet<DashboardLayout> DashboardLayouts => Set<DashboardLayout>();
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
    /// <summary>CSV imports (FR-12.3).</summary>
    public DbSet<ImportJob> Imports => Set<ImportJob>();
    /// <summary>Saved views (FR-5.4).</summary>
    public DbSet<SavedView> SavedViews => Set<SavedView>();
    /// <summary>Labels offered per project.</summary>
    public DbSet<ProjectLabel> Labels => Set<ProjectLabel>();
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
    /// <summary>Connected GitHub App installations (FR-15.1).</summary>
    public DbSet<GitInstallation> GitInstallations => Set<GitInstallation>();
    /// <summary>Repos used by projects.</summary>
    public DbSet<GitRepo> GitRepos => Set<GitRepo>();
    /// <summary>Repo ↔ project.</summary>
    public DbSet<GitRepoLink> GitRepoLinks => Set<GitRepoLink>();
    /// <summary>Per-project automation rules (FR-15.4).</summary>
    public DbSet<GitAutomation> GitAutomations => Set<GitAutomation>();
    /// <summary>Branches.</summary>
    public DbSet<GitBranch> GitBranches => Set<GitBranch>();
    /// <summary>Commits.</summary>
    public DbSet<GitCommit> GitCommits => Set<GitCommit>();
    /// <summary>Pull requests.</summary>
    public DbSet<GitPullRequest> GitPullRequests => Set<GitPullRequest>();
    /// <summary>CI checks per commit.</summary>
    public DbSet<GitCheck> GitChecks => Set<GitCheck>();
    /// <summary>Ticket ↔ branch / PR / commit.</summary>
    public DbSet<GitLink> GitLinks => Set<GitLink>();
    /// <summary>Webhook deliveries (idempotency; platform-wide).</summary>
    public DbSet<GitDelivery> GitDeliveries => Set<GitDelivery>();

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
    /// <param name="count">Reserves this many numbers at once; the last one is returned.</param>
    public async Task<int> NextNumberAsync(Guid projectId, CancellationToken ct, int count = 1)
    {
        const string sql = """
            INSERT INTO tickets.ticket_counters (project_id, org_id, last) VALUES ({0}, {1}, {2})
            ON CONFLICT (project_id) DO UPDATE SET last = ticket_counters.last + {2}
            RETURNING last AS "Value"
            """;
        return (await Database.SqlQueryRaw<int>(sql, projectId, CurrentOrgId, count).ToListAsync(ct)).Single();
    }

    /// <summary>Deletes tickets with everything this module hangs on them (project delete, import undo). Runs at once, not on SaveChanges.</summary>
    /// <param name="ids">Query for the ticket ids.</param>
    /// <param name="ct">Cancels the delete.</param>
    public async Task DeleteTicketsAsync(IQueryable<Guid> ids, CancellationToken ct)
    {
        await Activity.Where(a => ids.Contains(a.TicketId)).ExecuteDeleteAsync(ct);
        await Links.Where(l => ids.Contains(l.TicketId) || ids.Contains(l.OtherTicketId)).ExecuteDeleteAsync(ct);
        await Checklist.Where(c => ids.Contains(c.TicketId)).ExecuteDeleteAsync(ct);
        await Watchers.Where(w => ids.Contains(w.TicketId)).ExecuteDeleteAsync(ct);
        await KeyAliases.Where(a => ids.Contains(a.TicketId)).ExecuteDeleteAsync(ct);
        await MyDayPlans.Where(p => ids.Contains(p.ItemId)).ExecuteDeleteAsync(ct);
        await Reminders.Where(r => ids.Contains(r.TicketId)).ExecuteDeleteAsync(ct);
        await TimeEntries.Where(e => ids.Contains(e.TicketId)).ExecuteDeleteAsync(ct);
        await Timers.Where(x => ids.Contains(x.TicketId)).ExecuteDeleteAsync(ct);
        await GitLinks.Where(l => ids.Contains(l.TicketId)).ExecuteDeleteAsync(ct);
        await TicketFlow.Where(f => ids.Contains(f.TicketId)).ExecuteDeleteAsync(ct);
        await Tickets.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>Maps tickets, per-project number counters and activity.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ticket>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(20000);
            // FR-11: weighted search vector, generated by PostgreSQL so it can never drift from the row.
            e.Property<NpgsqlTypes.NpgsqlTsVector>(global::Tickets.Application.TicketSearch.Column)
                .HasComputedColumnSql("setweight(to_tsvector('english', coalesce(title, '')), 'A') || setweight(to_tsvector('english', coalesce(description, '')), 'B')", stored: true);
            e.HasIndex(global::Tickets.Application.TicketSearch.Column).HasMethod("GIN");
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
            e.HasIndex(x => x.ImportId);
            e.Property(x => x.Fields).HasColumnType("jsonb");
            e.HasIndex(x => x.Fields).HasMethod("gin");
        });
        modelBuilder.Entity<ImportJob>(e =>
        {
            e.ToTable("imports");
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.Mapping).HasColumnType("jsonb");
            e.HasIndex(x => x.ProjectId);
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
        modelBuilder.Entity<TicketFlow>(e =>
        {
            e.ToTable("ticket_flow");
            e.HasKey(x => x.TicketId);
            e.HasIndex(x => new { x.OrgId, x.DoneDay });
            // Written by one SQL statement (FlowRecorder), so EF never tracks a change here.
            e.Property(x => x.StatusHours).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<Dictionary<string, double>>(s, (JsonSerializerOptions?)null) ?? new Dictionary<string, double>());
        });
        modelBuilder.Entity<FlowDay>(e =>
        {
            e.ToTable("flow_days");
            e.HasKey(x => new { x.ProjectId, x.Day });
        });
        modelBuilder.Entity<DashboardLayout>(e =>
        {
            e.ToTable("dashboard_layouts");
            e.HasKey(x => new { x.OrgId, x.UserId, x.Scope });
            e.Property(x => x.Scope).HasMaxLength(20);
            // Replaced whole on every save.
            e.Property(x => x.Widgets).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<List<WidgetPlace>>(s, (JsonSerializerOptions?)null) ?? new List<WidgetPlace>());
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
        modelBuilder.Entity<SavedView>(e =>
        {
            e.ToTable("saved_views");
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Query).HasMaxLength(2000);
            // Defaults in the database too: during a deploy the old app version still inserts rows without these columns.
            e.Property(x => x.AlsoProjectIds).HasDefaultValueSql("'{}'::uuid[]");
            e.Property(x => x.SharedWith).HasDefaultValueSql("'{}'::uuid[]");
            e.HasIndex(x => x.ProjectId);
        });
        modelBuilder.Entity<ProjectLabel>(e =>
        {
            e.ToTable("labels");
            e.HasKey(x => new { x.ProjectId, x.Name });
            e.Property(x => x.Name).HasMaxLength(40);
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
        modelBuilder.Entity<GitInstallation>(e =>
        {
            e.ToTable("git_installations");
            e.HasIndex(x => x.InstallationId).IsUnique(); // one GitHub account → one org
            e.Property(x => x.Provider).HasMaxLength(20);
            e.Property(x => x.Account).HasMaxLength(100);
        });
        modelBuilder.Entity<GitRepo>(e =>
        {
            e.ToTable("git_repos");
            e.HasIndex(x => x.ExternalId).IsUnique();
            e.HasIndex(x => x.InstallationId);
            e.Property(x => x.ExternalId).HasMaxLength(40);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Url).HasMaxLength(300);
        });
        modelBuilder.Entity<GitRepoLink>(e =>
        {
            e.ToTable("git_repo_links");
            e.HasKey(x => new { x.RepoId, x.ProjectId });
            e.HasIndex(x => x.ProjectId);
        });
        modelBuilder.Entity<GitAutomation>(e =>
        {
            e.ToTable("git_automation");
            e.HasKey(x => x.ProjectId);
        });
        modelBuilder.Entity<GitBranch>(e =>
        {
            e.ToTable("git_branches");
            e.HasIndex(x => new { x.RepoId, x.Name }).IsUnique();
            e.Property(x => x.Name).HasMaxLength(250);
        });
        modelBuilder.Entity<GitCommit>(e =>
        {
            e.ToTable("git_commits");
            e.HasIndex(x => new { x.RepoId, x.Sha }).IsUnique();
            e.Property(x => x.Sha).HasMaxLength(64);
            e.Property(x => x.Message).HasMaxLength(300);
            e.Property(x => x.Author).HasMaxLength(100);
            e.Property(x => x.Url).HasMaxLength(300);
        });
        modelBuilder.Entity<GitPullRequest>(e =>
        {
            e.ToTable("git_pull_requests");
            e.HasIndex(x => new { x.RepoId, x.Number }).IsUnique();
            e.HasIndex(x => new { x.RepoId, x.HeadSha });
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.State).HasMaxLength(10);
            e.Property(x => x.Author).HasMaxLength(100);
            e.Property(x => x.Url).HasMaxLength(300);
            e.Property(x => x.HeadRef).HasMaxLength(250);
            e.Property(x => x.HeadSha).HasMaxLength(64);
            e.Property(x => x.Review).HasMaxLength(20);
        });
        modelBuilder.Entity<GitCheck>(e =>
        {
            e.ToTable("git_checks");
            e.HasKey(x => new { x.RepoId, x.Sha, x.Name });
            e.Property(x => x.Sha).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(10);
        });
        modelBuilder.Entity<GitLink>(e =>
        {
            e.ToTable("git_links");
            e.HasKey(x => new { x.TicketId, x.Kind, x.ItemId });
            e.HasIndex(x => x.ItemId);
            e.Property(x => x.Kind).HasMaxLength(10);
        });
        modelBuilder.Entity<GitDelivery>(e =>
        {
            e.ToTable("git_deliveries");
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.Event).HasMaxLength(50);
            e.HasIndex(x => x.ReceivedAt);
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
            e.HasIndex(x => new { x.ActorUserId, x.At });
            // Insert-only, so a plain JSON conversion is enough (no change tracking needed).
            e.Property(x => x.Changes).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<List<FieldChange>>(s, (JsonSerializerOptions?)null) ?? new List<FieldChange>());
            e.HasIndex(x => new { x.TicketId, x.At });
        });
    }
}
