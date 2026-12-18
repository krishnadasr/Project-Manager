using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Infrastructure;

namespace TestSupport;

/// <summary>Settable tenant for tests.</summary>
public sealed class TestTenant : ITenantContext
{
    public Guid OrgId { get; set; }
}

/// <summary>
/// A fresh, migrated PostgreSQL database (Projects schema only) per test class, dropped afterwards.
/// Server comes from PM_TEST_DB (CI) or the local docker compose db.
/// </summary>
public sealed class TestDb : IAsyncLifetime
{
    private readonly string _cs = NewConnectionString();

    public static string NewConnectionString() =>
        (Environment.GetEnvironmentVariable("PM_TEST_DB") ?? "Host=localhost;Port=5432;Username=pm;Password=pm")
        + $";Database=pm_test_{Guid.NewGuid():N}";

    public ProjectsDbContext Projects(ITenantContext tenant) =>
        new(new DbContextOptionsBuilder<ProjectsDbContext>()
            .UseNpgsql(_cs, n => n.MigrationsHistoryTable("__ef_migrations", ProjectsDbContext.SchemaName))
            .Options, tenant);

    public async Task InitializeAsync()
    {
        await using var db = Projects(new TestTenant());
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = Projects(new TestTenant());
        await db.Database.EnsureDeletedAsync();
    }
}
