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

    /// <summary>Terms of Service version they accepted (Platform.Legal.TermsVersion at the time).</summary>
    public string? TermsVersion { get; set; }

    /// <summary>When they accepted it.</summary>
    public DateTimeOffset? TermsAcceptedAt { get; set; }
}

/// <summary>Beta waitlist sign-up (marketing site). Double opt-in: counts once ConfirmedAt is set.</summary>
public sealed class WaitlistEntry
{
    /// <summary>Entry id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Email, lower-case; unique (a second sign-up changes nothing and sends nothing).</summary>
    public required string Email { get; init; }
    /// <summary>Team size bracket, e.g. "6–10".</summary>
    public required string TeamSize { get; init; }
    /// <summary>Their role.</summary>
    public required string Role { get; init; }
    /// <summary>Plan they asked about ("Notify me"), or empty.</summary>
    public string Plan { get; init; } = "";
    /// <summary>SHA-256 of the confirm token (the token itself is only in the email).</summary>
    public required string ConfirmTokenHash { get; init; }
    /// <summary>When the address was confirmed; null until then.</summary>
    public DateTimeOffset? ConfirmedAt { get; set; }
    /// <summary>When they signed up.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Message from the public contact form.</summary>
public sealed class ContactMessage
{
    /// <summary>Message id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Sender's name.</summary>
    public required string Name { get; init; }
    /// <summary>Sender's email.</summary>
    public required string Email { get; init; }
    /// <summary>The message.</summary>
    public required string Message { get; init; }
    /// <summary>When it was sent.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>PostgreSQL schema for Identity tables.</summary>
    public const string SchemaName = "accounts";

    /// <summary>Cookie and token signing keys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>Beta waitlist (not tenant data: visitors have no org).</summary>
    public DbSet<WaitlistEntry> Waitlist => Set<WaitlistEntry>();

    /// <summary>Contact form messages.</summary>
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    /// <summary>Identity tables plus the signing-key table, in the "accounts" schema.</summary>
    /// <param name="builder">EF model builder.</param>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(SchemaName);
        builder.Entity<AppUser>().Property(u => u.DisplayName).HasMaxLength(100);
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys");
        builder.Entity<AppUser>().Property(u => u.TermsVersion).HasMaxLength(20);
        builder.Entity<WaitlistEntry>(e =>
        {
            e.ToTable("waitlist");
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.ConfirmTokenHash).IsUnique();
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.TeamSize).HasMaxLength(20);
            e.Property(x => x.Role).HasMaxLength(60);
            e.Property(x => x.Plan).HasMaxLength(20);
            e.Property(x => x.ConfirmTokenHash).HasMaxLength(64);
        });
        builder.Entity<ContactMessage>(e =>
        {
            e.ToTable("contact_messages");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.Message).HasMaxLength(4000);
        });
    }
}
