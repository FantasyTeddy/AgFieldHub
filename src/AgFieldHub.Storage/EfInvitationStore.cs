using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfInvitationStore(AgFieldHubDbContext db) : IInvitationStore
{
    public async Task<IReadOnlyList<Invitation>> ListAsync(string? search, CancellationToken cancellationToken)
    {
        var matching = db.Invitations.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = Invitation.Normalize(search);
            matching = matching.Where(invitation => invitation.NormalizedEmail.Contains(normalized));
        }

        return await matching.OrderByDescending(invitation => invitation.Id).ToListAsync(cancellationToken);
    }

    public Task<Invitation?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Invitations.SingleOrDefaultAsync(invitation => invitation.Id == id, cancellationToken);

    public Task<Invitation?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = Invitation.Normalize(email);
        return db.Invitations.SingleOrDefaultAsync(invitation => invitation.NormalizedEmail == normalized, cancellationToken);
    }

    public Task<Invitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.Invitations.SingleOrDefaultAsync(invitation => invitation.TokenHash == tokenHash, cancellationToken);

    public void Add(Invitation invitation) => db.Invitations.Add(invitation);

    public void Remove(Invitation invitation) => db.Invitations.Remove(invitation);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
