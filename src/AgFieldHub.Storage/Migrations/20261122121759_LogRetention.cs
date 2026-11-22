using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261122121759_LogRetention : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "LogRetentionDays",
            table: "ServerSettings",
            type: "INTEGER",
            nullable: false,
            // An existing settings row gets the default period (NFR-12), not 0 days.
            defaultValue: 7);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LogRetentionDays",
            table: "ServerSettings");
    }
}
