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

    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Project>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(120);
            e.HasIndex(x => new { x.OrgId, x.Key }).IsUnique();
        });
    }
}
