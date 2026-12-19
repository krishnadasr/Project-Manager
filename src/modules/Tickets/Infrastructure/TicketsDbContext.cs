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
