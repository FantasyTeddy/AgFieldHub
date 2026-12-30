using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>On servers whose settings were saved before owners could invite, they can bring in new people, as on new ones (ACC-02).</summary>
public sealed class FarmInvitationsMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261230090353_AccountNames";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Existing_settings_let_owners_bring_in_new_people()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _context.DataFolder.Create();
        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration, cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO ServerSettings (Id, RegistrationOpen, SmtpPort, SmtpSecurity) VALUES (1, 0, 587, 'StartTls')",
                cancellation);
        }

        await _context.InitializeAsync();

        await using (var scope = _context.CreateScope())
        {
            var settings = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().ServerSettings.SingleAsync(cancellation);
            Assert.True(settings.OwnersInviteNewAccounts);
        }
    }
}
