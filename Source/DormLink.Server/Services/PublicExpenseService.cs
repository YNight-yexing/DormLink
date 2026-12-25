using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Services;

public sealed class PublicExpenseService(DormLinkDbContext db, CurrentUserService identity, StudentNoticeService notices)
{
    private static PublicExpenseDetail Map(PublicExpense x) => new(x.Id, x.DormId, x.Name, x.Amount, x.PayerId,
        x.CreatorId, x.Category, x.SpentAt, x.Note, x.CreatedAt, x.AffairId, x.Status,
        x.Shares.Select(s => new PublicExpenseShare(s.Id, s.MemberId, s.Amount, s.IsSettled, s.SettledAt)).ToArray());
    private async Task<PublicExpense> FindAsync(Guid id, User student)
    {
        var expense = await db.PublicExpenses.Include(x => x.Shares).SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ApiException(404, "账目不存在。");
        CurrentUserService.Require(expense.DormId == student.DormId, 403, "不能访问其他宿舍账目。");
        return expense;
    }
    public async Task<IReadOnlyList<PublicExpenseDetail>> ListAsync()
    {
        var student = await identity.RequireAsync(UserRole.Student);
        return (await db.PublicExpenses.Include(x => x.Shares).Where(x => x.DormId == student.DormId)
            .OrderByDescending(x => x.SpentAt).ToArrayAsync()).Select(Map).ToArray();
    }
    public async Task<PublicExpenseDetail> DetailAsync(Guid id) => Map(await FindAsync(id, await identity.RequireAsync(UserRole.Student)));
    private async Task<IReadOnlyList<ExpenseShareDto>> ValidateAsync(User student, PublicExpenseCreate request)
    {
        CurrentUserService.Require(student.DormId is not null, 409, "学生未入住宿舍。");
        CurrentUserService.Require(!string.IsNullOrWhiteSpace(request.Name) && !string.IsNullOrWhiteSpace(request.Category), 400, "名称和类别不能为空。");
        CurrentUserService.Require(request.ParticipantIds is not null, 400, "分摊成员不能为空。");
        IReadOnlyList<ExpenseShareDto> shares;
        try { shares = ExpenseSplitter.Split(request.Amount, request.ParticipantIds!); }
        catch (ArgumentException ex) { throw new ApiException(400, ex.Message); }
        var ids = request.ParticipantIds!.Append(request.PayerId).Distinct().ToArray();
        var validCount = await db.Users.CountAsync(x => ids.Contains(x.Id) && x.DormId == student.DormId &&
            x.Role == UserRole.Student && x.Status == "在住");
        CurrentUserService.Require(validCount == ids.Length, 403, "付款人和分摊成员必须是本宿舍在住学生。");
        if (request.AffairId is Guid affairId)
            CurrentUserService.Require(await db.PublicAffairs.AnyAsync(x => x.Id == affairId && x.DormId == student.DormId),
                403, "关联事务不属于本宿舍。");
        return shares;
    }
    public async Task<PublicExpenseDetail> CreateAsync(PublicExpenseCreate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        await using var tx = await db.Database.BeginTransactionAsync();
        var created = await CreateCoreAsync(student, request);
        await tx.CommitAsync(); return created;
    }
    public async Task<PublicExpenseDetail> CreateCoreAsync(User student, PublicExpenseCreate request)
    {
        var shares = await ValidateAsync(student, request);
        var now = DateTimeOffset.UtcNow;
        var expense = new PublicExpense { Id = Guid.NewGuid(), DormId = student.DormId!.Value, Name = request.Name.Trim(),
            Amount = request.Amount, PayerId = request.PayerId, CreatorId = student.Id, Category = request.Category.Trim(),
            SpentAt = request.SpentAt, Note = request.Note?.Trim(), CreatedAt = now, AffairId = request.AffairId,
            Status = PublicExpenseStatus.Active,
            Shares = shares.Select(s => new PublicExpenseAllocation { Id = Guid.NewGuid(), MemberId = s.MemberId,
                Amount = s.Amount, IsSettled = s.MemberId == request.PayerId,
                SettledAt = s.MemberId == request.PayerId ? now : null }).ToList() };
        db.PublicExpenses.Add(expense);
        var debtors = expense.Shares.Where(x => x.MemberId != expense.PayerId).ToArray();
        var debtorIds = debtors.Select(x => x.MemberId).ToArray();
        var otherMembers = await db.Users.Where(x => x.DormId == expense.DormId && x.Role == UserRole.Student &&
            x.Status == "在住" && x.Id != student.Id && !debtorIds.Contains(x.Id))
            .Select(x => x.Id).ToArrayAsync();
        foreach (var memberId in otherMembers)
            notices.Queue(memberId, NotificationType.Expense, "新公共账目", expense.Name, "expense", expense.Id);
        foreach (var share in debtors)
            notices.Queue(share.MemberId, NotificationType.Expense, "待分摊费用", $"{expense.Name}：{share.Amount:F2} 元", "expense", expense.Id);
        await db.SaveChangesAsync(); return Map(expense);
    }
    public async Task<PersonalLedgerSummary> MineAsync()
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var expenses = await db.PublicExpenses.Include(x => x.Shares).Where(x => x.DormId == student.DormId).ToArrayAsync();
        return new(expenses.SelectMany(x => x.Shares).Where(x => x.MemberId == student.Id).Sum(x => x.Amount),
            expenses.Where(x => x.PayerId == student.Id).Sum(x => x.Amount),
            expenses.SelectMany(x => x.Shares.Where(s => s.MemberId == student.Id && x.PayerId != student.Id && !s.IsSettled)).Sum(s => s.Amount),
            expenses.Where(x => x.PayerId == student.Id).SelectMany(x => x.Shares.Where(s => s.MemberId != student.Id && !s.IsSettled)).Sum(s => s.Amount));
    }
    public async Task<IReadOnlyList<MemberLedgerSummary>> MembersAsync()
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var members = await db.Users.Where(x => x.DormId == student.DormId && x.Role == UserRole.Student && x.Status == "在住")
            .OrderBy(x => x.StudentNumber).ToArrayAsync();
        var expenses = await db.PublicExpenses.Include(x => x.Shares).Where(x => x.DormId == student.DormId).ToArrayAsync();
        return members.Select(member => new MemberLedgerSummary(member.Id, member.Name,
            expenses.SelectMany(x => x.Shares).Where(x => x.MemberId == member.Id).Sum(x => x.Amount),
            expenses.Where(x => x.PayerId == member.Id).Sum(x => x.Amount),
            expenses.SelectMany(x => x.Shares.Where(s => s.MemberId == member.Id && x.PayerId != member.Id && !s.IsSettled)).Sum(s => s.Amount),
            expenses.Where(x => x.PayerId == member.Id).SelectMany(x => x.Shares.Where(s => s.MemberId != member.Id && !s.IsSettled)).Sum(s => s.Amount))).ToArray();
    }
    public async Task<PublicExpenseDetail> SettleAsync(Guid id, Guid shareId)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var expense = await FindAsync(id, student);
        var share = expense.Shares.FirstOrDefault(x => x.Id == shareId) ?? throw new ApiException(404, "分摊记录不存在。");
        CurrentUserService.Require(student.Id == share.MemberId || student.Id == expense.PayerId, 403, "只能处理自己的分摊或由付款人确认。");
        CurrentUserService.Require(!share.IsSettled, 409, "该分摊已结清。");
        share.IsSettled = true; share.SettledAt = DateTimeOffset.UtcNow;
        if (expense.Shares.All(x => x.IsSettled)) expense.Status = PublicExpenseStatus.Settled;
        await db.SaveChangesAsync(); return Map(expense);
    }
    public async Task<PublicExpenseDetail> UpdateAsync(Guid id, PublicExpenseUpdate request)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var expense = await FindAsync(id, student);
        CurrentUserService.Require(expense.CreatorId == student.Id, 403, "只能修改自己创建的账目。");
        CurrentUserService.Require(expense.Status == PublicExpenseStatus.Active &&
            !expense.Shares.Any(x => x.IsSettled && x.MemberId != expense.PayerId), 409, "已有结清记录，不能修改。");
        var create = new PublicExpenseCreate(request.Name, request.Amount, request.PayerId, request.ParticipantIds,
            request.Category, request.SpentAt, request.Note, expense.AffairId);
        var shares = await ValidateAsync(student, create);
        await using var tx = await db.Database.BeginTransactionAsync();
        db.PublicExpenseAllocations.RemoveRange(expense.Shares);
        await db.SaveChangesAsync();
        expense.Name = create.Name.Trim(); expense.Amount = create.Amount; expense.PayerId = create.PayerId;
        expense.Category = create.Category.Trim(); expense.SpentAt = create.SpentAt; expense.Note = create.Note?.Trim();
        var now = DateTimeOffset.UtcNow;
        expense.Shares = shares.Select(s => new PublicExpenseAllocation { Id = Guid.NewGuid(), ExpenseId = expense.Id,
            MemberId = s.MemberId, Amount = s.Amount, IsSettled = s.MemberId == expense.PayerId,
            SettledAt = s.MemberId == expense.PayerId ? now : null }).ToList();
        db.PublicExpenseAllocations.AddRange(expense.Shares);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return Map(expense);
    }
    public async Task DeleteAsync(Guid id)
    {
        var student = await identity.RequireAsync(UserRole.Student);
        var expense = await FindAsync(id, student);
        CurrentUserService.Require(expense.CreatorId == student.Id, 403, "只能删除自己创建的账目。");
        CurrentUserService.Require(expense.Status == PublicExpenseStatus.Active &&
            !expense.Shares.Any(x => x.IsSettled && x.MemberId != expense.PayerId), 409, "已有结清记录，不能删除。");
        if (expense.AffairId is Guid affairId)
        {
            var affair = await db.PublicAffairs.FindAsync(affairId);
            if (affair is not null) { affair.ExpenseId = null; affair.HasExpense = false; }
        }
        db.StudentNotices.RemoveRange(await db.StudentNotices.Where(x => x.RelatedType == "expense" && x.RelatedId == id).ToArrayAsync());
        db.PublicExpenses.Remove(expense); await db.SaveChangesAsync();
    }
}
