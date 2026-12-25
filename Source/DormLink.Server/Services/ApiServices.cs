using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class ApiException(int status, string message) : Exception(message) { public int Status { get; } = status; }

public sealed class CurrentUserService(DormLinkDbContext db, IHttpContextAccessor accessor)
{
    public async Task<User> RequireAsync(UserRole role)
    {
        var raw = accessor.HttpContext?.Request.Headers["X-DormLink-UserId"].ToString();
        if (!Guid.TryParse(raw, out var id)) throw new ApiException(401, "缺少或无效的演示身份。");
        var user = await db.Users.FindAsync(id);
        if (user is null || user.Status is not ("在住" or "在职")) throw new ApiException(401, "演示用户不存在或不可用。");
        if (user.Role != role) throw new ApiException(403, "当前身份无权访问。");
        return user;
    }
    public static T Found<T>(T? value) where T : class => value ?? throw new ApiException(404, "资源不存在。");
    public static void Require(bool condition, int status, string message) { if (!condition) throw new ApiException(status, message); }
}

public sealed class DormManagementService(DormLinkDbContext db, CurrentUserService identity)
{
    private static string? CleanPhone(string? phone)
    {
        var value = phone?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        CurrentUserService.Require(value.Length == 11 && value.All(char.IsDigit), 400, "手机号应为11位数字。");
        return value;
    }
    private static string? CleanRemark(string? remark)
    {
        var value = remark?.Trim();
        CurrentUserService.Require(value is null || value.Length <= 300, 400, "备注不能超过300字。");
        return value;
    }
    public async Task<IReadOnlyList<DormInfoDto>> BatchCreateAsync(BatchCreateDormRequest request)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        CurrentUserService.Require(request.Dorms is { Count: > 0 and <= 200 }, 400, "请选择包含1至200间宿舍的模板。");
        var rooms = request.Dorms.Select(x => x.RoomNumber?.Trim()).ToArray();
        var numbers = request.Dorms.SelectMany(x => x.Students ?? []).Select(x => x.StudentNumber?.Trim()).ToArray();
        CurrentUserService.Require(rooms.Distinct(StringComparer.OrdinalIgnoreCase).Count() == rooms.Length &&
            numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() == numbers.Length, 400, "模板内宿舍号或学号重复。");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var result = new List<DormInfoDto>();
        foreach (var dorm in request.Dorms) result.Add(await CreateAsync(dorm));
        db.DormImportBatches.Add(new DormImportBatch
        {
            Id = Guid.NewGuid(), BuildingId = manager.BuildingId, ImportedBy = manager.Id,
            ImportedAt = DateTimeOffset.UtcNow,
            Items = result.SelectMany(x => x.Members.Count == 0
                ? new[] { new DormImportItem { Id = Guid.NewGuid(), DormId = x.Id } }
                : x.Members.Select(m => new DormImportItem { Id = Guid.NewGuid(), DormId = x.Id, StudentId = m.Id }))
                .ToList()
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return result;
    }
    public async Task<IReadOnlyList<DormImportBatchDto>> ImportHistoryAsync()
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var batches = await db.DormImportBatches.Include(x => x.Items)
            .Where(x => x.BuildingId == manager.BuildingId).OrderByDescending(x => x.ImportedAt).ToListAsync();
        var names = await db.Users.Where(x => x.BuildingId == manager.BuildingId)
            .ToDictionaryAsync(x => x.Id, x => x.Name);
        var rooms = await db.Dorms.Where(x => x.BuildingId == manager.BuildingId)
            .ToDictionaryAsync(x => x.Id, x => x.RoomNumber);
        return batches.Select(x => new DormImportBatchDto(x.Id, x.ImportedAt,
            names.GetValueOrDefault(x.ImportedBy, "未知宿管"), x.Items.Select(i => i.DormId).Distinct().Count(),
            x.Items.Count(i => i.StudentId is not null),
            string.Join("、", x.Items.Select(i => i.DormId).Distinct().Select(id => rooms.GetValueOrDefault(id, "已移除")))))
            .ToArray();
    }
    public async Task RevokeImportAsync(Guid batchId)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var batch = CurrentUserService.Found(await db.DormImportBatches.Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == batchId && x.BuildingId == manager.BuildingId));
        var dormIds = batch.Items.Select(x => x.DormId).Distinct().ToArray();
        var importedStudentIds = batch.Items.Where(x => x.StudentId is not null)
            .Select(x => x.StudentId!.Value).ToArray();
        CurrentUserService.Require(!await db.Users.AnyAsync(x => importedStudentIds.Contains(x.Id) &&
            (x.DormId == null || !dormIds.Contains(x.DormId.Value))), 409,
            "本批导入的学生已转出原宿舍，请先核对其当前住宿信息。");
        if (dormIds.Length == 0)
        {
            db.DormImportBatches.Remove(batch);
            await db.SaveChangesAsync();
            return;
        }
        await DeleteManyCoreAsync(dormIds, batch);
    }
    public async Task<DormInfoDto> CreateAsync(CreateDormRequest request)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.RoomNumber) && request.Floor > 0, 400, "宿舍号和楼层必须填写。");
        var students = request.Students?.Where(x => !string.IsNullOrWhiteSpace(x.Name) || !string.IsNullOrWhiteSpace(x.StudentNumber)).ToArray() ?? [];
        CurrentUserService.Require(students.Length <= 4 && students.All(x => !string.IsNullOrWhiteSpace(x.Name) && !string.IsNullOrWhiteSpace(x.StudentNumber)), 400, "最多填写4名学生，姓名和学号须同时填写。");
        CurrentUserService.Require(!await db.Dorms.AnyAsync(x => x.BuildingId == manager.BuildingId && x.RoomNumber == request.RoomNumber.Trim()), 409, "宿舍号已存在。");
        var numbers = students.Select(x => x.StudentNumber.Trim()).ToArray();
        CurrentUserService.Require(numbers.Distinct().Count() == numbers.Length && !await db.Users.AnyAsync(x => x.StudentNumber != null && numbers.Contains(x.StudentNumber)), 409, "学号重复或已存在。");
        var now = DateTimeOffset.UtcNow;
        var dorm = new Dorm { Id = Guid.NewGuid(), BuildingId = manager.BuildingId, RoomNumber = request.RoomNumber.Trim(),
            Floor = request.Floor, Description = request.Description?.Trim() ?? "", Capacity = 4, Status = "正常", CreatedAt = now,
            Members = students.Select(x => new User { Id = Guid.NewGuid(), BuildingId = manager.BuildingId,
                Name = x.Name.Trim(), StudentNumber = x.StudentNumber.Trim(), Role = UserRole.Student,
                PhoneNumber = CleanPhone(x.PhoneNumber), Remark = CleanRemark(x.Remark),
                Status = "在住", MoveInDate = now, CreatedAt = now }).ToList() };
        db.Dorms.Add(dorm);
        foreach (var student in dorm.Members)
            db.DemoCredentials.Add(DemoCredentialService.Create(student.Id, student.StudentNumber!));
        await db.SaveChangesAsync(); return await DetailAsync(dorm.Id);
    }
    public Task DeleteAsync(Guid id) => DeleteManyAsync([id]);

    public Task DeleteManyAsync(IReadOnlyList<Guid> ids) => DeleteManyCoreAsync(ids, null);

    private async Task DeleteManyCoreAsync(IReadOnlyList<Guid> ids, DormImportBatch? batchToRemove)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        CurrentUserService.Require(ids.Count > 0 && ids.Count <= 200 && ids.Distinct().Count() == ids.Count, 400, "请选择要删除的宿舍。");
        var dorms = await db.Dorms.Where(x => ids.Contains(x.Id)).ToListAsync();
        CurrentUserService.Require(dorms.Count == ids.Count, 404, "部分宿舍不存在。");
        CurrentUserService.Require(dorms.All(x => x.BuildingId == manager.BuildingId), 403, "不能删除其他宿舍楼的宿舍。");
        var students = await db.Users.Where(x => x.Role == UserRole.Student && x.DormId != null && ids.Contains(x.DormId.Value)).ToListAsync();
        var studentIds = students.Select(x => x.Id).ToArray();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var targets = await db.AnnouncementTargets.Where(x => ids.Contains(x.DormId)).ToListAsync();
        var announcementIds = targets.Select(x => x.AnnouncementId).Distinct().ToArray();
        var orphanIds = (await db.AnnouncementTargets.Where(x => announcementIds.Contains(x.AnnouncementId) && !ids.Contains(x.DormId))
            .Select(x => x.AnnouncementId).Distinct().ToListAsync());
        var deletedAnnouncementIds = announcementIds.Except(orphanIds).ToArray();
        db.AnnouncementReads.RemoveRange(db.AnnouncementReads.Where(x => studentIds.Contains(x.StudentId) || deletedAnnouncementIds.Contains(x.AnnouncementId)));
        db.AnnouncementTargets.RemoveRange(targets);
        db.Announcements.RemoveRange(db.Announcements.Where(x => deletedAnnouncementIds.Contains(x.Id)));
        var repairIds = await db.RepairOrders.Where(x => ids.Contains(x.DormId)).Select(x => x.Id).ToArrayAsync();
        db.RepairProgress.RemoveRange(db.RepairProgress.Where(x => repairIds.Contains(x.RepairOrderId)));
        db.RepairOrders.RemoveRange(db.RepairOrders.Where(x => repairIds.Contains(x.Id)));
        var feedbackIds = await db.Feedbacks.Where(x => studentIds.Contains(x.StudentId)).Select(x => x.Id).ToArrayAsync();
        db.Feedbacks.RemoveRange(db.Feedbacks.Where(x => feedbackIds.Contains(x.Id)));
        db.Violations.RemoveRange(db.Violations.Where(x => ids.Contains(x.DormId)));
        var expenseIds = await db.PublicExpenses.Where(x => ids.Contains(x.DormId)).Select(x => x.Id).ToArrayAsync();
        db.PublicExpenseAllocations.RemoveRange(db.PublicExpenseAllocations.Where(x => expenseIds.Contains(x.ExpenseId)));
        db.PublicExpenses.RemoveRange(db.PublicExpenses.Where(x => expenseIds.Contains(x.Id)));
        db.PublicAffairs.RemoveRange(db.PublicAffairs.Where(x => ids.Contains(x.DormId)));
        db.DormMoments.RemoveRange(db.DormMoments.Where(x => ids.Contains(x.DormId)));
        var planIds = await db.RotationPlans.Where(x => ids.Contains(x.DormId)).Select(x => x.Id).ToArrayAsync();
        db.RotationTasks.RemoveRange(db.RotationTasks.Where(x => planIds.Contains(x.PlanId)));
        db.RotationPlans.RemoveRange(db.RotationPlans.Where(x => planIds.Contains(x.Id)));
        db.SharedResources.RemoveRange(db.SharedResources.Where(x => ids.Contains(x.DormId)));
        var dormIdsJson = System.Text.Json.JsonSerializer.Serialize(ids);
        var hygieneIds = await db.Database.SqlQuery<Guid>($"""
            SELECT Id AS Value FROM HygieneRecords WHERE DormId IN (SELECT upper(value) FROM json_each({dormIdsJson}))
            """).ToArrayAsync();
        db.StudentNotices.RemoveRange(db.StudentNotices.Where(x => studentIds.Contains(x.RecipientId) ||
            (x.RelatedId != null &&
             (x.RelatedType == "announcement" && deletedAnnouncementIds.Contains(x.RelatedId.Value) ||
              x.RelatedType == "repair" && repairIds.Contains(x.RelatedId.Value) ||
              x.RelatedType == "feedback" && feedbackIds.Contains(x.RelatedId.Value) ||
              x.RelatedType == "hygiene" && hygieneIds.Contains(x.RelatedId.Value)))));
        db.DemoCredentials.RemoveRange(db.DemoCredentials.Where(x => studentIds.Contains(x.UserId)));
        db.DormImportItems.RemoveRange(db.DormImportItems.Where(x => ids.Contains(x.DormId)));
        if (batchToRemove is not null) db.DormImportBatches.Remove(batchToRemove);
        db.Users.RemoveRange(students);
        db.Dorms.RemoveRange(dorms);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
    public async Task<DormInfoDto> MyDormAsync()
    {
        var user = await identity.RequireAsync(UserRole.Student);
        var dorm = CurrentUserService.Found(await db.Dorms.Include(x => x.Building).Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == user.DormId));
        var result = Map(dorm);
        return result with { Members = result.Members.Select(member => member with
            { PhoneNumber = member.Id == user.Id ? member.PhoneNumber : null, Remark = null }).ToArray() };
    }
    public async Task<IReadOnlyList<DormInfoDto>> ListAsync(string? room, int? floor)
    {
        var user = await identity.RequireAsync(UserRole.DormManager);
        var rows = await db.Dorms.Include(x => x.Building).Include(x => x.Members)
            .Where(x => x.BuildingId == user.BuildingId && (room == null || x.RoomNumber.Contains(room)) &&
                (floor == null || x.Floor == floor)).OrderBy(x => x.RoomNumber).ToListAsync();
        return rows.Select(Map).ToArray();
    }
    public async Task<DormInfoDto> DetailAsync(Guid id)
    {
        var user = await identity.RequireAsync(UserRole.DormManager);
        var dorm = CurrentUserService.Found(await db.Dorms.Include(x => x.Building).Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == id));
        CurrentUserService.Require(dorm.BuildingId == user.BuildingId, 403, "当前身份无权访问该宿舍。");
        return Map(dorm);
    }
    public async Task<DormInfoDto> UpdateAsync(Guid id, UpdateDormRequest request)
    {
        var user = await identity.RequireAsync(UserRole.DormManager);
        var dorm = CurrentUserService.Found(await db.Dorms.SingleOrDefaultAsync(x => x.Id == id));
        CurrentUserService.Require(dorm.BuildingId == user.BuildingId, 403, "当前身份无权修改该宿舍。");
        CurrentUserService.Require(request.Capacity == 4 && !string.IsNullOrWhiteSpace(request.Status), 400, "宿舍容量固定为4且状态不能为空。");
        dorm.Description = request.Description?.Trim() ?? ""; dorm.Status = request.Status.Trim();
        await db.SaveChangesAsync(); return await DetailAsync(id);
    }
    public async Task<MemberDto> AddAsync(Guid dormId, CreateMemberRequest request)
    {
        var user = await identity.RequireAsync(UserRole.DormManager);
        var dorm = CurrentUserService.Found(await db.Dorms.Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == dormId));
        CurrentUserService.Require(dorm.BuildingId == user.BuildingId, 403, "当前身份无权修改该宿舍。");
        CurrentUserService.Require(dorm.Members.Count < dorm.Capacity, 409, "宿舍已满。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Name) && !string.IsNullOrWhiteSpace(request.StudentNumber), 400, "姓名和学号不能为空。");
        CurrentUserService.Require(!await db.Users.AnyAsync(x => x.StudentNumber == request.StudentNumber.Trim()), 409, "学号已存在。");
        var member = new User { Id = Guid.NewGuid(), Name = request.Name.Trim(), StudentNumber = request.StudentNumber.Trim(),
            Role = UserRole.Student, BuildingId = user.BuildingId, DormId = dormId, MoveInDate = request.MoveInAt,
            PhoneNumber = CleanPhone(request.PhoneNumber), Remark = CleanRemark(request.Remark),
            Status = "在住", CreatedAt = DateTimeOffset.UtcNow };
        db.Users.Add(member);
        db.DemoCredentials.Add(DemoCredentialService.Create(member.Id, member.StudentNumber!));
        await db.SaveChangesAsync(); return Map(member);
    }
    public async Task<MemberDto> UpdateStudentAsync(Guid id, UpdateMemberRequest request)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var member = CurrentUserService.Found(await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Role == UserRole.Student && x.BuildingId == manager.BuildingId));
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Name) && !string.IsNullOrWhiteSpace(request.StudentNumber), 400, "姓名和学号不能为空。");
        CurrentUserService.Require(!await db.Users.AnyAsync(x => x.Id != id && x.StudentNumber == request.StudentNumber.Trim()), 409, "学号已存在。");
        member.Name = request.Name.Trim(); member.StudentNumber = request.StudentNumber.Trim(); member.MoveInDate = request.MoveInAt;
        member.PhoneNumber = CleanPhone(request.PhoneNumber); member.Remark = CleanRemark(request.Remark);
        member.Status = request.AccommodationStatus;
        var credential = await db.DemoCredentials.FindAsync(id);
        if (credential is not null) credential.Account = member.StudentNumber;
        await db.SaveChangesAsync(); return Map(member);
    }
    public async Task RemoveAsync(Guid id)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var member = CurrentUserService.Found(await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Role == UserRole.Student && x.BuildingId == manager.BuildingId));
        member.DormId = null; member.Status = "已移出"; await db.SaveChangesAsync();
    }
    public async Task<IReadOnlyList<MemberDto>> StudentsAsync(string? keyword, string? room)
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        var rows = await db.Users.Include(x => x.Dorm).Where(x => x.Role == UserRole.Student && x.BuildingId == manager.BuildingId &&
            x.DormId != null && (keyword == null || x.Name.Contains(keyword) || x.StudentNumber!.Contains(keyword)) &&
            (room == null || x.Dorm!.RoomNumber.Contains(room))).ToListAsync();
        return rows.Select(Map).ToArray();
    }

    public async Task<IReadOnlyList<StudentAccountDto>> StudentAccountsAsync()
    {
        var manager = await identity.RequireAsync(UserRole.DormManager);
        return await db.Users.Include(x => x.Dorm).Join(db.DemoCredentials, user => user.Id,
            credential => credential.UserId, (user, credential) => new { user, credential })
            .Where(x => x.user.Role == UserRole.Student && x.user.BuildingId == manager.BuildingId && x.user.DormId != null)
            .OrderBy(x => x.user.StudentNumber)
            .Select(x => new StudentAccountDto(x.user.Name, x.user.StudentNumber!,
                x.credential.InitialPassword ?? "已修改，不可导出", x.user.Dorm!.RoomNumber)).ToListAsync();
    }
    public static MemberDto Map(User x) => new(x.Id, x.Name, x.StudentNumber ?? "", "#5465D9", x.MoveInDate ?? x.CreatedAt,
        x.DormId ?? Guid.Empty, x.Status, x.PhoneNumber, x.Remark);
    public static DormInfoDto Map(Dorm x) => new(x.Building.Name, x.RoomNumber, x.Description, x.Members.Select(Map).ToArray(), x.Id, x.Floor, x.Capacity, x.Status);
}
