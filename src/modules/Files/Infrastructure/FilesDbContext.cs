using Files.Domain;
using Microsoft.EntityFrameworkCore;
using Platform;

namespace Files.Infrastructure;

public sealed class FilesDbContext(DbContextOptions<FilesDbContext> options, ITenantContext tenant) : ModuleDbContext(options, tenant)
{
    /// <summary>PostgreSQL schema of this module.</summary>
    public const string SchemaName = "files";

    /// <summary>This module's schema.</summary>
    public override string Schema => SchemaName;

    /// <summary>Stored files.</summary>
    public DbSet<DriveFile> Files => Set<DriveFile>();
    /// <summary>Drive folders.</summary>
    public DbSet<DriveFolder> Folders => Set<DriveFolder>();
    /// <summary>Project exports (FR-12.3), kept for 24 hours.</summary>
    public DbSet<ProjectExport> Exports => Set<ProjectExport>();
    /// <summary>File-to-ticket links.</summary>
    public DbSet<FileLink> Links => Set<FileLink>();

    /// <summary>Maps files, folders and links.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DriveFile>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(FileTypes.MaxName);
            e.Property(x => x.ContentType).HasMaxLength(120);
            e.Property(x => x.UploadedByName).HasMaxLength(100);
            e.Ignore(x => x.BlobPath);
            e.HasIndex(x => new { x.ProjectId, x.FolderId });
            // FR-17.10: file names are searchable (contents are not). Hyphens, dots and underscores split words.
            e.Property<NpgsqlTypes.NpgsqlTsVector>(global::Files.FileSearch.Column)
                .HasComputedColumnSql("to_tsvector('simple', translate(name, '._-', '   '))", stored: true);
            e.HasIndex(global::Files.FileSearch.Column).HasMethod("GIN");
        });
        modelBuilder.Entity<DriveFolder>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => x.ProjectId);
            // One Assets folder per project, even when two uploads race to create it.
            e.HasIndex(x => x.ProjectId, "ix_folders_one_assets").IsUnique().HasFilter("kind = 'Assets'");
        });
        modelBuilder.Entity<ProjectExport>(e =>
        {
            e.ToTable("exports");
            e.Property(x => x.Format).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.FileName).HasMaxLength(100);
            e.Ignore(x => x.BlobPath);
            e.HasIndex(x => x.ProjectId);
        });
        modelBuilder.Entity<FileLink>(e =>
        {
            e.HasIndex(x => x.FileId);
            e.HasIndex(x => x.TicketId);
        });
    }
}
