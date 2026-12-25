using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawid.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDemoSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "demo_expires_at_utc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "demo_expires_at_utc",
                table: "clinics",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_users_demo_expires_at_utc",
                table: "users",
                column: "demo_expires_at_utc",
                filter: "demo_expires_at_utc IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_users_demo_expires_at_utc",
                table: "users");

            migrationBuilder.DropColumn(
                name: "demo_expires_at_utc",
                table: "users");

            migrationBuilder.DropColumn(
                name: "demo_expires_at_utc",
                table: "clinics");
        }
    }
}
