using System.Linq.Expressions;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Platform;

/// <summary>
/// Base for every module's DbContext: own schema, own outbox table, global OrgId filter,
/// snake_case names, and a guard that refuses writes outside the current org.
/// </summary>
public abstract class ModuleDbContext(DbContextOptions options, ITenantContext tenant) : DbContext(options), IOutbox
{
    /// <summary>PostgreSQL schema of the module, e.g. "tickets".</summary>
    public abstract string Schema { get; }

    /// <summary>The module's outbox table.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>Queue events that commit with this context's changes.</summary>
    public IOutbox Outbox => this;

    /// <summary>Read by EF on every query (context members are parameterised), so one cached model serves all orgs.</summary>
    public Guid CurrentOrgId => tenant.OrgId;

    /// <summary>Queues an event to commit with this context's changes.</summary>
    /// <param name="message">The event payload.</param>
    void IOutbox.Add<T>(T message) => OutboxMessages.Add(new OutboxMessage
    {
        OrgId = CurrentOrgId == Guid.Empty ? null : CurrentOrgId,
        Type = typeof(T).FullName!,
        Payload = JsonSerializer.Serialize(message),
    });

    /// <summary>The module's own entity mapping.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected abstract void ConfigureModule(ModelBuilder modelBuilder);

    /// <summary>Adds the schema, outbox table, org filter and snake_case names around the module's mapping.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages");
            e.Property(x => x.Type).HasMaxLength(300);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.Property(x => x.LastError).HasMaxLength(2000);
            e.HasIndex(x => x.OccurredAt).HasFilter("processed_at IS NULL");
        });

        ConfigureModule(modelBuilder);

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IOrgScoped).IsAssignableFrom(entity.ClrType))
            {
                var e = Expression.Parameter(entity.ClrType, "e");
                var filter = Expression.Lambda(
                    Expression.Equal(
                        Expression.Property(e, nameof(IOrgScoped.OrgId)),
                        Expression.Property(Expression.Constant(this), nameof(CurrentOrgId))),
                    e);
                modelBuilder.Entity(entity.ClrType).HasQueryFilter(filter);
                modelBuilder.Entity(entity.ClrType).HasIndex(nameof(IOrgScoped.OrgId));
            }

            entity.SetTableName(ToSnake(entity.GetTableName()!));
            foreach (var p in entity.GetProperties())
            {
                p.SetColumnName(ToSnake(p.GetColumnName()));
            }
        }
    }

    /// <summary>Saves after checking every change stays in the current org.</summary>
    /// <param name="acceptAllChangesOnSuccess">EF: reset change tracking after saving.</param>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>Saves after checking every change stays in the current org.</summary>
    /// <param name="acceptAllChangesOnSuccess">EF: reset change tracking after saving.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Stamps new rows with the current org and throws on any write outside it.</summary>
    private void GuardTenant()
    {
        foreach (var entry in ChangeTracker.Entries<IOrgScoped>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (CurrentOrgId == Guid.Empty)
            {
                throw new InvalidOperationException("No tenant: tenant data cannot be written.");
            }

            if (entry.State == EntityState.Added && entry.Entity.OrgId == Guid.Empty)
            {
                entry.Entity.OrgId = CurrentOrgId;
            }

            var original = entry.State == EntityState.Added ? entry.Entity.OrgId : entry.Property(x => x.OrgId).OriginalValue;
            if (entry.Entity.OrgId != CurrentOrgId || original != CurrentOrgId)
            {
                throw new InvalidOperationException("Cross-tenant write blocked.");
            }
        }
    }

    /// <summary>PascalCase to snake_case ("OrgId" → "org_id").</summary>
    /// <param name="name">Table or column name.</param>
    private static string ToSnake(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                sb.Append('_');
            }

            sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString().Replace("__", "_");
    }
}
