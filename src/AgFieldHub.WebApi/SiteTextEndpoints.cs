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
        texts.MapGet("", async Task<Ok<SiteTextOverview>> (
            HttpContext context, ISiteTextStore store, ServerLanguage language) =>
        {
            var kinds = await store.ListKindsAsync(context.RequestAborted);
            return TypedResults.Ok(new SiteTextOverview(
                kinds.Contains(SiteTextKind.PrivacyPolicy),
                kinds.Contains(SiteTextKind.LegalNotice),
                new SiteTextInfo(
                    await store.GetAsync(SiteTextKind.Welcome, context.RequestAborted), await language.GetAsync(context.RequestAborted))));
        });

        texts.MapGet("/{textKind}", async Task<Results<Ok<SiteTextInfo>, NotFound>> (
            SiteTextKind textKind, HttpContext context, ISiteTextStore store, ServerLanguage language) =>
            Enum.IsDefined(textKind)
                ? TypedResults.Ok(new SiteTextInfo(
                    await store.GetAsync(textKind, context.RequestAborted), await language.GetAsync(context.RequestAborted)))
                : TypedResults.NotFound());
    }

    public static void MapSiteTextAdministration(this RouteGroupBuilder admin) =>
        admin.MapPut("/site-texts/{textKind}", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            SiteTextKind textKind, SiteTextRequest request, HttpContext context, SiteTexts texts) =>
        {
            // A number is read as a kind too, whether or not there is one.
            if (!Enum.IsDefined(textKind))
            {
                return TypedResults.NotFound();
            }

            // Without this, a request that leaves out the texts would remove them all.
            if (request.Texts is null)
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest);
            }

            return await texts.SaveAsync(textKind, request.Texts, context.RequestAborted) switch
            {
                SiteTextResult.Saved => TypedResults.NoContent(),
                SiteTextResult.TooLong => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.TextTooLong),
                _ => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest),
            };
        })
            .ProducesProblems(StatusCodes.Status400BadRequest);
}

/// <summary>
/// A text as Markdown, by language, with those that are filled in; and the main language of the server, which is shown to
/// visitors whose own is not filled in.
/// </summary>
public sealed record SiteTextInfo(IReadOnlyDictionary<string, string> Texts, string ServerLanguage);

/// <summary>A text in all its languages. One that is empty or left out is removed.</summary>
public sealed record SiteTextRequest(IReadOnlyDictionary<string, string?>? Texts);

/// <summary>Which legal pages are filled in, and the welcome text of the login page.</summary>
public sealed record SiteTextOverview(bool PrivacyPolicy, bool LegalNotice, SiteTextInfo Welcome);
