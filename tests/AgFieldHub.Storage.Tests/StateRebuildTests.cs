using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

public sealed class StateRebuildTests : IAsyncLifetime
{
    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync();

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    [Requirement("VER-04")]
    public async Task Rebuilding_from_the_originals_reproduces_every_stored_state()
    {
        var device = await _context.AddDeviceAsync(await _context.AddUserAsync());
        var externalId = Guid.NewGuid();
        await UploadAsync(device, externalId, "First");
        await UploadAsync(device, externalId, "Second");
        await UploadAsync(device, Guid.NewGuid(), "Other field");

        var report = await CheckAsync();

        Assert.Equal(3, report.CheckedVersions);
        Assert.Empty(report.Differences);
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task A_stored_state_that_differs_from_its_original_is_reported()
    {
        var device = await _context.AddDeviceAsync(await _context.AddUserAsync());
        await UploadAsync(device, Guid.NewGuid(), "Original name");
        Guid versionId;
        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            versionId = (await db.Versions.SingleAsync(TestContext.Current.CancellationToken)).Id;
            await db.Database.ExecuteSqlAsync(
                $"UPDATE Versions SET State = replace(State, 'Original name', 'Changed name')",
                TestContext.Current.CancellationToken);
        }

        var report = await CheckAsync();

        Assert.Equal(versionId, Assert.Single(report.Differences));
    }

    private async Task<RebuildReport> CheckAsync()
    {
        await using var scope = _context.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(TestContext.Current.CancellationToken);
    }

    private async Task UploadAsync(Device device, Guid externalId, string content)
    {
        await using var scope = _context.CreateScope();
        await scope.ServiceProvider.GetRequiredService<FieldOperations>().StoreUploadAsync(
            device, externalId, Encoding.UTF8.GetBytes(content), StorageTestContext.TestFormat.Name, "test-connector", TestContext.Current.CancellationToken);
    }
}
