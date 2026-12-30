using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

/// <summary>Creates accounts. Every way to create one uses this, so that no new account is without a farm (FRM-01).</summary>
public sealed class NewAccounts(UserManager<AgFieldHubUser> users, AgFieldHubDbContext db, TimeProvider time)
{
    /// <summary>
    /// Creates the account together with a farm it owns, or as a member of the farm whose invitation it uses up (FRM-03); nothing if the address or the
    /// password is not accepted.
    /// </summary>
    public async Task<IdentityResult> CreateAsync(AgFieldHubUser user, string password, FarmInvitation? joins = null)
    {
        ArgumentNullException.ThrowIfNull(user);

        // Added first, so that Identity saves them together with the account in one step. A transaction around the creation would
        // keep the database locked while the password is hashed, which is slow on purpose, and hold up the uploads of devices.
        var now = time.GetUtcNow();
        Farm? farm = null;
        FarmMember member;
        if (joins is not null)
        {
            member = new FarmMember { FarmId = joins.FarmId, UserId = user.Id, Role = joins.Role, JoinedAt = now };
            db.FarmInvitations.Remove(joins);
        }
        else
        {
            (farm, member) = Farm.CreateFor(user.Id, now);
            db.Farms.Add(farm);
        }

        db.FarmMembers.Add(member);
        var created = false;
        try
        {
            var result = await users.CreateAsync(user, password);
            created = result.Succeeded;
            return result;
        }
        finally
        {
            if (!created)
            {
                db.Entry(member).State = EntityState.Detached;
                if (farm is not null)
                {
                    db.Entry(farm).State = EntityState.Detached;
                }

                if (joins is not null)
                {
                    db.Entry(joins).State = EntityState.Unchanged;
                }
            }
        }
    }
}
