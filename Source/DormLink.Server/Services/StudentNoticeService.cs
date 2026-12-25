using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class StudentNoticeService(DormLinkDbContext db, CurrentUserService identity)
{
    public void Queue(Guid recipientId, NotificationType type, string title, string content, string relatedType, Guid? relatedId)
    {
        db.StudentNotices.Add(new StudentNotice { Id = Guid.NewGuid(), RecipientId = recipientId, Type = type,
            Title = title, Content = content, RelatedType = relatedType, RelatedId = relatedId,
            CreatedAt = DateTimeOffset.UtcNow });
    }
    public async Task QueueDormAsync(Guid dormId, NotificationType type, string title, string content,
        string relatedType, Guid? relatedId, Guid? exceptUserId = null)
    {
        var ids = await db.Users.Where(x => x.DormId == dormId && x.Role == UserRole.Student && x.Status == "在住" &&
            x.Id != exceptUserId).Select(x => x.Id).ToArrayAsync();
        foreach (var id in ids) Queue(id, type, title, content, relatedType, relatedId);
    }
    public async Task QueueManagersAsync(Guid buildingId, NotificationType type, string title, string content,
        string relatedType, Guid relatedId)
    {
        var recipients = await db.Users.Where(x => x.BuildingId == buildingId &&
            x.Role == UserRole.DormManager && x.Status == "在职").Select(x => x.Id).ToArrayAsync();
        foreach (var id in recipients) Queue(id, type, title, content, relatedType, relatedId);
    }
    public async Task<IReadOnlyList<StudentNoticeDetail>> ListAsync(UserRole role = UserRole.Student)
    {
        var student = await identity.RequireAsync(role);
        return (await db.StudentNotices.Where(x => x.RecipientId == student.Id)
            .OrderByDescending(x => x.CreatedAt).ToArrayAsync()).Select(Map).ToArray();
    }
    public async Task<int> UnreadAsync()
    {
        var student = await identity.RequireAsync(UserRole.Student);
        return await db.StudentNotices.CountAsync(x => x.RecipientId == student.Id && !x.IsRead);
    }
    public async Task<StudentNoticeDetail> ReadAsync(Guid id, UserRole role = UserRole.Student)
    {
        var student = await identity.RequireAsync(role);
        var notice = await db.StudentNotices.FindAsync(id) ?? throw new ApiException(404, "通知不存在。");
        CurrentUserService.Require(notice.RecipientId == student.Id, 403, "无权查看此通知。");
        if (!notice.IsRead) { notice.IsRead = true; notice.ReadAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(); }
        return Map(notice);
    }
    public async Task ReadAllAsync(UserRole role = UserRole.Student)
    {
        var student = await identity.RequireAsync(role);
        var notices = await db.StudentNotices.Where(x => x.RecipientId == student.Id && !x.IsRead).ToArrayAsync();
        var now = DateTimeOffset.UtcNow;
        foreach (var notice in notices) { notice.IsRead = true; notice.ReadAt = now; }
        await db.SaveChangesAsync();
    }
    private static StudentNoticeDetail Map(StudentNotice x) => new(x.Id, x.RecipientId, x.Type, x.Title,
        x.Content, x.RelatedType, x.RelatedId, x.IsRead, x.CreatedAt, x.ReadAt);
}
