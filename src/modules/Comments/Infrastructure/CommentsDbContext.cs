using Comments.Domain;
using Microsoft.EntityFrameworkCore;
using Platform;

namespace Comments.Infrastructure;

public sealed class CommentsDbContext(DbContextOptions<CommentsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    /// <summary>PostgreSQL schema of this module.</summary>
    public const string SchemaName = "comments";

    /// <summary>This module's schema.</summary>
    public override string Schema => SchemaName;

    /// <summary>Comments table.</summary>
    public DbSet<Comment> Comments => Set<Comment>();

    /// <summary>Maps comments, indexed by ticket and time.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Comment>(e =>
        {
            e.Property(x => x.AuthorName).HasMaxLength(100);
            e.Property(x => x.Body).HasMaxLength(CommentRules.MaxLength);
            e.HasIndex(x => new { x.TicketId, x.CreatedAt });
            // FR-11: comments weigh C; generated, so an edit or delete updates search at once.
            e.Property<NpgsqlTypes.NpgsqlTsVector>(global::Comments.Application.CommentSearch.Column)
                .HasComputedColumnSql("setweight(to_tsvector('english', coalesce(body, '')), 'C')", stored: true);
            e.HasIndex(global::Comments.Application.CommentSearch.Column).HasMethod("GIN");
        });
}

public static class CommentRules
{
    /// <summary>Longest comment allowed, in characters.</summary>
    public const int MaxLength = 5000;
    /// <summary>Most people one comment can mention.</summary>
    public const int MaxMentions = 20;
}
