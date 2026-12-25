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

    public async Task ReplaceAsync(SiteTextKind kind, IReadOnlyDictionary<string, string> texts, CancellationToken cancellationToken)
    {
        var stored = await db.SiteTexts.Where(text => text.Kind == kind).ToListAsync(cancellationToken);
        db.SiteTexts.RemoveRange(stored.Where(text => !texts.ContainsKey(text.Language)));
        foreach (var (language, value) in texts)
        {
            if (stored.Find(text => text.Language == language) is { } existing)
            {
                existing.Text = value;
            }
            else
            {
                db.SiteTexts.Add(new SiteText { Kind = kind, Language = language, Text = value });
            }
        }

        // One save, so one transaction: never one language new and the other old.
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }
}
