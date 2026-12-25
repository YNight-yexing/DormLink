using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed record AnnouncementDetail(AnnouncementDto Announcement, IReadOnlyList<Guid> DormIds, int ReadCount, int RecipientCount);

public sealed class AnnouncementService(DormLinkDbContext db, CurrentUserService identity, StudentNoticeService notices)
{
    public async Task<IReadOnlyList<AnnouncementDto>> ListAsync(bool admin)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var rows = await db.Announcements.Include(x => x.Publisher).Include(x => x.Targets).Include(x => x.Reads)
            .Where(x => admin ? x.Publisher.BuildingId == user.BuildingId : x.Targets.Any(t => t.DormId == user.DormId))
            .OrderByDescending(x => x.PublishedAt).ToListAsync();
        return rows.Select(x => Map(x, user.Id)).ToArray();
    }
    public async Task<AnnouncementDetail> DetailAsync(Guid id, bool admin)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var item = CurrentUserService.Found(await db.Announcements.Include(x => x.Publisher)
            .Include(x => x.Targets).Include(x => x.Reads)
            .SingleOrDefaultAsync(x => x.Id == id));
        CurrentUserService.Require(admin ? item.Publisher.BuildingId == user.BuildingId : item.Targets.Any(t => t.DormId == user.DormId), 403, "当前身份无权访问该公告。");
        var count = await db.Users.CountAsync(x => x.Role == UserRole.Student && x.DormId != null && item.Targets.Select(t => t.DormId).Contains(x.DormId.Value));
        return new(Map(item, user.Id), item.Targets.Select(x => x.DormId).ToArray(), item.Reads.Count, count);
    }
    public async Task<IReadOnlyList<AnnouncementReadDto>> ReadsAsync(Guid id)
    {
        await DetailAsync(id, true);
        return await db.AnnouncementReads.Where(x => x.AnnouncementId == id)
            .Select(x => new AnnouncementReadDto(x.AnnouncementId, x.StudentId, x.ReadAt)).ToArrayAsync();
    }
    public async Task<AnnouncementDetail> PublishAsync(PublishAnnouncementRequest request)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Title) && !string.IsNullOrWhiteSpace(request.Body), 400, "公告标题和正文不能为空。");
        var all = await db.Dorms.Where(x => x.BuildingId == manager.BuildingId).Select(x => x.Id).ToArrayAsync();
        var ids = request.AllDorms ? all : request.DormIds?.Distinct().ToArray() ?? [];
        CurrentUserService.Require(ids.Length > 0 && ids.All(all.Contains), 400, "公告接收范围不能为空或超出管理范围。");
        var item = new Announcement { Id = Guid.NewGuid(), Title = request.Title.Trim(), Content = request.Body.Trim(),
            PublisherId = manager.Id, PublishedAt = DateTimeOffset.UtcNow,
            Targets = ids.Select(x => new AnnouncementTarget { DormId = x }).ToList() };
        db.Announcements.Add(item);
        foreach (var dormId in ids)
            await notices.QueueDormAsync(dormId, NotificationType.Announcement, "新宿管公告", item.Title, "announcement", item.Id);
        await db.SaveChangesAsync(); return await DetailAsync(item.Id, true);
    }
    public async Task DeleteAsync(Guid id)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var item = CurrentUserService.Found(await db.Announcements.Include(x => x.Targets).Include(x => x.Reads)
            .SingleOrDefaultAsync(x => x.Id == id && x.PublisherId == manager.Id));
        db.StudentNotices.RemoveRange(db.StudentNotices.Where(x => x.RelatedType == "announcement" && x.RelatedId == id));
        db.AnnouncementReads.RemoveRange(item.Reads); db.AnnouncementTargets.RemoveRange(item.Targets);
        db.Announcements.Remove(item); await db.SaveChangesAsync();
    }
    public async Task ReadAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        await DetailAsync(id, false);
        if (!await db.AnnouncementReads.AnyAsync(x => x.AnnouncementId == id && x.StudentId == student.Id))
        {
            db.AnnouncementReads.Add(new AnnouncementRead { AnnouncementId = id, StudentId = student.Id, ReadAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
    }
    private static AnnouncementDto Map(Announcement x, Guid userId) => new(x.Id, x.Title, x.Content,
        x.Publisher.Name, x.PublishedAt, x.Reads.Any(r => r.StudentId == userId));
}
