using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261118182040_ReceiptCurrentVersionAndOutdatedParts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AttentionOutdatedParts",
            table: "Receipts",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<Guid>(
            name: "CurrentVersionId",
            table: "Receipts",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NoticeOutdatedParts",
            table: "Receipts",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        // Existing receipts: the version the request created, or else the last version created up to the request. New
        // receipts record the current version directly.
        migrationBuilder.Sql("""
            UPDATE "Receipts" SET "CurrentVersionId" = COALESCE("VersionId", (
                SELECT "v"."Id" FROM "Versions" AS "v"
                WHERE "v"."FieldId" = "Receipts"."FieldId" AND "v"."CreatedAt" <= "Receipts"."ReceivedAt"
                ORDER BY "v"."Number" DESC
                LIMIT 1));
            """);

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_CurrentVersionId",
            table: "Receipts",
            column: "CurrentVersionId");

        migrationBuilder.AddForeignKey(
            name: "FK_Receipts_Versions_CurrentVersionId",
            table: "Receipts",
            column: "CurrentVersionId",
            principalTable: "Versions",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Receipts_Versions_CurrentVersionId",
            table: "Receipts");

        migrationBuilder.DropIndex(
            name: "IX_Receipts_CurrentVersionId",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "AttentionOutdatedParts",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "CurrentVersionId",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "NoticeOutdatedParts",
            table: "Receipts");
    }
}
