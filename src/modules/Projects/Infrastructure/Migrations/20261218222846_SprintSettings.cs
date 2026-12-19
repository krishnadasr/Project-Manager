using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Projects.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SprintSettings : Migration
    {
        /// <inheritdoc />
        // Existing projects get the same defaults as new ones (Mon start, Mon–Fri, "Sprint {n}", ask on carry-over, Fibonacci).
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "carry_over",
                schema: "projects",
                table: "projects",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Ask");

            migrationBuilder.AddColumn<List<DateOnly>>(
                name: "holidays",
                schema: "projects",
                table: "projects",
                type: "date[]",
                nullable: false,
                defaultValueSql: "'{}'::date[]");

            migrationBuilder.AddColumn<string>(
                name: "point_scale",
                schema: "projects",
                table: "projects",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Fibonacci");

            migrationBuilder.AddColumn<int>(
                name: "sprint_custom_days",
                schema: "projects",
                table: "projects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sprint_name_pattern",
                schema: "projects",
                table: "projects",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Sprint {n}");

            migrationBuilder.AddColumn<string>(
                name: "sprint_start_day",
                schema: "projects",
                table: "projects",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Monday");

            migrationBuilder.AddColumn<List<int>>(
                name: "working_days",
                schema: "projects",
                table: "projects",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{1,2,3,4,5}'::integer[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "carry_over",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "holidays",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "point_scale",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "sprint_custom_days",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "sprint_name_pattern",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "sprint_start_day",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "working_days",
                schema: "projects",
                table: "projects");
        }
    }
}
