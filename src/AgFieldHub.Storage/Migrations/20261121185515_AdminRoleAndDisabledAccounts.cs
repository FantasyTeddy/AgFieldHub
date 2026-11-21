using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261121185515_AdminRoleAndDisabledAccounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "DisabledAt",
            table: "AspNetUsers",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "IsAdmin",
            table: "AspNetUsers",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        // Accounts made before roles existed (by command, until 1.0) need an admin: the oldest account becomes one. Ids are
        // version 7 GUIDs, stored as text, so their order is the order of creation.
        migrationBuilder.Sql("UPDATE AspNetUsers SET IsAdmin = 1 WHERE Id = (SELECT Id FROM AspNetUsers ORDER BY Id LIMIT 1);");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DisabledAt",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "IsAdmin",
            table: "AspNetUsers");
    }
}
