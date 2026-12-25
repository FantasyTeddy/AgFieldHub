using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfSiteTextStore(AgFieldHubDbContext db) : ISiteTextStore
{
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(SiteTextKind kind, CancellationToken cancellationToken) =>
        await db.SiteTexts.AsNoTracking().Where(text => text.Kind == kind)
            .ToDictionaryAsync(text => text.Language, text => text.Text, cancellationToken);

    public async Task<IReadOnlySet<SiteTextKind>> ListKindsAsync(CancellationToken cancellationToken) =>
        (await db.SiteTexts.Select(text => text.Kind).Distinct().ToListAsync(cancellationToken)).ToHashSet();

    public async Task ChangeAsync(SiteTextKind kind, IReadOnlyDictionary<string, string?> changes, CancellationToken cancellationToken)
    {
        var stored = await db.SiteTexts.Where(text => text.Kind == kind).ToListAsync(cancellationToken);
        foreach (var (language, value) in changes)
        {
            var existing = stored.Find(text => text.Language == language);
            if (existing is not null && value is not null)
            {
                existing.Text = value;
            }
            else if (existing is not null)
            {
                db.SiteTexts.Remove(existing);
            }
            else if (value is not null)
            {
                db.SiteTexts.Add(new SiteText { Kind = kind, Language = language, Text = value });
            }
        }

        // One save, so one transaction: never one language new and the other old.
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }
}
