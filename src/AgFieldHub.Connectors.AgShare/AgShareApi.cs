using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Connectors.AgShare;

/// <summary>
/// The AgShare-compatible API (ADR-0007), as described in docs/agopengps/agshare-protocol.md. The connector passes
/// request bodies on unchanged and reads only the field id from the path (ADR-0006).
/// </summary>
public static class AgShareApi
{
    /// <summary>The connector name recorded with each version.</summary>
    public const string ConnectorName = "agshare";

    private const string Policy = "AgShare";
    private const string JsonContentType = "application/json; charset=utf-8";

    public static IServiceCollection AddAgShareConnector(this IServiceCollection services)
    {
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        services.AddAuthorizationBuilder()
            .AddPolicy(Policy, policy => policy
                .AddAuthenticationSchemes(ApiKeyAuthenticationHandler.SchemeName)
                .RequireAuthenticatedUser());
        return services;
    }

    public static IEndpointRouteBuilder MapAgShareApi(this IEndpointRouteBuilder app)
    {
        var fields = app.MapGroup("/api/fields").RequireAuthorization(Policy);

        // Endpoint 1: the user's fields. Also used by clients as the connection test (API-02).
        fields.MapGet("", async (HttpContext context, FieldOperations operations) =>
        {
            var device = GetDevice(context);
            var json = await operations.ListFieldsAsync(device.UserId, FormatNames.AgShare, context.RequestAborted);
            return Results.Bytes(json, JsonContentType);
        });

        // Endpoint 2: the current version of a field (API-03).
        fields.MapGet("{id:guid}", async (Guid id, HttpContext context, FieldOperations operations) =>
        {
            var device = GetDevice(context);
            var json = await operations.GetFieldAsync(device.UserId, id, FormatNames.AgShare, context.RequestAborted);
            return json is null ? Results.NotFound() : Results.Bytes(json, JsonContentType);
        });

        // Endpoint 3: a full upload, which creates the field or stores a new version (API-04).
        fields.MapPut("{id:guid}", async (Guid id, HttpContext context, FieldOperations operations) =>
        {
            var device = GetDevice(context);
            var body = await ReadBodyAsync(context.Request);
            try
            {
                var result = await operations.StoreUploadAsync(
                    device, id, body, FormatNames.AgShareUpload, ConnectorName, context.RequestAborted);
                return result == UploadResult.Created ? Results.Created() : Results.Ok();
            }
            catch (InvalidFieldDataException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        });

        return app;
    }

    private static Device GetDevice(HttpContext context) =>
        context.Items[typeof(Device)] as Device
        ?? throw new InvalidOperationException("The request was not authenticated by the AgShare API key handler.");

    private static async Task<byte[]> ReadBodyAsync(HttpRequest request)
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, request.HttpContext.RequestAborted);
        return buffer.ToArray();
    }
}
