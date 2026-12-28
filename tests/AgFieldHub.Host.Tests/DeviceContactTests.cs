using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Every request of a device records when it was last seen. This write waits its turn like all others (ADR-0016). If two
/// writes meet in the database instead, SQLite's library tries again only every 150 ms, without a queue: single requests then
/// took almost as long as AgOpenGPS waits (NFR-03).
/// </summary>
public sealed class DeviceContactTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Recording_a_contact_waits_for_the_write_in_progress()
    {
        var created = await factory.AddUserWithDeviceAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Device device = await db.Devices.AsNoTracking().SingleAsync(candidate => candidate.UserId == created.UserId, Cancellation);
        var devices = scope.ServiceProvider.GetRequiredService<DeviceOperations>();

        Task contact;
        using (await factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            contact = devices.RecordContactAsync(device, Cancellation);
            Assert.False(contact.IsCompleted);
            Assert.Null(await LastSeenAsync());
        }

        await contact;
        Assert.NotNull(await LastSeenAsync());

        async Task<DateTimeOffset?> LastSeenAsync()
        {
            await using var other = factory.Services.CreateAsyncScope();
            return await other.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Devices
                .Where(candidate => candidate.Id == device.Id).Select(candidate => candidate.LastSeenAt).SingleAsync(Cancellation);
        }
    }
}
