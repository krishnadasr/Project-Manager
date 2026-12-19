using Microsoft.EntityFrameworkCore;
using Platform;

namespace Files.Infrastructure;

/// <summary>Files the user uploaded (metadata). On deletion the files stay in the project Drive; the uploader name is replaced.</summary>
internal sealed class FilesPersonalData(FilesDbContext db) : IPersonalData
{
    public string Section => "files";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) =>
        await db.Files.IgnoreQueryFilters().Where(f => f.UploadedBy == userId)
            .Select(f => new { f.Name, f.ContentType, f.Size, f.CreatedAt }).ToListAsync(ct);

    public Task EraseAsync(Guid userId, CancellationToken ct) =>
        db.Files.IgnoreQueryFilters().Where(f => f.UploadedBy == userId).ExecuteUpdateAsync(s => s.SetProperty(f => f.UploadedByName, PersonalData.DeletedName), ct);
}
