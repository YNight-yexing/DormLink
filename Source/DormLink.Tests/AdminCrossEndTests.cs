using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class AdminCrossEndTests
{
    private static (MockDataStore Store, MockStudentDataService Student, MockAdminDataService Admin) Create()
    {
        var store = new MockDataStore();
        return (store, new MockStudentDataService(store), new MockAdminDataService(store));
    }

    [Theory]
    [InlineData(AdminPageKind.Home)]
    [InlineData(AdminPageKind.Dorms)]
    [InlineData(AdminPageKind.Roster)]
    [InlineData(AdminPageKind.Announcements)]
    [InlineData(AdminPageKind.Repairs)]
    [InlineData(AdminPageKind.Violations)]
    [InlineData(AdminPageKind.Feedback)]
    public async Task EveryManagerPageLoadsLiveData(AdminPageKind kind)
    {
        var (_, _, admin) = Create();
        var page = new AdminPageViewModel(kind, admin, _ => { }, _ => { });
        await page.LoadAsync();
        Assert.False(page.HasError);
        Assert.NotEmpty(page.Rows);
    }

    [Fact]
    public async Task ManagerAnnouncementFormValidatesTargetAndPublishes()
    {
        var (_, _, admin) = Create();
        var page = new AdminPageViewModel(AdminPageKind.Announcements, admin, _ => { }, _ => { });
        await page.LoadAsync();
        var editor = Assert.IsType<EditorDialogViewModel>(page.CreateEditor());
        editor.Fields.Single(x => x.Key == "title").Value = "表单公告";
        editor.Fields.Single(x => x.Key == "body").Value = "请保持安静";
        editor.Fields.Single(x => x.Key == "all").IsChecked = false;
        Assert.False(await editor.SubmitAsync());
        Assert.Contains("选择", editor.Error);
        editor.Fields.Single(x => x.Key == "dorms").Options[0].IsSelected = true;
        Assert.True(await editor.SubmitAsync());
        Assert.Contains(await admin.GetAnnouncementsAsync(), x => x.Title == "表单公告");
    }

    [Fact]
    public async Task DormAndMemberChangesAppearForStudentAndRosterIsDerived()
    {
        var (_, student, admin) = Create();
        var dorms = await admin.GetDormsAsync();
        var dorm = dorms.Single(x => x.RoomNumber == "412");
        var first = dorm.Members[0];
        await student.SelectStudentAsync("member-a", first.Id);
        await admin.UpdateDormAsync(new(dorm.Id, "新的宿舍简介", 4, "正常"));
        await admin.UpdateMemberAsync(new(first.Id, "林晨改名", "2024999001", first.MoveInAt, "在住"));
        await admin.RemoveMemberAsync(dorm.Members[^1].Id);
        await admin.AddMemberAsync(new(dorm.Id, "新同学", "2024999002", DateTimeOffset.Now));
        var seen = (await student.GetSnapshotAsync()).Dorm;
        Assert.Equal("新的宿舍简介", seen.Description);
        Assert.Equal(4, seen.Capacity);
        Assert.Contains(seen.Members, x => x.Name == "林晨改名" && x.StudentNumber == "2024999001");
        Assert.Contains(seen.Members, x => x.Name == "新同学");
        Assert.Equal((await admin.GetDormsAsync()).Sum(x => x.Members.Count), (await admin.GetStudentsAsync()).Count);
        Assert.Single(await admin.GetStudentsAsync("2024999002", "412"));
        Assert.Equal(6, (await admin.GetOverviewAsync()).StudentCount);
        await admin.RemoveMemberAsync(seen.Members.Single(x => x.Name == "新同学").Id);
        Assert.DoesNotContain((await student.GetSnapshotAsync()).Dorm.Members, x => x.Name == "新同学");
    }

    [Fact]
    public async Task TargetedAndAllAnnouncementsRespectDormAndReadCount()
    {
        var (_, student, admin) = Create();
        var dorms = await admin.GetDormsAsync();
        var first = dorms.Single(x => x.RoomNumber == "412");
        var second = dorms.Single(x => x.RoomNumber == "413");
        await admin.PublishAnnouncementAsync(new("只给412", "请检查门窗", [first.Id]));
        var targeted = (await admin.GetAnnouncementsAsync()).First(x => x.Title == "只给412");
        await student.SelectStudentAsync("student-413", second.Members[0].Id);
        Assert.DoesNotContain((await student.GetSnapshotAsync()).Announcements, x => x.Id == targeted.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => student.MarkAnnouncementReadAsync(targeted.Id));
        await student.SelectStudentAsync("student-412", first.Members[0].Id);
        var before = await student.GetSnapshotAsync();
        Assert.Contains(before.Announcements, x => x.Id == targeted.Id && !x.IsRead);
        Assert.Contains(before.Notifications, x => x.TargetId == targeted.Id && !x.IsRead);
        await student.MarkAnnouncementReadAsync(targeted.Id);
        Assert.Single(await admin.GetAnnouncementReadsAsync(targeted.Id));
        await admin.PublishAnnouncementAsync(new("全楼通知", "统一清洁", dorms.Select(x => x.Id).ToArray()));
        var all = (await admin.GetAnnouncementsAsync()).First(x => x.Title == "全楼通知");
        await student.SelectStudentAsync("student-413", second.Members[0].Id);
        Assert.Contains((await student.GetSnapshotAsync()).Announcements, x => x.Id == all.Id);
        await student.SelectStudentAsync("student-412", first.Members[0].Id);
        Assert.Contains((await student.GetSnapshotAsync()).Announcements, x => x.Id == all.Id);
    }

    [Fact]
    public async Task StudentRepairFlowsThroughManagerInValidOrder()
    {
        var (_, student, admin) = Create();
        var member = (await admin.GetDormsAsync()).First().Members[0];
        await student.SelectStudentAsync("repair-student", member.Id);
        await student.AddRepairAsync(new("书桌", "插座", "无法供电", RepairUrgency.High, null));
        var order = (await admin.GetRepairsAsync()).First(x => x.Description == "无法供电");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            admin.AddRepairProgressAsync(new(order.Id, RepairStatus.Completed, "跳过受理")));
        await admin.AddRepairProgressAsync(new(order.Id, RepairStatus.InProgress, "已安排维修"));
        var processing = (await student.GetSnapshotAsync()).Repairs.Single(x => x.Id == order.Id);
        Assert.Equal(RepairStatus.InProgress, processing.Status);
        Assert.Equal("已安排维修", processing.ManagerNote);
        Assert.Contains((await student.GetSnapshotAsync()).Notifications,
            x => x.TargetId == order.Id && x.Type == NotificationType.Repair);
        await admin.AddRepairProgressAsync(new(order.Id, RepairStatus.Completed, "已更换插座"));
        Assert.Equal(RepairStatus.Completed, (await student.GetSnapshotAsync()).Repairs.Single(x => x.Id == order.Id).Status);
        Assert.Equal(2, (await admin.GetRepairProgressAsync(order.Id)).Count);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            admin.AddRepairProgressAsync(new(order.Id, RepairStatus.Pending, "错误回退")));
    }

    [Fact]
    public async Task StudentFeedbackGetsOneReplyAndPrivateDataStaysOutOfAdminService()
    {
        var (_, student, admin) = Create();
        var member = (await admin.GetDormsAsync()).First().Members[0];
        await student.SelectStudentAsync("feedback-student", member.Id);
        await student.AddFeedbackAsync(new("新建议", "建议", "增加照明"));
        var item = (await admin.GetFeedbacksAsync()).First(x => x.Title == "新建议");
        await admin.ReplyFeedbackAsync(item.Id, "已安排检查");
        var updated = (await student.GetSnapshotAsync()).Feedbacks.Single(x => x.Id == item.Id);
        Assert.Equal(FeedbackStatus.Replied, updated.Status);
        Assert.Equal("已安排检查", updated.ManagerReply);
        Assert.NotNull(updated.RepliedAt);
        Assert.Contains((await student.GetSnapshotAsync()).Notifications,
            x => x.TargetId == item.Id && x.Type == NotificationType.Feedback && !x.IsRead);
        await Assert.ThrowsAsync<InvalidOperationException>(() => admin.ReplyFeedbackAsync(item.Id, "再次回复"));
        Assert.DoesNotContain(typeof(IAdminDataService).GetMethods(), method =>
            method.Name.Contains("Expense") || method.Name.Contains("Affair") ||
            method.Name.Contains("Moment") || method.Name.Contains("Rotation") ||
            method.Name.Contains("Resource"));
        Assert.DoesNotContain(typeof(IStudentDataService).GetMethods(), method => method.Name.Contains("Violation"));
    }

    [Fact]
    public async Task AdminOverviewAndViolationAreDynamicAndStudentDormDataIsIsolated()
    {
        var (_, student, admin) = Create();
        var dorms = await admin.GetDormsAsync();
        var first = dorms.Single(x => x.RoomNumber == "412");
        var second = dorms.Single(x => x.RoomNumber == "413");
        var initial = await admin.GetOverviewAsync();
        await admin.AddViolationAsync(new(second.Id, "占用走廊", DateTimeOffset.Now, "物品未收纳"));
        Assert.Contains(await admin.GetViolationsAsync(), x => x.Type == "占用走廊");
        await student.SelectStudentAsync("isolated", second.Members[0].Id);
        var snapshot = await student.GetSnapshotAsync();
        Assert.Equal("413", snapshot.Dorm.RoomNumber);
        Assert.Empty(snapshot.Affairs);
        Assert.Empty(snapshot.Expenses);
        Assert.Empty(snapshot.Rotations);
        await student.PublishRotationAsync(new("413轮值", [second.Members[0].Id], DateTimeOffset.Now.Date));
        await student.SelectStudentAsync("first-dorm", first.Members[0].Id);
        Assert.Single((await student.GetSnapshotAsync()).Rotations);
        Assert.DoesNotContain((await student.GetSnapshotAsync()).Rotations, x => x.TaskName == "413轮值");
        var affairId = (await student.GetSnapshotAsync()).Affairs[0].Id;
        await student.SelectStudentAsync("isolated", second.Members[0].Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => student.MarkAffairReadAsync(affairId));
        var home = new AdminPageViewModel(AdminPageKind.Home, admin, _ => { }, _ => { });
        await home.LoadAsync();
        Assert.Equal(initial.DormCount.ToString(), home.Stats.Single(x => x.Label == "宿舍总数").Value);
        await admin.AddRepairProgressAsync(new((await admin.GetRepairsAsync()).First(x => x.Status == RepairStatus.Pending).Id,
            RepairStatus.InProgress, "已受理"));
        Assert.Equal(initial.PendingRepairs - 1, (await admin.GetOverviewAsync()).PendingRepairs);
        await home.LoadAsync();
        Assert.Equal((await admin.GetOverviewAsync()).PendingRepairs.ToString(),
            home.Stats.Single(x => x.Label == "待受理报修").Value);
    }
}
