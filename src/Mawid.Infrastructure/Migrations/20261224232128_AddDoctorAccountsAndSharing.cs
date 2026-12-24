using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawid.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDoctorAccountsAndSharing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "user_id",
                table: "doctors",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "shares_health_record",
                table: "appointments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "concurrency_stamp", "name", "normalized_name" },
                values: new object[] { new Guid("0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a04"), "0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a04", "Doctor", "DOCTOR" });

            migrationBuilder.CreateIndex(
                name: "ix_doctors_user_id",
                table: "doctors",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_doctors_asp_net_users_user_id",
                table: "doctors",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_doctors_asp_net_users_user_id",
                table: "doctors");

            migrationBuilder.DropIndex(
                name: "ix_doctors_user_id",
                table: "doctors");

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: new Guid("0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a04"));

            migrationBuilder.DropColumn(
                name: "user_id",
                table: "doctors");

            migrationBuilder.DropColumn(
                name: "shares_health_record",
                table: "appointments");
        }
    }
}
