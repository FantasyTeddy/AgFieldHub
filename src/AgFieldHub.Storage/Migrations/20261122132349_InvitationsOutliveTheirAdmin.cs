using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <inheritdoc />
public partial class _20261122132349_InvitationsOutliveTheirAdmin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Invitations_AspNetUsers_CreatedBy",
            table: "Invitations");

        migrationBuilder.AlterColumn<Guid>(
            name: "CreatedBy",
            table: "Invitations",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "TEXT");

        migrationBuilder.AddForeignKey(
            name: "FK_Invitations_AspNetUsers_CreatedBy",
            table: "Invitations",
            column: "CreatedBy",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Invitations_AspNetUsers_CreatedBy",
            table: "Invitations");

        migrationBuilder.AlterColumn<Guid>(
            name: "CreatedBy",
            table: "Invitations",
            type: "TEXT",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Invitations_AspNetUsers_CreatedBy",
            table: "Invitations",
            column: "CreatedBy",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
