using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgFieldHub.Host.Tests;

/// <summary>Not at the same time as other tests: they connect to fake mail servers, and connections are seen process-wide.</summary>
[CollectionDefinition(nameof(OutgoingConnectionTests), DisableParallelization = true)]
public sealed class OutgoingConnectionTestGroup;

/// <summary>
/// With the update check off and no email, the server connects to nothing (NFR-11). .NET reports every connection and name
/// lookup of the process; the server under test is in memory, so the test itself needs none.
/// </summary>
[Collection(nameof(OutgoingConnectionTests))]
[Requirement("NFR-11")]
public sealed class OutgoingConnectionTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_server_connects_only_for_the_update_check(bool updateCheck)
    {
        // Answers like GitHub; its address is the only one the server may connect to.
        using var gitHub = new TcpListener(IPAddress.Loopback, 0);
        gitHub.Start();
        var answering = AnswerOnceAsync(gitHub, """{"tag_name":"v99.0.0"}""");
        using var connections = new ConnectionListener();
        await using var server = new AgFieldHubFactory
        {
            // The real source, unlike in other tests.
            Releases = new GitHubReleaseSource(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [GitHubReleaseSource.AddressKey] = $"http://127.0.0.1:{((IPEndPoint)gitHub.LocalEndpoint).Port}/latest",
            }).Build()),
        };
        var device = await server.AddUserWithDeviceAsync();
        var admin = await server.AddUserAsync();
        await using (var scope = server.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        using var browser = await server.CreateLoggedInClientAsync(admin);
        await browser.PutAsync("/app/api/admin/settings/update-check", new { enabled = updateCheck });

        // What could send something: an invitation, a reset link, a forgotten password, a device, and the daily tasks.
        await browser.PostAsync("/app/api/admin/invitations", new { email = "new@example.com" });
        await browser.PostAsync($"/app/api/admin/users/{device.UserId}/password-reset-link", null);
        await browser.PostAsync("/app/api/password-reset/request", new { email = admin.Email, language = "en" });
        await browser.GetAsync("/app/api/dashboard");
        using (var client = server.CreateClient(device))
        {
            await client.GetAsync("/api/fields", Cancellation);
        }

        await new MaintenanceService(
            server.Services, server.Services.GetRequiredService<DataFolder>(), server.Clock, NullLogger<MaintenanceService>.Instance)
            .RunAsync(Cancellation);
        await server.Services.GetRequiredService<UpdateChecker>().CheckIfDueAsync(Cancellation);

        var status = await server.Services.GetRequiredService<IUpdateCheck>().GetStatusAsync(Cancellation);
        if (updateCheck)
        {
            // Proves that a connection is seen, and that the request says nothing about the server.
            Assert.NotEmpty(connections.Seen);
            Assert.Equal("99.0.0", status.LatestVersion);
            var request = await answering;
            var host = $"127.0.0.1:{((IPEndPoint)gitHub.LocalEndpoint).Port}";
            Assert.Equal(
                ["Accept: application/vnd.github+json", "GET /latest HTTP/1.1", $"Host: {host}", "User-Agent: AgFieldHub"],
                request.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        }
        else
        {
            Assert.Empty(connections.Seen);
            Assert.False(status.Enabled);
        }
    }

    [Theory]
    [InlineData("404 Not Found", "{}", false)]
    [InlineData("500 Internal Server Error", "{}", true)]
    [InlineData("200 OK", "<html>", true)]
    [InlineData("200 OK", "{}", true)]
    public async Task Only_not_found_means_that_there_is_no_release(string status, string body, bool fails)
    {
        using var gitHub = new TcpListener(IPAddress.Loopback, 0);
        gitHub.Start();
        var answering = AnswerOnceAsync(gitHub, body, status);
        using var source = new GitHubReleaseSource(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [GitHubReleaseSource.AddressKey] = $"http://127.0.0.1:{((IPEndPoint)gitHub.LocalEndpoint).Port}/latest",
        }).Build());

        var failure = await Record.ExceptionAsync(async () => Assert.Null(await source.GetLatestTagAsync(Cancellation)));

        Assert.Equal(fails, failure is not null);
        await answering;
    }

    private static async Task<string> AnswerOnceAsync(TcpListener listener, string body, string status = "200 OK")
    {
        try
        {
            using var client = await listener.AcceptTcpClientAsync(Cancellation);
            await using var stream = client.GetStream();
            var buffer = new byte[4096];
            var request = new StringBuilder();
            while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                var read = await stream.ReadAsync(buffer, Cancellation);
                if (read == 0)
                {
                    break;
                }

                request.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }

            await stream.WriteAsync(
                Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"), Cancellation);
            return request.ToString();
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // The listener was stopped: nobody asked.
            return string.Empty;
        }
    }

    /// <summary>Notes every outgoing connection and name lookup of the process, which .NET reports as events.</summary>
    private sealed class ConnectionListener : EventListener
    {
        // Created before the base class calls OnEventSourceCreated for the sources that exist already.
        private readonly ConcurrentQueue<string> _seen = new();

        public IReadOnlyCollection<string> Seen => _seen;

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name is "System.Net.Sockets" or "System.Net.NameResolution")
            {
                EnableEvents(eventSource, EventLevel.Informational);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventName is "ConnectStart" or "ResolutionStart")
            {
                _seen.Enqueue($"{eventData.EventName} {string.Join(' ', eventData.Payload ?? new([]))}");
            }
        }
    }
}
