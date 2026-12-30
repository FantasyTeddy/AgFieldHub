using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261230123436_FarmInvitations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "OwnersInviteNewAccounts",
            table: "ServerSettings",
            type: "INTEGER",
            nullable: false,
            // On for servers whose settings were saved before, as for new ones.
            defaultValue: true);

        migrationBuilder.CreateTable(
            name: "FarmInvitations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                FarmId = table.Column<Guid>(type: "TEXT", nullable: false),
                Email = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                NormalizedEmail = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Role = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                TokenHash = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                ExpiresAt = table.Column<long>(type: "INTEGER", nullable: false),
                CreatedBy = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FarmInvitations", x => x.Id);
                table.ForeignKey(
                    name: "FK_FarmInvitations_AspNetUsers_CreatedBy",
                    column: x => x.CreatedBy,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FarmInvitations_Farms_FarmId",
                    column: x => x.FarmId,
                    principalTable: "Farms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_FarmInvitations_CreatedBy",
            table: "FarmInvitations",
            column: "CreatedBy");

        migrationBuilder.CreateIndex(
            name: "IX_FarmInvitations_FarmId_NormalizedEmail",
            table: "FarmInvitations",
            columns: new[] { "FarmId", "NormalizedEmail" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FarmInvitations_TokenHash",
            table: "FarmInvitations",
            column: "TokenHash",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FarmInvitations");

        migrationBuilder.DropColumn(
            name: "OwnersInviteNewAccounts",
            table: "ServerSettings");
    }
}
