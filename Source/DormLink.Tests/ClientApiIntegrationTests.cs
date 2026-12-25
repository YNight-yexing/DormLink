using DormLink.Client.Services;
using DormLink.Contracts;
using DormLink.Server.Data;
using Xunit;

namespace DormLink.Tests;

public sealed class ClientApiIntegrationTests
{
    [Fact]
    public async Task Api_services_complete_cross_role_repair_feedback_and_affair_expense()
    {
        using var factory = new ServerTestFactory();
        using var startup = factory.CreateClient();
        var identity = new DemoIdentity { UserId = DemoSeeder.StudentId(1) };
        using var http = new HttpClient(new IdentityHeaderHandler(identity) { InnerHandler = factory.Server.CreateHandler() })
        { BaseAddress = new Uri("http://localhost/") };
        var api = new ApiTransport(http);
        var student = new ApiStudentDataService(api, identity);
        var admin = new ApiAdminDataService(api, identity);
        await student.AddRepairAsync(new CreateRepairRequest("412房间", "灯具", "不亮", RepairUrgency.Normal, null));
        await student.AddFeedbackAsync(new CreateFeedbackRequest("楼道", "建议", "加强照明"));
        await student.AddAffairAsync(new CreateAffairRequest("买扫帚", "宿舍共用"));
        var first = await student.GetSnapshotAsync();
        var repair = first.Repairs.Single(x => x.FaultType == "灯具");
        var feedback = first.Feedbacks.Single(x => x.Title == "楼道");
        var affair = first.Affairs.Single(x => x.Title == "买扫帚");
        identity.UserId = DemoSeeder.ManagerId;
        Assert.Contains(await admin.GetRepairsAsync(), x => x.Id == repair.Id);
        Assert.Contains(await admin.GetFeedbacksAsync(), x => x.Id == feedback.Id);
        await admin.AddRepairProgressAsync(new AddRepairProgressRequest(repair.Id, RepairStatus.InProgress, "已受理，安排检修"));
        await admin.ReplyFeedbackAsync(feedback.Id, "已安排补灯");
        identity.UserId = DemoSeeder.StudentId(1);
        var updated = await student.GetSnapshotAsync();
        Assert.Equal(RepairStatus.InProgress, updated.Repairs.Single(x => x.Id == repair.Id).Status);
        Assert.Equal("已安排补灯", updated.Feedbacks.Single(x => x.Id == feedback.Id).ManagerReply);
        identity.UserId = DemoSeeder.StudentId(2);
        await student.AdvanceAffairAsync(affair.Id);
        await student.AdvanceAffairAsync(affair.Id, new CompleteAffairRequest(true, 12m));
        var second = await student.GetSnapshotAsync();
        Assert.Equal(AffairStatus.Completed, second.Affairs.Single(x => x.Id == affair.Id).Status);
        Assert.Contains(second.Expenses, x => x.RelatedAffairId == affair.Id && x.Amount == 12m);
        Assert.Equal(12m, second.Expenses.Single(x => x.RelatedAffairId == affair.Id).Shares.Sum(x => x.Amount));
    }

    [Fact]
    public async Task Api_services_read_database_and_share_announcement_changes()
    {
        using var factory = new ServerTestFactory();
        using var startup = factory.CreateClient();
        var identity = new DemoIdentity { UserId = DemoSeeder.ManagerId };
        using var http = new HttpClient(new IdentityHeaderHandler(identity) { InnerHandler = factory.Server.CreateHandler() })
        { BaseAddress = new Uri("http://localhost/") };
        var api = new ApiTransport(http);
        var admin = new ApiAdminDataService(api, identity);
        var student = new ApiStudentDataService(api, identity);
        var before = await admin.GetSnapshotAsync();
        Assert.Equal(4, before.Dorms.Count);
        Assert.NotEmpty(before.Repairs);
        var title = "HTTP联调公告";
        await admin.PublishAnnouncementAsync(new PublishAnnouncementRequest(title, "面向412宿舍", [DemoSeeder.DormId(1)]));
        identity.UserId = DemoSeeder.StudentId(1);
        var target = await student.GetSnapshotAsync();
        Assert.Contains(target.Announcements, x => x.Title == title);
        Assert.NotEmpty(target.Affairs);
        Assert.NotEmpty(target.Expenses);
        Assert.NotEmpty(target.Notifications);
        identity.UserId = DemoSeeder.StudentId(3);
        var other = await student.GetSnapshotAsync();
        Assert.DoesNotContain(other.Announcements, x => x.Title == title);
        Assert.DoesNotContain(other.Affairs, x => target.Affairs.Any(y => y.Id == x.Id));
    }
}
