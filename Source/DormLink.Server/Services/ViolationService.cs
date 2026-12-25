using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class ViolationService(DormLinkDbContext db, CurrentUserService identity)
{
    private async Task<ViolationRecord> FindAsync(Guid id, Guid buildingId)
    {
        var item = CurrentUserService.Found(await db.Violations.Include(x => x.Dorm).SingleOrDefaultAsync(x => x.Id == id));
        CurrentUserService.Require(item.Dorm.BuildingId == buildingId, 403, "当前身份无权访问该违规记录。");
        return item;
    }
    public async Task<IReadOnlyList<ViolationRecordDto>> ListAsync(string? room, string? type, ViolationStatus? status)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var query = db.Violations.Include(x => x.Dorm).Where(x => x.Dorm.BuildingId == manager.BuildingId);
        if (room is not null) query = query.Where(x => x.Dorm.RoomNumber.Contains(room));
        if (type is not null) query = query.Where(x => x.ViolationType.Contains(type));
        if (status is not null) query = query.Where(x => x.Status == status);
        return (await query.OrderByDescending(x => x.OccurredAt).ToListAsync()).Select(Map).ToArray();
    }
    public async Task<ViolationRecordDto> DetailAsync(Guid id)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        return Map(await FindAsync(id, manager.BuildingId));
    }
    public async Task<ViolationRecordDto> CreateAsync(CreateViolationRequest request)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        CurrentUserService.Require(await db.Dorms.AnyAsync(x => x.Id == request.DormId && x.BuildingId == manager.BuildingId), 403, "宿舍不在管理范围内。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Type) && !string.IsNullOrWhiteSpace(request.Description), 400, "违规类型和说明不能为空。");
        var item = new ViolationRecord { Id = Guid.NewGuid(), DormId = request.DormId, ViolationType = request.Type.Trim(),
            Description = request.Description.Trim(), OccurredAt = request.OccurredAt, Status = ViolationStatus.Pending,
            CreatedBy = manager.Id, CreatedAt = DateTimeOffset.UtcNow };
        db.Violations.Add(item); await db.SaveChangesAsync(); return Map(item);
    }
    public async Task<ViolationRecordDto> UpdateAsync(Guid id, UpdateViolationRequest request)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var item = await FindAsync(id, manager.BuildingId);
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Description), 400, "说明不能为空。");
        item.Description = request.Description.Trim(); item.Status = request.Status;
        await db.SaveChangesAsync(); return Map(item);
    }
    public async Task DeleteAsync(Guid id)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        db.Violations.Remove(await FindAsync(id, manager.BuildingId)); await db.SaveChangesAsync();
    }
    private static ViolationRecordDto Map(ViolationRecord x) => new(x.Id, x.DormId, x.ViolationType, x.OccurredAt, x.Description, x.Status);
}
