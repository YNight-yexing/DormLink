using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class ClientViewModelApiTests
{
    [Fact]
    public async Task Dorm_page_only_requests_its_dorm_and_loads_member()
    {
        var id = Guid.NewGuid();
        var dorm = new DormInfoDto("5栋", "412", "测试", [new MemberDto(id, "林晨", "20240001", "#5465D9", DateTimeOffset.Now)]);
        var paths = new List<string>();
        using var http = new HttpClient(new Stub(request =>
        {
            paths.Add(request.RequestUri!.AbsolutePath);
            return Json(HttpStatusCode.OK, JsonSerializer.Serialize(dorm, ApiTransport.JsonOptions));
        })) { BaseAddress = new Uri("http://localhost:5079/") };
        var vm = new StudentPageViewModel(StudentPageKind.Dorm,
            new ApiStudentDataService(new ApiTransport(http), new DemoIdentity { UserId = id }), _ => { }, () => { });
        await vm.LoadAsync();
        Assert.Equal(["/api/student/dorm"], paths);
        Assert.Single(vm.Rows);
        Assert.False(vm.HasError);
    }

    [Fact]
    public async Task Empty_and_failed_page_states_are_visible()
    {
        var id = Guid.NewGuid();
        var dorm = new DormInfoDto("5栋", "412", "", [new MemberDto(id, "林晨", "20240001", "#5465D9", DateTimeOffset.Now)]);
        using var emptyHttp = new HttpClient(new Stub(request =>
            Json(HttpStatusCode.OK, request.RequestUri!.AbsolutePath.EndsWith("/dorm")
                ? JsonSerializer.Serialize(dorm, ApiTransport.JsonOptions) : "[]")))
        { BaseAddress = new Uri("http://localhost:5079/") };
        var empty = new StudentPageViewModel(StudentPageKind.Moments,
            new ApiStudentDataService(new ApiTransport(emptyHttp), new DemoIdentity { UserId = id }), _ => { }, () => { });
        await empty.LoadAsync();
        Assert.True(empty.IsEmpty);
        using var errorHttp = new HttpClient(new Stub(_ => Json(HttpStatusCode.InternalServerError, "{}")))
        { BaseAddress = new Uri("http://localhost:5079/") };
        var failed = new StudentPageViewModel(StudentPageKind.Dorm,
            new ApiStudentDataService(new ApiTransport(errorHttp), new DemoIdentity { UserId = id }), _ => { }, () => { });
        await failed.LoadAsync();
        Assert.True(failed.HasError);
        Assert.False(failed.IsLoading);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
