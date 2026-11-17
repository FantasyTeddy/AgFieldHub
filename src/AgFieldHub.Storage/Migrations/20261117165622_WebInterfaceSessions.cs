using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261117165622_WebInterfaceSessions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Language",
            table: "AspNetUsers",
            type: "TEXT",
            maxLength: 16,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "UnitSystem",
            table: "AspNetUsers",
            type: "TEXT",
            maxLength: 16,
            nullable: false,
            defaultValue: "Metric");

        migrationBuilder.CreateTable(
            name: "Sessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false),
                Ticket = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Sessions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Sessions_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Sessions_UserId",
            table: "Sessions",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Sessions");

        migrationBuilder.DropColumn(
            name: "Language",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "UnitSystem",
            table: "AspNetUsers");
    }
}
