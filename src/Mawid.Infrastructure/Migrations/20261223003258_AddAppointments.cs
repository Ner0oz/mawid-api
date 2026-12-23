using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mawid.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAppointments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "appointments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    doctor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    hold_expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fee_halalas = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appointments", x => x.id);
                    table.CheckConstraint("ck_appointments_order", "starts_at_utc < ends_at_utc");
                    table.ForeignKey(
                        name: "fk_appointments_asp_net_users_patient_id",
                        column: x => x.patient_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_doctors_doctor_id",
                        column: x => x.doctor_id,
                        principalTable: "doctors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_appointments_services_service_id",
                        column: x => x.service_id,
                        principalTable: "services",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_doctor_id_starts_at_utc",
                table: "appointments",
                columns: new[] { "doctor_id", "starts_at_utc" });

            migrationBuilder.CreateIndex(
                name: "ix_appointments_hold_expires_at_utc",
                table: "appointments",
                column: "hold_expires_at_utc",
                filter: "status = 'Held'");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_patient_id_idempotency_key",
                table: "appointments",
                columns: new[] { "patient_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_appointments_service_id",
                table: "appointments",
                column: "service_id");

            // Visits have different lengths, so a unique index on the start time can't stop overlaps.
            // '[)' leaves out the end, so one visit can start exactly when another finishes.
            migrationBuilder.Sql(
                """
                CREATE EXTENSION IF NOT EXISTS btree_gist;

                ALTER TABLE appointments
                  ADD CONSTRAINT ex_appointments_doctor_no_overlap
                  EXCLUDE USING gist (doctor_id WITH =, tstzrange(starts_at_utc, ends_at_utc, '[)') WITH &&)
                  WHERE (status IN ('Held', 'Confirmed', 'CheckedIn'));

                ALTER TABLE appointments
                  ADD CONSTRAINT ex_appointments_patient_no_overlap
                  EXCLUDE USING gist (patient_id WITH =, tstzrange(starts_at_utc, ends_at_utc, '[)') WITH &&)
                  WHERE (status IN ('Held', 'Confirmed', 'CheckedIn'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "appointments");
        }
    }
}
