using System.Text.Json.Serialization;
using DormLink.Contracts;
using DormLink.Server.Services;
using DormLink.Server.Data;
using DormLink.Server.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(options => options.AddOperationTransformer((operation, context, _) =>
{
    var path = context.Description.RelativePath ?? "";
    if (path.StartsWith("api/student/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("api/admin/", StringComparison.OrdinalIgnoreCase))
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-DormLink-UserId", In = ParameterLocation.Header, Required = true,
            Description = "演示身份：先从 GET /api/demo/users 获取用户 ID。",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" }
        });
    }
    return Task.CompletedTask;
}));
builder.Services.AddProblemDetails();
if (builder.Configuration.GetValue<bool>("DormLinkLanDiscovery"))
    builder.Services.AddHostedService<LanDiscovery>();
builder.Services.AddHttpContextAccessor();
var connection = builder.Configuration.GetConnectionString("DormLink") ?? throw new InvalidOperationException("缺少 DormLink 数据库连接字符串。");
if (connection.StartsWith("Data Source=data/", StringComparison.OrdinalIgnoreCase))
{
    var folder = Path.Combine(builder.Environment.ContentRootPath, "data");
    Directory.CreateDirectory(folder);
    connection = $"Data Source={Path.Combine(folder, Path.GetFileName(connection["Data Source=data/".Length..]))}";
}
builder.Services.AddDbContext<DormLinkDbContext>(options => options.UseSqlite(connection));
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<DormManagementService>();
builder.Services.AddScoped<AnnouncementService>();
builder.Services.AddScoped<RepairService>();
builder.Services.AddScoped<FeedbackService>();
builder.Services.AddScoped<ViolationService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<StudentNoticeService>();
builder.Services.AddScoped<PublicExpenseService>();
builder.Services.AddScoped<PublicAffairService>();
builder.Services.AddScoped<DormContentService>();
builder.Services.AddScoped<RotationPlanService>();

var app = builder.Build();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var status = error is ApiException api ? api.Status : 500;
    context.Response.StatusCode = status;
    await Results.Problem(statusCode: status, title: status == 500 ? "服务器内部错误" : error?.Message)
        .ExecuteAsync(context);
}));
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().WithTags("System");
    app.MapGet("/api/docs", async (IWebHostEnvironment env) => Results.Content(
        await File.ReadAllTextAsync(Path.Combine(env.ContentRootPath, "wwwroot", "api-docs.html")), "text/html; charset=utf-8"))
        .ExcludeFromDescription();
}
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
    await db.Database.MigrateAsync();
    await LegacyDateTimeRepair.NormalizeAsync(db);
    await DemoSeeder.SeedAsync(db);
}

app.MapGet("/api/health", () =>
    new HealthResponse("Healthy", DateTimeOffset.UtcNow, "DormLink.Server")).WithTags("System");

app.MapPost("/api/auth/demo-login", async (AccountLoginRequest request, DormLinkDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(request.Account) || string.IsNullOrEmpty(request.Password))
        return Results.BadRequest(new ErrorResponse("账号和密码不能为空。"));
    if (!await db.DemoCredentials.AnyAsync(x => x.Account == request.Account.Trim()))
        return Results.Problem(statusCode: 404, title: "账号不存在");
    var result = await DemoCredentialService.LoginAsync(db, request);
    return result is null ? Results.Problem(statusCode: 401, title: "密码错误") : Results.Ok(result);
}).WithTags("Demo");

app.MapPost("/api/auth/change-password", async (ChangeDemoPasswordRequest request, CurrentUserService identity, DormLinkDbContext db) =>
{
    var user = await identity.RequireAsync(UserRole.Student);
    return await DemoCredentialService.ChangePasswordAsync(db, user.Id, request)
        ? Results.NoContent() : Results.BadRequest(new ErrorResponse("原密码不正确。"));
}).WithTags("Demo");

app.MapDormEndpoints();
app.MapAnnouncementEndpoints();
app.MapRepairEndpoints();
app.MapFeedbackEndpoints();
app.MapViolationEndpoints();
app.MapStudentInternalEndpoints();
app.MapHygiene();
if (app.Environment.IsDevelopment())
{
    app.MapPost("/api/demo/reset", async (DormLinkDbContext db, CurrentUserService identity, HttpContext context) =>
    {
        await identity.RequireAsync(UserRole.DormManager);
        CurrentUserService.Require(context.Request.Headers["X-DormLink-Confirm-Reset"] == "RESET", 400,
            "重置会覆盖全部演示数据。确认后请携带 X-DormLink-Confirm-Reset: RESET。");
        await db.Database.EnsureDeletedAsync();
        db.ChangeTracker.Clear();
        await db.Database.MigrateAsync();
        await DemoSeeder.SeedAsync(db);
        return Results.NoContent();
    }).WithTags("Demo");
}

app.MapGet("/api/demo/users", async (DormLinkDbContext db) => await db.Users
    .Include(x => x.Dorm).Select(x => new { x.Id, x.Name, x.Role, x.BuildingId, x.DormId, RoomNumber = x.Dorm != null ? x.Dorm.RoomNumber : null })
    .ToListAsync()).WithTags("Demo");

app.Run();

public partial class Program
{
}
