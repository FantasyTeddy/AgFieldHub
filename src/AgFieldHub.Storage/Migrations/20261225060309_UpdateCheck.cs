using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261225060309_UpdateCheck : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "UpdateCheckEnabled",
            table: "ServerSettings",
            type: "INTEGER",
            nullable: false,
            // On for servers whose settings were saved before, as for new ones.
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "UpdateCheckEnabled",
            table: "ServerSettings");
    }
}
