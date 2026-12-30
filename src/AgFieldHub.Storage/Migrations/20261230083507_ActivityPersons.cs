using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFieldHub.Storage.Migrations;

/// <summary>
/// The activity log names the person only for what was done in the web interface. A migration of its own, because the column
/// can be empty only once the previous one has rebuilt the table.
/// </summary>
public partial class _20261230083507_ActivityPersons : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""UPDATE "Activities" SET "UserId" = NULL WHERE "DeviceId" IS NOT NULL;""");

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("An older version is started with the backup made before the update (OPS-05).");
}
