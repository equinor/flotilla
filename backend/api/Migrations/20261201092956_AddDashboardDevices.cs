using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Migrations
{
    /// <inheritdoc />
    public partial class AddDashboardDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DashboardDevices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CredentialHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DashboardDevices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DashboardDeviceInstallation",
                columns: table => new
                {
                    DashboardDeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstallationsId = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DashboardDeviceInstallation", x => new { x.DashboardDeviceId, x.InstallationsId });
                    table.ForeignKey(
                        name: "FK_DashboardDeviceInstallation_DashboardDevices_DashboardDevic~",
                        column: x => x.DashboardDeviceId,
                        principalTable: "DashboardDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DashboardDeviceInstallation_Installations_InstallationsId",
                        column: x => x.InstallationsId,
                        principalTable: "Installations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DashboardDeviceInstallation_InstallationsId",
                table: "DashboardDeviceInstallation",
                column: "InstallationsId");

            migrationBuilder.CreateIndex(
                name: "IX_DashboardDevices_CredentialHash",
                table: "DashboardDevices",
                column: "CredentialHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DashboardDeviceInstallation");

            migrationBuilder.DropTable(
                name: "DashboardDevices");
        }
    }
}
