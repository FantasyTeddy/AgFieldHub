using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>
/// The farm in the address of a request of the web interface, and the logged-in user as its member (FRM-01). Every endpoint
/// for fields and devices is behind <see cref="RequireAsync"/>.
/// </summary>
internal static class WebApiFarm
{
    /// <summary>The start of the addresses in a farm.</summary>
    public const string Path = "/farms/{farmId:guid}";

    /// <summary>
    /// Refuses the request with 404 if the user is not a member of the farm: the answer does not tell whether the farm exists.
    /// </summary>
    public static async ValueTask<object?> RequireAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var farms = context.RequestServices.GetRequiredService<IFarmStore>();
        var farmId = Guid.Parse((string)context.GetRouteValue("farmId")!);
        if (await farms.FindAccessAsync(farmId, WebApiUser.GetUserId(context), context.RequestAborted) is not { } access)
        {
            return TypedResults.NotFound();
        }

        context.Items[typeof(FarmAccess)] = access;
        // The addresses that delete the farm and cancel that check a locked farm by themselves.
        context.RequestServices.GetRequiredService<FarmWriteLock>().Access = access;
        try
        {
            return await next(invocation);
        }
        catch (FarmAccessLostException lost)
        {
            return lost.Now switch
            {
                null => TypedResults.NotFound(),
                { Locked: true } => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FarmLocked),
                _ => Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired),
            };
        }
    }

    /// <summary>
    /// Refuses the request with 409 while the farm is to be deleted (FRM-08). It runs after <see cref="RequireAsync"/>; only the
    /// addresses that delete the farm and cancel that are not behind it.
    /// </summary>
    public static async ValueTask<object?> RefuseLockedAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next) =>
        GetAccess(invocation.HttpContext).Locked
            ? Problems.Create(StatusCodes.Status409Conflict, ProblemCode.FarmLocked)
            : await next(invocation);

    /// <summary>
    /// Refuses the request with 403 if the user is not an owner of the farm (FRM-02). It runs after <see cref="RequireAsync"/>:
    /// only members learn that the farm exists.
    /// </summary>
    public static async ValueTask<object?> RequireOwnerAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        invocation.HttpContext.RequestServices.GetRequiredService<FarmWriteLock>().OwnersOnly = true;
        return GetAccess(invocation.HttpContext).Role == FarmRole.Owner
            ? await next(invocation)
            : Problems.Create(StatusCodes.Status403Forbidden, ProblemCode.OwnerRequired);
    }

    /// <summary>The user as a member of the farm, for what they change.</summary>
    public static FarmAccess GetAccess(HttpContext context) =>
        context.Items[typeof(FarmAccess)] as FarmAccess
            ?? throw new InvalidOperationException("The endpoint is not behind the check of the farm.");

    public static Guid GetId(HttpContext context) => GetAccess(context).FarmId;
}
