using System.Net;
using AgFieldHub.Storage;
using AgFieldHub.Storage.Maintenance;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>The daily cleanup of originals that nothing refers to any more (DEL-03, ADR-0019, architecture section 6.4).</summary>
[Requirement("DEL-03")]
public sealed class OriginalCleanupTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Originals_of_a_permanently_deleted_field_are_removed_unless_another_field_shares_them()
    {
        var shared = AgShareUploads.Field("North", 100);
        var own = AgShareUploads.Field("North", 120);

        // The user's field has two versions; another user uploaded exactly the first one, which is then stored once.
        var user = await factory.AddUserAsync();
        using var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(device, factory.Clock, externalId, shared);
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(device, factory.Clock, externalId, own);
        var other = await factory.AddUserWithDeviceAsync();
        using var otherDevice = factory.CreateClient(other);
        await AgShareUploads.FullUploadAsync(otherDevice, factory.Clock, Guid.NewGuid(), shared);

        var hashes = await HashesAsync(await factory.FarmOfAsync(user.Id));
        var sharedHashes = (await HashesAsync(other.FarmId)).ToHashSet();
        var released = hashes.Except(sharedHashes).ToList();
        Assert.NotEmpty(released);
        Assert.NotEmpty(hashes.Intersect(sharedHashes));
        Assert.All(hashes, hash => Assert.True(File.Exists(OriginalPath(hash))));

        await DeletePermanentlyAsync(user);
        Assert.All(hashes, hash => Assert.True(File.Exists(OriginalPath(hash)), "Permanent deletion leaves files to the cleanup."));

        var removed = await RunCleanupAsync();

        Assert.True(removed >= released.Count);
        Assert.All(released, hash => Assert.False(File.Exists(OriginalPath(hash))));
        Assert.All(sharedHashes, hash => Assert.True(File.Exists(OriginalPath(hash))));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.False(await db.Originals.AnyAsync(original => released.Contains(original.Hash), Cancellation));
        Assert.Equal(sharedHashes.Count, await db.Originals.CountAsync(original => sharedHashes.Contains(original.Hash), Cancellation));

        // The other user's field still downloads.
        using var download = await otherDevice.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
    }

    [Fact]
    public async Task Files_left_by_failed_writes_are_removed_and_recorded_originals_are_kept()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        await AgShareUploads.FullUploadAsync(client, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("Kept", 90));
        var kept = await HashesAsync(device.FarmId);

        // A file whose row was never written, and a temporary file of an interrupted write.
        var orphan = OriginalPath(new string('a', 64));
        Directory.CreateDirectory(Path.GetDirectoryName(orphan)!);
        await File.WriteAllTextAsync(orphan, "orphan", Cancellation);
        var temporary = OriginalPath(new string('b', 64)) + ".0123.tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(temporary)!);
        await File.WriteAllTextAsync(temporary, "partial", Cancellation);

        await RunCleanupAsync();

        Assert.False(File.Exists(orphan));
        Assert.False(File.Exists(temporary));
        Assert.False(Directory.Exists(Path.GetDirectoryName(orphan)));
        Assert.All(kept, hash => Assert.True(File.Exists(OriginalPath(hash))));
    }

    [Fact]
    public async Task An_original_is_kept_while_only_a_version_or_only_a_receipt_refers_to_it()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var externalId = Guid.NewGuid();
        var json = AgShareUploads.Field("Kept", 90);
        await AgShareUploads.FullUploadAsync(client, factory.Clock, externalId, json);
        var versionOriginal = Assert.Single(await HashesAsync(device.FarmId));

        // The same field sent again with different spacing: a new original, recorded by the receipt, but no new version.
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(client, factory.Clock, externalId, json + " ");
        Assert.Single(await HashesAsync(device.FarmId));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var receiptOriginal = await db.Receipts.Where(receipt => receipt.DeviceId == device.DeviceId && receipt.OriginalHash != null && receipt.OriginalHash != versionOriginal)
                .Select(receipt => receipt.OriginalHash!).SingleAsync(Cancellation);

            // Versions from before receipts existed (milestone M1) have no receipt that refers to their original.
            await db.Receipts.Where(receipt => receipt.OriginalHash == versionOriginal).ExecuteDeleteAsync(Cancellation);

            await RunCleanupAsync();

            Assert.True(File.Exists(OriginalPath(versionOriginal)));
            Assert.True(File.Exists(OriginalPath(receiptOriginal)));
        }
    }

    [Fact]
    public async Task The_cleanup_waits_while_a_backup_runs()
    {
        var maintenanceLock = factory.Services.GetRequiredService<MaintenanceLock>();
        Task<int> cleanup;
        using (await maintenanceLock.AcquireAsync(Cancellation))
        {
            cleanup = RunCleanupAsync();
            await Task.Delay(TimeSpan.FromMilliseconds(500), Cancellation);
            Assert.False(cleanup.IsCompleted);
        }

        await cleanup.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
    }

    private async Task<int> RunCleanupAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OriginalCleanup>().RunAsync(Cancellation);
    }

    private async Task<List<string>> HashesAsync(Guid farmId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var fields = db.Fields.Where(field => field.FarmId == farmId).Select(field => field.Id);
        return await db.Versions.Where(version => fields.Contains(version.FieldId) && version.OriginalHash != null)
            .Select(version => version.OriginalHash!).Distinct().ToListAsync(Cancellation);
    }

    private async Task DeletePermanentlyAsync(TestUser user)
    {
        using var browser = await factory.CreateLoggedInClientAsync(user);
        var field = Assert.Single(await browser.GetJsonAsync<FieldDto[]>("/app/api/fields"));
        (await browser.PostAsync($"/app/api/fields/{field.Id}/trash", null)).Dispose();
        var trashed = Assert.Single(await browser.GetJsonAsync<TrashItemDto[]>("/app/api/trash"));
        using var response = await browser.DeleteAsync($"/app/api/fields/{field.Id}?trashedAt={Uri.EscapeDataString(trashed.TrashedAt.ToString("O"))}");
        Assert.True(response.IsSuccessStatusCode);
    }

    private string OriginalPath(string hash) =>
        Path.Combine(factory.DataFolderPath, "originals", hash[..2], hash[2..4], hash);

    private sealed record FieldDto(Guid Id);

    private sealed record TrashItemDto(Guid Id, DateTimeOffset TrashedAt);
}
