using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>
/// The farm a request of the web interface works in, and the logged-in user as its member (FRM-01). Every endpoint for fields
/// and devices is behind <see cref="RequireAsync"/>.
/// </summary>
internal static class WebApiFarm
{
    /// <summary>Refuses the request with 404 if the user is in no farm.</summary>
    public static async ValueTask<object?> RequireAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var farms = context.RequestServices.GetRequiredService<IFarmStore>();
        if (await farms.FindFirstAccessAsync(WebApiUser.GetUserId(context), context.RequestAborted) is not { } access)
        {
            return TypedResults.NotFound();
        }

        context.Items[typeof(FarmAccess)] = access;
        return await next(invocation);
    }

    /// <summary>The user as a member of the farm, for what they change.</summary>
    public static FarmAccess GetAccess(HttpContext context) =>
        context.Items[typeof(FarmAccess)] as FarmAccess
            ?? throw new InvalidOperationException("The endpoint is not behind the check of the farm.");

    public static Guid GetId(HttpContext context) => GetAccess(context).FarmId;
}
