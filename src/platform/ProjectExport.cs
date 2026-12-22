namespace Platform;

/// <summary>One module's share of a project's JSON export (FR-12.3). Runs in the worker as the project's org.</summary>
public interface IProjectExportPart
{
    /// <summary>JSON property that holds this part.</summary>
    string Section { get; }

    /// <summary>Everything the module keeps about the project.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the export.</param>
    Task<object> ExportAsync(Guid projectId, CancellationToken ct);
}
