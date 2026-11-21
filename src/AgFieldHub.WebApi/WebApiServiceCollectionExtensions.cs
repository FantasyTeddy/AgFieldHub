using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

public static class WebApiServiceCollectionExtensions
{
    /// <summary>The authentication scheme of the web interface: a cookie that refers to a session on the server.</summary>
    public const string SessionScheme = "AgFieldHubSession";

    /// <summary>The authorisation policy of the web API.</summary>
    public const string Policy = "WebApi";

    /// <summary>The authorisation policy of the admin area (ACC-03, ACC-07): a logged-in admin.</summary>
    public const string AdminPolicy = "Admin";

    /// <summary>A session that is not used for this long ends (ACC-04).</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);

    /// <summary>
    /// The expiry of a session in use is moved forward at most this often, so that not every request writes to the database.
    /// </summary>
    public static readonly TimeSpan SessionRenewalInterval = TimeSpan.FromMinutes(5);

    public static IServiceCollection AddAgFieldHubWebApi(this IServiceCollection services)
    {
        services.AddSingleton<SessionTicketStore>();
        services.AddAuthentication()
            .AddCookie(SessionScheme, options =>
            {
                options.Cookie.Name = "AgFieldHub.Session";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = SessionLifetime;

                // The framework's own sliding expiry renews only after half the lifetime has passed. Sessions are renewed
                // on use instead (RenewOnUse), so that a session ends 30 days after its last use.
                options.SlidingExpiration = false;
                options.Events = new CookieAuthenticationEvents
                {
                    OnValidatePrincipal = RenewOnUse,
                    OnRedirectToLogin = context => SetStatus(context.Response, StatusCodes.Status401Unauthorized),
                    OnRedirectToAccessDenied = context => SetStatus(context.Response, StatusCodes.Status403Forbidden),
                };
            });
        services.AddOptions<CookieAuthenticationOptions>(SessionScheme)
            .Configure<SessionTicketStore>((options, store) => options.SessionStore = store);

        services.AddAuthorizationBuilder()
            .AddPolicy(Policy, policy => policy.AddAuthenticationSchemes(SessionScheme).RequireAuthenticatedUser())
            .AddPolicy(AdminPolicy, policy => policy
                .AddAuthenticationSchemes(SessionScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new AdminRequirement()));
        services.AddScoped<IAuthorizationHandler, AdminRequirementHandler>();

        // Requests that change data must carry a token that only pages of this server can read (ADR-0018).
        services.AddAntiforgery(options =>
        {
            options.HeaderName = Antiforgery.HeaderName;
            options.Cookie.Name = "AgFieldHub.Antiforgery";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });

        services.Configure<JsonOptions>(options =>
        {
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());

            // Numbers are numbers: the web defaults would also accept them as strings, which the web interface never sends,
            // and which would make every number in the generated types a string or a number.
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
        return services;
    }

    private static Task RenewOnUse(CookieValidatePrincipalContext context)
    {
        var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        if (context.Properties.ExpiresUtc is { } expires && expires <= now)
        {
            context.RejectPrincipal();
            return Task.CompletedTask;
        }

        if (context.Properties.IssuedUtc is not { } issued || now - issued >= SessionRenewalInterval)
        {
            context.Properties.IssuedUtc = now;
            context.Properties.ExpiresUtc = now + SessionLifetime;
            context.ShouldRenew = true;
        }

        return Task.CompletedTask;
    }

    private static Task SetStatus(HttpResponse response, int statusCode)
    {
        response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
