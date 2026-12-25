using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class RotationPlanService(DormLinkDbContext db, CurrentUserService identity,
    StudentNoticeService notices, TimeProvider clock)
{
    private static RotationPlanDetail Map(RotationPlan x) => new(x.Id, x.DormId, x.Name, x.Description,
        x.CreatorId, x.StartDate, x.IsEnabled, x.CreatedAt, x.Tasks.OrderBy(t => t.Date)
            .Select(t => new RotationTaskDetail(t.Id, t.MemberId, t.Date, t.IsCompleted, t.CompletedAt)).ToArray());
    private async Task<RotationPlan> FindAsync(Guid id, User student)
    {
        var plan = await db.RotationPlans.Include(x => x.Tasks).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ApiException(404, "轮值计划不存在。");
        CurrentUserService.Require(plan.DormId == student.DormId, 403, "不能访问其他宿舍轮值安排。");
        return plan;
    }
    public async Task<RotationPlanDetail?> CurrentAsync()
    {
        var student = await identity.RequireAsync(UserRole.Student);
        // Read the task horizon under the same SQLite write transaction used to extend it.
        // The home page and unread refresh can request the same plan concurrently.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await db.RotationPlans.Include(x => x.Tasks).SingleOrDefaultAsync(x => x.DormId == student.DormId);
        if (plan is { IsEnabled: true }) await ExtendAndRemindAsync(plan);
        await transaction.CommitAsync();
        return plan is null ? null : Map(plan);
    }
    public async Task<RotationPlanDetail> DetailAsync(Guid id) => Map(await FindAsync(id, await identity.RequireAsync(UserRole.Student)));
    private async Task ValidateAsync(User student, RotationPlanCreate request)
    {
        CurrentUserService.Require(student.DormId is not null, 409, "学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Name), 400, "轮值名称不能为空。");
        CurrentUserService.Require(request.MemberIds is { Count: > 0 } && request.MemberIds.Distinct().Count() == request.MemberIds.Count, 400, "参与成员不能为空或重复。");
        var count = await db.Users.CountAsync(x => request.MemberIds.Contains(x.Id) && x.DormId == student.DormId &&
            x.Role == UserRole.Student && x.Status == "在住");
        CurrentUserService.Require(count == request.MemberIds.Count, 403, "参与成员必须属于本宿舍。");
    }
    private static List<RotationTask> Generate(Guid planId, RotationPlanCreate request) =>
        Enumerable.Range(0, 30).Select(day => new RotationTask { Id = Guid.NewGuid(), PlanId = planId,
            MemberId = request.MemberIds[day % request.MemberIds.Count], Sequence = day,
            Date = request.StartDate.AddDays(day) }).ToList();
    public async Task<RotationPlanDetail> CreateAsync(RotationPlanCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        await ValidateAsync(student, request);
        CurrentUserService.Require(!await db.RotationPlans.AnyAsync(x => x.DormId == student.DormId), 409, "本宿舍已有轮值计划，请使用重新发布。");
        var plan = new RotationPlan { Id = Guid.NewGuid(), DormId = student.DormId!.Value, Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? "", CreatorId = student.Id, StartDate = request.StartDate,
            IsEnabled = true, CreatedAt = clock.GetUtcNow() };
        plan.Tasks = Generate(plan.Id, request); db.RotationPlans.Add(plan);
        await RemindAsync(plan);
        await db.SaveChangesAsync(); return Map(plan);
    }
    public async Task<RotationPlanDetail> ReplaceAsync(Guid id, RotationPlanCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var plan = await FindAsync(id, student);
        await ValidateAsync(student, request);
        await using var tx = await db.Database.BeginTransactionAsync();
        var oldIds = plan.Tasks.Select(x => x.Id).ToArray();
        db.StudentNotices.RemoveRange(await db.StudentNotices.Where(x => x.RelatedType == "rotation" &&
            x.RelatedId != null && oldIds.Contains(x.RelatedId.Value)).ToArrayAsync());
        db.RotationTasks.RemoveRange(plan.Tasks);
        await db.SaveChangesAsync();
        plan.Name = request.Name.Trim(); plan.Description = request.Description?.Trim() ?? "";
        plan.StartDate = request.StartDate; plan.CreatorId = student.Id; plan.IsEnabled = true;
        plan.Tasks = Generate(plan.Id, request);
        db.RotationTasks.AddRange(plan.Tasks);
        await RemindAsync(plan); await db.SaveChangesAsync(); await tx.CommitAsync(); return Map(plan);
    }
    public async Task<RotationPlanDetail> EnableAsync(Guid id, bool enabled)
    {
        var student = await identity.RequireAsync(UserRole.Student); var plan = await FindAsync(id, student);
        plan.IsEnabled = enabled; await db.SaveChangesAsync(); return Map(plan);
    }
    public async Task<RotationPlanDetail> CompleteAsync(Guid id, Guid taskId)
    {
        var student = await identity.RequireAsync(UserRole.Student); var plan = await FindAsync(id, student);
        var task = plan.Tasks.FirstOrDefault(x => x.Id == taskId) ?? throw new ApiException(404, "轮值记录不存在。");
        CurrentUserService.Require(plan.IsEnabled && task.Date == DateOnly.FromDateTime(clock.GetLocalNow().Date), 409, "只能完成今天启用的轮值任务。");
        CurrentUserService.Require(task.MemberId == student.Id, 403, "只能完成自己的轮值任务。");
        CurrentUserService.Require(!task.IsCompleted, 409, "今天的轮值已完成。");
        task.IsCompleted = true; task.CompletedAt = clock.GetUtcNow();
        var reminders = await db.StudentNotices.Where(x => x.RecipientId == student.Id &&
            x.RelatedType == "rotation" && x.RelatedId == task.Id && !x.IsRead).ToArrayAsync();
        foreach (var reminder in reminders) { reminder.IsRead = true; reminder.ReadAt = clock.GetUtcNow(); }
        await db.SaveChangesAsync(); return Map(plan);
    }
    public async Task DeleteAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student); var plan = await FindAsync(id, student);
        var ids = plan.Tasks.Select(x => x.Id).ToArray();
        db.StudentNotices.RemoveRange(await db.StudentNotices.Where(x => x.RelatedType == "rotation" &&
            x.RelatedId != null && ids.Contains(x.RelatedId.Value)).ToArrayAsync());
        db.RotationPlans.Remove(plan); await db.SaveChangesAsync();
    }
    private async Task ExtendAndRemindAsync(RotationPlan plan)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().Date);
        var ordered = plan.Tasks.OrderBy(x => x.Sequence).ToArray();
        if (ordered.Length > 0)
        {
            var members = ordered.Select(x => x.MemberId).Distinct().ToArray();
            var last = ordered[^1];
            for (var date = last.Date.AddDays(1); date <= today.AddDays(365); date = date.AddDays(1))
            {
                var sequence = last.Sequence + 1;
                last = new RotationTask { Id = Guid.NewGuid(), PlanId = plan.Id, Date = date,
                    Sequence = sequence, MemberId = members[sequence % members.Length] };
                // The key is assigned here, so mark the new row Added explicitly.
                db.RotationTasks.Add(last);
            }
        }
        var futureTaskIds = plan.Tasks.Where(x => x.Date > today).Select(x => x.Id).ToArray();
        db.StudentNotices.RemoveRange(await db.StudentNotices.Where(x => x.RelatedType == "rotation" &&
            x.RelatedId != null && futureTaskIds.Contains(x.RelatedId.Value)).ToArrayAsync());
        await RemindAsync(plan);
        await db.SaveChangesAsync();
    }
    private async Task RemindAsync(RotationPlan plan)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().Date);
        var task = plan.Tasks.SingleOrDefault(x => x.Date == today && !x.IsCompleted);
        if (task is null || await db.StudentNotices.AnyAsync(x => x.RecipientId == task.MemberId &&
            x.RelatedType == "rotation" && x.RelatedId == task.Id)) return;
        notices.Queue(task.MemberId, NotificationType.Rotation, "轮值提醒", $"{task.Date}: {plan.Name}", "rotation", task.Id);
    }
}
