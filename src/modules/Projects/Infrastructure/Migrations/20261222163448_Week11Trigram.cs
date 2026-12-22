using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Projects.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week11Trigram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // FR-11 typo-tolerant names: pg_trgm when the server allows it (Azure: azure.extensions must list PG_TRGM).
            // Never fails the deploy: without it, search uses prefix matching and logs a warning.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  CREATE EXTENSION IF NOT EXISTS pg_trgm;
                EXCEPTION WHEN OTHERS THEN
                  RAISE NOTICE 'pg_trgm not available: search falls back to prefix matching';
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
