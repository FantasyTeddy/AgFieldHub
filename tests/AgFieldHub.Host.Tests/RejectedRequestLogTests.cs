using System.Net;
using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.Host.Tests;

/// <summary>The log of requests of devices that are refused or fail (NFR-14).</summary>
[Requirement("NFR-14")]
public sealed class RejectedRequestLogTests : IAsyncLifetime
{
    private readonly CapturedLog _log = new();
    private AgFieldHubFactory _server = null!;
    private TestDevice _device = null!;
    private HttpClient _client = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _server = new AgFieldHubFactory { ConnectionAddress = IPAddress.Parse("192.168.1.20"), TestServices = _log.AddTo };
        _device = await _server.AddUserWithDeviceAsync();
        _client = _server.CreateClient(_device);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task An_invalid_upload_is_logged_with_the_device_the_reason_and_the_position()
    {
        var id = Guid.NewGuid();
        // The value and the unknown name must not reach the log, wherever the error is.
        var body = AgShareUploads.Field("Secret name").Replace("\"Longitude\":8", "\"Longitude\":\"8.1234567\",\"X\":8", StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(id, body));

        var entry = Assert.Single(_log.Requests);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Matches(
            $@"^PUT /api/fields/{id} from device ""Tractor"": 400\. The upload is not valid JSON\. The error is at \$\.Origin\.Longitude, line 1, byte \d+\.$",
            entry.Text);
        Assert.DoesNotContain(_log.Entries, each => each.Text.Contains("8.123", StringComparison.Ordinal) || each.Text.Contains("Secret name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unusual_name_at_the_position_is_not_logged()
    {
        await PutAsync(Guid.NewGuid(), """{"Boundary":{"47.1234":[x]}}""");

        Assert.DoesNotContain("47.1", Assert.Single(_log.Requests).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_key_is_logged_once_within_ten_minutes_without_the_key()
    {
        using var client = _server.CreateClient(_device with { ApiKey = "AgFieldHub-11112222-aaaa-4bbb-8ccc-333344445555" });
        for (var i = 0; i < 50; i++)
        {
            (await client.GetAsync("/api/fields", Cancellation)).Dispose();
            (await client.GetAsync($"/api/fields/{Guid.NewGuid()}", Cancellation)).Dispose();
        }

        Assert.Equal("GET /api/fields from unknown device at 192.168.1.20: 401. The API key is unknown.", Assert.Single(_log.Requests).Text);

        _server.Clock.Advance(TimeSpan.FromMinutes(10));
        (await client.GetAsync("/api/fields", Cancellation)).Dispose();

        Assert.EndsWith("The API key is unknown. 99 more like this since the last entry.", _log.Requests[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(_log.Entries, entry => entry.Text.Contains("11112222", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Entries, entry => entry.Text.Contains("333344445555", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_missing_key_and_a_revoked_key_have_their_own_reason()
    {
        using (var withoutKey = _server.CreateClient())
        {
            (await withoutKey.GetAsync("/api/fields", Cancellation)).Dispose();
        }

        await using (var scope = _server.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DeviceOperations>().RevokeAsync(new FarmAccess(_device.FarmId, _device.UserId, FarmRole.Owner), _device.DeviceId, Cancellation);
        }

        (await _client.GetAsync("/api/fields", Cancellation)).Dispose();

        Assert.Equal(
            [
                "GET /api/fields from unknown device at 192.168.1.20: 401. The request has no API key.",
                "GET /api/fields from device \"Tractor\": 401. The API key of this device is revoked.",
            ],
            _log.Requests.Select(entry => entry.Text));
    }

    [Fact]
    public async Task The_key_of_a_disabled_account_is_logged_with_its_device()
    {
        await using (var scope = _server.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountStore>().SetDisabledAsync(_device.UserId, _server.Clock.GetUtcNow(), Cancellation);
        }

        (await _client.GetAsync("/api/fields", Cancellation)).Dispose();

        Assert.Equal(
            "GET /api/fields from device \"Tractor\": 401. No member of this device's farm has an active account.", Assert.Single(_log.Requests).Text);
    }

    [Fact]
    public async Task Different_failed_uploads_of_a_device_are_all_logged()
    {
        await PutAsync(Guid.NewGuid(), "x");
        await PutAsync(Guid.NewGuid(), "x");

        Assert.Equal(2, _log.Requests.Count);
    }

    /// <summary>A normal first synchronisation gives no warning, so that warnings mean something.</summary>
    [Fact]
    public async Task A_first_upload_gives_no_warning()
    {
        await AgShareUploads.FullUploadAsync(_client, _server.Clock, Guid.NewGuid(), AgShareUploads.Field("North"));

        var entry = Assert.Single(_log.Requests);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("404. This field does not exist or is in the trash. This is normal before its first upload.", entry.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_that_does_not_exist_is_logged_without_unknown_parts_and_the_query()
    {
        (await _client.GetAsync("/api/api/fields/AgFieldHub-1111%0Afake?key=2222", Cancellation)).Dispose();

        Assert.Equal(
            "GET /api/api/fields/(other) from unknown device at 192.168.1.20: 404. The API has no such path. Check the server address on the device.",
            Assert.Single(_log.Requests).Text);
    }

    [Fact]
    public async Task A_device_name_stays_on_one_line()
    {
        using var client = _server.CreateClient(await _server.AddDeviceAsync(_device.UserId, "A\nB"));
        (await client.PutAsync($"/api/fields/{Guid.NewGuid()}", new StringContent("x"), Cancellation)).Dispose();

        Assert.Contains("device \"A B\"", Assert.Single(_log.Requests).Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(413, LogLevel.Warning, "413. The upload is too large.")]
    [InlineData(408, LogLevel.Warning, "408. The upload arrived too slowly.")]
    [InlineData(500, LogLevel.Error, "500. An error in AgFieldHub (InvalidOperationException).")]
    public async Task A_failing_request_is_logged_with_its_device(int status, LogLevel level, string expected)
    {
        await using var server = new AgFieldHubFactory
        {
            // In the Development environment, ASP.NET Core answers with a page about the error instead.
            Environment = "Production",
            TestServices = services =>
            {
                _log.AddTo(services);
                services.Remove(services.Single(service => service.ImplementationType?.Name == "AgShareUploadReader"));
                services.AddSingleton<IFormatReader>(new FailingReader(
                    status == 500 ? new InvalidOperationException("internal details") : new BadHttpRequestException("details", status)));
            },
        };
        using var client = server.CreateClient(await server.AddUserWithDeviceAsync());
        var id = Guid.NewGuid();

        if (status == 500)
        {
            // Passed on to the web server, which logs it with its call stack.
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.PutAsync($"/api/fields/{id}", new StringContent("{}"), Cancellation));
        }
        else
        {
            using var response = await client.PutAsync($"/api/fields/{id}", new StringContent("{}"), Cancellation);
            Assert.Equal(status, (int)response.StatusCode);
        }

        var entry = Assert.Single(_log.Requests);
        Assert.Equal(level, entry.Level);
        Assert.Equal($"PUT /api/fields/{id} from device \"Tractor\": {expected}", entry.Text);
    }

    /// <summary>AgOpenGPS gives up after a few seconds, so many errors happen when nobody waits any more.</summary>
    [Fact]
    public async Task An_error_stays_an_error_when_the_client_has_given_up()
    {
        await using var server = new AgFieldHubFactory
        {
            Environment = "Production",
            TestServices = services =>
            {
                _log.AddTo(services);
                services.AddSingleton<IStartupFilter>(new InterruptedBodies(new IOException("The disk is full.")));
            },
        };
        using var client = server.CreateClient(await server.AddUserWithDeviceAsync());

        await Assert.ThrowsAnyAsync<Exception>(() => client.PutAsync($"/api/fields/{Guid.NewGuid()}", new StringContent("{}"), Cancellation));

        var entry = await FirstRequestAsync();
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.EndsWith("An error in AgFieldHub (IOException).", entry.Text, StringComparison.Ordinal);
    }

    /// <summary>Recording the contact is the first write of a request, where a problem of the database shows first.</summary>
    [Fact]
    public async Task The_device_is_named_when_the_database_fails()
    {
        await using (var scope = _server.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER refuse BEFORE UPDATE ON Devices BEGIN SELECT RAISE(ABORT, 'refused'); END", Cancellation);
        }

        (await _client.GetAsync("/api/fields", Cancellation)).Dispose();

        Assert.StartsWith("GET /api/fields from device \"Tractor\": 500.", Assert.Single(_log.Requests).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_interrupted_upload_is_logged_and_is_no_error_of_the_server()
    {
        await using var server = new AgFieldHubFactory
        {
            Environment = "Production",
            TestServices = services =>
            {
                _log.AddTo(services);
                services.AddSingleton<IStartupFilter>(new InterruptedBodies(new OperationCanceledException()));
            },
        };
        using var client = server.CreateClient(await server.AddUserWithDeviceAsync());
        var id = Guid.NewGuid();

        await Assert.ThrowsAnyAsync<Exception>(() => client.PutAsync($"/api/fields/{id}", new StringContent("{}"), Cancellation));

        Assert.Equal($"PUT /api/fields/{id} from device \"Tractor\": no answer. The connection was interrupted.", (await FirstRequestAsync()).Text);
        Assert.DoesNotContain(_log.Entries, entry => entry.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task Requests_that_succeed_are_not_logged()
    {
        (await _client.GetAsync("/api/fields", Cancellation)).Dispose();

        Assert.Empty(_log.Requests);
    }

    /// <summary>Waits for the entry: when the connection is gone, the client does not wait for the server.</summary>
    private async Task<LogEntry> FirstRequestAsync()
    {
        for (var i = 0; i < 500 && _log.Requests.Count == 0; i++)
        {
            await Task.Delay(20, Cancellation);
        }

        return Assert.Single(_log.Requests);
    }

    private async Task<HttpStatusCode> PutAsync(Guid id, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _client.PutAsync($"/api/fields/{id}", content, Cancellation);
        return response.StatusCode;
    }

    /// <summary>The connection is gone while the body is read, as the web server reports it.</summary>
    private sealed class InterruptedBodies(Exception exception) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use((context, nextMiddleware) =>
                {
                    context.Request.Body = new InterruptedStream(context, exception);
                    return nextMiddleware(context);
                });
                next(app);
            };
    }

    private sealed class InterruptedStream(HttpContext context, Exception exception) : MemoryStream
    {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            context.Abort();
            throw exception;
        }
    }

    /// <summary>Fails while an upload is read, as an error of the server or an interrupted request would.</summary>
    private sealed class FailingReader(Exception exception) : IFormatReader
    {
        public string Format => Core.Domain.FormatNames.AgShareUpload;

        public FieldReading Read(ReadOnlySpan<byte> data, Core.Domain.FieldState? previous) => throw exception;
    }
}
