using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class StudentUnreadFlowTests
{
    [Theory]
    [InlineData(StudentPageKind.Affairs)]
    [InlineData(StudentPageKind.Ledger)]
    [InlineData(StudentPageKind.Repairs)]
    [InlineData(StudentPageKind.Feedback)]
    [InlineData(StudentPageKind.Announcements)]
    public async Task ViewingEveryItemThroughPageClearsItsBadge(StudentPageKind kind)
    {
        var service = new MockStudentDataService();
        var page = new StudentPageViewModel(kind, service, _ => { }, () => { });
        await page.LoadAsync();

        foreach (var row in page.Rows.ToArray()) await page.ViewAsync(row);

        var after = await service.GetSnapshotAsync();
        switch (kind)
        {
            case StudentPageKind.Affairs:
                Assert.DoesNotContain(after.Affairs, StudentUnreadRules.HasUnreadAffair);
                break;
            case StudentPageKind.Ledger:
                Assert.DoesNotContain(after.Expenses, StudentUnreadRules.HasUnreadExpense);
                break;
            case StudentPageKind.Repairs:
                Assert.DoesNotContain(after.Repairs, StudentUnreadRules.HasUnreadRepairResult);
                break;
            case StudentPageKind.Feedback:
                Assert.DoesNotContain(after.Feedbacks, StudentUnreadRules.HasUnreadFeedbackReply);
                break;
            case StudentPageKind.Announcements:
                Assert.DoesNotContain(after.Announcements, x => !x.IsRead);
                break;
        }
        var relatedType = kind switch
        {
            StudentPageKind.Affairs => NotificationType.Affair,
            StudentPageKind.Ledger => NotificationType.Expense,
            StudentPageKind.Repairs => NotificationType.Repair,
            StudentPageKind.Feedback => NotificationType.Feedback,
            _ => NotificationType.Announcement
        };
        Assert.DoesNotContain(after.Notifications, x => x.Type == relatedType && !x.IsRead);
    }

    [Fact]
    public async Task OpeningEachUnreadItemClearsItsBadgeAndRelatedMessage()
    {
        var service = new MockStudentDataService();
        var initial = await service.GetSnapshotAsync();
        var affair = Assert.Single(initial.Affairs, StudentUnreadRules.HasUnreadAffair);
        var expense = Assert.Single(initial.Expenses, StudentUnreadRules.HasUnreadExpense);
        var repair = Assert.Single(initial.Repairs, StudentUnreadRules.HasUnreadRepairResult);
        var feedback = Assert.Single(initial.Feedbacks, StudentUnreadRules.HasUnreadFeedbackReply);
        var announcement = initial.Announcements.First(x => !x.IsRead);

        await service.MarkAffairReadAsync(affair.Id);
        await service.MarkExpenseReadAsync(expense.Id);
        await service.MarkRepairReadAsync(repair.Id);
        await service.MarkFeedbackReadAsync(feedback.Id);
        await service.MarkAnnouncementReadAsync(announcement.Id);

        var after = await service.GetSnapshotAsync();
        Assert.DoesNotContain(after.Affairs, StudentUnreadRules.HasUnreadAffair);
        Assert.DoesNotContain(after.Expenses, StudentUnreadRules.HasUnreadExpense);
        Assert.DoesNotContain(after.Repairs, StudentUnreadRules.HasUnreadRepairResult);
        Assert.DoesNotContain(after.Feedbacks, StudentUnreadRules.HasUnreadFeedbackReply);
        Assert.DoesNotContain(after.Announcements, x => x.Id == announcement.Id && !x.IsRead);
        Assert.DoesNotContain(after.Notifications, x => x.TargetId == affair.Id && !x.IsRead);
        Assert.DoesNotContain(after.Notifications, x => x.TargetId == expense.Id && !x.IsRead);
        Assert.DoesNotContain(after.Notifications, x => x.TargetId == repair.Id && !x.IsRead);
        Assert.DoesNotContain(after.Notifications, x => x.TargetId == feedback.Id && !x.IsRead);
        Assert.DoesNotContain(after.Notifications, x => x.TargetId == announcement.Id && !x.IsRead);
    }

    [Fact]
    public async Task ReadingMessageDoesNotPretendLinkedContentWasViewed()
    {
        var service = new MockStudentDataService();
        var initial = await service.GetSnapshotAsync();
        var notification = initial.Notifications.First(x => x.Type == NotificationType.Affair && !x.IsRead);

        await service.MarkNotificationReadAsync(notification.Id);

        var after = await service.GetSnapshotAsync();
        Assert.True(after.Notifications.Single(x => x.Id == notification.Id).IsRead);
        Assert.True(StudentUnreadRules.HasUnreadAffair(after.Affairs.Single(x => x.Id == notification.TargetId)));
    }

    [Fact]
    public async Task MarkingAllMessagesReadClearsOnlyMessageBadge()
    {
        var service = new MockStudentDataService();
        await service.MarkAllNotificationsReadAsync();

        var after = await service.GetSnapshotAsync();
        Assert.DoesNotContain(after.Notifications, x => !x.IsRead);
        Assert.Contains(after.Affairs, StudentUnreadRules.HasUnreadAffair);
        Assert.Contains(after.Announcements, x => !x.IsRead);
    }

    [Fact]
    public async Task OwnNewAffairsAndExpensesDoNotCreateUnreadBadges()
    {
        var service = new MockStudentDataService();
        var initial = await service.GetSnapshotAsync();
        await service.AddAffairAsync(new CreateAffairRequest("新事务", "说明"));
        await service.AddExpenseAsync(new CreateExpenseRequest("新支出", 10m, initial.CurrentStudentId,
            [initial.CurrentStudentId], null));

        var after = await service.GetSnapshotAsync();
        Assert.True(after.Affairs.First().IsRead);
        Assert.True(after.Expenses.First().IsRead);
        Assert.All(after.Notifications.Where(x => x.Summary is "新事务" or "新支出"), x => Assert.True(x.IsRead));
    }
}
