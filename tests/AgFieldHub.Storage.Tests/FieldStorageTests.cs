using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

public sealed class FieldStorageTests : IAsyncLifetime
{
    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync();

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    [Requirement("VER-02")]
    public async Task Every_upload_creates_a_new_version_with_its_origin()
    {
        var userId = await _context.AddUserAsync();
        var device = await _context.AddDeviceAsync(userId);
        var externalId = Guid.NewGuid();

        Assert.Equal(UploadResult.Created, await UploadAsync(device, externalId, "First"));
        Assert.Equal(UploadResult.Updated, await UploadAsync(device, externalId, "Second"));

        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var field = await db.Fields.SingleAsync(TestContext.Current.CancellationToken);
        var versions = await db.Versions.OrderBy(v => v.Number).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Collection(
            versions,
            first =>
            {
                Assert.Equal(1, first.Number);
                Assert.Null(first.PredecessorId);
                Assert.Equal("First", first.State.Name);
            },
            second =>
            {
                Assert.Equal(2, second.Number);
                Assert.Equal(versions[0].Id, second.PredecessorId);
                Assert.Equal("Second", second.State.Name);
            });
        Assert.All(versions, version =>
        {
            Assert.Equal(device.Id, version.DeviceId);
            Assert.Equal("test-connector", version.Connector);
            Assert.Equal(VersionKind.Upload, version.Kind);
        });
        Assert.Equal(versions[1].Id, field.CurrentVersionId);
        Assert.Equal("Second", field.Name);
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task Originals_are_stored_unchanged_and_only_once()
    {
        var userId = await _context.AddUserAsync();
        var device = await _context.AddDeviceAsync(userId);

        await UploadAsync(device, Guid.NewGuid(), "Same content");
        await UploadAsync(device, Guid.NewGuid(), "Same content");

        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var original = await db.Originals.SingleAsync(TestContext.Current.CancellationToken);
        var hash = ContentHash.Compute(Encoding.UTF8.GetBytes("Same content"));

        Assert.Equal(hash, original.Hash);
        Assert.Equal(StorageTestContext.TestFormat.Name, original.Format);
        var file = Path.Combine(_context.DataFolder.OriginalsFolder, hash[..2], hash[2..4], hash);
        Assert.Equal("Same content", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(_context.DataFolder.OriginalsFolder, "*", SearchOption.AllDirectories));
    }

    [Fact]
    [Requirement("VER-01")]
    public async Task The_same_external_id_from_two_users_creates_two_fields()
    {
        var firstDevice = await _context.AddDeviceAsync(await _context.AddUserAsync());
        var secondDevice = await _context.AddDeviceAsync(await _context.AddUserAsync());
        var externalId = Guid.NewGuid();

        Assert.Equal(UploadResult.Created, await UploadAsync(firstDevice, externalId, "Field of the first user"));
        Assert.Equal(UploadResult.Created, await UploadAsync(secondDevice, externalId, "Field of the second user"));

        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var fields = await db.Fields.OrderBy(f => f.Name).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, fields.Count);
        Assert.Equal(firstDevice.UserId, fields[0].UserId);
        Assert.Equal(secondDevice.UserId, fields[1].UserId);
    }

    private async Task<UploadResult> UploadAsync(Device device, Guid externalId, string content)
    {
        await using var scope = _context.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<FieldOperations>().StoreUploadAsync(
            device,
            externalId,
            Encoding.UTF8.GetBytes(content),
            StorageTestContext.TestFormat.Name,
            "test-connector",
            TestContext.Current.CancellationToken);
    }
}
