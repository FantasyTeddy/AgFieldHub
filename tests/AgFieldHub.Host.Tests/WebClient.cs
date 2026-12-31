using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// A browser of the web interface: it keeps cookies and sends the antiforgery token from its cookie in a header, as the
/// web interface does.
/// </summary>
public sealed class WebClient : IDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client;
    private readonly string _tokenCookie;

    public WebClient(AgFieldHubFactory factory, bool https = false)
    {
        _client = factory.CreateDefaultClient(new Uri(https ? "https://localhost/" : "http://localhost/"), new CookieContainerHandler(Cookies));
        _tokenCookie = https ? "__Host-XSRF-TOKEN" : "XSRF-TOKEN";
    }

    public CookieContainer Cookies { get; } = new();

    /// <summary>Whether requests carry the antiforgery header.</summary>
    public bool SendAntiforgeryToken { get; set; } = true;

    /// <summary>The client address a reverse proxy would report, sent as X-Forwarded-For.</summary>
    public string? ForwardedFor { get; set; }

    /// <summary>A Host header of the client's choice, as anyone can send it.</summary>
    public string? Host { get; set; }

    /// <summary>The languages the browser asks for, such as "de-CH, en;q=0.5"; none by default.</summary>
    public string? AcceptLanguage { get; set; }

    /// <summary>A token to send instead of the one from the cookie.</summary>
    public string? AntiforgeryTokenOverride { get; set; }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>
    /// Sends a request. A path that starts with "~/" is in the farm the user joined first, for example "~/fields". Without a
    /// login or a farm, it is in one that does not exist.
    /// </summary>
    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null);

    public Task<HttpResponseMessage> PostAsync(string path, object? body) => SendAsync(HttpMethod.Post, path, body);

    public Task<HttpResponseMessage> PutAsync(string path, object? body) => SendAsync(HttpMethod.Put, path, body);

    public Task<HttpResponseMessage> PatchAsync(string path, object? body) => SendAsync(HttpMethod.Patch, path, body);

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path, null);

    /// <summary>A body of the type an endpoint takes, for tests that go through all of them: an empty form, or the given JSON.</summary>
    public static object BodyFor(Endpoint endpoint, object json) =>
        endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes.Contains("multipart/form-data") == true
            ? new MultipartFormDataContent { { new StringContent(string.Empty), "nothing" } }
            : json;

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body)
    {
        if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            path = $"/app/api/farms/{await FirstFarmAsync()}{path[1..]}";
        }

        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = body as HttpContent ?? JsonContent.Create(body, options: Json);
        }

        var token = AntiforgeryTokenOverride ?? Cookies.GetCookies(_client.BaseAddress!)[_tokenCookie]?.Value;
        if (SendAntiforgeryToken && token is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", token);
        }

        if (Host is not null)
        {
            request.Headers.Host = Host;
        }

        if (AcceptLanguage is not null)
        {
            request.Headers.Add("Accept-Language", AcceptLanguage);
        }

        if (ForwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", ForwardedFor);
        }

        return await _client.SendAsync(request, Cancellation);
    }

    public async Task<T> GetJsonAsync<T>(string path)
    {
        using var response = await GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Cancellation))!;
    }

    /// <summary>The id of the farm the logged-in user joined first; a random one without a login or a farm.</summary>
    public async Task<Guid> FirstFarmAsync()
    {
        using var response = await GetAsync("/app/api/farms");
        return response.StatusCode == HttpStatusCode.OK
            && (await response.Content.ReadFromJsonAsync<FarmDto[]>(Json, Cancellation))!.FirstOrDefault() is { } farm
                ? farm.Id
                : Guid.NewGuid();
    }

    /// <summary>Opens the web interface, which fetches the session and its antiforgery token first.</summary>
    public async Task<SessionInfoDto> OpenAsync() => await GetJsonAsync<SessionInfoDto>("/app/api/session");

    /// <summary>Opens the web interface and logs in.</summary>
    public async Task<HttpResponseMessage> LoginAsync(string email, string password)
    {
        await OpenAsync();
        return await PostAsync("/app/api/session", new { email, password });
    }

    public void Dispose() => _client.Dispose();
}

public sealed record SessionInfoDto(
    AccountDto? Account, bool SetupRequired = false, bool RegistrationOpen = false, bool PasswordResetByEmail = false);

public sealed record AccountDto(
    Guid Id, string Email, string? Name, string? Language, string UnitSystem, string ColorScheme, bool IsAdmin = false);

public sealed record FarmDto(Guid Id, string? Name, string Role);

public sealed record FarmMemberDto(Guid UserId, string? Name, string Email, string Role, bool IsYou);

public sealed record ApiErrorDto(string Code, int? RetryAfterSeconds = null);
