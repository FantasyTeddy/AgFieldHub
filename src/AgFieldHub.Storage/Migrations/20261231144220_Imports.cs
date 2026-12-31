using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261231144220_Imports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Import",
            table: "Versions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "FieldCount",
            table: "Activities",
            type: "INTEGER",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Import",
            table: "Versions");

        migrationBuilder.DropColumn(
            name: "FieldCount",
            table: "Activities");
    }
}
