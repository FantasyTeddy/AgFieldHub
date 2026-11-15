using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AgFieldHub.Storage;

namespace AgFieldHub.Host;

/// <summary>
/// A developer tool that writes every request to the AgShare-compatible API and its response to a file, to record
/// the request sequences of real clients as test data (ADR-0020). It only works in the Development environment and
/// when <c>AgFieldHub:Recording:Enabled</c> is set. API keys are not recorded.
/// </summary>
internal static partial class RequestRecording
{
    public const string EnabledKey = "AgFieldHub:Recording:Enabled";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static bool IsEnabled(WebApplication app) =>
        app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>(EnabledKey);

    public static void UseRequestRecording(this WebApplication app)
    {
        if (!IsEnabled(app))
        {
            return;
        }

        var folder = Path.Combine(
            app.Services.GetRequiredService<DataFolder>().Path,
            "recordings",
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        var sequence = 0;
        var gate = new object();

        LogRecordingOn(app.Logger, folder);

        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api", StringComparison.Ordinal))
            {
                await next(context);
                return;
            }

            var stopwatch = Stopwatch.StartNew();
            context.Request.EnableBuffering();
            var requestBody = await ReadAllAsync(context.Request.Body, context.RequestAborted);
            context.Request.Body.Position = 0;

            var originalResponseBody = context.Response.Body;
            using var responseBuffer = new MemoryStream();
            context.Response.Body = responseBuffer;
            try
            {
                await next(context);
            }
            finally
            {
                context.Response.Body = originalResponseBody;
            }

            responseBuffer.Position = 0;
            await responseBuffer.CopyToAsync(originalResponseBody, context.RequestAborted);

            int number;
            lock (gate)
            {
                number = ++sequence;
            }

            var recording = new
            {
                Number = number,
                Time = DateTimeOffset.UtcNow,
                DurationMilliseconds = stopwatch.ElapsedMilliseconds,
                Request = new
                {
                    context.Request.Method,
                    Path = context.Request.Path.Value,
                    Query = context.Request.QueryString.Value,
                    Headers = Headers(context.Request.Headers),
                    Body = Body(requestBody),
                },
                Response = new
                {
                    Status = context.Response.StatusCode,
                    Headers = Headers(context.Response.Headers),
                    Body = Body(responseBuffer.ToArray()),
                },
            };

            Directory.CreateDirectory(folder);
            var name = $"{number:D4}-{context.Request.Method}-{SafeName(context.Request.Path.Value)}.json";
            await File.WriteAllTextAsync(Path.Combine(folder, name), JsonSerializer.Serialize(recording, JsonOptions), CancellationToken.None);
        });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request recording is on. AgShare requests and responses are written to {Folder}.")]
    private static partial void LogRecordingOn(ILogger logger, string folder);

    /// <summary>Headers as recorded. The value of the Authorization header is replaced, so that no API key is stored.</summary>
    private static Dictionary<string, string> Headers(IHeaderDictionary headers) =>
        headers.ToDictionary(
            header => header.Key,
            header => header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
                ? RedactAuthorization(header.Value.ToString())
                : header.Value.ToString());

    private static string RedactAuthorization(string value)
    {
        var separator = value.IndexOf(' ', StringComparison.Ordinal);
        return separator < 0 ? "(removed)" : value[..separator] + " (removed)";
    }

    private static string? Body(byte[] body)
    {
        if (body.Length == 0)
        {
            return null;
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(body);
        }
        catch (DecoderFallbackException)
        {
            return "base64:" + Convert.ToBase64String(body);
        }
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static string SafeName(string? path)
    {
        var name = new string((path ?? string.Empty).Trim('/').Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? c : '_').ToArray());
        return name.Length > 80 ? name[..80] : name;
    }
}
