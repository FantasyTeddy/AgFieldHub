using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The operator's texts (ACC-10): read by anyone, also without login, and written by admins.</summary>
internal static class SiteTextEndpoints
{
    public static void MapSiteTextEndpoints(this RouteGroupBuilder api)
    {
        var texts = api.MapGroup("/site-texts").WithTags("Site texts");

        // For the frame of every page: which legal pages there are to link, and the welcome text for the login page.
        texts.MapGet("", async Task<Ok<SiteTextOverview>> (HttpContext context, ISiteTextStore store) =>
        {
            var kinds = await store.ListKindsAsync(context.RequestAborted);
            return TypedResults.Ok(new SiteTextOverview(
                kinds.Contains(SiteTextKind.PrivacyPolicy),
                kinds.Contains(SiteTextKind.LegalNotice),
                SiteTextInfo.From(await store.GetAsync(SiteTextKind.Welcome, context.RequestAborted))));
        });

        texts.MapGet("/{textKind}", async Task<Results<Ok<SiteTextInfo>, NotFound>> (
            SiteTextKind textKind, HttpContext context, ISiteTextStore store) =>
            Enum.IsDefined(textKind)
                ? TypedResults.Ok(SiteTextInfo.From(await store.GetAsync(textKind, context.RequestAborted)))
                : TypedResults.NotFound());
    }

    public static void MapSiteTextAdministration(this RouteGroupBuilder admin) =>
        admin.MapPut("/site-texts/{textKind}", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            SiteTextKind textKind, SiteTextInfo request, HttpContext context, SiteTexts texts) =>
        {
            // A number is read as a kind too, whether or not there is one.
            if (!Enum.IsDefined(textKind))
            {
                return TypedResults.NotFound();
            }

            return await texts.SaveAsync(textKind, request.En, request.De, context.RequestAborted)
                ? TypedResults.NoContent()
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.TextTooLong);
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
}

/// <summary>A text in English and German, as Markdown; null where it is not filled in.</summary>
public sealed record SiteTextInfo(string? En, string? De)
{
    internal static SiteTextInfo From(IReadOnlyDictionary<string, string> texts) =>
        new(texts.GetValueOrDefault(SiteTexts.English), texts.GetValueOrDefault(SiteTexts.German));
}

/// <summary>Which legal pages are filled in, and the welcome text of the login page.</summary>
public sealed record SiteTextOverview(bool PrivacyPolicy, bool LegalNotice, SiteTextInfo Welcome);
