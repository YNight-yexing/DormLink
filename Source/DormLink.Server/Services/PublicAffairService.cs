using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class PublicAffairService(DormLinkDbContext db, CurrentUserService identity,
    StudentNoticeService notices, PublicExpenseService expenses)
{
    private static AffairDetail Map(PublicAffair x) => new(x.Id, x.DormId, x.Title, x.Description, x.PublisherId,
        x.PublishedAt, x.Deadline, x.Status, x.HandlerId, x.CompletedAt, x.HasExpense, x.ExpenseId);
    private async Task<PublicAffair> FindAsync(Guid id, User student)
    {
        var item = await db.PublicAffairs.FindAsync(id) ?? throw new ApiException(404, "公共事务不存在。");
        CurrentUserService.Require(item.DormId == student.DormId, 403, "不能访问其他宿舍事务。");
        return item;
    }
    public async Task<IReadOnlyList<AffairDetail>> ListAsync(AffairStatus? status)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var query = db.PublicAffairs.Where(x => x.DormId == student.DormId);
        if (status is not null) query = query.Where(x => x.Status == status);
        return (await query.OrderByDescending(x => x.PublishedAt).ToArrayAsync()).Select(Map).ToArray();
    }
    public async Task<AffairDetail> DetailAsync(Guid id) => Map(await FindAsync(id, await identity.RequireAsync(UserRole.Student)));
    public async Task<AffairDetail> CreateAsync(AffairCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        CurrentUserService.Require(student.DormId is not null, 409, "学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Title) && !string.IsNullOrWhiteSpace(request.Description), 400, "标题和说明不能为空。");
        var item = new PublicAffair { Id = Guid.NewGuid(), DormId = student.DormId!.Value,
            PublisherId = student.Id, Title = request.Title.Trim(), Description = request.Description.Trim(),
            PublishedAt = DateTimeOffset.UtcNow, Deadline = request.Deadline, Status = AffairStatus.Unhandled };
        db.PublicAffairs.Add(item);
        await notices.QueueDormAsync(item.DormId, NotificationType.Affair, "新公共事务", item.Title, "affair", item.Id, student.Id);
        await db.SaveChangesAsync(); return Map(item);
    }
    public async Task<AffairDetail> ClaimAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var item = await FindAsync(id, student);
        CurrentUserService.Require(item.Status == AffairStatus.Unhandled, 409, "事务不能重复认领。");
        item.Status = AffairStatus.InProgress; item.HandlerId = student.Id;
        if (item.PublisherId != student.Id)
            notices.Queue(item.PublisherId, NotificationType.Affair, "事务已被认领", item.Title, "affair", item.Id);
        await db.SaveChangesAsync(); return Map(item);
    }
    public async Task<AffairDetail> UnclaimAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var item = await FindAsync(id, student);
        CurrentUserService.Require(item.Status == AffairStatus.InProgress, 409, "事务不处于处理中。");
        CurrentUserService.Require(item.HandlerId == student.Id, 403, "只能取消自己的认领。");
        item.Status = AffairStatus.Unhandled; item.HandlerId = null;
        await db.SaveChangesAsync(); return Map(item);
    }
    public async Task<AffairDetail> CompleteAsync(Guid id, AffairComplete request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        await using var tx = await db.Database.BeginTransactionAsync();
        var item = await FindAsync(id, student);
        CurrentUserService.Require(item.Status is AffairStatus.Unhandled or AffairStatus.InProgress, 409, "事务已经完成或取消。");
        CurrentUserService.Require(request.HasExpense == (request.Expense is not null), 400, "费用选项与费用信息不一致。");
        if (request.HasExpense)
        {
            var expense = await expenses.CreateCoreAsync(student, request.Expense! with { AffairId = item.Id });
            item.ExpenseId = expense.Id; item.HasExpense = true;
        }
        item.Status = AffairStatus.Completed; item.HandlerId = student.Id; item.CompletedAt = DateTimeOffset.UtcNow;
        await notices.QueueDormAsync(item.DormId, NotificationType.Affair, "公共事务已完成", item.Title, "affair", item.Id, student.Id);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return Map(item);
    }
    public async Task<AffairDetail> CancelAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var item = await FindAsync(id, student);
        CurrentUserService.Require(item.PublisherId == student.Id, 403, "只能取消自己发布的事务。");
        CurrentUserService.Require(item.Status is AffairStatus.Unhandled or AffairStatus.InProgress, 409, "事务已经完成或取消。");
        item.Status = AffairStatus.Cancelled;
        await db.SaveChangesAsync(); return Map(item);
    }
}
