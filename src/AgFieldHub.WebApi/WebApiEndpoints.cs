using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The API of the web interface, under <c>/app/api/</c> (ADR-0017).</summary>
public static class WebApiEndpoints
{
    public const string PathPrefix = "/app/api";

    /// <summary>
    /// The largest request body in bytes. The longest is a text of the operator, with up to 50,000 characters. Some requests
    /// need no login, so the server's default of 30 MB would let anyone fill its memory.
    /// </summary>
    public const long MaximumBodySize = 1_000_000;

    public static IEndpointRouteBuilder MapAgFieldHubWebApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup(PathPrefix).AddEndpointFilter(Antiforgery.ValidateAsync).WithMetadata(new BodySizeLimit());

        // Reachable without login.
        api.MapSessionEndpoints();
        api.MapSetupEndpoints();
        api.MapPasswordResetEndpoints();
        api.MapInvitationEndpoints();
        api.MapRegistrationEndpoints();
        api.MapSiteTextEndpoints();

        // Everything else requires a login.
        var authorised = api.MapGroup("").RequireAuthorization(WebApiServiceCollectionExtensions.Policy);
        authorised.MapAccountEndpoints();

        // Fields and devices belong to a farm.
        var farm = authorised.MapGroup("").AddEndpointFilter(WebApiFarm.RequireAsync);
        farm.MapDeviceEndpoints();
        farm.MapFieldEndpoints();
        farm.MapFieldActionEndpoints();
        farm.MapConflictEndpoints();
        farm.MapEntryEndpoints();
        farm.MapTrashEndpoints();
        farm.MapDashboardEndpoints();
        farm.MapAttentionEndpoints();

        authorised.MapAdminEndpoints();

        return app;
    }

    private sealed class BodySizeLimit : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => MaximumBodySize;
    }
}
