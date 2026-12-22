using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Comments.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week11Search : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "search",
                schema: "comments",
                table: "comments",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "setweight(to_tsvector('english', coalesce(body, '')), 'C')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_comments_search",
                schema: "comments",
                table: "comments",
                column: "search")
                .Annotation("Npgsql:IndexMethod", "GIN");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_comments_search",
                schema: "comments",
                table: "comments");

            migrationBuilder.DropColumn(
                name: "search",
                schema: "comments",
                table: "comments");
        }
    }
}
