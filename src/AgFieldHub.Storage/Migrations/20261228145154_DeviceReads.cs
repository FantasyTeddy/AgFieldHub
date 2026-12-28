using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261228145154_DeviceReads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DeviceReads",
            columns: table => new
            {
                DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                FieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                ReadVersions = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DeviceReads", x => new { x.DeviceId, x.FieldId });
                table.ForeignKey(
                    name: "FK_DeviceReads_DeviceBases_DeviceId_FieldId",
                    columns: x => new { x.DeviceId, x.FieldId },
                    principalTable: "DeviceBases",
                    principalColumns: new[] { "DeviceId", "FieldId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DeviceReads_Devices_DeviceId",
                    column: x => x.DeviceId,
                    principalTable: "Devices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DeviceReads_Fields_FieldId",
                    column: x => x.FieldId,
                    principalTable: "Fields",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DeviceReads_FieldId",
            table: "DeviceReads",
            column: "FieldId");

        migrationBuilder.Sql(
            "INSERT INTO DeviceReads (DeviceId, FieldId, ReadVersions) SELECT DeviceId, FieldId, ReadVersions FROM DeviceBases;");

        migrationBuilder.DropColumn(
            name: "ReadVersions",
            table: "DeviceBases");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ReadVersions",
            table: "DeviceBases",
            type: "TEXT",
            nullable: false,
            defaultValue: "{}");

        migrationBuilder.Sql(
            "UPDATE DeviceBases SET ReadVersions = (SELECT ReadVersions FROM DeviceReads WHERE DeviceReads.DeviceId = DeviceBases.DeviceId AND DeviceReads.FieldId = DeviceBases.FieldId);");

        migrationBuilder.DropTable(
            name: "DeviceReads");
    }
}
