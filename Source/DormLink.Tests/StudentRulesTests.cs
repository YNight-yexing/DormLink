using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class StudentRulesTests
{
    [Fact]
    public void SplitAlwaysPreservesTotal()
    {
        var members = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var shares = ExpenseSplitter.Split(42.50m, members);
        Assert.Equal(42.50m, shares.Sum(x => x.Amount));
        Assert.All(shares, x => Assert.Equal(x.Amount, decimal.Round(x.Amount, 2)));
    }

    [Fact]
    public void SplitDistributesRemainderInParticipantOrder()
    {
        var members = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var shares = ExpenseSplitter.Split(10m, members);
        Assert.Equal(new[] { 3.34m, 3.33m, 3.33m }, shares.Select(x => x.Amount));
        Assert.Equal(10m, shares.Sum(x => x.Amount));
    }

    [Fact]
    public void RotationFollowsSelectedOrder()
    {
        var members = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var schedule = new RotationScheduleDto(Guid.NewGuid(), "值日", members,
            new DateTimeOffset(2026, 10, 9, 0, 0, 0, TimeSpan.FromHours(8)), members[0], true);
        var entries = RotationGenerator.Generate(schedule, 5);
        Assert.Equal(new[] { members[0], members[1], members[2], members[0], members[1] }, entries.Select(x => x.MemberId));
        Assert.All(entries, x => Assert.Equal(TimeSpan.FromHours(8), x.Date.Offset));
        Assert.Equal(new DateTimeOffset(2026, 10, 11, 0, 0, 0, TimeSpan.FromHours(8)),
            RotationGenerator.ForDate(schedule, new DateOnly(2026, 10, 11))?.Date);
        var upcoming = RotationGenerator.Upcoming(schedule, schedule.StartDate.AddDays(4), 2);
        Assert.Equal(new[] { members[1], members[2] }, upcoming.Select(x => x.MemberId));
    }

    [Fact]
    public void MarkReadChangesNotificationState()
    {
        var original = new NotificationDto(Guid.NewGuid(), "公告", "摘要", NotificationType.Announcement,
            DateTimeOffset.Now, false, "查看公告", null);
        Assert.True(NotificationRules.MarkRead(original).IsRead);
        Assert.False(original.IsRead);
    }

    [Fact]
    public void AffairTransitionsAreSequential()
    {
        Assert.True(AffairRules.CanTransition(AffairStatus.Unhandled, AffairStatus.InProgress));
        Assert.True(AffairRules.CanTransition(AffairStatus.InProgress, AffairStatus.Completed));
        Assert.False(AffairRules.CanTransition(AffairStatus.Unhandled, AffairStatus.Completed));
        Assert.False(AffairRules.CanTransition(AffairStatus.Completed, AffairStatus.InProgress));
    }

    [Fact]
    public void RepairAndFeedbackStatusesAreDistinct()
    {
        Assert.Equal(3, Enum.GetValues<RepairStatus>().Length);
        Assert.Contains(RepairStatus.Pending, Enum.GetValues<RepairStatus>());
        Assert.Contains(RepairStatus.InProgress, Enum.GetValues<RepairStatus>());
        Assert.Contains(RepairStatus.Completed, Enum.GetValues<RepairStatus>());
        Assert.Equal(new[] { FeedbackStatus.Pending, FeedbackStatus.Replied }, Enum.GetValues<FeedbackStatus>());
    }

    [Theory]
    [InlineData(RepairStatus.Pending, false, false)]
    [InlineData(RepairStatus.InProgress, false, false)]
    [InlineData(RepairStatus.Completed, false, true)]
    [InlineData(RepairStatus.Completed, true, false)]
    public void RepairBadgeOnlyShowsForUnreadCompletedResult(RepairStatus status, bool isRead, bool expected)
    {
        var repair = new RepairOrderDto(Guid.NewGuid(), Guid.NewGuid(), "宿舍", "插座", "损坏",
            RepairUrgency.Normal, null, DateTimeOffset.Now, status, null, DateTimeOffset.Now, isRead);
        Assert.Equal(expected, StudentUnreadRules.HasUnreadRepairResult(repair));
    }

    [Theory]
    [InlineData(FeedbackStatus.Pending, false, false)]
    [InlineData(FeedbackStatus.Replied, false, true)]
    [InlineData(FeedbackStatus.Replied, true, false)]
    public void FeedbackBadgeOnlyShowsForUnreadReply(FeedbackStatus status, bool isRead, bool expected)
    {
        var feedback = new FeedbackDto(Guid.NewGuid(), Guid.NewGuid(), "建议", "设施", "内容",
            DateTimeOffset.Now, status, null, null, isRead);
        Assert.Equal(expected, StudentUnreadRules.HasUnreadFeedbackReply(feedback));
    }

    [Fact]
    public void ContentBadgesDependOnContentReadState()
    {
        var student = Guid.NewGuid();
        var affair = new AffairDto(Guid.NewGuid(), "事务", "说明", student, DateTimeOffset.Now,
            AffairStatus.Completed, null, null, DateTimeOffset.Now, false, null, false);
        var expense = new ExpenseDto(Guid.NewGuid(), "支出", 12m, student, [student],
            [new ExpenseShareDto(student, 12m)], DateTimeOffset.Now, null, student, false);

        Assert.True(StudentUnreadRules.HasUnreadAffair(affair));
        Assert.True(StudentUnreadRules.HasUnreadExpense(expense));
        Assert.False(StudentUnreadRules.HasUnreadAffair(affair with { IsRead = true }));
        Assert.False(StudentUnreadRules.HasUnreadExpense(expense with { IsRead = true }));
    }

    [Fact]
    public void RotationBadgeBelongsOnlyToTodaysUnfinishedMember()
    {
        var members = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var date = new DateOnly(2026, 10, 23);
        var schedule = new RotationScheduleDto(Guid.NewGuid(), "值日", members,
            new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.FromHours(8)), members[0], true);
        Assert.True(StudentUnreadRules.HasPendingTodayRotation(schedule, [], date, members[0]));
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(schedule, [], date, members[1]));
        var completion = new RotationCompletionDto(schedule.Id, date, members[0], schedule.StartDate);
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(schedule, [completion], date, members[0]));
        Assert.False(StudentUnreadRules.HasPendingTodayRotation(schedule, [], date.AddDays(-1), members[0]));
    }

    [Fact]
    public void CalendarDaysAreWhiteRedOrGreenFromDailyCompletion()
    {
        var member = Guid.NewGuid();
        var date = new DateOnly(2026, 10, 23);
        var schedule = new RotationScheduleDto(Guid.NewGuid(), "值日", [member],
            new DateTimeOffset(2026, 10, 23, 0, 0, 0, TimeSpan.FromHours(8)), member, true);
        Assert.Equal(RotationDayStatus.NoSchedule,
            RotationCalendarRules.ForDate([schedule], [], date.AddDays(-1)).Status);
        Assert.Equal(new RotationDaySummary(RotationDayStatus.Pending, 1, 0),
            RotationCalendarRules.ForDate([schedule], [], date));
        var completion = new RotationCompletionDto(schedule.Id, date, member, schedule.StartDate);
        Assert.Equal(new RotationDaySummary(RotationDayStatus.Completed, 1, 1),
            RotationCalendarRules.ForDate([schedule], [completion], date));
        var second = schedule with { Id = Guid.NewGuid() };
        Assert.Equal(new RotationDaySummary(RotationDayStatus.Pending, 2, 1),
            RotationCalendarRules.ForDate([schedule, second], [completion], date));
    }
}
