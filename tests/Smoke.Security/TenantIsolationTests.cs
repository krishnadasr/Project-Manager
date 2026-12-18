using Microsoft.EntityFrameworkCore;
using Projects.Domain;
using TestSupport;

namespace Smoke.Security;

public sealed class TenantIsolationTests(TestDb db) : IClassFixture<TestDb>
{
    private readonly TestTenant _orgA = new() { OrgId = Guid.CreateVersion7() };
    private readonly TestTenant _orgB = new() { OrgId = Guid.CreateVersion7() };

    private async Task<Guid> SeedProjectForOrgB()
    {
        await using var ctx = db.Projects(_orgB);
        var p = new Project { Key = "BEE", Name = "Org B project" };
        ctx.Projects.Add(p);
        await ctx.SaveChangesAsync();
        return p.Id;
    }

    [Fact]
    public async Task Org_A_cannot_read_org_B_data()
    {
        var id = await SeedProjectForOrgB();

        await using var asA = db.Projects(_orgA);
        Assert.Null(await asA.Projects.FindAsync(id));
        Assert.DoesNotContain(await asA.Projects.ToListAsync(), p => p.Id == id);

        await using var asB = db.Projects(_orgB);
        Assert.NotNull(await asB.Projects.FindAsync(id));
    }

    [Fact]
    public async Task Org_A_cannot_write_into_org_B()
    {
        await using var asA = db.Projects(_orgA);
        asA.Projects.Add(new Project { Key = "SNK", Name = "Sneaky", OrgId = _orgB.OrgId });
        await Assert.ThrowsAsync<InvalidOperationException>(() => asA.SaveChangesAsync());
    }

    [Fact]
    public async Task No_tenant_sees_nothing_and_cannot_write()
    {
        await SeedProjectForOrgB();

        await using var anon = db.Projects(new TestTenant());
        Assert.Empty(await anon.Projects.ToListAsync());
        anon.Projects.Add(new Project { Key = "ANO", Name = "Anon" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => anon.SaveChangesAsync());
    }
}
