using Microsoft.AspNetCore.StaticFiles;
using Platform;

namespace Files.Domain;

/// <summary>What a folder is: made by people, named by date, or the system's Assets folder.</summary>
public enum FolderKind
{
    /// <summary>An ordinary folder.</summary>
    Normal,
    /// <summary>Named from the project's date ("2027-01-12 Sprint review").</summary>
    Dated,
    /// <summary>System folder holding every ticket attachment (FR-17.3); can't be renamed, moved or deleted.</summary>
    Assets,
}

/// <summary>A folder in a project's Drive (FR-17.1).</summary>
public sealed class DriveFolder : IOrgScoped
{
    /// <summary>Folder id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project whose Drive it is in.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Parent folder; null = the Drive's top level.</summary>
    public Guid? ParentId { get; set; }
    /// <summary>Folder name.</summary>
    public required string Name { get; set; }
    /// <summary>Normal, dated or Assets.</summary>
    public FolderKind Kind { get; init; }
    /// <summary>Who made it (Guid.Empty for Assets).</summary>
    public Guid CreatedBy { get; init; }
    /// <summary>When it was made.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>One stored file. The blob path is built from ids only, never from the client's name or type.</summary>
public sealed class DriveFile : IOrgScoped
{
    /// <summary>File id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project whose Drive holds it.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Folder; null = the Drive's top level.</summary>
    public Guid? FolderId { get; set; }
    /// <summary>Display name (cleaned).</summary>
    public required string Name { get; set; }
    /// <summary>Content type from our own extension table.</summary>
    public required string ContentType { get; set; }
    /// <summary>Size in bytes, as declared and then checked against the blob on confirm.</summary>
    public long Size { get; init; }
    /// <summary>Who uploaded it.</summary>
    public Guid UploadedBy { get; init; }
    /// <summary>Uploader's name at the time.</summary>
    public required string UploadedByName { get; init; }
    /// <summary>When the upload was requested.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>When the blob was checked; null while uploading (cleaned up after 24 h).</summary>
    public DateTimeOffset? ConfirmedAt { get; set; }
    /// <summary>When it went to the trash (purged after 30 days).</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    /// <summary>True once a small WebP preview was stored at "{BlobPath}.thumb".</summary>
    public bool HasThumb { get; set; }

    /// <summary>Blob name: org/{orgId}/project/{projectId}/{fileId}.</summary>
    public string BlobPath => $"org/{OrgId}/project/{ProjectId}/{Id}";
}

/// <summary>A file used in a ticket (or one of its comments). The same file, not a copy (FR-17.3).</summary>
public sealed class FileLink : IOrgScoped
{
    /// <summary>Link id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The file.</summary>
    public Guid FileId { get; init; }
    /// <summary>The project (same as the file's).</summary>
    public Guid ProjectId { get; init; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>The comment it was attached to, if any.</summary>
    public Guid? CommentId { get; init; }
    /// <summary>When it was linked.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>File names and types: what may be uploaded and how it is served.</summary>
public static class FileTypes
{
    /// <summary>Longest file name kept.</summary>
    public const int MaxName = 200;

    private static readonly FileExtensionContentTypeProvider Known = new();

    /// <summary>Executables, scripts and anything a browser would run as a page (HTML, SVG).</summary>
    private static readonly HashSet<string> Blocked =
    [
        ".exe", ".msi", ".msp", ".bat", ".cmd", ".com", ".scr", ".pif", ".cpl", ".dll", ".so", ".dylib", ".sys", ".lnk", ".reg", ".msc",
        ".ps1", ".psm1", ".psd1", ".vbs", ".vbe", ".js", ".mjs", ".cjs", ".jse", ".wsf", ".wsh", ".hta", ".jar", ".sh", ".bash", ".zsh",
        ".app", ".apk", ".dmg", ".pkg", ".deb", ".rpm", ".php", ".asp", ".aspx", ".jsp", ".py", ".rb", ".pl",
        ".html", ".htm", ".xhtml", ".shtml", ".mht", ".mhtml", ".svg", ".svgz", ".xml", ".xsl",
    ];

    /// <summary>Shown in the browser (images and PDF previews, FR-17.7); everything else downloads.</summary>
    private static readonly HashSet<string> Inline = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf"];

    /// <summary>The last path segment, without control characters, trimmed to 200 characters; "" when nothing is left.</summary>
    /// <param name="name">Name sent by the client.</param>
    public static string CleanName(string? name)
    {
        var last = (name ?? "").Replace('\\', '/').Split('/')[^1];
        var clean = new string(last.Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or '*' or '?' or ':')).ToArray()).Trim().Trim('.');
        return clean.Length > MaxName ? clean[^MaxName..] : clean;
    }

    /// <summary>True when the extension may not be uploaded.</summary>
    /// <param name="name">A cleaned file name.</param>
    public static bool IsBlocked(string name) => Blocked.Contains(Path.GetExtension(name).ToLowerInvariant());

    /// <summary>Content type from the extension (our table, not the client's).</summary>
    /// <param name="name">A cleaned file name.</param>
    public static string ContentTypeOf(string name) => Known.TryGetContentType(name, out var type) ? type : "application/octet-stream";

    /// <summary>True for images and PDFs, which open in the browser.</summary>
    /// <param name="name">A cleaned file name.</param>
    public static bool IsInline(string name) => Inline.Contains(Path.GetExtension(name).ToLowerInvariant());

    /// <summary>True for images (thumbnails).</summary>
    /// <param name="name">A cleaned file name.</param>
    public static bool IsImage(string name) => IsInline(name) && !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
}
