using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class DormContentService(DormLinkDbContext db, CurrentUserService identity)
{
    private static void ValidateMomentImage(string? image)
    {
        if (image is null) return;
        CurrentUserService.Require(image.Length <= 2_800_000 &&
            (image.StartsWith("data:image/png;base64,") || image.StartsWith("data:image/jpeg;base64,")),
            400, "图片仅支持 PNG/JPEG，大小不超过 2 MB。");
        try
        {
            CurrentUserService.Require(Convert.FromBase64String(image[(image.IndexOf(',') + 1)..]).Length <= 2_097_152,
                400, "图片不能超过 2 MB。");
        }
        catch (FormatException) { throw new ApiException(400, "图片数据无效。"); }
    }
    private async Task<string> NameAsync(Guid id) => (await db.Users.FindAsync(id))?.Name ?? "未知成员";
    private async Task<DormMomentDetail> MapAsync(DormMoment x) => new(x.Id, x.DormId, x.PublisherId,
        await NameAsync(x.PublisherId), x.Content, x.ImagePath, x.PublishedAt, x.UpdatedAt);
    private async Task<SharedResourceDetail> MapAsync(SharedResource x) => new(x.Id, x.DormId, x.CreatorId,
        await NameAsync(x.CreatorId), x.Name, x.Type, x.Description, x.LinkOrPath, x.CreatedAt, x.UpdatedAt);
    private async Task<DormMoment> MomentAsync(Guid id, User student)
    {
        var item = await db.DormMoments.FindAsync(id) ?? throw new ApiException(404, "宿舍时刻不存在。");
        CurrentUserService.Require(item.DormId == student.DormId, 403, "不能访问其他宿舍时刻。");
        return item;
    }
    private async Task<SharedResource> ResourceAsync(Guid id, User student)
    {
        var item = await db.SharedResources.FindAsync(id) ?? throw new ApiException(404, "共享资源不存在。");
        CurrentUserService.Require(item.DormId == student.DormId, 403, "不能访问其他宿舍资源。");
        return item;
    }
    public async Task<IReadOnlyList<DormMomentDetail>> MomentsAsync()
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var items = await db.DormMoments.Where(x => x.DormId == student.DormId).OrderByDescending(x => x.PublishedAt).ToArrayAsync();
        var result = new List<DormMomentDetail>(); foreach (var item in items) result.Add(await MapAsync(item)); return result;
    }
    public async Task<DormMomentDetail> MomentDetailAsync(Guid id) => await MapAsync(await MomentAsync(id, await identity.RequireAsync(UserRole.Student)));
    public async Task<DormMomentDetail> CreateMomentAsync(DormMomentCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        CurrentUserService.Require(student.DormId is not null, 409, "学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Content), 400, "内容不能为空。");
        ValidateMomentImage(request.ImagePath);
        var item = new DormMoment { Id = Guid.NewGuid(), DormId = student.DormId!.Value, PublisherId = student.Id,
            Content = request.Content.Trim(), ImagePath = request.ImagePath, PublishedAt = DateTimeOffset.UtcNow };
        db.DormMoments.Add(item); await db.SaveChangesAsync(); return await MapAsync(item);
    }
    public async Task<DormMomentDetail> UpdateMomentAsync(Guid id, DormMomentCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student); var item = await MomentAsync(id, student);
        CurrentUserService.Require(item.PublisherId == student.Id, 403, "只能修改自己发布的时刻。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Content), 400, "内容不能为空。");
        ValidateMomentImage(request.ImagePath);
        item.Content = request.Content.Trim(); item.ImagePath = request.ImagePath; item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(); return await MapAsync(item);
    }
    public async Task DeleteMomentAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student); var item = await MomentAsync(id, student);
        CurrentUserService.Require(item.PublisherId == student.Id, 403, "只能删除自己发布的时刻。");
        db.DormMoments.Remove(item); await db.SaveChangesAsync();
    }
    public async Task<IReadOnlyList<SharedResourceDetail>> ResourcesAsync(string? type)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var query = db.SharedResources.Where(x => x.DormId == student.DormId);
        if (!string.IsNullOrWhiteSpace(type)) query = query.Where(x => x.Type == type);
        var items = await query.OrderByDescending(x => x.CreatedAt).ToArrayAsync();
        var result = new List<SharedResourceDetail>(); foreach (var item in items) result.Add(await MapAsync(item)); return result;
    }
    public async Task<SharedResourceDetail> ResourceDetailAsync(Guid id) => await MapAsync(await ResourceAsync(id, await identity.RequireAsync(UserRole.Student)));
    public async Task<SharedResourceDetail> CreateResourceAsync(SharedResourceCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        CurrentUserService.Require(student.DormId is not null, 409, "学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Name) && !string.IsNullOrWhiteSpace(request.Type), 400, "资源名称和类型不能为空。");
        var item = new SharedResource { Id = Guid.NewGuid(), DormId = student.DormId!.Value, CreatorId = student.Id,
            Name = request.Name.Trim(), Type = request.Type.Trim(), Description = request.Description?.Trim() ?? "",
            LinkOrPath = request.LinkOrPath, CreatedAt = DateTimeOffset.UtcNow };
        db.SharedResources.Add(item); await db.SaveChangesAsync(); return await MapAsync(item);
    }
    public async Task<SharedResourceDetail> UpdateResourceAsync(Guid id, SharedResourceCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student); var item = await ResourceAsync(id, student);
        CurrentUserService.Require(item.CreatorId == student.Id, 403, "只能修改自己发布的资源。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Name) && !string.IsNullOrWhiteSpace(request.Type), 400, "资源名称和类型不能为空。");
        item.Name = request.Name.Trim(); item.Type = request.Type.Trim(); item.Description = request.Description?.Trim() ?? "";
        item.LinkOrPath = request.LinkOrPath; item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(); return await MapAsync(item);
    }
    public async Task DeleteResourceAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student); var item = await ResourceAsync(id, student);
        CurrentUserService.Require(item.CreatorId == student.Id, 403, "只能删除自己发布的资源。");
        db.SharedResources.Remove(item); await db.SaveChangesAsync();
    }
}
