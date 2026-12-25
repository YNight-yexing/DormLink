using System.Net;
using System.Net.Http;
using System.IO;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DormLink.Contracts;

namespace DormLink.Client.Services;

public sealed record ClientSettings(string DataMode, string ServerBaseUrl, Guid? DefaultUserId)
{
    public bool IsApi => DataMode.Equals("Api", StringComparison.OrdinalIgnoreCase);

    public static ClientSettings Load(string path)
    {
        if (!File.Exists(path)) return new("Api", "http://localhost:5079", null);
        var value = JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(path), ApiTransport.JsonOptions)
            ?? throw new InvalidDataException("客户端配置文件为空。");
        if (!(value.DataMode.Equals("Api", StringComparison.OrdinalIgnoreCase) ||
              value.DataMode.Equals("Mock", StringComparison.OrdinalIgnoreCase)) ||
            !Uri.TryCreate(value.ServerBaseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https"))
            throw new InvalidDataException("DataMode 应为 Api 或 Mock，请检查 ServerBaseUrl。");
        return value;
    }
}

public sealed record DemoUser(Guid Id, string Name, UserRole Role, Guid BuildingId, Guid? DormId, string? RoomNumber)
{
    public string DisplayName => $"{Name} · {(Role == UserRole.Student ? $"学生 {RoomNumber}" : "宿管")}";
}

public sealed class DemoIdentity
{
    public Guid? UserId { get; set; }
}

public enum ClientErrorKind { Connection, Timeout, Input, Forbidden, NotFound, Conflict, Server, Json }

public sealed class ClientApiException(ClientErrorKind kind, string message) : Exception(message)
{
    public ClientErrorKind Kind { get; } = kind;
}

public sealed class IdentityHeaderHandler(DemoIdentity identity) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (identity.UserId is Guid id && !request.Headers.Contains("X-DormLink-UserId"))
            request.Headers.Add("X-DormLink-UserId", id.ToString());
        return base.SendAsync(request, cancellationToken);
    }
}

public sealed class ApiTransport(HttpClient http)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Task<T> GetAsync<T>(string path) => SendAsync<T>(HttpMethod.Get, path);
    public async Task<T?> GetOptionalAsync<T>(string path) where T : class
    {
        using var response = await RequestAsync(HttpMethod.Get, path, null);
        var json = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "null") return null;
        try { return JsonSerializer.Deserialize<T>(json, JsonOptions); }
        catch (JsonException) { throw new ClientApiException(ClientErrorKind.Json, "服务端返回的数据格式无法识别。"); }
    }
    public Task<T> PostAsync<T>(string path, object? body = null) => SendAsync<T>(HttpMethod.Post, path, body);
    public Task<T> PutAsync<T>(string path, object body) => SendAsync<T>(HttpMethod.Put, path, body);
    public Task PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);
    public Task PutAsync(string path, object body) => SendAsync(HttpMethod.Put, path, body);
    public Task DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path);

    private async Task SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var response = await RequestAsync(method, path, body);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null)
    {
        using var response = await RequestAsync(method, path, body);
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions)
                ?? throw new JsonException("响应为空。");
        }
        catch (JsonException)
        {
            throw new ClientApiException(ClientErrorKind.Json, "服务端返回的数据格式无法识别。");
        }
    }

    private async Task<HttpResponseMessage> RequestAsync(HttpMethod method, string path, object? body)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body, options: JsonOptions);
            var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode) return response;
            var message = await TryProblemAsync(response);
            var kind = response.StatusCode switch
            {
                HttpStatusCode.BadRequest => ClientErrorKind.Input,
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ClientErrorKind.Forbidden,
                HttpStatusCode.NotFound => ClientErrorKind.NotFound,
                HttpStatusCode.Conflict => ClientErrorKind.Conflict,
                _ => ClientErrorKind.Server
            };
            response.Dispose();
            throw new ClientApiException(kind, message ?? kind switch
            {
                ClientErrorKind.Input => "输入内容不符合要求。",
                ClientErrorKind.Forbidden => "当前身份无权执行此操作。",
                ClientErrorKind.NotFound => "请求的数据不存在。",
                ClientErrorKind.Conflict => "当前状态下无法执行此操作。",
                _ => "服务端暂时无法处理请求。"
            });
        }
        catch (HttpRequestException) { throw new ClientApiException(ClientErrorKind.Connection, "无法连接服务端，请确认服务端已启动并检查地址。"); }
        catch (TaskCanceledException) { throw new ClientApiException(ClientErrorKind.Timeout, "请求超时，请稍后重试。"); }
    }

    private static async Task<string?> TryProblemAsync(HttpResponseMessage response)
    {
        try
        {
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            if (json.RootElement.TryGetProperty("title", out var title)) return title.GetString();
            if (json.RootElement.TryGetProperty("message", out var message)) return message.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
