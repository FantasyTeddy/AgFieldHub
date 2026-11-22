using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfSessionStore(AgFieldHubDbContext db) : ISessionStore
{
    /// <remarks>
    /// A session of a disabled account, or of one to be deleted, is not found. Disabling and asking for the deletion remove
    /// the sessions; this also covers a login that was checking the password at that moment (ACC-07, ACC-09).
    /// </remarks>
    public Task<Session?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Sessions.AsNoTracking().SingleOrDefaultAsync(
            session => session.Id == id && db.Users.Any(user => user.Id == session.UserId && user.DisabledAt == null && user.DeletionDueAt == null),
            cancellationToken);

    public async Task AddAsync(Session session, CancellationToken cancellationToken)
    {
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task UpdateAsync(Session session, CancellationToken cancellationToken) =>
        db.Sessions.Where(stored => stored.Id == session.Id).ExecuteUpdateAsync(
            setters => setters.SetProperty(s => s.ExpiresAt, session.ExpiresAt).SetProperty(s => s.Ticket, session.Ticket),
            cancellationToken);

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken) =>
        db.Sessions.Where(session => session.Id == id).ExecuteDeleteAsync(cancellationToken);

    public Task RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Sessions.Where(session => session.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

    public Task RemoveAllOfUserAsync(Guid userId, Guid? except, CancellationToken cancellationToken) =>
        db.Sessions.Where(session => session.UserId == userId && session.Id != except).ExecuteDeleteAsync(cancellationToken);
}
