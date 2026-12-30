using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>
/// Who did something in the web interface (FRM-07): the name, or the email address of an account without a name. The name is
/// null if the account was deleted.
/// </summary>
public sealed record PersonInfo(string? Name, bool IsYou);

/// <summary>The people in the history of a farm, as the logged-in user sees them.</summary>
internal sealed class People
{
    private readonly IReadOnlyDictionary<Guid, string> _names;
    private readonly Guid _you;

    private People(IReadOnlyDictionary<Guid, string> names, Guid you)
    {
        _names = names;
        _you = you;
    }

    /// <summary>Loads the names of these accounts; null stands for something no person did.</summary>
    public static async Task<People> LoadAsync(HttpContext context, IEnumerable<Guid?> userIds)
    {
        var accounts = context.RequestServices.GetRequiredService<IAccountStore>();
        var names = await accounts.GetNamesAsync([.. userIds.OfType<Guid>().Distinct()], context.RequestAborted);
        return new People(names, WebApiUser.GetUserId(context));
    }

    /// <summary>The person of this account, or null if no person did it.</summary>
    public PersonInfo? Find(Guid? userId) =>
        userId is { } id ? new PersonInfo(_names.GetValueOrDefault(id), id == _you) : null;
}
