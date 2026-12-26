using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.Connectors.AgShare;

/// <summary>
/// Logs requests to the AgShare-compatible API that are refused or fail (NFR-14).
/// </summary>
/// <remarks>
/// <para>
/// API keys, coordinates and request bodies are never logged. What a client sends freely is therefore left out or reduced to
/// known words: other headers, the query, unknown parts of the path, and unusual names in the position of a JSON error.
/// </para>
/// <para>
/// A client with a wrong key repeats its requests. The same problem of the same client is logged at most once within
/// <see cref="RepeatAfter"/>; the next entry says how many were left out.
/// </para>
/// </remarks>
internal sealed partial class RejectedRequests(TimeProvider time, ILogger<RejectedRequests> logger)
{
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(10);

    /// <summary>How many different problems are remembered. When there are more, the oldest are forgotten.</summary>
    public const int MaximumProblems = 1_000;

    private static readonly object ReasonItem = new();

    private static readonly string[] KnownSegments = ["api", "fields", "public", "boundary", "ablines"];

    private static readonly string[] KnownMethods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

    private readonly Dictionary<string, (DateTimeOffset LoggedAt, int LeftOut)> _problems = [];
    private readonly Lock _lock = new();

    /// <summary>Notes why the request is about to be refused, and the device if it is known but not authenticated.</summary>
    public static void SetReason(HttpContext context, string reason, Device? device = null) =>
        context.Items[ReasonItem] = new Rejection(reason, device);

    /// <summary>The reason why data cannot be read, with the position of an error in the JSON but without its content.</summary>
    public static string Describe(InvalidFieldDataException exception)
    {
        if (exception.InnerException is not JsonException json)
        {
            return exception.Message;
        }

        var position = json.LineNumber is { } line ? $"line {line + 1}, byte {json.BytePositionInLine + 1}" : "position unknown";
        return json.Path is { } path && PlainJsonPath.IsMatch(path)
            ? $"{exception.Message} The error is at {path}, {position}."
            : $"{exception.Message} The error is at {position}.";
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException exception) when (!context.Response.HasStarted)
        {
            // The client's fault. Passed on, the web server would log it as an error with its whole call stack each time.
            context.Response.StatusCode = exception.StatusCode;
            SetReason(context, exception.StatusCode switch
            {
                StatusCodes.Status413PayloadTooLarge => "The upload is too large.",
                StatusCodes.Status408RequestTimeout => "The upload arrived too slowly.",
                _ => "The request was incomplete or invalid.",
            });
        }
        catch (Exception exception) when (
            context.RequestAborted.IsCancellationRequested && exception is OperationCanceledException or ConnectionResetException)
        {
            // Nobody waits for an answer any more. Other exceptions are errors, even if the client has given up meanwhile.
            Log(context, LogLevel.Warning, "no answer", "The connection was interrupted.", context.Items[typeof(Device)] as Device);
            return;
        }
        catch (Exception exception)
        {
            // The web server logs the exception itself, but not which request it was.
            Log(context, LogLevel.Error, "500", $"An error in AgFieldHub ({exception.GetType().Name}).", context.Items[typeof(Device)] as Device);
            throw;
        }

        var status = context.Response.StatusCode;
        if (status < StatusCodes.Status400BadRequest)
        {
            return;
        }

        var rejection = context.Items[ReasonItem] as Rejection;
        var device = context.Items[typeof(Device)] as Device ?? rejection?.Device;
        if (status == StatusCodes.Status404NotFound && device is not null)
        {
            // Part of the protocol: AgOpenGPS asks for a field before it uploads it for the first time.
            Log(context, LogLevel.Information, $"{status}", "This field does not exist or is in the trash. This is normal before its first upload.", device);
            return;
        }

        var reason = rejection?.Reason
            ?? (status == StatusCodes.Status404NotFound ? "The API has no such path. Check the server address on the device." : "No reason is known.");
        Log(context, LogLevel.Warning, $"{status}", reason, device);
    }

    private void Log(HttpContext context, LogLevel level, string status, string reason, Device? device)
    {
        var method = KnownMethods.Contains(context.Request.Method) ? context.Request.Method : "(other method)";
        var path = SafePath(context.Request.Path);
        var address = context.Connection.RemoteIpAddress;

        // A client without a valid key can try any number of paths; they count as one problem.
        var problem = context.Items[typeof(Device)] is Device
            ? $"{device!.Id} {method} {path} {status} {reason}"
            : $"{device?.Id.ToString() ?? FailureThrottle.Source("log", address)} {reason}";
        if (LeftOutBefore(problem) is not { } leftOut)
        {
            return;
        }

        var client = device is not null ? $"device \"{OnOneLine(device.Name)}\"" : $"unknown device at {Address(address)}";
        var repeated = leftOut > 0 ? $" {leftOut} more like this since the last entry." : string.Empty;
        LogRejected(logger, level, method, path, client, status, reason, repeated);
    }

    /// <summary>How many entries about the problem were left out since the last one, or null if this one is left out too.</summary>
    private int? LeftOutBefore(string problem)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            var known = _problems.TryGetValue(problem, out var last);
            if (known && now - last.LoggedAt < RepeatAfter)
            {
                _problems[problem] = last with { LeftOut = last.LeftOut + 1 };
                return null;
            }

            if (!known && _problems.Count >= MaximumProblems)
            {
                foreach (var oldest in _problems.OrderBy(pair => pair.Value.LoggedAt).Take(MaximumProblems / 10).Select(pair => pair.Key).ToList())
                {
                    _problems.Remove(oldest);
                }
            }

            _problems[problem] = (now, 0);
            return last.LeftOut;
        }
    }

    /// <summary>The path with only its known words and the field id; anything else could be a key or anything typed by hand.</summary>
    internal static string SafePath(PathString path)
    {
        var segments = (path.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        var safe = segments.Take(8).Select((segment, index) =>
            KnownSegments.FirstOrDefault(known => known.Equals(segment, StringComparison.OrdinalIgnoreCase))
            ?? (index > 0 && segments[index - 1].Equals("fields", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(segment, out var id)
                ? id.ToString()
                : "(other)"));
        return "/" + string.Join('/', safe);
    }

    private static string Address(IPAddress? address) =>
        address is null ? "an unknown address" : $"{(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address)}";

    /// <summary>A name typed by a user cannot start a new line in the log.</summary>
    private static string OnOneLine(string name) =>
        string.Concat(name.Select(character => char.IsControl(character) || character is '\u2028' or '\u2029' ? ' ' : character));

    /// <summary>A position such as <c>$.boundary.outer[3].latitude</c>. Other names could be content.</summary>
    [GeneratedRegex(@"^\$(\.[A-Za-z]{1,30}|\[\d{1,9}\])*$")]
    private static partial Regex PlainJsonPath { get; }

    [LoggerMessage(Message = "{Method} {Path} from {Client}: {Status}. {Reason}{Repeated}")]
    private static partial void LogRejected(
        ILogger logger, LogLevel level, string method, string path, string client, string status, string reason, string repeated);

    private sealed record Rejection(string Reason, Device? Device);
}

public static class RejectedRequestLog
{
    /// <summary>Logs refused and failed requests to the AgShare-compatible API. It must come before the authentication.</summary>
    public static IApplicationBuilder UseRejectedRequestLog(this IApplicationBuilder app)
    {
        var log = app.ApplicationServices.GetRequiredService<RejectedRequests>();
        return app.Use((context, next) => context.Request.Path.StartsWithSegments("/api") ? log.InvokeAsync(context, next) : next(context));
    }
}
