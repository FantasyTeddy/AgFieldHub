using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>The API of the web interface, under <c>/app/api/</c> (ADR-0017).</summary>
public static class WebApiEndpoints
{
    public const string PathPrefix = "/app/api";

    public static IEndpointRouteBuilder MapAgFieldHubWebApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup(PathPrefix).AddEndpointFilter(Antiforgery.ValidateAsync);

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
        authorised.MapDeviceEndpoints();
        authorised.MapFieldEndpoints();
        authorised.MapFieldActionEndpoints();
        authorised.MapConflictEndpoints();
        authorised.MapEntryEndpoints();
        authorised.MapTrashEndpoints();
        authorised.MapDashboardEndpoints();
        authorised.MapAttentionEndpoints();
        authorised.MapAdminEndpoints();

        return app;
    }
}
