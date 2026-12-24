using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>Runs a pass per (org, project) "as" that org; a project deleted meanwhile is skipped.</summary>
internal static class PerProject
{
    /// <summary>Calls <paramref name="work"/> in a fresh scope for each pair.</summary>
    /// <param name="services">Root service provider.</param>
    /// <param name="pairs">Picks the (org, project) pairs to visit, across orgs.</param>
    /// <param name="work">The work for one project.</param>
    /// <param name="ct">Cancels the pass.</param>
    public static async Task RunAsync(
        IServiceProvider services, Func<IQueryable<Ticket>, IQueryable<Ticket>> pairs, Func<IServiceProvider, Guid, CancellationToken, Task> work, CancellationToken ct)
    {
        List<(Guid OrgId, Guid ProjectId)> list;
        await using (var scope = services.CreateAsyncScope())
        {
            list = (await pairs(scope.ServiceProvider.GetRequiredService<TicketsDbContext>().Tickets.IgnoreQueryFilters())
                .Select(t => new { t.OrgId, t.ProjectId }).Distinct().ToListAsync(ct)).Select(p => (p.OrgId, p.ProjectId)).ToList();
        }

        foreach (var (orgId, projectId) in list)
        {
            await using var scope = services.CreateAsyncScope();
            using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
            try
            {
                await work(scope.ServiceProvider, projectId, ct);
            }
            catch (InvalidOperationException)
            {
                // A project deleted between the listing and now: skip it, the rest still run.
            }
        }
    }
}

/// <summary>
/// FR-7.2: every hour, blocked open tickets that reached N (level 1) or 2N (level 2) working days blocked escalate.
/// Level 1 tells the project's Team Leads (PMs when there are none); level 2 tells the PMs. Each level fires once per blocked period.
/// shortcut: two workers running the same hour could both send; one worker runs today (single container or the worker app).
/// </summary>
internal sealed class EscalationJob(IServiceProvider services) : IHourlyJob
{
    /// <summary>One pass.</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the pass.</param>
    public Task RunAsync(DateTimeOffset now, CancellationToken ct) =>
        PerProject.RunAsync(services, q => q.Where(t => t.BlockedAt != null && t.EscalationLevel < 2), async (sp, projectId, ct2) =>
        {
            var db = sp.GetRequiredService<TicketsDbContext>();
            var projects = sp.GetRequiredService<IProjectsApi>();
            var rules = await projects.GetSprintRulesAsync(projectId, ct2);
            if (rules.IsSample)
            {
                return;
            }

            var key = await projects.GetKeyAsync(projectId, ct2) ?? "?";
            var done = (await projects.GetStatusesAsync(projectId, ct2)).Where(s => s.Category == StatusCategory.Done).Select(s => s.Id).ToList();
            var people = await projects.GetPeopleAsync(projectId, ct2);
            var pms = people.Where(p => p.Role == ProjectRole.ProjectManager).Select(p => p.UserId).ToList();
            var leads = people.Where(p => p.Role == ProjectRole.TeamLead).Select(p => p.UserId).ToList();
            var tickets = await db.Tickets.Where(t => t.ProjectId == projectId && t.BlockedAt != null && t.EscalationLevel < 2 && !done.Contains(t.StatusId)).ToListAsync(ct2);
            foreach (var t in tickets)
            {
                var level = Escalation.LevelAt(t.BlockedAt!.Value, now, rules.EscalateAfterDays, rules.WorkingDays, rules.Holidays, rules.TimeZone);
                for (var l = t.EscalationLevel + 1; l <= level; l++)
                {
                    var to = l == 1 && leads.Count > 0 ? leads : pms;
                    db.Outbox.Add(new TicketEscalated(t.Id, $"{key}-{t.Number}", t.Title, l, to, t.BlockedReason ?? "", now));
                }

                if (level > t.EscalationLevel)
                {
                    db.Outbox.Add(new TicketChanged(t.Id, "Escalation", now, [new FieldChange("Escalation", t.EscalationLevel == 0 ? null : $"Level {t.EscalationLevel}", $"Level {level}")]));
                    t.EscalationLevel = level;
                }
            }

            await db.SaveChangesAsync(ct2);
        }, ct);
}

/// <summary>
/// FR-10.2 due dates, in the assignee's time zone: "due soon" from 00:00 the day before the due date, "overdue" once from 08:00 the day after.
/// A row in tickets.reminders makes each fire once per due date.
/// </summary>
internal sealed class DueReminderJob(IServiceProvider services) : IHourlyJob
{
    /// <summary>One pass.</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the pass.</param>
    public Task RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        var utc = DateOnly.FromDateTime(now.UtcDateTime);
        var (from, to) = (utc.AddDays(-2), utc.AddDays(2));
        return PerProject.RunAsync(services, q => q.Where(t => t.AssigneeUserId != null && t.DueDate >= from && t.DueDate <= to), async (sp, projectId, ct2) =>
        {
            var db = sp.GetRequiredService<TicketsDbContext>();
            var projects = sp.GetRequiredService<IProjectsApi>();
            if ((await projects.GetSprintRulesAsync(projectId, ct2)).IsSample)
            {
                return;
            }

            var clock = sp.GetRequiredService<IUserClock>();
            var key = await projects.GetKeyAsync(projectId, ct2) ?? "?";
            var done = (await projects.GetStatusesAsync(projectId, ct2)).Where(s => s.Category == StatusCategory.Done).Select(s => s.Id).ToList();
            var tickets = await db.Tickets.Where(t => t.ProjectId == projectId && t.AssigneeUserId != null && t.DueDate >= from && t.DueDate <= to && !done.Contains(t.StatusId))
                .ToListAsync(ct2);
            foreach (var t in tickets)
            {
                var (zone, _) = await clock.GetAsync(t.AssigneeUserId!.Value, ct2);
                var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var tz) ? tz : TimeZoneInfo.Utc);
                var today = DateOnly.FromDateTime(local.DateTime);
                var due = t.DueDate!.Value;
                var kind = today > due && local.Hour >= 8 ? "Overdue" : today >= due.AddDays(-1) && today <= due ? "DueSoon" : null;
                if (kind is null)
                {
                    continue;
                }

                await using var tx = await db.Database.BeginTransactionAsync(ct2);
                var added = await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO tickets.reminders (ticket_id, kind, due_date, org_id) VALUES ({0}, {1}, {2}, {3}) ON CONFLICT DO NOTHING",
                    [t.Id, kind, due, db.CurrentOrgId], ct2);
                if (added == 1)
                {
                    db.Outbox.Add(new TicketDueReminder(t.Id, $"{key}-{t.Number}", t.Title, t.AssigneeUserId.Value, kind == "Overdue", due, now));
                    await db.SaveChangesAsync(ct2);
                }

                await tx.CommitAsync(ct2);
            }
        }, ct);
    }
}
