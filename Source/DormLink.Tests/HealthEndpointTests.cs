using System.Net;
using System.Net.Http.Json;
using DormLink.Contracts;
using DormLink.Server.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DormLink.Tests;

public sealed class HealthEndpointTests : IClassFixture<ServerTestFactory>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(ServerTestFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task HealthEndpointReturnsApplicationStatusAndTime()
    {
        var response = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var health = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.NotNull(health);
        Assert.Equal("Healthy", health.Status);
        Assert.Equal("DormLink.Server", health.ApplicationName);
        Assert.InRange(health.ServerTime, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task OpenApiDocumentIsAvailable()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/health", await response.Content.ReadAsStringAsync());
        Assert.Contains("X-DormLink-UserId", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DevelopmentApiDebugPageCanBeOpened()
    {
        var response = await _client.GetAsync("/api/docs");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("X-DormLink-UserId", await response.Content.ReadAsStringAsync());
    }

}
