using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The settings of the logged-in user's account (UI-09).</summary>
internal static class AccountEndpoints
{
    public static void MapAccountEndpoints(this RouteGroupBuilder api)
    {
        var account = api.MapGroup("/account").WithTags("Account");

        // Language, unit system and colour scheme (LANG-01, LANG-03, UI-09).
        account.MapPut("/preferences", async Task<Results<Ok<AccountInfo>, JsonHttpResult<ApiError>, NotFound>> (
            PreferencesRequest request, HttpContext context, IAccountStore accounts) =>
        {
            if ((request.Language is not null && !Languages.IsSupported(request.Language)) || !Enum.IsDefined(request.UnitSystem)
                || !Enum.IsDefined(request.ColorScheme))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            var updated = await accounts.SetPreferencesAsync(
                WebApiUser.GetUserId(context),
                new Preferences(request.Language, request.UnitSystem, request.ColorScheme),
                context.RequestAborted);
            return updated is null ? TypedResults.NotFound() : TypedResults.Ok(AccountInfo.From(updated));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
    }
}

/// <summary>The display preferences. A null language keeps it unchosen, so that the browser's language is used.</summary>
public sealed record PreferencesRequest(string? Language, UnitSystem UnitSystem, ColorScheme ColorScheme);
