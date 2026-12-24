using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Orgs.Domain;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Endpoints;

/// <summary>Organization settings form.</summary>
/// <param name="Name">Org name.</param>
/// <param name="TimeZone">Default time zone (IANA id).</param>
/// <param name="WorkingDays">Working weekdays (0 = Sunday).</param>
/// <param name="Holidays">Days off.</param>
public sealed record OrgSettingsRequest(string? Name, string? TimeZone, int[]? WorkingDays, DateOnly[]? Holidays);

/// <summary>Two-factor rule.</summary>
/// <param name="Required">Everyone needs two-factor.</param>
public sealed record TwoFactorRuleRequest(bool Required);

/// <summary>FR-12 Admin console: org settings, logo, two-factor rule and the audit log. Owner and Org Admin only.</summary>
public static class OrgAdminEndpoints
{
    /// <summary>Entries per page of the audit log.</summary>
    private const int PageSize = 50;
    /// <summary>Most rows in an audit CSV.</summary>
    private const int ExportMax = 50_000;

    /// <summary>Maps /api/org/settings, /logo, /two-factor and /audit.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapOrgAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var org = app.MapGroup("/api/org");
        org.MapGet("/settings", Settings).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapPut("/settings", SaveSettings).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapPut("/two-factor", SetTwoFactor).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapGet("/theme", async (OrgsDbContext db, CancellationToken ct) =>
        {
            var id = db.CurrentOrgId;
            var o = await db.Orgs.AsNoTracking().FirstAsync(x => x.Id == id, ct);
            return Results.Ok(new { theme = o.Theme ?? new OrgTheme(), canCustomize = Plans.HasCustomTheme(o.Plan) });
        }).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapPut("/theme", SaveTheme).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapPut("/logo", SaveLogo).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapDelete("/logo", async (OrgsDbContext db, CancellationToken ct) =>
        {
            await db.Logos.ExecuteDeleteAsync(ct);
            return Results.NoContent();
        }).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapGet("/logo", async (OrgsDbContext db, ICurrentUser me, CancellationToken ct) =>
            !me.IsAuthenticated ? Results.Problem(statusCode: 401, title: "Sign in first.")
            : await me.GetOrgRoleAsync(ct) is not null && await db.Logos.AsNoTracking().FirstOrDefaultAsync(ct) is { } logo ? Results.Bytes(logo.Data, logo.ContentType)
            : PermissionFilters.NotFound());
        org.MapGet("/audit", Audit).RequireOrgPermission(Permissions.OrgAdmin);
        org.MapGet("/audit/export.csv", ExportAudit).RequireOrgPermission(Permissions.OrgAdmin);
    }

    /// <summary>GET /api/org/settings.</summary>
    private static async Task<IResult> Settings(OrgsDbContext db, CancellationToken ct)
    {
        var o = await db.Orgs.AsNoTracking().FirstAsync(x => x.Id == db.CurrentOrgId, ct);
        return Results.Ok(new
        {
            o.Name, o.Plan, o.TimeZone, o.WorkingDays, Holidays = o.Holidays.Order(), o.TwoFactorRequiredAt, TwoFactorDeadline = o.TwoFactorRequiredAt?.AddDays(Org.TwoFactorGraceDays),
            HasLogo = await db.Logos.AnyAsync(ct),
        });
    }

    /// <summary>PUT /api/org/settings: name and calendar. Projects that inherit the calendar follow within seconds (outbox).</summary>
    private static async Task<IResult> SaveSettings(OrgSettingsRequest req, OrgsDbContext db, IOrgsApi orgs, IAuditLog audit, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 100)
        {
            return PeopleEndpoints.Invalid("name", "Enter a name (up to 100 characters).");
        }

        if (req.TimeZone is not { Length: > 0 and <= 64 } zone || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
        {
            return PeopleEndpoints.Invalid("timeZone", "Pick a time zone from the list.");
        }

        if (req.WorkingDays is not { Length: > 0 } days || days.Any(d => d is < 0 or > 6))
        {
            return PeopleEndpoints.Invalid("workingDays", "Pick at least one working day.");
        }

        if (req.Holidays?.Length > 366)
        {
            return PeopleEndpoints.Invalid("holidays", "Up to 366 holidays.");
        }

        var o = await db.Orgs.FirstAsync(x => x.Id == db.CurrentOrgId, ct);
        var oldZone = o.TimeZone;
        (o.Name, o.TimeZone, o.WorkingDays, o.Holidays) = (name, zone, [.. days.Distinct().Order()], [.. (req.Holidays ?? []).Distinct().Order()]);
        db.Outbox.Add(new OrgCalendarChanged(o.TimeZone, o.WorkingDays, o.Holidays, oldZone));
        await audit.WriteAsync(AuditActions.SettingsChanged, name, ct: ct);
        await orgs.RecordActivationAsync(Activation.OrgNamed, ct);
        return Results.NoContent();
    }

    /// <summary>PUT /api/org/two-factor: makes two-factor mandatory (7 days of reminders, then blocked until set up) or optional.</summary>
    private static async Task<IResult> SetTwoFactor(TwoFactorRuleRequest req, OrgsDbContext db, IAuditLog audit, TimeProvider time, CancellationToken ct)
    {
        var o = await db.Orgs.FirstAsync(x => x.Id == db.CurrentOrgId, ct);
        if (req.Required != o.TwoFactorRequiredAt is not null)
        {
            o.TwoFactorRequiredAt = req.Required ? time.GetUtcNow() : null;
            await audit.WriteAsync(AuditActions.TwoFactorRule, detail: req.Required ? "Required for everyone" : "Optional", ct: ct);
        }

        return Results.NoContent();
    }

    /// <summary>PUT /api/org/theme (FR-18): refused when a colour pair can't be read, whatever the page let through.</summary>
    private static async Task<IResult> SaveTheme(OrgTheme req, OrgsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var id = db.CurrentOrgId;
        var o = await db.Orgs.FirstAsync(x => x.Id == id, ct);
        var custom = req.Preset == ThemeRules.Custom;
        if (custom && !Plans.HasCustomTheme(o.Plan))
        {
            return Results.Problem(statusCode: 402, type: "plan-limit", title: "Your own theme is part of the Business plan. Presets work on every plan.");
        }

        if (ThemeRules.Problem(req) is { } problem)
        {
            return PeopleEndpoints.Invalid("theme", problem);
        }

        o.Theme = custom ? req : new OrgTheme(req.Preset, req.Mode, req.GlassCards, req.GlassButtons);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(AuditActions.SettingsChanged, "Theme", req.Preset, ct: ct);
        return Results.NoContent();
    }

    /// <summary>PUT /api/org/logo: the raw image as the body. The type comes from its first bytes, so nothing else (an SVG with script, HTML) gets in.</summary>
    private static async Task<IResult> SaveLogo(HttpRequest request, OrgsDbContext db, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        for (int n; (n = await request.Body.ReadAsync(chunk, ct)) > 0;)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > OrgLogo.MaxBytes)
            {
                return PeopleEndpoints.Invalid("logo", "The logo can be up to 256 KB.");
            }
        }

        var data = buffer.ToArray();
        if (ImageType(data) is not { } type)
        {
            return PeopleEndpoints.Invalid("logo", "Use a PNG, JPEG or WebP image.");
        }

        if (await db.Logos.FirstOrDefaultAsync(ct) is { } logo)
        {
            (logo.ContentType, logo.Data) = (type, data);
        }
        else
        {
            db.Logos.Add(new OrgLogo { ContentType = type, Data = data });
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Content type from the magic bytes, or null.</summary>
    private static string? ImageType(ReadOnlySpan<byte> d) =>
        d.Length > 12 && d[0] == 0x89 && d[1..].StartsWith("PNG\r\n"u8) ? "image/png"
        : d.Length > 12 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF ? "image/jpeg"
        : d.Length > 12 && d.StartsWith("RIFF"u8) && d[8..].StartsWith("WEBP"u8) ? "image/webp"
        : null;

    /// <summary>GET /api/org/audit?q=&amp;action=&amp;from=&amp;to=&amp;page=: newest first.</summary>
    private static async Task<IResult> Audit(string? q, string? action, DateOnly? from, DateOnly? to, int? page, OrgsDbContext db, CancellationToken ct)
    {
        var names = await NamesAsync(db, ct);
        var rows = await (await FilterAsync(q, action, from, to, names, db, ct)).Skip(PageSize * Math.Clamp(page ?? 0, 0, 10_000)).Take(PageSize + 1).ToListAsync(ct);
        return Results.Ok(new
        {
            Actions = await db.Audit.Select(a => a.Action).Distinct().Order().ToListAsync(ct),
            More = rows.Count > PageSize,
            Entries = rows.Take(PageSize).Select(a => new { a.Id, a.At, Who = Who(a.ActorUserId, names), a.Action, Target = TargetOf(a, names), a.Detail, a.Ip, a.UserAgent }),
        });
    }

    /// <summary>GET /api/org/audit/export.csv: the filtered log; the export is itself logged.</summary>
    private static async Task<IResult> ExportAudit(string? q, string? action, DateOnly? from, DateOnly? to, OrgsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var names = await NamesAsync(db, ct);
        var rows = await (await FilterAsync(q, action, from, to, names, db, ct)).Take(ExportMax).ToListAsync(ct);
        var csv = new StringBuilder(Csv.Line(["Time (UTC)", "Who", "Action", "Target", "Detail", "IP", "Browser"]));
        foreach (var a in rows)
        {
            csv.Append(Csv.Line([a.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss"), Who(a.ActorUserId, names), a.Action, TargetOf(a, names), a.Detail, a.Ip, a.UserAgent]));
        }

        await audit.WriteAsync(AuditActions.Exported, "Audit log", $"{rows.Count} entries, CSV", ct: ct);
        return Results.File(Csv.Bytes(csv.ToString()), "text/csv; charset=utf-8", "audit-log.csv");
    }

    /// <summary>The filtered log. Dates are days in the org's time zone; text matches the target, detail, IP or a person's name.</summary>
    private static async Task<IQueryable<AuditEntry>> FilterAsync(string? q, string? action, DateOnly? from, DateOnly? to, Dictionary<Guid, string> names, OrgsDbContext db, CancellationToken ct)
    {
        var rows = db.Audit.AsNoTracking();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await db.Orgs.Where(o => o.Id == db.CurrentOrgId).Select(o => o.TimeZone).FirstAsync(ct));
        DateTimeOffset StartOf(DateOnly d) => new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), zone.GetUtcOffset(d.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
        if (from is { } f)
        {
            var at = StartOf(f);
            rows = rows.Where(a => a.At >= at);
        }

        if (to is { } t && t < DateOnly.MaxValue)
        {
            var at = StartOf(t.AddDays(1));
            rows = rows.Where(a => a.At < at);
        }

        if (!string.IsNullOrEmpty(action))
        {
            rows = rows.Where(a => a.Action == action);
        }

        if (q?.Trim() is { Length: > 0 } text)
        {
            var people = names.Where(n => n.Value.Contains(text, StringComparison.OrdinalIgnoreCase)).Select(n => n.Key).ToList();
            var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            rows = rows.Where(a => (a.ActorUserId != null && people.Contains(a.ActorUserId.Value)) || (a.TargetUserId != null && people.Contains(a.TargetUserId.Value))
                || EF.Functions.ILike(a.Target!, like) || EF.Functions.ILike(a.Detail!, like) || EF.Functions.ILike(a.Ip!, like));
        }

        return rows.OrderByDescending(a => a.At).ThenByDescending(a => a.Id);
    }

    private static Task<Dictionary<Guid, string>> NamesAsync(OrgsDbContext db, CancellationToken ct) =>
        db.Members.ToDictionaryAsync(m => m.UserId, People.NameOf, ct);

    private static string Who(Guid? id, Dictionary<Guid, string> names) => id is null ? "System" : names.GetValueOrDefault(id.Value, PersonalData.DeletedName);

    private static string? TargetOf(AuditEntry a, Dictionary<Guid, string> names) => a.TargetUserId is { } id ? Who(id, names) : a.Target;
}
