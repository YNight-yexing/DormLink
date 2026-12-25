using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class FeedbackService(DormLinkDbContext db, CurrentUserService identity, StudentNoticeService notices)
{
    private async Task<Feedback> FindAsync(Guid id, bool admin)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var item = CurrentUserService.Found(await db.Feedbacks.Include(x => x.Student).SingleOrDefaultAsync(x => x.Id == id));
        CurrentUserService.Require(admin ? item.Student.BuildingId == user.BuildingId : item.StudentId == user.Id, 403, "当前身份无权访问该反馈。");
        return item;
    }
    public async Task<IReadOnlyList<FeedbackDto>> ListAsync(bool admin, FeedbackStatus? status, string? keyword)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var query = db.Feedbacks.Include(x => x.Student).Where(x => admin ? x.Student.BuildingId == user.BuildingId : x.StudentId == user.Id);
        if (status is not null) query = query.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(keyword)) query = query.Where(x => x.Title.Contains(keyword) || x.Content.Contains(keyword));
        return await query.AsNoTracking().OrderByDescending(x => x.CreatedAt)
            .Select(x => new FeedbackDto(x.Id, x.StudentId, x.Title, x.FeedbackType, x.Content,
                x.CreatedAt, x.Status, x.ReplyContent, x.RepliedAt, false,
                x.Student.DormId ?? Guid.Empty, null)).ToArrayAsync();
    }
    public async Task<FeedbackDto> DetailAsync(Guid id, bool admin) => Map(await FindAsync(id, admin));
    public async Task<FeedbackDto> CreateAsync(CreateFeedbackRequest request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        CurrentUserService.Require(student.DormId is not null, 409, "当前学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Title) && !string.IsNullOrWhiteSpace(request.Type) && !string.IsNullOrWhiteSpace(request.Content), 400, "反馈标题、类型和内容不能为空。");
        if (request.ImageDataUrl is not null)
        {
            var separator = request.ImageDataUrl.IndexOf(',');
            CurrentUserService.Require(separator > 0 && separator < 40 &&
                (request.ImageDataUrl.StartsWith("data:image/png;base64,") || request.ImageDataUrl.StartsWith("data:image/jpeg;base64,")) &&
                request.ImageDataUrl.Length <= 2_800_000, 400, "图片仅支持 PNG/JPEG，大小不超过 2 MB。");
            try { CurrentUserService.Require(Convert.FromBase64String(request.ImageDataUrl[(separator + 1)..]).Length <= 2_097_152, 400, "图片不能超过 2 MB。"); }
            catch (FormatException) { throw new ApiException(400, "图片数据无效。"); }
        }
        var item = new Feedback { Id = Guid.NewGuid(), StudentId = student.Id, Title = request.Title.Trim(),
            FeedbackType = request.Type.Trim(), Content = request.Content.Trim(), ImageDataUrl = request.ImageDataUrl, Status = FeedbackStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow };
        db.Feedbacks.Add(item);
        await notices.QueueManagersAsync(student.BuildingId, NotificationType.Feedback, "新学生反馈", item.Title, "feedback", item.Id);
        await db.SaveChangesAsync(); return Map(item, student.DormId!.Value);
    }
    public async Task DeleteAsync(Guid id)
    {
        var item = await FindAsync(id, false);
        CurrentUserService.Require(item.Status == FeedbackStatus.Pending, 409, "只有待回复反馈可以删除。");
        db.StudentNotices.RemoveRange(await db.StudentNotices.Where(x => x.RelatedType == "feedback" && x.RelatedId == id).ToArrayAsync());
        db.Feedbacks.Remove(item); await db.SaveChangesAsync();
    }
    public async Task<FeedbackDto> ReplyAsync(Guid id, string content)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var item = await FindAsync(id, true);
        CurrentUserService.Require(item.Status == FeedbackStatus.Pending, 409, "反馈已回复。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(content), 400, "回复内容不能为空。");
        item.ReplyContent = content.Trim(); item.RepliedAt = DateTimeOffset.UtcNow; item.RepliedBy = manager.Id;
        item.Status = FeedbackStatus.Replied;
        notices.Queue(item.StudentId, NotificationType.Feedback, "反馈已回复", content.Trim(), "feedback", item.Id);
        await db.SaveChangesAsync(); return Map(item);
    }
    private static FeedbackDto Map(Feedback x, Guid? dormId = null) => new(x.Id, x.StudentId, x.Title, x.FeedbackType,
        x.Content, x.CreatedAt, x.Status, x.ReplyContent, x.RepliedAt, false, dormId ?? x.Student?.DormId ?? Guid.Empty, x.ImageDataUrl);
}
