namespace DormLink.Contracts;

public static class ExpenseSplitter
{
    public static IReadOnlyList<ExpenseShareDto> Split(decimal amount, IReadOnlyList<Guid> participantIds)
    {
        if (amount <= 0 || amount != decimal.Round(amount, 2))
            throw new ArgumentOutOfRangeException(nameof(amount), "金额必须大于零且最多两位小数。");
        if (participantIds.Count == 0 || participantIds.Distinct().Count() != participantIds.Count)
            throw new ArgumentException("至少选择一位不同的分摊成员。", nameof(participantIds));

        var cents = decimal.ToInt64(amount * 100);
        var each = cents / participantIds.Count;
        var remainder = cents % participantIds.Count;
        return participantIds.Select((id, index) =>
            new ExpenseShareDto(id, (each + (index < remainder ? 1 : 0)) / 100m)).ToArray();
    }
}

public static class RotationGenerator
{
    public static RotationEntryDto? ForDate(RotationScheduleDto schedule, DateOnly date)
    {
        if (schedule.MemberIds.Count == 0) throw new ArgumentException("轮值成员不能为空。", nameof(schedule));
        var start = DateOnly.FromDateTime(schedule.StartDate.Date);
        var offset = date.DayNumber - start.DayNumber;
        if (offset < 0 || schedule.EndDate is DateOnly end && date > end) return null;
        return new RotationEntryDto(AtScheduleOffset(schedule, date),
            schedule.MemberIds[offset % schedule.MemberIds.Count]);
    }

    public static IReadOnlyList<RotationEntryDto> Generate(RotationScheduleDto schedule, int days)
    {
        if (schedule.MemberIds.Count == 0 || days < 0)
            throw new ArgumentException("轮值成员不能为空，天数不能为负数。");
        return Enumerable.Range(0, days)
            .Select(day => new RotationEntryDto(AtScheduleOffset(schedule, DateOnly.FromDateTime(schedule.StartDate.Date).AddDays(day)),
                schedule.MemberIds[day % schedule.MemberIds.Count])).ToArray();
    }

    public static IReadOnlyList<RotationEntryDto> Upcoming(RotationScheduleDto schedule, DateTimeOffset from, int days)
    {
        if (schedule.MemberIds.Count == 0 || days < 0)
            throw new ArgumentException("轮值成员不能为空，天数不能为负数。");
        var offset = Math.Max(0, (from.Date - schedule.StartDate.Date).Days);
        return Enumerable.Range(offset, days).Select(day =>
            new RotationEntryDto(AtScheduleOffset(schedule, DateOnly.FromDateTime(schedule.StartDate.Date).AddDays(day)),
                schedule.MemberIds[day % schedule.MemberIds.Count])).ToArray();
    }

    private static DateTimeOffset AtScheduleOffset(RotationScheduleDto schedule, DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue), schedule.StartDate.Offset);
}

public enum RotationDayStatus { NoSchedule, Pending, Completed }

public sealed record RotationDaySummary(RotationDayStatus Status, int ScheduledCount, int CompletedCount);

public static class RotationCalendarRules
{
    public static RotationDaySummary ForDate(IEnumerable<RotationScheduleDto> schedules,
        IReadOnlyList<RotationCompletionDto> completions, DateOnly date)
    {
        var scheduled = schedules.Where(x => RotationGenerator.ForDate(x, date) is not null).ToArray();
        var completed = scheduled.Count(x => completions.Any(c => c.ScheduleId == x.Id && c.Date == date));
        var status = scheduled.Length == 0 ? RotationDayStatus.NoSchedule :
            completed == scheduled.Length ? RotationDayStatus.Completed : RotationDayStatus.Pending;
        return new(status, scheduled.Length, completed);
    }
}

public sealed record PersonalExpenseAmounts(decimal Share, decimal Advanced, decimal ToRepay, decimal ToReceive);

public static class PersonalLedgerCalculator
{
    public static PersonalExpenseAmounts ForExpense(ExpenseDto expense, Guid studentId)
    {
        if (expense.Shares.Sum(x => x.Amount) != expense.Amount)
            throw new ArgumentException("分摊金额总和必须等于支出金额。", nameof(expense));
        var share = expense.Shares.FirstOrDefault(x => x.MemberId == studentId)?.Amount ?? 0m;
        var advanced = expense.PayerId == studentId ? expense.Amount : 0m;
        var personalShare = expense.Shares.FirstOrDefault(x => x.MemberId == studentId);
        return new(share, advanced, expense.PayerId == studentId || personalShare?.IsSettled == true ? 0m : share,
            expense.PayerId == studentId ? expense.Shares.Where(x => x.MemberId != studentId && !x.IsSettled).Sum(x => x.Amount) : 0m);
    }

    public static PersonalExpenseAmounts Total(IEnumerable<ExpenseDto> expenses, Guid studentId)
    {
        var parts = expenses.Select(x => ForExpense(x, studentId)).ToArray();
        return new(parts.Sum(x => x.Share), parts.Sum(x => x.Advanced),
            parts.Sum(x => x.ToRepay), parts.Sum(x => x.ToReceive));
    }
}

public static class AffairRules
{
    public static bool CanTransition(AffairStatus from, AffairStatus to) =>
        (from == AffairStatus.Unhandled && to == AffairStatus.InProgress) ||
        (from == AffairStatus.InProgress && to == AffairStatus.Completed);
}

public static class NotificationRules
{
    public static NotificationDto MarkRead(NotificationDto notification) => notification with { IsRead = true };
}
