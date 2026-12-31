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
        var api = app.MapGroup(PathPrefix).AddEndpointFilter(Antiforgery.ValidateAsync).WithMetadata(new BodySizeLimit(MaximumBodySize));

        // Reachable without login.
        api.MapSessionEndpoints();
        api.MapSetupEndpoints();
        api.MapPasswordResetEndpoints();
        api.MapInvitationEndpoints();
        api.MapRegistrationEndpoints();
        api.MapSiteTextEndpoints();

        // Everything else requires a login.
        var loggedIn = api.MapGroup("").RequireAuthorization(WebApiServiceCollectionExtensions.Policy);
        loggedIn.MapAccountNameEndpoint();

        // And everything but entering the name requires that the account has one.
        var authorised = loggedIn.MapGroup("").AddEndpointFilter(WebApiUser.RequireNameAsync);
        authorised.MapAccountEndpoints();
        authorised.MapFarmListEndpoints();
        authorised.MapJoinEndpoint();
        authorised.MapAttentionEndpoints();

        // Fields and devices belong to a farm, which is part of the address, so that browser tabs can show different ones.
        var anyFarm = authorised.MapGroup(WebApiFarm.Path).AddEndpointFilter(WebApiFarm.RequireAsync);
        anyFarm.MapFarmDeletionEndpoints();

        // Nothing else in a farm can be opened while it is to be deleted.
        var farm = anyFarm.MapGroup("").AddEndpointFilter(WebApiFarm.RefuseLockedAsync);
        farm.MapFarmEndpoints();
        farm.MapFarmInvitationEndpoints();
        farm.MapDeviceEndpoints();
        farm.MapFieldEndpoints();
        farm.MapFieldActionEndpoints();
        farm.MapImportEndpoints();
        farm.MapConflictEndpoints();
        farm.MapEntryEndpoints();
        farm.MapTrashEndpoints();
        farm.MapDashboardEndpoints();

        authorised.MapAdminEndpoints();

        return app;
    }

    internal sealed class BodySizeLimit(long maximum) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => maximum;
    }
}
