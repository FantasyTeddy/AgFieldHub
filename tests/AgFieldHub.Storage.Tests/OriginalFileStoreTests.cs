using System.Text;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Storage.Tests;

public sealed class OriginalFileStoreTests : IDisposable
{
    private readonly DataFolder _dataFolder = new(Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N")));

    public OriginalFileStoreTests() => _dataFolder.Create();

    [Fact]
    public async Task Replaces_an_incomplete_file_left_over_from_a_failure()
    {
        var store = new OriginalFileStore(_dataFolder);
        var content = Encoding.UTF8.GetBytes("complete content");
        var hash = ContentHash.Compute(content);
        var path = Path.Combine(_dataFolder.OriginalsFolder, hash[..2], hash[2..4], hash);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, [], TestContext.Current.CancellationToken);

        await store.StoreAsync(hash, content, TestContext.Current.CancellationToken);

        Assert.Equal(content, await store.ReadAsync(hash, TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(_dataFolder.OriginalsFolder, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Storing_the_same_content_twice_keeps_one_file()
    {
        var store = new OriginalFileStore(_dataFolder);
        var content = Encoding.UTF8.GetBytes("same content");
        var hash = ContentHash.Compute(content);

        await store.StoreAsync(hash, content, TestContext.Current.CancellationToken);
        await store.StoreAsync(hash, content, TestContext.Current.CancellationToken);

        Assert.Equal(content, await store.ReadAsync(hash, TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(_dataFolder.OriginalsFolder, "*", SearchOption.AllDirectories));
    }

    public void Dispose() => Directory.Delete(_dataFolder.Path, recursive: true);
}
