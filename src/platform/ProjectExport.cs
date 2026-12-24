using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace Platform;

/// <summary>One module's share of a project's JSON export (FR-12.3). Runs in the worker as the project's org.</summary>
public interface IProjectExportPart
{
    /// <summary>JSON property that holds this part.</summary>
    string Section { get; }

    /// <summary>Everything the module keeps about the project. Long lists go in as <see cref="ExportRows.Rows"/>, so they are written row by row.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the export.</param>
    Task<object> ExportAsync(Guid projectId, CancellationToken ct);
}

/// <summary>Lists that go to the export file without being held in memory.</summary>
public static class ExportRows
{
    /// <summary>
    /// The query's rows, read while they are written. The JSON writer disposes a finished list only at its next flush, which would leave
    /// the database reader open while the next list starts; here the reader closes with the last row.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="ct">Cancels the export.</param>
    public static async IAsyncEnumerable<T> Rows<T>(this IQueryable<T> query, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var row in query.AsAsyncEnumerable().WithCancellation(ct))
        {
            yield return row;
        }
    }
}
