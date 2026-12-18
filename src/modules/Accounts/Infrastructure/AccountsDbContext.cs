using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Accounts.Infrastructure;

/// <summary>A person. Not tenant-scoped: one account can belong to several orgs (membership lives in Orgs).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    /// <summary>Name shown in the app.</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>The org they last signed in to or joined; becomes the org claim at sign-in.</summary>
    public Guid? LastOrgId { get; set; }
}

public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>PostgreSQL schema for Identity tables.</summary>
    public const string SchemaName = "accounts";

    /// <summary>Cookie and token signing keys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Identity tables plus the signing-key table, in the "accounts" schema.</summary>
    /// <param name="builder">EF model builder.</param>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(SchemaName);
        builder.Entity<AppUser>().Property(u => u.DisplayName).HasMaxLength(100);
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys");
    }
}
