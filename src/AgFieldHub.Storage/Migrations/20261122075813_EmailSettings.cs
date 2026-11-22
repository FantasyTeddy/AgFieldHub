using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261122075813_EmailSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SenderAddress",
            table: "ServerSettings",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SenderName",
            table: "ServerSettings",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SmtpHost",
            table: "ServerSettings",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SmtpPasswordProtected",
            table: "ServerSettings",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "SmtpPort",
            table: "ServerSettings",
            type: "INTEGER",
            nullable: false,
            defaultValue: 587);

        migrationBuilder.AddColumn<string>(
            name: "SmtpSecurity",
            table: "ServerSettings",
            type: "TEXT",
            maxLength: 16,
            nullable: false,
            defaultValue: "StartTls");

        migrationBuilder.AddColumn<string>(
            name: "SmtpUser",
            table: "ServerSettings",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SenderAddress",
            table: "ServerSettings");

        migrationBuilder.DropColumn(
            name: "SenderName",
            table: "ServerSettings");

        migrationBuilder.DropColumn(
            name: "SmtpHost",
            table: "ServerSettings");

        migrationBuilder.DropColumn(
            name: "SmtpPasswordProtected",
            table: "ServerSettings");

        migrationBuilder.DropColumn(
            name: "SmtpPort",
            table: "ServerSettings");

        migrationBuilder.DropColumn(
            name: "SmtpSecurity",
            table: "ServerSettings");

        migrationBuilder.DropColumn(
            name: "SmtpUser",
            table: "ServerSettings");
    }
}
