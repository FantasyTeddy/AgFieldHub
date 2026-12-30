using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

/// <summary>Creates accounts. Every way to create one uses this, so that no account is left without a farm (FRM-01).</summary>
public sealed class NewAccounts(UserManager<AgFieldHubUser> users, AgFieldHubDbContext db, TimeProvider time)
{
    /// <summary>Creates the account together with a farm it owns, or neither if the address or the password is not accepted.</summary>
    public async Task<IdentityResult> CreateAsync(AgFieldHubUser user, string password)
    {
        ArgumentNullException.ThrowIfNull(user);

        // Added first, so that Identity saves them together with the account in one step. A transaction around the creation would
        // keep the database locked while the password is hashed, which is slow on purpose, and hold up the uploads of devices.
        var (farm, owner) = Farm.CreateFor(user.Id, time.GetUtcNow());
        db.Farms.Add(farm);
        db.FarmMembers.Add(owner);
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
                db.Entry(owner).State = EntityState.Detached;
                db.Entry(farm).State = EntityState.Detached;
            }
        }
    }
}
