using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfSettingsStore(AgFieldHubDbContext db) : ISettingsStore
{
    public async Task<ServerSettings> GetAsync(CancellationToken cancellationToken) =>
        await db.ServerSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new ServerSettings();

    public async Task SaveAsync(ServerSettings settings, CancellationToken cancellationToken)
    {
        if (await db.ServerSettings.AnyAsync(cancellationToken))
        {
            db.ServerSettings.Update(settings);
        }
        else
        {
            db.ServerSettings.Add(settings);
        }

        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }
}
