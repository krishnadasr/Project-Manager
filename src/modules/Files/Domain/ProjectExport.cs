using Platform;

namespace Files.Domain;

/// <summary>What an export holds.</summary>
public enum ExportFormat
{
    /// <summary>Tickets with their custom fields.</summary>
    Csv,
    /// <summary>Everything about the project (files as a list, not their contents).</summary>
    Json,
}

/// <summary>A project export (FR-12.3): built by the worker, downloadable for 24 hours.</summary>
public sealed class ProjectExport : IOrgScoped
{
    /// <summary>How long it can be downloaded.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromHours(24);
    /// <summary>Not ready after this long = something went wrong; a new one may be started.</summary>
    public static readonly TimeSpan GivenUpAfter = TimeSpan.FromHours(1);

    /// <summary>Export id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Who asked; gets the email.</summary>
    public Guid UserId { get; init; }
    /// <summary>CSV or JSON.</summary>
    public ExportFormat Format { get; init; }
    /// <summary>Download name.</summary>
    public required string FileName { get; init; }
    /// <summary>When it was asked for.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>When the file was ready; null = still being built.</summary>
    public DateTimeOffset? ReadyAt { get; set; }

    /// <summary>Where the file is stored.</summary>
    public string BlobPath => $"org/{OrgId}/project/{ProjectId}/exports/{Id}";
}

/// <summary>Event: build this export.</summary>
/// <param name="ExportId">The export.</param>
public sealed record ExportRequested(Guid ExportId);
