using System.Net;
using System.Net.Http.Json;
using DormLink.Client.Services;
using DormLink.Contracts;
using DormLink.Server.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DormLink.Tests;

public sealed class DemoCredentialApiTests
{
    [Fact]
    public async Task SeededAccountsUseDemoPasswordAndCanLogin()
    {
        using var factory = new ServerTestFactory();
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        foreach (var seeded in DormLink.Server.Services.DemoCredentialService.SeedAccounts)
        {
            var credential = await db.DemoCredentials.AsNoTracking().SingleAsync(x => x.UserId == seeded.UserId);
            Assert.Equal(seeded.Account, credential.Account);
            Assert.False(string.IsNullOrWhiteSpace(credential.InitialPassword));
            Assert.Equal("1234", credential.InitialPassword);
            var role = seeded.UserId == DemoSeeder.ManagerId || seeded.UserId == DemoSeeder.ManagerId2
                ? UserRole.DormManager : UserRole.Student;
            var response = await client.PostAsJsonAsync("/api/auth/demo-login",
                new AccountLoginRequest(seeded.Account, credential.InitialPassword));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var login = (await response.Content.ReadFromJsonAsync<DemoLoginResponse>(ApiTransport.JsonOptions))!;
            Assert.Equal(seeded.UserId, login.UserId);
            Assert.Equal(role, login.Role);
        }
        var wrongPassword = await client.PostAsJsonAsync("/api/auth/demo-login",
            new AccountLoginRequest("s1", "wrong-password"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Contains("密码错误", await wrongPassword.Content.ReadAsStringAsync());
        var unknownAccount = await client.PostAsJsonAsync("/api/auth/demo-login",
            new AccountLoginRequest("not-an-account", "anything"));
        Assert.Equal(HttpStatusCode.NotFound, unknownAccount.StatusCode);
        Assert.Contains("账号不存在", await unknownAccount.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AdminCreatedStudentCanLoginExportAndChangePassword()
    {
        using var factory = new ServerTestFactory();
        using var manager = factory.CreateClient();
        manager.DefaultRequestHeaders.Add("X-DormLink-UserId", DemoSeeder.ManagerId.ToString());
        var create = await manager.PostAsJsonAsync("/api/admin/dorms",
            new CreateDormRequest("991", 9, "账号联动测试", [new("新增学生", "DLTEST991")])) ;
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var accounts = (await manager.GetFromJsonAsync<List<StudentAccountDto>>("/api/admin/students/accounts"))!;
        var account = Assert.Single(accounts, x => x.StudentNumber == "DLTEST991");
        Assert.NotEmpty(account.Password);
        using var anonymous = factory.CreateClient();
        var login = await anonymous.PostAsJsonAsync("/api/auth/demo-login",
            new AccountLoginRequest(account.StudentNumber, account.Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var user = (await login.Content.ReadFromJsonAsync<DemoLoginResponse>(ApiTransport.JsonOptions))!;
        using var student = factory.CreateClient();
        student.DefaultRequestHeaders.Add("X-DormLink-UserId", user.UserId.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/admin/students/accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await student.PostAsJsonAsync("/api/auth/change-password",
            new ChangeDemoPasswordRequest(account.Password, "Changed@991"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/auth/demo-login",
            new AccountLoginRequest(account.StudentNumber, account.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/auth/demo-login",
            new AccountLoginRequest(account.StudentNumber, "Changed@991"))).StatusCode);
        accounts = (await manager.GetFromJsonAsync<List<StudentAccountDto>>("/api/admin/students/accounts"))!;
        Assert.Equal("已修改，不可导出", Assert.Single(accounts, x => x.StudentNumber == "DLTEST991").Password);
    }

    [Fact]
    public async Task LegacyTextDatesAreConvertedBeforeApiReadsThem()
    {
        using var factory = new ServerTestFactory();
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        var binary = (long)new DateTimeOffsetToBinaryConverter().ConvertToProvider(
            new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero))!;
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Announcements SET PublishedAt = {binary}");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE PublicExpenseAllocations SET SettledAt = {binary} WHERE IsSettled = 1");
        await LegacyDateTimeRepair.NormalizeAsync(db);
        var value = await db.Announcements.AsNoTracking().Select(x => x.PublishedAt).FirstAsync();
        Assert.Equal(2026, value.Year);
        var settled = await db.PublicExpenseAllocations.AsNoTracking().Where(x => x.IsSettled)
            .Select(x => x.SettledAt).FirstAsync();
        Assert.Equal(2026, settled!.Value.Year);
        await LegacyDateTimeRepair.NormalizeAsync(db);
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM Announcements WHERE typeof(PublishedAt) = 'integer'").SingleAsync());
    }
}
