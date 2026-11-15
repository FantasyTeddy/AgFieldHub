using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>A write that fails after its changes were saved, but before its transaction was committed, leaves no trace (ADR-0016).</summary>
public sealed class WriteAtomicityTests : IAsyncLifetime
{
    private readonly FailAfterSave _failure = new();
    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() =>
        _context = await StorageTestContext.CreateAsync(services => services.AddSingleton<IInterceptor>(_failure));

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    [Requirement("NFR-02")]
    public async Task A_failed_write_changes_nothing_in_the_database()
    {
        var device = await _context.AddDeviceAsync(await _context.AddUserAsync());
        var externalId = Guid.NewGuid();
        await UploadAsync(device, externalId, "First");
        var before = await SnapshotAsync();

        _failure.Armed = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => UploadAsync(device, externalId, "Second"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => UploadAsync(device, Guid.NewGuid(), "Other field"));
        _failure.Armed = false;

        Assert.Equal(before, await SnapshotAsync());
        Assert.Equal(WriteResult.Updated, await UploadAsync(device, externalId, "Second"));
    }

    private async Task<WriteResult> UploadAsync(Device device, Guid externalId, string content)
    {
        await using var scope = _context.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<FieldOperations>().StoreUploadAsync(
            device, externalId, Encoding.UTF8.GetBytes(content), StorageTestContext.TestFormat.Name, "test-connector", TestContext.Current.CancellationToken);
    }

    /// <summary>The number of rows in each table that a write touches, and the current version of every field.</summary>
    private async Task<string> SnapshotAsync()
    {
        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var cancellation = TestContext.Current.CancellationToken;
        var currentVersions = string.Join(",", await db.Fields.OrderBy(f => f.Id).Select(f => f.CurrentVersionId).ToListAsync(cancellation));
        return $"{await db.Fields.CountAsync(cancellation)} {await db.Versions.CountAsync(cancellation)} {await db.Originals.CountAsync(cancellation)} "
            + $"{await db.DeviceBases.CountAsync(cancellation)} {await db.Activities.CountAsync(cancellation)} {currentVersions}";
    }

    /// <summary>Fails a write after its changes were saved to the database, but before the transaction is committed.</summary>
    private sealed class FailAfterSave : SaveChangesInterceptor
    {
        public bool Armed { get; set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
            Armed ? throw new InvalidOperationException("Simulated failure after saving.") : ValueTask.FromResult(result);
    }
}
