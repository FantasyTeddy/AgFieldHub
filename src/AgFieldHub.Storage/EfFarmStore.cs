using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfFarmStore(AgFieldHubDbContext db) : IFarmStore
{
    public Task<FarmAccess?> FindFirstAccessAsync(Guid userId, CancellationToken cancellationToken) =>
        db.FarmMembers.AsNoTracking()
            .Where(member => member.UserId == userId)
            .OrderBy(member => member.JoinedAt)
            .ThenBy(member => member.FarmId)
            .Select(member => new FarmAccess(member.FarmId, member.UserId, member.Role))
            .FirstOrDefaultAsync(cancellationToken);
}
