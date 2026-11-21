using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace AgFieldHub.WebApi;

/// <summary>The user is an admin. Checked against the account on every request, so that a role taken away counts at once.</summary>
internal sealed class AdminRequirement : IAuthorizationRequirement;

internal sealed class AdminRequirementHandler(IAccountStore accounts) : AuthorizationHandler<AdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && await accounts.FindAsync(WebApiUser.GetUserId(context.User), (context.Resource as HttpContext)?.RequestAborted ?? default) is { IsAdmin: true })
        {
            context.Succeed(requirement);
        }
    }
}
