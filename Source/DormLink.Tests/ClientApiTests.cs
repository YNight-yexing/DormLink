using System.Net;
using System.Net.Http;
using System.Text;
using DormLink.Client.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DormLink.Tests;

public sealed class ClientApiTests
{
    [Fact]
    public void Both_data_modes_register_matching_service_interfaces()
    {
        using var mock = new ServiceCollection().AddDormLinkDataServices(new ClientSettings("Mock", "http://localhost:5079", null))
            .BuildServiceProvider();
        Assert.IsType<MockStudentDataService>(mock.GetRequiredService<IStudentDataService>());
        Assert.IsType<MockAdminDataService>(mock.GetRequiredService<IAdminDataService>());
        using var api = new ServiceCollection().AddDormLinkDataServices(new ClientSettings("Api", "http://127.0.0.1:5091", null))
            .BuildServiceProvider();
        Assert.IsType<ApiStudentDataService>(api.GetRequiredService<IStudentDataService>());
        Assert.IsType<ApiAdminDataService>(api.GetRequiredService<IAdminDataService>());
        Assert.Equal(new Uri("http://127.0.0.1:5091/"), api.GetRequiredService<HttpClient>().BaseAddress);
    }

    [Fact]
    public void Settings_selects_mode_and_server_url()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"dataMode\":\"Api\",\"serverBaseUrl\":\"http://127.0.0.1:5091\",\"defaultUserId\":null}");
            var settings = ClientSettings.Load(path);
            Assert.True(settings.IsApi);
            Assert.Equal("http://127.0.0.1:5091", settings.ServerBaseUrl);
            Assert.False(new ClientSettings("Mock", settings.ServerBaseUrl, null).IsApi);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Identity_header_tracks_current_user()
    {
        var identity = new DemoIdentity { UserId = Guid.NewGuid() };
        var observed = new List<string?>();
        using var client = Client(identity, request =>
        {
            observed.Add(request.Headers.TryGetValues("X-DormLink-UserId", out var values) ? values.Single() : null);
            return Json(HttpStatusCode.OK, "{\"count\":1}");
        });
        var api = new ApiTransport(client);
        await api.GetAsync<CountResult>("first");
        identity.UserId = Guid.NewGuid();
        await api.GetAsync<CountResult>("second");
        Assert.Equal(2, observed.Count);
        Assert.NotEqual(observed[0], observed[1]);
        Assert.Equal(identity.UserId.ToString(), observed[1]);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ClientErrorKind.Input)]
    [InlineData(HttpStatusCode.Forbidden, ClientErrorKind.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, ClientErrorKind.NotFound)]
    [InlineData(HttpStatusCode.Conflict, ClientErrorKind.Conflict)]
    [InlineData(HttpStatusCode.InternalServerError, ClientErrorKind.Server)]
    public async Task Http_errors_become_friendly_messages(HttpStatusCode status, ClientErrorKind expected)
    {
        using var client = Client(new DemoIdentity(), _ => Json(status, "{\"title\":\"操作暂不可用\"}"));
        var error = await Assert.ThrowsAsync<ClientApiException>(() => new ApiTransport(client).GetAsync<CountResult>("test"));
        Assert.Equal(expected, error.Kind);
        Assert.Equal("操作暂不可用", error.Message);
    }

    [Fact]
    public async Task Success_deserializes_and_invalid_json_is_reported()
    {
        using var success = Client(new DemoIdentity(), _ => Json(HttpStatusCode.OK, "{\"count\":7}"));
        Assert.Equal(7, (await new ApiTransport(success).GetAsync<CountResult>("test")).Count);
        using var invalid = Client(new DemoIdentity(), _ => Json(HttpStatusCode.OK, "not-json"));
        var error = await Assert.ThrowsAsync<ClientApiException>(() => new ApiTransport(invalid).GetAsync<CountResult>("test"));
        Assert.Equal(ClientErrorKind.Json, error.Kind);
    }

    [Fact]
    public async Task Connection_failure_does_not_escape_as_raw_http_exception()
    {
        using var client = Client(new DemoIdentity(), _ => throw new HttpRequestException("offline"));
        var error = await Assert.ThrowsAsync<ClientApiException>(() => new ApiTransport(client).GetAsync<CountResult>("test"));
        Assert.Equal(ClientErrorKind.Connection, error.Kind);
    }

    private static HttpClient Client(DemoIdentity identity, Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new IdentityHeaderHandler(identity) { InnerHandler = new StubHandler(respond) })
        { BaseAddress = new Uri("http://localhost:5079/"), Timeout = TimeSpan.FromSeconds(2) };
    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    private sealed record CountResult(int Count);
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
