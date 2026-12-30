using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261230131501_FarmDeletion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "DeletedBy",
            table: "Farms",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "DeletedWithAccount",
            table: "Farms",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "DeletionDueAt",
            table: "Farms",
            type: "INTEGER",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DeletedBy",
            table: "Farms");

        migrationBuilder.DropColumn(
            name: "DeletedWithAccount",
            table: "Farms");

        migrationBuilder.DropColumn(
            name: "DeletionDueAt",
            table: "Farms");
    }
}
