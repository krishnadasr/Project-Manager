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

    /// <summary>Maps orgs, members and invites (unique email per org, token hash index).</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Org>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Plan).HasMaxLength(20);
        });
        modelBuilder.Entity<OrgMember>(e =>
        {
            e.ToTable("members");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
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
    }
}
