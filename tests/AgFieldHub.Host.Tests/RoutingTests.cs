using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AgFieldHub.Host.Tests;

public class RoutingTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("GET", "/api/unknown")]
    [InlineData("POST", "/api/fields/unknown/endpoint")]
    [InlineData("GET", "/app/api/unknown")]
    [InlineData("DELETE", "/app/api/unknown")]
    public async Task Unknown_API_paths_return_404(string method, string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/fields/123")]
    public async Task Other_paths_return_the_web_interface(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
