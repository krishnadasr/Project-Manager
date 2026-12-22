using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Files.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week11Search : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "search",
                schema: "files",
                table: "files",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "to_tsvector('simple', translate(name, '._-', '   '))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_files_search",
                schema: "files",
                table: "files",
                column: "search")
                .Annotation("Npgsql:IndexMethod", "GIN");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_files_search",
                schema: "files",
                table: "files");

            migrationBuilder.DropColumn(
                name: "search",
                schema: "files",
                table: "files");
        }
    }
}
