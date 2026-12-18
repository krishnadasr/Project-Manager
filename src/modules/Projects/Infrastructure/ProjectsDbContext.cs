using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Domain;

namespace Projects.Infrastructure;

public sealed class ProjectsDbContext(DbContextOptions<ProjectsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    public const string SchemaName = "projects";

    public override string Schema => SchemaName;

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> Members => Set<ProjectMember>();
    public DbSet<WorkflowStatus> Statuses => Set<WorkflowStatus>();
    public DbSet<ProjectKey> Keys => Set<ProjectKey>();
    public DbSet<ProjectStar> Stars => Set<ProjectStar>();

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
            e.HasIndex(x => new { x.OrgId, x.Key }).IsUnique();
        });
        modelBuilder.Entity<ProjectMember>(e =>
        {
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
        modelBuilder.Entity<ProjectStar>(e =>
        {
            e.ToTable("stars");
            e.HasIndex(x => new { x.UserId, x.ProjectId }).IsUnique();
        });
    }
}
