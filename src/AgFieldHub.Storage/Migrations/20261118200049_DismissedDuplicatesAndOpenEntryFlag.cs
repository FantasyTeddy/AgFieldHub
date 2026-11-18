using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261118200049_DismissedDuplicatesAndOpenEntryFlag : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "HasOpenEntries",
            table: "Receipts",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        // Existing receipts: open if a notice or an attention entry has parts and no handling.
        migrationBuilder.Sql("""
            UPDATE "Receipts" SET "HasOpenEntries" = 1
            WHERE ("NoticeParts" <> '[]' AND "NoticeHandling" IS NULL)
               OR ("AttentionParts" <> '[]' AND "AttentionHandling" IS NULL);
            """);

        migrationBuilder.CreateTable(
            name: "DismissedDuplicates",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                FieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                OtherFieldId = table.Column<Guid>(type: "TEXT", nullable: false),
                FieldFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                OtherFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                DismissedAt = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DismissedDuplicates", x => x.Id);
                table.ForeignKey(
                    name: "FK_DismissedDuplicates_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DismissedDuplicates_Fields_FieldId",
                    column: x => x.FieldId,
                    principalTable: "Fields",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_DismissedDuplicates_Fields_OtherFieldId",
                    column: x => x.OtherFieldId,
                    principalTable: "Fields",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Receipts_FieldId_HasOpenEntries",
            table: "Receipts",
            columns: new[] { "FieldId", "HasOpenEntries" });

        migrationBuilder.CreateIndex(
            name: "IX_DismissedDuplicates_FieldId",
            table: "DismissedDuplicates",
            column: "FieldId");

        migrationBuilder.CreateIndex(
            name: "IX_DismissedDuplicates_OtherFieldId",
            table: "DismissedDuplicates",
            column: "OtherFieldId");

        migrationBuilder.CreateIndex(
            name: "IX_DismissedDuplicates_UserId_FieldId_OtherFieldId",
            table: "DismissedDuplicates",
            columns: new[] { "UserId", "FieldId", "OtherFieldId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DismissedDuplicates");

        migrationBuilder.DropIndex(
            name: "IX_Receipts_FieldId_HasOpenEntries",
            table: "Receipts");

        migrationBuilder.DropColumn(
            name: "HasOpenEntries",
            table: "Receipts");
    }
}
