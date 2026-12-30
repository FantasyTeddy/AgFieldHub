using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <summary>Moves fields and devices from accounts to farms (ADR-0038).</summary>
public partial class _20261230083439_Farms : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Farms",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Farms", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "FarmMembers",
            columns: table => new
            {
                FarmId = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                Role = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                JoinedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FarmMembers", x => new { x.FarmId, x.UserId });
                table.ForeignKey(
                    name: "FK_FarmMembers_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FarmMembers_Farms_FarmId",
                    column: x => x.FarmId,
                    principalTable: "Farms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FarmMembers_UserId",
            table: "FarmMembers",
            column: "UserId");

        // One farm for every account, also for a disabled one or one that is to be deleted: the account owns it, and it gets the
        // account's fields and devices. The name holds the account's id only until the membership is made. The ids are random
        // UUIDs, written as Entity Framework stores them; the times are ticks.
        migrationBuilder.Sql(
            """
            INSERT INTO "Farms" ("Id", "Name", "CreatedAt")
            SELECT
                hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-4' || substr(hex(randomblob(2)), 2) || '-'
                    || substr('89AB', 1 + (random() & 3), 1) || substr(hex(randomblob(2)), 2) || '-' || hex(randomblob(6)),
                "Id",
                CAST(strftime('%s', 'now') AS INTEGER) * 10000000 + 621355968000000000
            FROM "AspNetUsers";
            """);
        migrationBuilder.Sql(
            """
            INSERT INTO "FarmMembers" ("FarmId", "UserId", "Role", "JoinedAt")
            SELECT "Id", "Name", 'Owner', "CreatedAt" FROM "Farms";
            """);
        migrationBuilder.Sql("""UPDATE "Farms" SET "Name" = NULL;""");

        migrationBuilder.AddColumn<Guid>(
            name: "FarmId",
            table: "Activities",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "FarmId",
            table: "Devices",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "FarmId",
            table: "DismissedDuplicates",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "FarmId",
            table: "Fields",
            type: "TEXT",
            nullable: true);

        foreach (var table in new[] { "Activities", "Devices", "DismissedDuplicates", "Fields" })
        {
            migrationBuilder.Sql(
                $"""
                UPDATE "{table}" SET "FarmId" = (SELECT "FarmId" FROM "FarmMembers" WHERE "FarmMembers"."UserId" = "{table}"."UserId");
                """);
        }

        // From here, the tables are rebuilt. Entity Framework does this after all other steps, so nothing may be filled below.
        migrationBuilder.DropForeignKey(
            name: "FK_Activities_AspNetUsers_UserId",
            table: "Activities");

        migrationBuilder.DropForeignKey(
            name: "FK_Devices_AspNetUsers_UserId",
            table: "Devices");

        migrationBuilder.DropForeignKey(
            name: "FK_DismissedDuplicates_AspNetUsers_UserId",
            table: "DismissedDuplicates");

        migrationBuilder.DropForeignKey(
            name: "FK_Fields_AspNetUsers_UserId",
            table: "Fields");

        migrationBuilder.DropIndex(
            name: "IX_Activities_UserId_Time",
            table: "Activities");

        migrationBuilder.DropIndex(
            name: "IX_Devices_UserId",
            table: "Devices");

        migrationBuilder.DropColumn(
            name: "UserId",
            table: "Devices");

        migrationBuilder.DropIndex(
            name: "IX_DismissedDuplicates_UserId_FieldId_OtherFieldId",
            table: "DismissedDuplicates");

        migrationBuilder.DropColumn(
            name: "UserId",
            table: "DismissedDuplicates");

        migrationBuilder.DropIndex(
            name: "IX_Fields_UserId_ExternalId",
            table: "Fields");

        migrationBuilder.DropColumn(
            name: "UserId",
            table: "Fields");

        migrationBuilder.AlterColumn<Guid>(
            name: "UserId",
            table: "Activities",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "TEXT");

        migrationBuilder.AlterColumn<Guid>(
            name: "FarmId",
            table: "Activities",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "FarmId",
            table: "Devices",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "FarmId",
            table: "DismissedDuplicates",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "FarmId",
            table: "Fields",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Activities_FarmId_Time",
            table: "Activities",
            columns: new[] { "FarmId", "Time" });

        migrationBuilder.CreateIndex(
            name: "IX_Devices_FarmId",
            table: "Devices",
            column: "FarmId");

        migrationBuilder.CreateIndex(
            name: "IX_DismissedDuplicates_FarmId_FieldId_OtherFieldId",
            table: "DismissedDuplicates",
            columns: new[] { "FarmId", "FieldId", "OtherFieldId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Fields_FarmId_ExternalId",
            table: "Fields",
            columns: new[] { "FarmId", "ExternalId" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Activities_Farms_FarmId",
            table: "Activities",
            column: "FarmId",
            principalTable: "Farms",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Devices_Farms_FarmId",
            table: "Devices",
            column: "FarmId",
            principalTable: "Farms",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DismissedDuplicates_Farms_FarmId",
            table: "DismissedDuplicates",
            column: "FarmId",
            principalTable: "Farms",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Fields_Farms_FarmId",
            table: "Fields",
            column: "FarmId",
            principalTable: "Farms",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("An older version is started with the backup made before the update (OPS-05).");
}
