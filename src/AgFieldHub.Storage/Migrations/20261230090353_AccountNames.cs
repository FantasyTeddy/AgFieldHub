using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261230090353_AccountNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Name",
            table: "AspNetUsers",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NormalizedName",
            table: "AspNetUsers",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Name",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "NormalizedName",
            table: "AspNetUsers");
    }
}
