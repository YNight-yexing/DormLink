using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed record RepairDetail(RepairOrderDto Order, IReadOnlyList<RepairProgressDto> Progress);

public sealed class RepairService(DormLinkDbContext db, CurrentUserService identity, StudentNoticeService notices)
{
    private async Task<RepairOrder> FindAsync(Guid id, bool admin)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var item = CurrentUserService.Found(await db.RepairOrders.Include(x => x.Dorm).Include(x => x.Progress).ThenInclude(x => x.Operator)
            .SingleOrDefaultAsync(x => x.Id == id));
        CurrentUserService.Require(admin ? item.Dorm.BuildingId == user.BuildingId : item.StudentId == user.Id, 403, "当前身份无权访问该报修。");
        return item;
    }
    public async Task<IReadOnlyList<RepairOrderDto>> ListAsync(bool admin, RepairStatus? status, RepairUrgency? priority, string? room, string? sort)
    {
        var user = await identity.RequireAsync(admin ? UserRole.DormManager : UserRole.Student);
        var query = db.RepairOrders.Include(x => x.Dorm).AsQueryable();
        query = query.Where(x => admin ? x.Dorm.BuildingId == user.BuildingId : x.StudentId == user.Id);
        if (status is not null) query = query.Where(x => x.Status == status);
        if (priority is not null) query = query.Where(x => x.Priority == priority);
        if (room is not null) query = query.Where(x => x.Dorm.RoomNumber.Contains(room));
        query = sort == "priority" ? query.OrderByDescending(x => x.Priority).ThenByDescending(x => x.CreatedAt) : query.OrderByDescending(x => x.CreatedAt);
        return (await query.ToListAsync()).Select(Map).ToArray();
    }
    public async Task<RepairDetail> DetailAsync(Guid id, bool admin) => MapDetail(await FindAsync(id, admin));
    public async Task<RepairDetail> CreateAsync(CreateRepairRequest request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        CurrentUserService.Require(student.DormId is not null, 409, "当前学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Location) && !string.IsNullOrWhiteSpace(request.FaultType) && !string.IsNullOrWhiteSpace(request.Description), 400, "报修位置、类型和说明不能为空。");
        var now = DateTimeOffset.UtcNow;
        var item = new RepairOrder { Id = Guid.NewGuid(), DormId = student.DormId!.Value, StudentId = student.Id,
            Location = request.Location.Trim(), RepairType = request.FaultType.Trim(), Description = request.Description.Trim(),
            Priority = request.Urgency, Status = RepairStatus.Pending, ImagePath = request.ImagePath, CreatedAt = now, UpdatedAt = now };
        db.RepairOrders.Add(item);
        await notices.QueueManagersAsync(student.BuildingId, NotificationType.Repair, "新故障报修", item.Location, "repair", item.Id);
        await db.SaveChangesAsync(); return await DetailAsync(item.Id, false);
    }
    public async Task DeleteAsync(Guid id)
    {
        var item = await FindAsync(id, false);
        CurrentUserService.Require(item.Status == RepairStatus.Pending, 409, "只有待受理报修可以删除。");
        db.StudentNotices.RemoveRange(await db.StudentNotices.Where(x => x.RelatedType == "repair" && x.RelatedId == id).ToArrayAsync());
        db.RepairOrders.Remove(item); await db.SaveChangesAsync();
    }
    public async Task<RepairDetail> AcceptAsync(Guid id, string? note)
    {
        var item = await FindAsync(id, true);
        CurrentUserService.Require(item.Status == RepairStatus.Pending, 409, "只能受理待受理工单。");
        item.Status = RepairStatus.InProgress;
        await AddProgressCore(item, note ?? "已受理报修。");
        return await DetailAsync(id, true);
    }
    public async Task<RepairDetail> ProgressAsync(Guid id, string note)
    {
        var item = await FindAsync(id, true);
        CurrentUserService.Require(item.Status == RepairStatus.InProgress, 409, "只有处理中工单可以更新进展。");
        await AddProgressCore(item, note); return await DetailAsync(id, true);
    }
    public async Task<RepairDetail> CompleteAsync(Guid id, string? note)
    {
        var item = await FindAsync(id, true);
        CurrentUserService.Require(item.Status == RepairStatus.InProgress, 409, "必须先受理工单，且不能重复完成。");
        item.Status = RepairStatus.Completed;
        await AddProgressCore(item, note ?? "报修已完成。"); return await DetailAsync(id, true);
    }
    private async Task AddProgressCore(RepairOrder item, string note)
    {
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(note), 400, "处理说明不能为空。");
        var manager = await identity.RequireAsync(UserRole.DormManager);
        item.UpdatedAt = DateTimeOffset.UtcNow;
        db.RepairProgress.Add(new RepairProgress { Id = Guid.NewGuid(), RepairOrderId = item.Id,
            OperatorId = manager.Id, Content = note.Trim(), CreatedAt = item.UpdatedAt });
        notices.Queue(item.StudentId, NotificationType.Repair, "报修进度更新", note.Trim(), "repair", item.Id);
        await db.SaveChangesAsync();
    }
    private static RepairOrderDto Map(RepairOrder x) => new(x.Id, x.StudentId, x.Location, x.RepairType,
        x.Description, x.Priority, x.ImagePath, x.CreatedAt, x.Status, x.Progress.OrderByDescending(p => p.CreatedAt).FirstOrDefault()?.Content,
        x.UpdatedAt, false, x.DormId);
    private static RepairDetail MapDetail(RepairOrder x)
    {
        var progress = x.Progress.OrderBy(p => p.CreatedAt).ToArray();
        return new(Map(x), progress.Select((p, i) => new RepairProgressDto(p.Id, x.Id,
            x.Status == RepairStatus.Completed && i == progress.Length - 1 ? RepairStatus.Completed : RepairStatus.InProgress,
            p.Content, p.CreatedAt, p.Operator.Name)).ToArray());
    }
}
