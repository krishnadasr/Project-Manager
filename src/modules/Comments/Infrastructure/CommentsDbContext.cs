using Comments.Domain;
using Microsoft.EntityFrameworkCore;
using Platform;

namespace Comments.Infrastructure;

public sealed class CommentsDbContext(DbContextOptions<CommentsDbContext> options, ITenantContext tenant)
    : ModuleDbContext(options, tenant)
{
    public const string SchemaName = "comments";

    public override string Schema => SchemaName;

    public DbSet<Comment> Comments => Set<Comment>();

    /// <summary>Maps comments, indexed by ticket and time.</summary>
    /// <param name="modelBuilder">EF model builder.</param>
    protected override void ConfigureModule(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Comment>(e =>
        {
            e.Property(x => x.AuthorName).HasMaxLength(100);
            e.Property(x => x.Body).HasMaxLength(CommentRules.MaxLength);
            e.HasIndex(x => new { x.TicketId, x.CreatedAt });
        });
}

public static class CommentRules
{
    public const int MaxLength = 5000;
    public const int MaxMentions = 20;
}
