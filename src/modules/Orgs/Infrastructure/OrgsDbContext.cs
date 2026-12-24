using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Orgs.Domain;
using Platform;

namespace Orgs.Infrastructure;

public sealed class OrgsDbContext(DbContextOptions<OrgsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    /// <summary>PostgreSQL schema of this module.</summary>
    public const string SchemaName = "orgs";

    /// <summary>This module's schema.</summary>
    public override string Schema => SchemaName;

    /// <summary>Orgs table.</summary>
    public DbSet<Org> Orgs => Set<Org>();
    /// <summary>Org memberships.</summary>
    public DbSet<OrgMember> Members => Set<OrgMember>();
    /// <summary>Org invites.</summary>
    public DbSet<Invite> Invites => Set<Invite>();
    /// <summary>Teams.</summary>
    public DbSet<Team> Teams => Set<Team>();
    /// <summary>Who is in which team.</summary>
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    /// <summary>Leave.</summary>
    public DbSet<TimeOff> TimeOff => Set<TimeOff>();
    /// <summary>Org logos.</summary>
    public DbSet<OrgLogo> Logos => Set<OrgLogo>();
    /// <summary>The audit log (add only).</summary>
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    /// <summary>Activation events, one per org and name; holds no org id (FR-13.4).</summary>
    public DbSet<ActivationEvent> Activation => Set<ActivationEvent>();

    /// <summary>Maps orgs, members and invites (unique email per org, token hash index).</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Org>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Plan).HasMaxLength(20);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.Theme).HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<OrgTheme>(s, (JsonSerializerOptions?)null));
        });
        modelBuilder.Entity<OrgMember>(e =>
        {
            e.ToTable("members");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(100);
            e.Property(x => x.WeeklyHours).HasPrecision(5, 2);
            e.HasIndex(x => new { x.OrgId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId);
        });
        modelBuilder.Entity<Invite>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.InvitedByName).HasMaxLength(100);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });
        modelBuilder.Entity<Team>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.OrgId);
        });
        modelBuilder.Entity<TeamMember>(e =>
        {
            e.HasIndex(x => new { x.TeamId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId);
        });
        modelBuilder.Entity<TimeOff>(e =>
        {
            e.ToTable("time_off");
            e.Property(x => x.Reason).HasMaxLength(200);
            e.HasIndex(x => new { x.OrgId, x.EndDate });
        });
        modelBuilder.Entity<OrgLogo>(e =>
        {
            e.Property(x => x.ContentType).HasMaxLength(20);
            e.HasIndex(x => x.OrgId).IsUnique();
        });
        modelBuilder.Entity<ActivationEvent>(e =>
        {
            e.ToTable("activation_events");
            e.HasKey(x => new { x.OrgKey, x.Name });
            e.Property(x => x.OrgKey).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(40);
        });
        modelBuilder.Entity<AuditEntry>(e =>
        {
            e.ToTable("audit_entries");
            e.Property(x => x.Action).HasMaxLength(60);
            e.Property(x => x.Target).HasMaxLength(300);
            e.Property(x => x.Detail).HasMaxLength(500);
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.UserAgent).HasMaxLength(300);
            e.HasIndex(x => new { x.OrgId, x.At });
        });
    }
}
