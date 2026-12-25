using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DormLink.Tests;

public sealed class ServerIntegrationTests
{
    [Fact]
    public async Task ManagerNotificationsAreCreatedAndReadPerAccount()
    {
        using var factory = new ServerTestFactory();
        using var student = Client(factory, DemoSeeder.StudentId(1));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        using var colleague = Client(factory, DemoSeeder.ManagerId2);
        const string inbox = "/api/admin/notifications";
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(inbox)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await student.PostAsJsonAsync("/api/student/repairs",
            new CreateRepairRequest("楼道", "故障", "灯不亮", RepairUrgency.Normal, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await student.PostAsJsonAsync("/api/student/feedback",
            new CreateFeedbackRequest("建议", "建议", "延长开放时间"))).StatusCode);
        var mine = (await Body(await manager.GetAsync(inbox))).AsArray();
        Assert.Equal(2, mine.Count);
        var id = mine.Single(x => (string?)x?["relatedType"] == "repair")!["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.PostAsync(inbox + "/" + id + "/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync(inbox + "/" + id + "/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync(inbox + "/read-all", null)).StatusCode);
        Assert.All((await Body(await manager.GetAsync(inbox))).AsArray(), x => Assert.True(x!["isRead"]!.GetValue<bool>()));
        Assert.All((await Body(await colleague.GetAsync(inbox))).AsArray(), x => Assert.False(x!["isRead"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task HygienePublicationIsScopedAndReadStateIsPerStudent()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        using var student = Client(factory, DemoSeeder.StudentId(1));
        using var roommate = Client(factory, DemoSeeder.StudentId(2));
        using var other = Client(factory, DemoSeeder.StudentId(3));
        const string image = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+j6ioAAAAASUVORK5CYII=";
        var request = new PublishHygiene(DemoSeeder.DormId(1), "清理桌面", "请整理公共区域", [image, image],
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)));
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("/api/admin/hygiene", request)).StatusCode);
        var record = Assert.Single((await student.GetFromJsonAsync<HygieneItem[]>("/api/student/hygiene"))!);
        Assert.Equal(request.Images, record.Images);
        Assert.Empty((await other.GetFromJsonAsync<HygieneItem[]>("/api/student/hygiene"))!);
        Assert.Equal(HttpStatusCode.NoContent, (await student.PostAsJsonAsync("/api/student/hygiene/read", new[] { record.Id })).StatusCode);
        const string pending = "/api/student/hygiene/pending-count";
        Assert.Equal(1, await student.GetFromJsonAsync<int>(pending));
        Assert.Equal(0, await other.GetFromJsonAsync<int>(pending));
        foreach (var (client, expected) in new[] { (student, true), (roommate, false) })
        {
            var items = (await Body(await client.GetAsync("/api/student/notifications"))).AsArray();
            var notice = Assert.Single(items, x => x!["relatedId"]?.GetValue<string>() == record.Id.ToString());
            Assert.Equal(expected, notice!["isRead"]!.GetValue<bool>());
        }
        var complete = $"/api/student/hygiene/{record.Id}/complete";
        Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(complete, new CompleteHygiene(null, []))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync(complete, new CompleteHygiene(null, [image]))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await student.PostAsJsonAsync(complete, new CompleteHygiene("已清理", [image]))).StatusCode);
        Assert.Equal(0, await roommate.GetFromJsonAsync<int>(pending));
        var completed = Assert.Single((await manager.GetFromJsonAsync<HygieneItem[]>("/api/admin/hygiene"))!);
        Assert.NotNull(completed.CompletedAt);
        Assert.Equal("已清理", completed.Note);
        Assert.Equal(new[] { image }, completed.AfterImages);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/admin/hygiene/{record.Id}")).StatusCode);
        Assert.Empty((await roommate.GetFromJsonAsync<HygieneItem[]>("/api/student/hygiene"))!);
    }
    [Fact]
    public async Task DeletingAnnouncementAlsoRemovesItsStudentNotices()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        using var student = Client(factory, DemoSeeder.StudentId(1));
        var response = await manager.PostAsJsonAsync("/api/admin/announcements",
            new PublishAnnouncementRequest("临时公告", "测试删除", [DemoSeeder.DormId(1)]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = Guid.Parse((string)(await Body(response))["announcement"]!["id"]!);
        var before = (await Body(await student.GetAsync("/api/student/notifications"))).AsArray();
        Assert.Contains(before, x => x!["relatedId"]?.GetValue<string>() == id.ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/admin/announcements/{id}")).StatusCode);
        var after = (await Body(await student.GetAsync("/api/student/notifications"))).AsArray();
        Assert.DoesNotContain(after, x => x!["relatedId"]?.GetValue<string>() == id.ToString());
    }

    [Fact]
    public async Task FeedbackImageIsSavedForStudentAndManager()
    {
        using var factory = new ServerTestFactory();
        using var student = Client(factory, DemoSeeder.StudentId(1));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var image = "data:image/png;base64," + Convert.ToBase64String([137, 80, 78, 71]);
        var created = await student.PostAsJsonAsync("/api/student/feedback", new CreateFeedbackRequest("图片反馈", "建议", "附图说明", image));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var feedback = await Body(created);
        Assert.Equal(image, feedback["imageDataUrl"]!.GetValue<string>());
        var list = await Body(await manager.GetAsync("/api/admin/feedback"));
        Assert.Null(list.AsArray().Single(x => x!["id"]!.GetValue<string>() == feedback["id"]!.GetValue<string>())!["imageDataUrl"]);
        var managerView = await Body(await manager.GetAsync($"/api/admin/feedback/{feedback["id"]!.GetValue<string>()}"));
        Assert.Equal(image, managerView["imageDataUrl"]!.GetValue<string>());
    }
    [Fact]
    public async Task BatchDeleteRemovesDormDataButPreservesOtherAnnouncementTargets()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        await manager.GetAsync("/api/admin/dorms");
        var first = DemoSeeder.DormId(1);
        var second = DemoSeeder.DormId(2);
        var shared = await db.AnnouncementTargets.Where(x => x.DormId == first)
            .Select(x => x.AnnouncementId).FirstAsync(id => db.AnnouncementTargets.Any(t => t.AnnouncementId == id && t.DormId == second));
        var onlyFirst = await db.AnnouncementTargets.Where(x => x.DormId == first)
            .Select(x => x.AnnouncementId).FirstAsync(id => !db.AnnouncementTargets.Any(t => t.AnnouncementId == id && t.DormId != first));
        var response = await manager.PostAsJsonAsync("/api/admin/dorms/delete-batch", new[] { first });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        db.ChangeTracker.Clear();
        Assert.False(await db.Dorms.AnyAsync(x => x.Id == first));
        Assert.False(await db.Users.AnyAsync(x => x.DormId == first));
        Assert.False(await db.Announcements.AnyAsync(x => x.Id == onlyFirst));
        Assert.True(await db.Announcements.AnyAsync(x => x.Id == shared));
        Assert.True(await db.AnnouncementTargets.AnyAsync(x => x.AnnouncementId == shared && x.DormId == second));
    }
    private static HttpClient Client(ServerTestFactory factory, Guid? id = null)
    {
        var client = factory.CreateClient();
        if (id is Guid userId) client.DefaultRequestHeaders.Add("X-DormLink-UserId", userId.ToString());
        return client;
    }
    private static async Task<JsonNode> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    [Fact]
    public async Task MigrationAndSeedAreIdempotentAndIsolated()
    {
        using var factory = new ServerTestFactory();
        using var client = Client(factory);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        Assert.Equal(8, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal(4, await db.Dorms.CountAsync());
        Assert.Equal(3, await db.Announcements.CountAsync());
        await db.Database.MigrateAsync();
        await DemoSeeder.SeedAsync(db);
        Assert.Equal(4, await db.Dorms.CountAsync());
        Assert.Equal(8, await db.Users.CountAsync(x => x.Role == UserRole.Student));
        Assert.Equal(2, await db.Violations.CountAsync());
    }

    [Fact]
    public async Task IdentityRolesAndDormScopeWork()
    {
        using var factory = new ServerTestFactory();
        using var anonymous = Client(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/student/dorm")).StatusCode);
        using var student = Client(factory, DemoSeeder.StudentId(1));
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/admin/dorms")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/admin/violations")).StatusCode);
        var dorm = await Body(await student.GetAsync("/api/student/dorm"));
        Assert.Equal("412", (string?)dorm["roomNumber"]);
        Assert.Equal(2, dorm["members"]!.AsArray().Count);
        using var manager = Client(factory, DemoSeeder.ManagerId);
        Assert.Equal(4, (await Body(await manager.GetAsync("/api/admin/dorms"))).AsArray().Count);
        var changed = await manager.PutAsJsonAsync($"/api/admin/dorms/{DemoSeeder.DormId(1)}",
            new UpdateDormRequest(DemoSeeder.DormId(1), "已更新简介", 4, "正常"));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal("已更新简介", (string?)(await Body(await student.GetAsync("/api/student/dorm")))["description"]);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/admin/dorms/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task TargetedAndAllAnnouncementsAreScopedAndReadsDeduplicated()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        using var target = Client(factory, DemoSeeder.StudentId(1));
        using var other = Client(factory, DemoSeeder.StudentId(3));
        var created = await manager.PostAsJsonAsync("/api/admin/announcements", new PublishAnnouncementRequest("单宿舍", "内容", [DemoSeeder.DormId(1)]));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = Guid.Parse((string)(await Body(created))["announcement"]!["id"]!);
        Assert.Equal(HttpStatusCode.OK, (await target.GetAsync($"/api/student/announcements/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/announcements/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await target.PostAsync($"/api/student/announcements/{id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await target.PostAsync($"/api/student/announcements/{id}/read", null)).StatusCode);
        Assert.Equal(1, (int)(await Body(await manager.GetAsync($"/api/admin/announcements/{id}")))["readCount"]!);
        var all = await manager.PostAsJsonAsync("/api/admin/announcements", new PublishAnnouncementRequest("全楼", "内容", [], true));
        Assert.Equal(HttpStatusCode.Created, all.StatusCode);
        var allId = Guid.Parse((string)(await Body(all))["announcement"]!["id"]!);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync($"/api/student/announcements/{allId}")).StatusCode);
    }

    [Fact]
    public async Task RepairAndFeedbackFollowOwnerAndStateRules()
    {
        using var factory = new ServerTestFactory();
        using var owner = Client(factory, DemoSeeder.StudentId(1));
        using var other = Client(factory, DemoSeeder.StudentId(2));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var repair = await owner.PostAsJsonAsync("/api/student/repairs", new CreateRepairRequest("阳台", "水管", "漏水", RepairUrgency.High, null));
        Assert.Equal(HttpStatusCode.Created, repair.StatusCode);
        var repairId = Guid.Parse((string)(await Body(repair))["order"]!["id"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/repairs/{repairId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/admin/repairs/{repairId}/complete", new { note = "完成" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/admin/repairs/{repairId}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/admin/repairs/{repairId}/progress", new { note = "维修中" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/admin/repairs/{repairId}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/admin/repairs/{repairId}/complete", new { note = "再次完成" })).StatusCode);
        Assert.Equal(3, (await Body(await owner.GetAsync($"/api/student/repairs/{repairId}")))["progress"]!.AsArray().Count);
        var feedback = await owner.PostAsJsonAsync("/api/student/feedback", new CreateFeedbackRequest("建议", "设施", "请改善"));
        Assert.Equal(HttpStatusCode.Created, feedback.StatusCode);
        var feedbackId = Guid.Parse((string)(await Body(feedback))["id"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/feedback/{feedbackId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/admin/feedback/{feedbackId}/reply", new { content = "已处理" })).StatusCode);
        Assert.Equal("已处理", (string?)(await Body(await owner.GetAsync($"/api/student/feedback/{feedbackId}")))["managerReply"]);
    }

    [Fact]
    public async Task ManagerCannotAccessAnotherBuildingRecords()
    {
        using var factory = new ServerTestFactory();
        using var owner = Client(factory, DemoSeeder.ManagerId);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/admin/violations")).StatusCode);
        var foreignManagerId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
            var buildingId = Guid.NewGuid();
            db.Buildings.Add(new Building { Id = buildingId, Name = "外楼", CreatedAt = DateTimeOffset.UtcNow });
            db.Users.Add(new User { Id = foreignManagerId, Name = "外楼宿管", Role = UserRole.DormManager,
                BuildingId = buildingId, Status = "在职", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        using var foreign = Client(factory, foreignManagerId);
        Assert.Empty((await Body(await foreign.GetAsync("/api/admin/violations"))).AsArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await foreign.GetAsync($"/api/admin/violations/{Guid.Parse("80000000-0000-0000-0000-000000000001")}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await foreign.GetAsync($"/api/admin/dorms/{DemoSeeder.DormId(1)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await foreign.GetAsync($"/api/admin/repairs/{Guid.Parse("60000000-0000-0000-0000-000000000001")}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await foreign.GetAsync($"/api/admin/feedback/{Guid.Parse("70000000-0000-0000-0000-000000000001")}")).StatusCode);
    }

    [Fact]
    public async Task DevelopmentResetRecreatesSeedWithoutDuplicates()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsync("/api/demo/reset", null)).StatusCode);
        manager.DefaultRequestHeaders.Add("X-DormLink-Confirm-Reset", "RESET");
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync("/api/demo/reset", null)).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        Assert.Equal(4, await db.Dorms.CountAsync());
        Assert.Equal(3, await db.Announcements.CountAsync());
        Assert.Equal(8, (await db.Database.GetAppliedMigrationsAsync()).Count());
    }

    [Fact]
    public async Task MemberCreationAndRemovalRespectCapacityWithoutPhysicalDeletion()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var dormId = DemoSeeder.DormId(1);
        var first = await manager.PostAsJsonAsync($"/api/admin/dorms/{dormId}/members",
            new CreateMemberRequest(dormId, "新增甲", "2024999001", DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var second = await manager.PostAsJsonAsync($"/api/admin/dorms/{dormId}/members",
            new CreateMemberRequest(dormId, "新增乙", "2024999002", DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/admin/dorms/{dormId}/members",
            new CreateMemberRequest(dormId, "超员", "2024999003", DateTimeOffset.UtcNow))).StatusCode);
        var id = Guid.Parse((string)(await Body(first))["id"]!);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/admin/students/{id}/dorm")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        Assert.NotNull(await db.Users.FindAsync(id));
        Assert.Null((await db.Users.FindAsync(id))!.DormId);
        Assert.Equal(3, (await Body(await manager.GetAsync($"/api/admin/dorms/{dormId}")))["members"]!.AsArray().Count);
    }

    [Fact]
    public async Task ViolationCrudIsManagerOnlyAndBadRequestsUseProblemDetails()
    {
        using var factory = new ServerTestFactory();
        using var manager = Client(factory, DemoSeeder.ManagerId);
        using var student = Client(factory, DemoSeeder.StudentId(1));
        var bad = await manager.PostAsJsonAsync("/api/admin/violations",
            new CreateViolationRequest(DemoSeeder.DormId(1), "", DateTimeOffset.UtcNow, ""));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("application/problem+json", bad.Content.Headers.ContentType?.MediaType);
        var created = await manager.PostAsJsonAsync("/api/admin/violations",
            new CreateViolationRequest(DemoSeeder.DormId(1), "卫生", DateTimeOffset.UtcNow, "人工测试"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = Guid.Parse((string)(await Body(created))["id"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync($"/api/admin/violations/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PutAsJsonAsync($"/api/admin/violations/{id}",
            new UpdateViolationRequest(id, "已处理", ViolationStatus.Resolved))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/admin/violations/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/admin/violations/{id}")).StatusCode);
    }
}
