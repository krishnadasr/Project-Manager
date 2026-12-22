using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Domain;

namespace Projects.Infrastructure;

public sealed class ProjectsDbContext(DbContextOptions<ProjectsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    /// <summary>PostgreSQL schema of this module.</summary>
    public const string SchemaName = "projects";

    /// <summary>This module's schema.</summary>
    public override string Schema => SchemaName;

    /// <summary>Projects table.</summary>
    public DbSet<Project> Projects => Set<Project>();
    /// <summary>Project seats.</summary>
    public DbSet<ProjectMember> Members => Set<ProjectMember>();
    /// <summary>Workflow statuses.</summary>
    public DbSet<WorkflowStatus> Statuses => Set<WorkflowStatus>();
    /// <summary>Current and former project keys.</summary>
    public DbSet<ProjectKey> Keys => Set<ProjectKey>();
    /// <summary>Who starred which project.</summary>
    public DbSet<ProjectStar> Stars => Set<ProjectStar>();
    /// <summary>Custom ticket fields.</summary>
    public DbSet<CustomField> CustomFields => Set<CustomField>();
    /// <summary>The org's own workflow templates.</summary>
    public DbSet<OrgTemplateStatus> TemplateStatuses => Set<OrgTemplateStatus>();

    /// <summary>Maps projects, statuses, members, stars and former keys.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Project>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Template).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Estimates).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Visibility).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.SprintStartDay).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.SprintNamePattern).HasMaxLength(40);
            e.Property(x => x.CarryOver).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PointScale).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.FocusFactor).HasPrecision(3, 2);
            e.Ignore(x => x.SprintLengthDays);
            e.HasIndex(x => new { x.OrgId, x.Key }).IsUnique();
        });
        modelBuilder.Entity<ProjectMember>(e =>
        {
            e.Ignore(x => x.ShownName);
            e.ToTable("members");
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ProjectId, x.Email }).IsUnique();
            e.HasIndex(x => x.UserId);
        });
        modelBuilder.Entity<WorkflowStatus>(e =>
        {
            e.ToTable("statuses");
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ProjectId, x.Position });
        });
        modelBuilder.Entity<ProjectKey>(e =>
        {
            e.ToTable("keys");
            e.Property(x => x.Key).HasMaxLength(10);
            e.HasIndex(x => new { x.OrgId, x.Key }).IsUnique();
        });
        modelBuilder.Entity<CustomField>(e =>
        {
            e.ToTable("custom_fields");
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ProjectId, x.Position });
        });
        modelBuilder.Entity<OrgTemplateStatus>(e =>
        {
            e.ToTable("template_statuses");
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.Template).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.OrgId, x.Template });
        });
        modelBuilder.Entity<ProjectStar>(e =>
        {
            e.ToTable("stars");
            e.HasIndex(x => new { x.UserId, x.ProjectId }).IsUnique();
        });
    }
}
