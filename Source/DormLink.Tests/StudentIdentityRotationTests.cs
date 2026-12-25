using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class StudentIdentityRotationTests
{
    private sealed class FixedClock : TimeProvider
    {
        private readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("test-shanghai", TimeSpan.FromHours(8), "测试时区", "测试时区");
        private DateTimeOffset _utcNow;

        public FixedClock(DateOnly date) => SetDate(date);
        public override TimeZoneInfo LocalTimeZone => _zone;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void SetDate(DateOnly date) => _utcNow = new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0)),
            TimeSpan.FromHours(8)).ToUniversalTime();
    }

    [Fact]
    public async Task AccountBindingAndReadStatesStayWithTheirStudent()
    {
        var clock = new FixedClock(new DateOnly(2026, 10, 23));
        var service = new MockStudentDataService(clock);
        var members = await service.GetDemoMembersAsync();
        await service.SelectStudentAsync("student-a", members[0].Id);
        var first = await service.GetSnapshotAsync();
        var affairId = first.Affairs.First(x => !x.IsRead).Id;
        var announcementId = first.Announcements.First(x => !x.IsRead).Id;
        await service.MarkAffairReadAsync(affairId);
        await service.MarkAnnouncementReadAsync(announcementId);
        await service.MarkAllNotificationsReadAsync();

        await service.SelectStudentAsync("student-b", members[1].Id);
        var second = await service.GetSnapshotAsync();
        Assert.Equal("student-b", second.CurrentAccount);
        Assert.Equal(members[1].Id, second.CurrentStudentId);
        Assert.False(second.Announcements.Single(x => x.Id == announcementId).IsRead);
        Assert.Contains(second.Notifications, x => !x.IsRead);
        Assert.DoesNotContain(second.Repairs, x => x.StudentId == members[0].Id);
        Assert.DoesNotContain(second.Feedbacks, x => x.StudentId == members[0].Id);

        await service.SelectStudentAsync("STUDENT-A", members[0].Id);
        var returned = await service.GetSnapshotAsync();
        Assert.True(returned.Affairs.Single(x => x.Id == affairId).IsRead);
        Assert.True(returned.Announcements.Single(x => x.Id == announcementId).IsRead);
        Assert.DoesNotContain(returned.Notifications, x => !x.IsRead);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SelectStudentAsync("student-a", members[1].Id));
    }

    [Fact]
    public async Task TodaysReminderIsPrivateUniqueAndCompletionBelongsToDueMember()
    {
        var clock = new FixedClock(new DateOnly(2026, 10, 23));
        var service = new MockStudentDataService(clock);
        var members = await service.GetDemoMembersAsync();
        await service.SelectStudentAsync("not-due", members[0].Id);
        var first = await service.GetSnapshotAsync();
        var schedule = Assert.Single(first.Rotations);
        Assert.Equal(members[2].Id, RotationGenerator.ForDate(schedule, first.Today)?.MemberId);
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(schedule, first.RotationCompletions,
            first.Today, members[0].Id));
        Assert.DoesNotContain(first.Notifications, x => x.Type == NotificationType.Rotation && x.Title == "今日轮值提醒");
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CompleteTodayRotationAsync(schedule.Id));

        await service.SelectStudentAsync("due", members[2].Id);
        for (var i = 0; i < 3; i++) await service.GetSnapshotAsync();
        var due = await service.GetSnapshotAsync();
        var reminder = Assert.Single(due.Notifications, x => x.Type == NotificationType.Rotation && x.Title == "今日轮值提醒");
        Assert.False(reminder.IsRead);
        Assert.Equal(members[2].Id, reminder.RecipientId);

        var page = new StudentPageViewModel(StudentPageKind.Rotation, service, _ => { }, () => { });
        await page.LoadAsync();
        var row = Assert.Single(page.Rows);
        Assert.Equal("已完成", row.ActionLabel);
        Assert.Equal("#FCE8EC", row.StatusBackground);
        Assert.True(row.ActionInDetail);
        Assert.Equal("#FCE8EC", page.CalendarDays.Single(x => x.Day == "23").Background);
        await page.ViewAsync(row);
        var viewed = await service.GetSnapshotAsync();
        Assert.True(viewed.Notifications.Single(x => x.Id == reminder.Id).IsRead);
        Assert.True(StudentUnreadRules.HasPendingTodayRotation(schedule, viewed.RotationCompletions,
            viewed.Today, members[2].Id));

        var completedDetails = await page.CompleteRotationFromDetailAsync(schedule.Id);
        Assert.Contains("已完成", completedDetails);
        Assert.Equal("#E2F5EB", page.CalendarDays.Single(x => x.Day == "23").Background);
        var done = await service.GetSnapshotAsync();
        Assert.Single(done.RotationCompletions, x => x.ScheduleId == schedule.Id && x.Date == done.Today);
        Assert.True(done.Notifications.Single(x => x.Id == reminder.Id).IsRead);
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(schedule, done.RotationCompletions,
            done.Today, members[2].Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CompleteTodayRotationAsync(schedule.Id));
        Assert.Single((await service.GetSnapshotAsync()).RotationCompletions);

        await service.SelectStudentAsync("not-due", members[0].Id);
        var notDue = await service.GetSnapshotAsync();
        Assert.DoesNotContain(notDue.Notifications, x => x.Id == reminder.Id);
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(schedule, notDue.RotationCompletions,
            notDue.Today, members[0].Id));
        clock.SetDate(new DateOnly(2026, 10, 27));
        await service.SelectStudentAsync("due", members[2].Id);
        var nextDue = await service.GetSnapshotAsync();
        Assert.Equal(2, nextDue.Notifications.Count(x => x.Type == NotificationType.Rotation && x.Title == "今日轮值提醒"));
    }

    [Fact]
    public async Task AnyDormMemberCanRepublishOnePlanWithoutNotifyingUnassignedMembers()
    {
        var clock = new FixedClock(new DateOnly(2026, 10, 23));
        var service = new MockStudentDataService(clock);
        var members = await service.GetDemoMembersAsync();
        await service.SelectStudentAsync("editor", members[1].Id);
        var original = Assert.Single((await service.GetSnapshotAsync()).Rotations);
        await service.PublishRotationAsync(new CreateRotationRequest("新值日", [members[1].Id, members[0].Id],
            new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.FromHours(8))));
        var edited = await service.GetSnapshotAsync();
        var current = Assert.Single(edited.Rotations);
        Assert.Equal("新值日", current.TaskName);
        Assert.NotEqual(original.Id, current.Id);
        Assert.True(StudentUnreadRules.HasPendingTodayRotation(edited.Rotations[0], edited.RotationCompletions,
            edited.Today, members[1].Id));
        Assert.Single(edited.Notifications, x => x.Type == NotificationType.Rotation && x.RecipientId == members[1].Id);

        var page = new StudentPageViewModel(StudentPageKind.Rotation, service, _ => { }, () => { });
        await page.LoadAsync();
        Assert.Equal("重新发布", page.CreateLabel);
        Assert.Equal("周雨", page.CalendarDays.Single(x => x.Day == "23").MemberName);
        Assert.Equal("", page.CalendarDays.Single(x => x.Day == "22").MemberName);
        var editor = page.CreateEditor();
        Assert.Equal("重新发布轮值日程", editor.Title);
        Assert.Equal("新值日", editor.Text("task"));
        Assert.Equal(new[] { members[1].Id, members[0].Id }, editor.SelectedIds("members"));

        await service.SelectStudentAsync("not-assigned-today", members[0].Id);
        var other = await service.GetSnapshotAsync();
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(other.Rotations[0], other.RotationCompletions,
            other.Today, members[0].Id));
        Assert.DoesNotContain(other.Notifications, x => x.Type == NotificationType.Rotation);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CompleteTodayRotationAsync(original.Id));

        await service.SelectStudentAsync("editor", members[1].Id);
        await service.CompleteTodayRotationAsync(current.Id);
        Assert.Single((await service.GetSnapshotAsync()).RotationCompletions);
        await service.SelectStudentAsync("not-assigned-today", members[0].Id);
        await service.PublishRotationAsync(new CreateRotationRequest("再次调整", [members[0].Id, members[1].Id],
            new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.FromHours(8))));
        var reassigned = await service.GetSnapshotAsync();
        Assert.Single(reassigned.Rotations);
        Assert.Empty(reassigned.RotationCompletions);
        Assert.True(StudentUnreadRules.HasPendingTodayRotation(reassigned.Rotations[0], reassigned.RotationCompletions,
            reassigned.Today, members[0].Id));
        Assert.Single(reassigned.Notifications, x => x.Type == NotificationType.Rotation);

        await service.PublishRotationAsync(new CreateRotationRequest("另一项轮值", [members[1].Id],
            new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.FromHours(8))));
        var latestForOther = await service.GetSnapshotAsync();
        Assert.Single(latestForOther.Rotations);
        Assert.DoesNotContain(latestForOther.Notifications, x => x.Type == NotificationType.Rotation);
        await service.SelectStudentAsync("editor", members[1].Id);
        Assert.Single((await service.GetSnapshotAsync()).Notifications, x => x.Type == NotificationType.Rotation);
    }

    [Fact]
    public async Task AnyDormMemberCanDeleteArrangementAndCalendarBecomesEmpty()
    {
        var clock = new FixedClock(new DateOnly(2026, 10, 23));
        var service = new MockStudentDataService(clock);
        var members = await service.GetDemoMembersAsync();
        await service.SelectStudentAsync("due-member", members[2].Id);
        var schedule = Assert.Single((await service.GetSnapshotAsync()).Rotations);
        await service.CompleteTodayRotationAsync(schedule.Id);

        await service.SelectStudentAsync("another-member", members[1].Id);
        var page = new StudentPageViewModel(StudentPageKind.Rotation, service, _ => { }, () => { });
        await page.LoadAsync();
        Assert.True(page.CanClearRotations);
        Assert.Single(page.Rows);

        await page.ClearRotationsAsync();
        var cleared = await service.GetSnapshotAsync();
        Assert.Empty(cleared.Rotations);
        Assert.Empty(cleared.RotationCompletions);
        Assert.DoesNotContain(cleared.Notifications, x => x.Type == NotificationType.Rotation);
        Assert.Empty(page.Rows);
        Assert.True(page.IsRotationEmpty);
        Assert.False(page.CanClearRotations);
        Assert.Equal("发布轮值", page.CreateLabel);
        Assert.All(page.CalendarDays, cell =>
        {
            Assert.Equal("#FFFFFF", cell.Background);
            Assert.Equal("", cell.MemberName);
        });

        await service.SelectStudentAsync("due-member", members[2].Id);
        var otherStudent = await service.GetSnapshotAsync();
        Assert.DoesNotContain(otherStudent.Notifications, x => x.Type == NotificationType.Rotation);
        Assert.Empty(otherStudent.Rotations);

        await service.PublishRotationAsync(new CreateRotationRequest("重新安排", [members[2].Id],
            new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.FromHours(8))));
        Assert.Single((await service.GetSnapshotAsync()).Rotations);
    }

    [Fact]
    public async Task MyAffairAppearsAsPersonalTodoAfterIVolunteer()
    {
        var service = new MockStudentDataService(new FixedClock(new DateOnly(2026, 10, 23)));
        var members = await service.GetDemoMembersAsync();
        await service.SelectStudentAsync("volunteer", members[0].Id);
        var affair = (await service.GetSnapshotAsync()).Affairs.First(x => x.Status == AffairStatus.Unhandled);
        await service.AdvanceAffairAsync(affair.Id);

        var home = new StudentPageViewModel(StudentPageKind.Home, service, _ => { }, () => { });
        await home.LoadAsync();
        Assert.Contains(home.Rows, x => x.Id == affair.Id && x.Title.StartsWith("我的待办 · "));
        await service.AdvanceAffairAsync(affair.Id);
        await home.LoadAsync();
        Assert.DoesNotContain(home.Rows, x => x.Id == affair.Id && x.Title.StartsWith("我的待办 · "));
    }
}
