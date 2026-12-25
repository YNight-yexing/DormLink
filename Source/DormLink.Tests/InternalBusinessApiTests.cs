using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DormLink.Contracts;
using DormLink.Server.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DormLink.Tests;

public sealed class InternalBusinessApiTests
{
    [Fact]
    public async Task ClaimingOwnAffairDoesNotNotifySelf()
    {
        using var factory = new ServerTestFactory();
        using var student = Client(factory, DemoSeeder.StudentId(1));
        var created = await student.PostAsJsonAsync("/api/student/affairs", new AffairCreate("自己处理", "自愿处理", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = Id(await Json(created));
        Assert.Equal(HttpStatusCode.OK, (await student.PostAsync($"/api/student/affairs/{id}/claim", null)).StatusCode);
        var notices = (await Json(await student.GetAsync("/api/student/notifications"))).AsArray();
        Assert.DoesNotContain(notices, x => x!["relatedType"]?.GetValue<string>() == "affair" &&
            x["relatedId"]?.GetValue<string>() == id.ToString());
    }

    private static HttpClient Client(ServerTestFactory factory, Guid id)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-DormLink-UserId", id.ToString());
        return client;
    }
    private static async Task<JsonNode> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    private static Guid Id(JsonNode node) => Guid.Parse((string)node["id"]!);

    [Fact]
    public async Task AffairsArePrivateToDormAndCannotBeCompletedTwice()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(1));
        using var b = Client(factory, DemoSeeder.StudentId(2));
        using var other = Client(factory, DemoSeeder.StudentId(3));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var created = await a.PostAsJsonAsync("/api/student/affairs", new AffairCreate("测试事务", "自愿处理", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = Id(await Json(created));
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync($"/api/student/affairs/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/affairs/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/student/affairs")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.PostAsync($"/api/student/affairs/{id}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync($"/api/student/affairs/{id}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.PostAsJsonAsync($"/api/student/affairs/{id}/complete", new AffairComplete(false, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync($"/api/student/affairs/{id}/complete", new AffairComplete(false, null))).StatusCode);
    }

    [Fact]
    public async Task ExpenseSplitAndSettlementRespectOwnershipAndTotals()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(1));
        using var b = Client(factory, DemoSeeder.StudentId(2));
        using var other = Client(factory, DemoSeeder.StudentId(3));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var added = await manager.PostAsJsonAsync($"/api/admin/dorms/{DemoSeeder.DormId(1)}/members",
            new CreateMemberRequest(DemoSeeder.DormId(1), "第三位", "2024999999", DateTimeOffset.UtcNow));
        var thirdId = Id(await Json(added));
        var request = new PublicExpenseCreate("十元支出", 10m, DemoSeeder.StudentId(1),
            [DemoSeeder.StudentId(1), DemoSeeder.StudentId(2), thirdId], "日用品", DateTimeOffset.UtcNow, null, null);
        var payerBefore = await Json(await a.GetAsync("/api/student/expenses/mine"));
        var debtorBefore = await Json(await b.GetAsync("/api/student/expenses/mine"));
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/student/expenses", request with { Amount = 0m })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await a.PostAsJsonAsync("/api/student/expenses", request with
        { ParticipantIds = [DemoSeeder.StudentId(1), DemoSeeder.StudentId(3)] })).StatusCode);
        var created = await a.PostAsJsonAsync("/api/student/expenses", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var node = await Json(created); var id = Id(node);
        var debtorNotices = (await Json(await b.GetAsync("/api/student/notifications"))).AsArray();
        Assert.Single(debtorNotices, x => x!["relatedType"]?.GetValue<string>() == "expense" &&
            x["relatedId"]?.GetValue<string>() == id.ToString());
        var shares = node["shares"]!.AsArray().Select(x => (decimal)x!["amount"]!).ToArray();
        Assert.Equal([3.34m, 3.33m, 3.33m], shares);
        Assert.Equal(10m, shares.Sum());
        var payerAfter = await Json(await a.GetAsync("/api/student/expenses/mine"));
        var debtorAfter = await Json(await b.GetAsync("/api/student/expenses/mine"));
        Assert.Equal(6.66m, (decimal)payerAfter["toReceive"]! - (decimal)payerBefore["toReceive"]!);
        Assert.Equal(3.33m, (decimal)debtorAfter["toRepay"]! - (decimal)debtorBefore["toRepay"]!);
        var memberTotals = (await Json(await a.GetAsync("/api/student/expenses/members"))).AsArray();
        var payerTotals = memberTotals.Single(x => (string)x!["memberId"]! == DemoSeeder.StudentId(1).ToString())!;
        Assert.Equal(20m, (decimal)payerTotals["advanced"]!); // 含初始化时的10元公共清洁用品
        Assert.Equal(8.34m, (decimal)payerTotals["share"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/expenses/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await b.DeleteAsync($"/api/student/expenses/{id}")).StatusCode);
        var bShare = Guid.Parse((string)node["shares"]!.AsArray()[1]!["id"]!);
        Assert.Equal(HttpStatusCode.OK, (await b.PostAsync($"/api/student/expenses/{id}/shares/{bShare}/settle", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.DeleteAsync($"/api/student/expenses/{id}")).StatusCode);
    }

    [Fact]
    public async Task AffairExpenseLinkAndFailedCompletionRollBack()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(1));
        using var b = Client(factory, DemoSeeder.StudentId(2));
        var created = await a.PostAsJsonAsync("/api/student/affairs", new AffairCreate("购买用品", "自愿", null));
        var id = Id(await Json(created));
        var invalid = new PublicExpenseCreate("用品", 10m, DemoSeeder.StudentId(2),
            [DemoSeeder.StudentId(2), DemoSeeder.StudentId(3)], "日用品", DateTimeOffset.UtcNow, null, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await b.PostAsJsonAsync($"/api/student/affairs/{id}/complete", new AffairComplete(true, invalid))).StatusCode);
        Assert.Equal("Unhandled", (string)(await Json(await b.GetAsync($"/api/student/affairs/{id}")))["status"]!);
        var valid = invalid with { ParticipantIds = [DemoSeeder.StudentId(1), DemoSeeder.StudentId(2)] };
        var finished = await b.PostAsJsonAsync($"/api/student/affairs/{id}/complete", new AffairComplete(true, valid));
        Assert.Equal(HttpStatusCode.OK, finished.StatusCode);
        var expenseId = Guid.Parse((string)(await Json(finished))["expenseId"]!);
        var expense = await Json(await a.GetAsync($"/api/student/expenses/{expenseId}"));
        Assert.Equal(id.ToString(), (string)expense["affairId"]!);
        Assert.Equal(2, expense["shares"]!.AsArray().Count);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        Assert.True(await db.StudentNotices.AnyAsync(x => x.RelatedId == expenseId));
    }

    [Fact]
    public async Task MomentsAndResourcesArePrivateAndOwnerEditable()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(1));
        using var b = Client(factory, DemoSeeder.StudentId(2));
        using var other = Client(factory, DemoSeeder.StudentId(3));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var moment = await a.PostAsJsonAsync("/api/student/moments", new DormMomentCreate("一起学习", null));
        var momentId = Id(await Json(moment));
        var image = "data:image/png;base64," + Convert.ToBase64String([137, 80, 78, 71]);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/student/moments",
            new DormMomentCreate("本地路径", @"C:\\photo.png"))).StatusCode);
        var imageMoment = await Json(await a.PostAsJsonAsync("/api/student/moments", new DormMomentCreate("有图片", image)));
        var otherView = await Json(await b.GetAsync($"/api/student/moments/{Id(imageMoment)}"));
        Assert.Equal(image, otherView["imagePath"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync($"/api/student/moments/{momentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/moments/{momentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await b.DeleteAsync($"/api/student/moments/{momentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/student/moments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/student/moments/{momentId}", new DormMomentCreate("修改后", null))).StatusCode);
        var resource = await a.PostAsJsonAsync("/api/student/resources", new SharedResourceCreate("Wi-Fi", "说明", "连接方式", null));
        var resourceId = Id(await Json(resource));
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/resources/{resourceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await b.DeleteAsync($"/api/student/resources/{resourceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PutAsJsonAsync($"/api/student/resources/{resourceId}", new SharedResourceCreate("Wi-Fi", "说明", "已修改", null))).StatusCode);
    }

    [Fact]
    public async Task RotationAndNotificationsArePerStudent()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(3));
        using var b = Client(factory, DemoSeeder.StudentId(4));
        using var other = Client(factory, DemoSeeder.StudentId(1));
        var aBefore = (int)(await Json(await a.GetAsync("/api/student/notifications/unread-count")))["count"]!;
        var bBefore = (int)(await Json(await b.GetAsync("/api/student/notifications/unread-count")))["count"]!;
        var plan = await a.PostAsJsonAsync("/api/student/rotations", new RotationPlanCreate("值日", "按天轮换",
            DateOnly.FromDateTime(DateTime.Now), [DemoSeeder.StudentId(3), DemoSeeder.StudentId(4)]));
        Assert.Equal(HttpStatusCode.Created, plan.StatusCode);
        var node = await Json(plan); var id = Id(node);
        Assert.Equal(DemoSeeder.StudentId(3).ToString(), (string)node["tasks"]!.AsArray()[0]!["memberId"]!);
        Assert.Equal(DemoSeeder.StudentId(4).ToString(), (string)node["tasks"]!.AsArray()[1]!["memberId"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/student/rotations/{id}")).StatusCode);
        var task = Guid.Parse((string)node["tasks"]!.AsArray()[0]!["id"]!);
        Assert.Equal(bBefore, (int)(await Json(await b.GetAsync("/api/student/notifications/unread-count")))["count"]!);
        Assert.Equal(aBefore + 1, (int)(await Json(await a.GetAsync("/api/student/notifications/unread-count")))["count"]!);
        Assert.Equal(HttpStatusCode.Forbidden, (await b.PostAsync($"/api/student/rotations/{id}/tasks/{task}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PostAsync($"/api/student/rotations/{id}/tasks/{task}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync($"/api/student/rotations/{id}/tasks/{task}/complete", null)).StatusCode);
        var unread = await Json(await a.GetAsync("/api/student/notifications/unread-count"));
        Assert.Equal(aBefore, (int)unread["count"]!);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PostAsync("/api/student/notifications/read-all", null)).StatusCode);
        Assert.Equal(0, (int)(await Json(await a.GetAsync("/api/student/notifications/unread-count")))["count"]!);
        Assert.Equal(bBefore, (int)(await Json(await b.GetAsync("/api/student/notifications/unread-count")))["count"]!);
    }

    [Fact]
    public async Task RotationContinuesAfterThirtyDaysWithoutDuplicatingTodayReminder()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(3));
        using var b = Client(factory, DemoSeeder.StudentId(4));
        var start = DateOnly.FromDateTime(DateTime.Now).AddDays(-31);
        var response = await a.PostAsJsonAsync("/api/student/rotations",
            new RotationPlanCreate("长期值日", "", start, [DemoSeeder.StudentId(3), DemoSeeder.StudentId(4)]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var first = await Json(await a.GetAsync("/api/student/rotations"));
        Assert.True(first["tasks"]!.AsArray().Count > 30);
        var today = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
        var todayTask = first["tasks"]!.AsArray().Single(x => x!["date"]!.GetValue<string>() == today)!;
        Assert.Equal(DemoSeeder.StudentId(4).ToString(), todayTask["memberId"]!.GetValue<string>());
        var firstCount = first["tasks"]!.AsArray().Count;
        var second = await Json(await b.GetAsync("/api/student/rotations"));
        Assert.Equal(firstCount, second["tasks"]!.AsArray().Count);
        var aNotices = (await Json(await a.GetAsync("/api/student/notifications"))).AsArray();
        var bNotices = (await Json(await b.GetAsync("/api/student/notifications"))).AsArray();
        Assert.DoesNotContain(aNotices, x => x!["relatedType"]?.GetValue<string>() == "rotation");
        Assert.Single(bNotices, x => x!["relatedType"]?.GetValue<string>() == "rotation");
    }

    [Fact]
    public async Task UnsettledExpenseCanBeEditedAndRotationRepublished()
    {
        using var factory = new ServerTestFactory();
        using var a = Client(factory, DemoSeeder.StudentId(3));
        var expenseRequest = new PublicExpenseCreate("旧名称", 9m, DemoSeeder.StudentId(3),
            [DemoSeeder.StudentId(3), DemoSeeder.StudentId(4)], "日用品", DateTimeOffset.UtcNow, null, null);
        var created = await a.PostAsJsonAsync("/api/student/expenses", expenseRequest);
        var expenseId = Id(await Json(created));
        var updated = await a.PutAsJsonAsync($"/api/student/expenses/{expenseId}", new PublicExpenseUpdate("新名称", 10m,
            DemoSeeder.StudentId(3), [DemoSeeder.StudentId(3), DemoSeeder.StudentId(4)], "日用品", DateTimeOffset.UtcNow, null));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(10m, (decimal)(await Json(updated))["amount"]!);
        var plan = await a.PostAsJsonAsync("/api/student/rotations", new RotationPlanCreate("旧计划", "",
            DateOnly.FromDateTime(DateTime.Now), [DemoSeeder.StudentId(3), DemoSeeder.StudentId(4)]));
        var planId = Id(await Json(plan));
        var replaced = await a.PutAsJsonAsync($"/api/student/rotations/{planId}", new RotationPlanCreate("新计划", "",
            DateOnly.FromDateTime(DateTime.Now), [DemoSeeder.StudentId(4), DemoSeeder.StudentId(3)]));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.Equal(DemoSeeder.StudentId(4).ToString(), (string)(await Json(replaced))["tasks"]!.AsArray()[0]!["memberId"]!);
    }

    [Fact]
    public async Task ExistingAnnouncementRepairAndFeedbackGenerateNotices()
    {
        using var factory = new ServerTestFactory();
        using var student = Client(factory, DemoSeeder.StudentId(1));
        using var manager = Client(factory, DemoSeeder.ManagerId);
        var published = await manager.PostAsJsonAsync("/api/admin/announcements",
            new PublishAnnouncementRequest("通知测试", "内容", [DemoSeeder.DormId(1)]));
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        var repair = await student.PostAsJsonAsync("/api/student/repairs",
            new CreateRepairRequest("阳台", "水管", "漏水", RepairUrgency.Normal, null));
        var repairId = Guid.Parse((string)(await Json(repair))["order"]!["id"]!);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/admin/repairs/{repairId}/accept", null)).StatusCode);
        var feedback = await student.PostAsJsonAsync("/api/student/feedback",
            new CreateFeedbackRequest("建议", "设施", "请改进"));
        var feedbackId = Id(await Json(feedback));
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/admin/feedback/{feedbackId}/reply",
            new { content = "已收到" })).StatusCode);
        var notices = (await Json(await student.GetAsync("/api/student/notifications"))).AsArray();
        var types = notices.Select(x => (string)x!["type"]!).ToArray();
        Assert.Contains("Announcement", types);
        Assert.Contains("Repair", types);
        Assert.Contains("Feedback", types);
        var before = (int)(await Json(await student.GetAsync("/api/student/notifications/unread-count")))["count"]!;
        var noticeId = Id(notices.First(x => (string)x!["type"]! == "Feedback")!);
        Assert.Equal(HttpStatusCode.OK, (await student.PostAsync($"/api/student/notifications/{noticeId}/read", null)).StatusCode);
        Assert.Equal(before - 1, (int)(await Json(await student.GetAsync("/api/student/notifications/unread-count")))["count"]!);
    }

    [Fact]
    public async Task DatabaseFailureDuringExpenseNotificationRollsBackAffairCompletion()
    {
        using var factory = new ServerTestFactory();
        using var student = Client(factory, DemoSeeder.StudentId(1));
        var affair = await student.PostAsJsonAsync("/api/student/affairs", new AffairCreate("回滚测试", "产生费用", null));
        var id = Id(await Json(affair));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER FailExpenseNotice BEFORE INSERT ON StudentNotices WHEN NEW.RelatedType = 'expense' BEGIN SELECT RAISE(ABORT, 'forced failure'); END");
        }
        var expense = new PublicExpenseCreate("回滚账目", 10m, DemoSeeder.StudentId(1),
            [DemoSeeder.StudentId(1), DemoSeeder.StudentId(2)], "日用品", DateTimeOffset.UtcNow, null, null);
        var response = await student.PostAsJsonAsync($"/api/student/affairs/{id}/complete", new AffairComplete(true, expense));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("Unhandled", (string)(await Json(await student.GetAsync($"/api/student/affairs/{id}")))["status"]!);
        using var checkScope = factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        Assert.False(await checkDb.PublicExpenses.AnyAsync(x => x.AffairId == id));
        Assert.False(await checkDb.StudentNotices.AnyAsync(x => x.RelatedType == "expense" && x.Content.Contains("回滚账目")));
    }
}
