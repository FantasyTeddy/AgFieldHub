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
        services.AddSingleton<RejectedRequests>();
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

        // Endpoint 1: the fields of the device's farm. Also used by clients as the connection test (API-02).
        fields.MapGet("", async (HttpContext context, FieldOperations operations) =>
        {
            var device = GetDevice(context);
            var json = await operations.ListFieldsAsync(device, FormatNames.AgShare, context.RequestAborted);
            return Results.Bytes(json, JsonContentType);
        });

        // Endpoint 2: the current version of a field (API-03).
        fields.MapGet("{id:guid}", async (Guid id, HttpContext context, FieldOperations operations) =>
        {
            var device = GetDevice(context);
            var json = await operations.GetFieldAsync(device, id, FormatNames.AgShare, context.RequestAborted);
            return json is null ? Results.NotFound() : Results.Bytes(json, JsonContentType);
        });

        // Endpoint 3: a full upload, which creates the field or stores a new version (API-04).
        fields.MapPut("{id:guid}", (Guid id, HttpContext context, FieldOperations operations) =>
            ReceiveAsync(context, (device, body, cancellation) =>
                operations.StoreUploadAsync(device, id, body, FormatNames.AgShareUpload, ConnectorName, cancellation)));

        // Endpoint 4: a new boundary (API-05).
        fields.MapPatch("{id:guid}/boundary", (Guid id, HttpContext context, FieldOperations operations) =>
            ReceiveAsync(context, (device, body, cancellation) =>
                operations.StoreChangeAsync(device, id, body, FormatNames.AgShareBoundary, ConnectorName, cancellation)));

        // Endpoint 5: a new or changed guidance line (API-05).
        fields.MapPut("{id:guid}/ablines", (Guid id, HttpContext context, FieldOperations operations) =>
            ReceiveAsync(context, (device, body, cancellation) =>
                operations.StoreChangeAsync(device, id, body, FormatNames.AgShareGuidanceLine, ConnectorName, cancellation)));

        // Endpoint 6: a deleted guidance line (API-05). The request has no body; the name is in the query (ADR-0028).
        fields.MapDelete("{id:guid}/ablines", async (Guid id, string? name, HttpContext context, FieldOperations operations) =>
        {
            if (string.IsNullOrEmpty(name))
            {
                RejectedRequests.SetReason(context, "The name of the guidance line is missing.");
                return Results.Problem("The name of the guidance line is missing.", statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await operations.DeleteGuidanceLineAsync(GetDevice(context), id, name, ConnectorName, context.RequestAborted);
            return ToResponse(result);
        });

        // Endpoint 7: deleting a field moves it to the trash (API-06).
        fields.MapDelete("{id:guid}", async (Guid id, HttpContext context, FieldOperations operations) =>
            await operations.MoveToTrashAsync(GetDevice(context), id, context.RequestAborted) ? Results.NoContent() : Results.NotFound());

        // Endpoint 8: the public field search, which returns no fields in this version (API-07).
        fields.MapGet("public", () => Results.Text("[]", JsonContentType));

        return app;
    }

    private static async Task<IResult> ReceiveAsync(
        HttpContext context, Func<Device, byte[], CancellationToken, Task<WriteResult>> write)
    {
        var body = await ReadBodyAsync(context.Request);
        try
        {
            return ToResponse(await write(GetDevice(context), body, context.RequestAborted));
        }
        catch (InvalidFieldDataException exception)
        {
            RejectedRequests.SetReason(context, RejectedRequests.Describe(exception));
            return Results.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>
    /// Clients only check for success. <c>404</c> makes them fall back to a full upload after a change-only request (API-05).
    /// </summary>
    private static IResult ToResponse(WriteResult result) => result switch
    {
        WriteResult.Created => Results.Created(),
        WriteResult.NotFound => Results.NotFound(),
        WriteResult.DeviceRemoved => Results.Unauthorized(),
        _ => Results.Ok(),
    };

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
