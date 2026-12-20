using Microsoft.EntityFrameworkCore;
using Notifications.Domain;
using Platform;

namespace Notifications.Infrastructure;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    /// <summary>PostgreSQL schema of this module.</summary>
    public const string SchemaName = "notifications";

    /// <summary>Postgres NOTIFY channel: the payload is the user id whose bell changed.</summary>
    public const string Channel = "pm_notifications";

    /// <summary>This module's schema.</summary>
    public override string Schema => SchemaName;

    /// <summary>Notifications table.</summary>
    public DbSet<Notification> Notifications => Set<Notification>();
    /// <summary>Per-user notification settings (FR-10.1).</summary>
    public DbSet<NotificationSettings> Settings => Set<NotificationSettings>();

    /// <summary>Tells every API instance (LISTEN) to ping this user's open tabs over SignalR. Sent on commit.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    public Task PingAsync(Guid userId, CancellationToken ct) =>
        Database.ExecuteSqlAsync($"SELECT pg_notify({Channel}, {userId.ToString()})", ct);

    /// <summary>Maps notifications (one per event per user).</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<NotificationSettings>(e =>
        {
            e.ToTable("settings");
            e.HasKey(x => new { x.OrgId, x.UserId });
            e.Property(x => x.TimeZone).HasMaxLength(64);
        });
        modelBuilder.Entity<Notification>(e =>
        {
            e.Property(x => x.Path).HasMaxLength(200);
            e.HasIndex(x => new { x.UserId, x.TicketId, x.CreatedAt });
            e.HasIndex(x => x.DigestPending).HasFilter("digest_pending");
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.TicketKey).HasMaxLength(30);
            e.Property(x => x.TicketTitle).HasMaxLength(200);
            e.Property(x => x.ActorName).HasMaxLength(100);
            e.Property(x => x.Text).HasMaxLength(300);
            e.HasIndex(x => new { x.SourceId, x.UserId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });
    }
}
