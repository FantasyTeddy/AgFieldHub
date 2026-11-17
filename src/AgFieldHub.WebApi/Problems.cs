using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AgFieldHub.WebApi;

/// <summary>
/// Why a request failed. The web interface shows a translated text for each code, so the server sends no texts (ADR-0010).
/// </summary>
public enum ProblemCode
{
    /// <summary>A request that changes data had no valid antiforgery token.</summary>
    Antiforgery,

    /// <summary>The email address or password is wrong, or the account is locked after too many failures.</summary>
    InvalidLogin,

    /// <summary>The request is incomplete or has invalid values.</summary>
    InvalidRequest,

    /// <summary>A device name is empty or longer than 100 characters.</summary>
    InvalidDeviceName,
}

/// <summary>The body of a failed request.</summary>
public sealed record ApiError(ProblemCode Code);

internal static class Problems
{
    public static JsonHttpResult<ApiError> Create(int statusCode, ProblemCode code) =>
        TypedResults.Json(new ApiError(code), statusCode: statusCode);

    /// <summary>Describes the failures of an endpoint in the OpenAPI description.</summary>
    public static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statusCodes)
    {
        foreach (var statusCode in statusCodes)
        {
            builder.Produces<ApiError>(statusCode);
        }

        return builder;
    }
}
