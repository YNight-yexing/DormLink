namespace DormLink.Contracts;

public static class StudentUnreadRules
{
    public static bool HasUnreadAffair(AffairDto affair) => !affair.IsRead;

    public static bool HasUnreadExpense(ExpenseDto expense) => !expense.IsRead;

    public static bool HasPendingTodayRotation(RotationScheduleDto rotation,
        IReadOnlyList<RotationCompletionDto> completions, DateOnly today, Guid studentId) =>
        RotationGenerator.ForDate(rotation, today)?.MemberId == studentId &&
        !completions.Any(x => x.ScheduleId == rotation.Id && x.Date == today);

    public static bool HasUnreadRepairResult(RepairOrderDto repair) =>
        repair.Status == RepairStatus.Completed && !repair.IsRead;

    public static bool HasUnreadFeedbackReply(FeedbackDto feedback) =>
        feedback.Status == FeedbackStatus.Replied && !feedback.IsRead;
}
