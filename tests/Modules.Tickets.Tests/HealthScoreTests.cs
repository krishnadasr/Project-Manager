using Tickets.Application;

namespace Modules.Tickets.Tests;

/// <summary>Week-5 required health-score smoke tests, exactly as the table in docs/week-5/PLAN.md. The rest are in TEST-PLAN.md.</summary>
public sealed class HealthScoreTests
{
    [Fact]
    public void Main_slip_blockers_reopens_and_scope_give_59_Off_track()
    {
        // committed 30, ideal 15, actual 21, 4 blocked > 3 days, 2 of 10 verified reopened, 6 points added
        var r = HealthScore.Compute(new HealthInput(true, 20, 30, 15, 21, 4, 10, 2, 6));

        Assert.Equal([("Slip", 10), ("Scope", 5), ("Blockers", 16), ("Reopens", 10)], r.Lines.Select(l => (l.Factor, l.Points)));
        Assert.Equal(59, r.Score);
        Assert.Equal("Off track", r.Band);
        Assert.Equal("4 tickets blocked over 3 days", r.Lines.Single(l => l.Factor == "Blockers").Text);
    }

    [Fact]
    public void Edge_every_factor_at_its_cap_gives_5()
    {
        // committed 30, ideal 15, actual 30, 10 blocked, 10 of 10 reopened, 30 added
        var r = HealthScore.Compute(new HealthInput(true, 40, 30, 15, 30, 10, 10, 10, 30));

        Assert.Equal([("Slip", 30), ("Scope", 25), ("Blockers", 20), ("Reopens", 20)], r.Lines.Select(l => (l.Factor, l.Points)));
        Assert.Equal(5, r.Score);
        Assert.Equal("Off track", r.Band);
    }
}
