using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>
/// Keeps logins on the server. The cookie holds only the session id, so a session ends when it is removed (ADR-0018).
/// </summary>
internal sealed class SessionTicketStore(IServiceScopeFactory scopes, TimeProvider time) : ITicketStore
{
    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var now = time.GetUtcNow();
        var session = new Session
        {
            Id = Guid.CreateVersion7(now),
            UserId = WebApiUser.GetUserId(ticket.Principal),
            CreatedAt = now,
            ExpiresAt = ticket.Properties.ExpiresUtc ?? now + WebApiServiceCollectionExtensions.SessionLifetime,
            Ticket = TicketSerializer.Default.Serialize(ticket),
        };

        await using var scope = scopes.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionStore>();

        // Each login also clears out sessions that have expired, so that abandoned logins do not stay in the database.
        await sessions.RemoveExpiredAsync(now, CancellationToken.None);
        await sessions.AddAsync(session, CancellationToken.None);
        return session.Id.ToString();
    }

    public async Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        if (!Guid.TryParse(key, out var id))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionStore>();
        var session = await sessions.FindAsync(id, CancellationToken.None);
        if (session is null)
        {
            return;
        }

        // The session would still end with the first user, and not with the one it now logs in.
        if (session.UserId != WebApiUser.GetUserId(ticket.Principal))
        {
            throw new InvalidOperationException("A session cannot be handed over to another user; SessionCookie starts a new one.");
        }

        session.ExpiresAt = ticket.Properties.ExpiresUtc ?? time.GetUtcNow() + WebApiServiceCollectionExtensions.SessionLifetime;
        session.Ticket = TicketSerializer.Default.Serialize(ticket);
        await sessions.UpdateAsync(session, CancellationToken.None);
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!Guid.TryParse(key, out var id))
        {
            return null;
        }

        await using var scope = scopes.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionStore>();
        var session = await sessions.FindAsync(id, CancellationToken.None);
        if (session is null)
        {
            return null;
        }

        if (session.ExpiresAt <= time.GetUtcNow())
        {
            await sessions.RemoveAsync(session.Id, CancellationToken.None);
            return null;
        }

        var ticket = TicketSerializer.Default.Deserialize(session.Ticket);
        if (ticket is not null)
        {
            // The session id lets the server tell this session apart from the user's other sessions.
            ticket.Properties.Items[WebApiUser.SessionIdItem] = session.Id.ToString();
        }

        return ticket;
    }

    public async Task RemoveAsync(string key)
    {
        if (!Guid.TryParse(key, out var id))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISessionStore>().RemoveAsync(id, CancellationToken.None);
    }
}
