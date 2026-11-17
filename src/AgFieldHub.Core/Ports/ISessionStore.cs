using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Login sessions of the web interface (ADR-0018).</summary>
public interface ISessionStore
{
    Task<Session?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Session session, CancellationToken cancellationToken);

    Task UpdateAsync(Session session, CancellationToken cancellationToken);

    Task RemoveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Deletes all sessions that expired before the given time.</summary>
    Task RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ends all sessions of a user, except the one given.</summary>
    Task RemoveAllOfUserAsync(Guid userId, Guid? except, CancellationToken cancellationToken);
}
