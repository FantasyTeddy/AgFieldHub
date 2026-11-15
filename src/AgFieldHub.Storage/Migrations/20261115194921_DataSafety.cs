using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261115194921_DataSafety : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Change",
            table: "Versions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TakenParts",
            table: "Versions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "TrashedAt",
            table: "Fields",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "TrashedByDeviceId",
            table: "Fields",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Activities",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                FieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                Time = table.Column<long>(type: "INTEGER", nullable: false),
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                DeviceId = table.Column<Guid>(type: "TEXT", nullable: true),
                VersionId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Activities", x => x.Id);
                table.ForeignKey(
                    name: "FK_Activities_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Activities_Devices_DeviceId",
                    column: x => x.DeviceId,
                    principalTable: "Devices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Activities_Fields_FieldId",
                    column: x => x.FieldId,
                    principalTable: "Fields",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Activities_Versions_VersionId",
                    column: x => x.VersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Conflicts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                FieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                VersionId = table.Column<Guid>(type: "TEXT", nullable: false),
                OtherVersionId = table.Column<Guid>(type: "TEXT", nullable: false),
                BaseVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                Parts = table.Column<string>(type: "TEXT", nullable: false),
                ResolutionVersionId = table.Column<Guid>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Conflicts", x => x.Id);
                table.ForeignKey(
                    name: "FK_Conflicts_Fields_FieldId",
                    column: x => x.FieldId,
                    principalTable: "Fields",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Conflicts_Versions_BaseVersionId",
                    column: x => x.BaseVersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Conflicts_Versions_OtherVersionId",
                    column: x => x.OtherVersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Conflicts_Versions_ResolutionVersionId",
                    column: x => x.ResolutionVersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Conflicts_Versions_VersionId",
                    column: x => x.VersionId,
                    principalTable: "Versions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "DeviceBases",
            columns: table => new
            {
                DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                FieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                BaseVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                OlderParts = table.Column<string>(type: "TEXT", nullable: false),
                UnconfirmedReadVersionId = table.Column<Guid>(type: "TEXT", nullable: true),
                UnconfirmedReadAt = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DeviceBases", x => new { x.DeviceId, x.FieldId });
                table.ForeignKey(
                    name: "FK_DeviceBases_Devices_DeviceId",
                    column: x => x.DeviceId,
                    principalTable: "Devices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DeviceBases_Fields_FieldId",
                    column: x => x.FieldId,
                    principalTable: "Fields",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Fields_TrashedByDeviceId",
            table: "Fields",
            column: "TrashedByDeviceId");

        migrationBuilder.CreateIndex(
            name: "IX_Activities_DeviceId",
            table: "Activities",
            column: "DeviceId");

        migrationBuilder.CreateIndex(
            name: "IX_Activities_FieldId",
            table: "Activities",
            column: "FieldId");

        migrationBuilder.CreateIndex(
            name: "IX_Activities_UserId_Time",
            table: "Activities",
            columns: new[] { "UserId", "Time" });

        migrationBuilder.CreateIndex(
            name: "IX_Activities_VersionId",
            table: "Activities",
            column: "VersionId");

        migrationBuilder.CreateIndex(
            name: "IX_Conflicts_BaseVersionId",
            table: "Conflicts",
            column: "BaseVersionId");

        migrationBuilder.CreateIndex(
            name: "IX_Conflicts_FieldId",
            table: "Conflicts",
            column: "FieldId");

        migrationBuilder.CreateIndex(
            name: "IX_Conflicts_OtherVersionId",
            table: "Conflicts",
            column: "OtherVersionId");

        migrationBuilder.CreateIndex(
            name: "IX_Conflicts_ResolutionVersionId",
            table: "Conflicts",
            column: "ResolutionVersionId");

        migrationBuilder.CreateIndex(
            name: "IX_Conflicts_VersionId",
            table: "Conflicts",
            column: "VersionId");

        migrationBuilder.CreateIndex(
            name: "IX_DeviceBases_FieldId",
            table: "DeviceBases",
            column: "FieldId");

        migrationBuilder.AddForeignKey(
            name: "FK_Fields_Devices_TrashedByDeviceId",
            table: "Fields",
            column: "TrashedByDeviceId",
            principalTable: "Devices",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Fields_Devices_TrashedByDeviceId",
            table: "Fields");

        migrationBuilder.DropTable(
            name: "Activities");

        migrationBuilder.DropTable(
            name: "Conflicts");

        migrationBuilder.DropTable(
            name: "DeviceBases");

        migrationBuilder.DropIndex(
            name: "IX_Fields_TrashedByDeviceId",
            table: "Fields");

        migrationBuilder.DropColumn(
            name: "Change",
            table: "Versions");

        migrationBuilder.DropColumn(
            name: "TakenParts",
            table: "Versions");

        migrationBuilder.DropColumn(
            name: "TrashedAt",
            table: "Fields");

        migrationBuilder.DropColumn(
            name: "TrashedByDeviceId",
            table: "Fields");
    }
}
