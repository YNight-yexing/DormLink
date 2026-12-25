using System.IO;
using DormLink.Contracts;

namespace DormLink.Client.Services;

public sealed class ApiStudentDataService(ApiTransport api, DemoIdentity identity) : IStudentDataService
{
    public event EventHandler? Changed;
    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);

    public async Task<IReadOnlyList<MemberDto>> GetDemoMembersAsync() =>
        (await api.GetAsync<List<DemoUser>>("api/demo/users"))
        .Where(x => x.Role == UserRole.Student)
        .Select(x => new MemberDto(x.Id, x.Name, "", "#5465D9", DateTimeOffset.MinValue, x.DormId ?? Guid.Empty)).ToArray();
    public Task SelectStudentAsync(string account, Guid memberId) { identity.UserId = memberId; Notify(); return Task.CompletedTask; }
    public Task<MemberDto> LoginStudentAsync(string studentNumber, string password) =>
        Task.FromException<MemberDto>(new ClientApiException(ClientErrorKind.Forbidden, "API 模式请选择演示学生身份。"));
    public Task ChangeMyPasswordAsync(string oldPassword, string newPassword) =>
        api.PostAsync("api/auth/change-password", new ChangeDemoPasswordRequest(oldPassword, newPassword));

    public async Task<StudentSnapshot> GetSnapshotAsync(StudentDataScope scope = StudentDataScope.All)
    {
        var id = identity.UserId ?? throw new ClientApiException(ClientErrorKind.Forbidden, "请先选择演示学生身份。");
        var dorm = await api.GetAsync<DormInfoDto>("api/student/dorm");
        var affairs = scope is StudentDataScope.All or StudentDataScope.Home or StudentDataScope.Affairs or StudentDataScope.Ledger or StudentDataScope.Unread
            ? await api.GetAsync<List<AffairDetail>>("api/student/affairs") : [];
        var expenses = scope is StudentDataScope.All or StudentDataScope.Home or StudentDataScope.Affairs or StudentDataScope.Ledger or StudentDataScope.Unread
            ? await api.GetAsync<List<PublicExpenseDetail>>("api/student/expenses") : [];
        var moments = scope is StudentDataScope.All or StudentDataScope.Moments
            ? await api.GetAsync<List<DormMomentDetail>>("api/student/moments") : [];
        var rotation = scope is StudentDataScope.All or StudentDataScope.Home or StudentDataScope.Rotation or StudentDataScope.Unread
            ? await api.GetOptionalAsync<RotationPlanDetail>("api/student/rotations") : null;
        var notices = scope is StudentDataScope.All or StudentDataScope.Home or StudentDataScope.Notifications or StudentDataScope.Unread
            or StudentDataScope.Affairs or StudentDataScope.Ledger or StudentDataScope.Rotation or StudentDataScope.Repairs
            or StudentDataScope.Announcements or StudentDataScope.Feedback
            ? await api.GetAsync<List<StudentNoticeDetail>>("api/student/notifications") : [];
        var resources = scope is StudentDataScope.All or StudentDataScope.Resources
            ? await api.GetAsync<List<SharedResourceDetail>>("api/student/resources") : [];
        var repairs = scope is StudentDataScope.All or StudentDataScope.Home or StudentDataScope.Repairs or StudentDataScope.Unread
            ? await api.GetAsync<List<RepairOrderDto>>("api/student/repairs") : [];
        var announcements = scope is StudentDataScope.All or StudentDataScope.Home or StudentDataScope.Announcements or StudentDataScope.Unread
            ? await api.GetAsync<List<AnnouncementDto>>("api/student/announcements") : [];
        var feedback = scope is StudentDataScope.All or StudentDataScope.Feedback or StudentDataScope.Unread
            ? await api.GetAsync<List<FeedbackDto>>("api/student/feedback") : [];
        var today = DateOnly.FromDateTime(DateTime.Today);
        var account = dorm.Members.FirstOrDefault(x => x.Id == id)?.StudentNumber ?? "";
        return new(id, dorm,
            affairs.Select(x => Map(x, expenses, notices)).ToArray(),
            expenses.Select(x => Map(x, notices)).ToArray(),
            moments.Select(x => new DormMomentDto(x.Id, x.PublisherId, x.Content, x.PublishedAt, x.ImagePath)).ToArray(),
            rotation is { IsEnabled: true } ? [Map(rotation)] : [],
            notices.Select(Map).ToArray(),
            resources.Select(x => new SharedResourceDto(x.Id, x.Name, x.Description, x.LinkOrPath, x.CreatorId, x.CreatedAt)).ToArray(),
            repairs.Select(x => x with { IsRead = !Unread(notices, "repair", x.Id) }).ToArray(),
            announcements,
            feedback.Select(x => x with { IsRead = !Unread(notices, "feedback", x.Id) }).ToArray(),
            rotation?.Tasks.Where(x => x.IsCompleted && x.CompletedAt is not null)
                .Select(x => new RotationCompletionDto(rotation.Id, x.Date, x.MemberId, x.CompletedAt!.Value)).ToArray() ?? [],
            account, today);
    }

    private static bool Unread(IEnumerable<StudentNoticeDetail> notices, string type, Guid id) =>
        notices.Any(x => !x.IsRead && x.RelatedType == type && x.RelatedId == id);
    private static AffairDto Map(AffairDetail x, IReadOnlyList<PublicExpenseDetail> expenses, IEnumerable<StudentNoticeDetail> notices) =>
        new(x.Id, x.Title, x.Description, x.PublisherId, x.PublishedAt, x.Status,
            x.HandlerId, x.Status == AffairStatus.Completed ? x.HandlerId : null, x.CompletedAt,
            x.HasExpense, expenses.FirstOrDefault(e => e.Id == x.ExpenseId)?.Amount,
            !Unread(notices, "affair", x.Id));
    private static ExpenseDto Map(PublicExpenseDetail x, IEnumerable<StudentNoticeDetail> notices) =>
        new(x.Id, x.Name, x.Amount, x.PayerId, x.Shares.Select(s => s.MemberId).ToArray(),
            x.Shares.Select(s => new ExpenseShareDto(s.MemberId, s.Amount, s.IsSettled, s.Id)).ToArray(),
            x.SpentAt, x.AffairId, x.CreatorId, !Unread(notices, "expense", x.Id));
    private static RotationScheduleDto Map(RotationPlanDetail x) =>
        new(x.Id, x.Name, x.Tasks.OrderBy(t => t.Date).Select(t => t.MemberId).Distinct().ToArray(),
            new DateTimeOffset(x.StartDate.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local.GetUtcOffset(x.StartDate.ToDateTime(TimeOnly.MinValue))),
            x.CreatorId, true, x.DormId, x.Tasks.Count == 0 ? null : x.Tasks.Max(t => t.Date));
    private static NotificationDto Map(StudentNoticeDetail x) =>
        new(x.Id, x.Title, x.Content, x.Type, x.CreatedAt, x.IsRead, x.RelatedType switch
        {
            "announcement" => "查看公告", "repair" => "故障报修", "feedback" => "意见反馈",
            "hygiene" => "卫生整改", "rotation" => "轮值日程", "affair" => "公共事务", "expense" => "共同账本", _ => "消息通知"
        }, x.RelatedId, x.RecipientId);

    public async Task AddAffairAsync(CreateAffairRequest request) { await api.PostAsync("api/student/affairs", new AffairCreate(request.Title, request.Description, null)); Notify(); }
    public Task MarkAffairReadAsync(Guid id) => ReadRelatedAsync("affair", id);
    public async Task AdvanceAffairAsync(Guid id, CompleteAffairRequest? completion = null)
    {
        var item = await api.GetAsync<AffairDetail>($"api/student/affairs/{id}");
        if (item.Status == AffairStatus.Unhandled) await api.PostAsync($"api/student/affairs/{id}/claim");
        else if (item.Status == AffairStatus.InProgress)
        {
            PublicExpenseCreate? expense = null;
            if (completion?.HasExpense == true)
            {
                var dorm = await api.GetAsync<DormInfoDto>("api/student/dorm");
                expense = new PublicExpenseCreate(item.Title, completion.ExpenseAmount ?? 0,
                    completion.PayerId ?? identity.UserId!.Value,
                    completion.ParticipantIds is { Count: > 0 } ids ? ids : dorm.Members.Select(x => x.Id).ToArray(), "公共事务",
                    DateTimeOffset.Now, null, id);
            }
            await api.PostAsync($"api/student/affairs/{id}/complete", new AffairComplete(expense is not null, expense));
        }
        else throw new ClientApiException(ClientErrorKind.Conflict, "该事务当前不能继续处理。");
        Notify();
    }
    public async Task DeleteAffairAsync(Guid id) { await api.PostAsync($"api/student/affairs/{id}/cancel"); Notify(); }
    public async Task AddExpenseAsync(CreateExpenseRequest request)
    {
        await api.PostAsync("api/student/expenses", new PublicExpenseCreate(request.Name, request.Amount,
            request.PayerId, request.ParticipantIds, "公共支出", DateTimeOffset.Now, null, request.RelatedAffairId)); Notify();
    }
    public Task MarkExpenseReadAsync(Guid id) => ReadRelatedAsync("expense", id);
    public async Task SettleExpenseShareAsync(Guid expenseId, Guid shareId)
    { await api.PostAsync($"api/student/expenses/{expenseId}/shares/{shareId}/settle"); Notify(); }
    public async Task DeleteExpenseAsync(Guid id) { await api.DeleteAsync($"api/student/expenses/{id}"); Notify(); }
    public async Task AddMomentAsync(CreateMomentRequest request)
    {
        string? image = null;
        if (!string.IsNullOrWhiteSpace(request.ImagePath))
        {
            var path = request.ImagePath;
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".png" or ".jpg" or ".jpeg"))
                throw new InvalidOperationException("图片仅支持 PNG 或 JPEG。");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > 2_097_152)
                throw new InvalidOperationException("图片不存在或超过 2 MB。");
            image = $"data:image/{(extension == ".png" ? "png" : "jpeg")};base64,{Convert.ToBase64String(await File.ReadAllBytesAsync(path))}";
        }
        await api.PostAsync("api/student/moments", new DormMomentCreate(request.Content, image));
        Notify();
    }
    public async Task DeleteMomentAsync(Guid id) { await api.DeleteAsync($"api/student/moments/{id}"); Notify(); }
    public async Task PublishRotationAsync(CreateRotationRequest request)
    {
        var plan = await api.GetOptionalAsync<RotationPlanDetail>("api/student/rotations");
        var body = new RotationPlanCreate(request.TaskName, "", DateOnly.FromDateTime(request.StartDate.DateTime), request.MemberIds);
        if (plan is null) await api.PostAsync("api/student/rotations", body);
        else await api.PutAsync($"api/student/rotations/{plan.Id}", body);
        Notify();
    }
    public async Task MarkRotationReadAsync(Guid id)
    {
        var plan = await api.GetAsync<RotationPlanDetail>($"api/student/rotations/{id}");
        var task = plan.Tasks.FirstOrDefault(x => x.Date == DateOnly.FromDateTime(DateTime.Today) && x.MemberId == identity.UserId);
        if (task is not null) await ReadRelatedAsync("rotation", task.Id);
    }
    public async Task CompleteTodayRotationAsync(Guid id)
    {
        var plan = await api.GetAsync<RotationPlanDetail>($"api/student/rotations/{id}");
        var task = plan.Tasks.FirstOrDefault(x => x.Date == DateOnly.FromDateTime(DateTime.Today) && x.MemberId == identity.UserId)
            ?? throw new ClientApiException(ClientErrorKind.Forbidden, "今天没有分配给你的轮值任务。");
        await api.PostAsync($"api/student/rotations/{id}/tasks/{task.Id}/complete");
        await ReadRelatedAsync("rotation", task.Id);
        Notify();
    }
    public async Task ClearRotationsAsync()
    {
        var plan = await api.GetOptionalAsync<RotationPlanDetail>("api/student/rotations");
        if (plan is not null) { await api.DeleteAsync($"api/student/rotations/{plan.Id}"); Notify(); }
    }
    public async Task MarkNotificationReadAsync(Guid id) { await api.PostAsync($"api/student/notifications/{id}/read"); Notify(); }
    public async Task MarkAllNotificationsReadAsync() { await api.PostAsync("api/student/notifications/read-all"); Notify(); }
    public async Task AddResourceAsync(CreateResourceRequest request)
    { await api.PostAsync("api/student/resources", new SharedResourceCreate(request.Name, "链接", request.Description, request.LinkOrFilePath)); Notify(); }
    public async Task DeleteResourceAsync(Guid id) { await api.DeleteAsync($"api/student/resources/{id}"); Notify(); }
    public async Task AddRepairAsync(CreateRepairRequest request) { await api.PostAsync("api/student/repairs", request); Notify(); }
    public Task MarkRepairReadAsync(Guid id) => ReadRelatedAsync("repair", id);
    public async Task DeleteRepairAsync(Guid id) { await api.DeleteAsync($"api/student/repairs/{id}"); Notify(); }
    public async Task MarkAnnouncementReadAsync(Guid id) { await api.PostAsync($"api/student/announcements/{id}/read"); await ReadRelatedAsync("announcement", id); Notify(); }
    public async Task AddFeedbackAsync(CreateFeedbackRequest request) { await api.PostAsync("api/student/feedback", request); Notify(); }
    public Task<FeedbackDto> GetFeedbackAsync(Guid id) => api.GetAsync<FeedbackDto>($"api/student/feedback/{id}");
    public Task MarkFeedbackReadAsync(Guid id) => ReadRelatedAsync("feedback", id);
    public async Task DeleteFeedbackAsync(Guid id) { await api.DeleteAsync($"api/student/feedback/{id}"); Notify(); }
    public async Task ResetAsync() { await api.PostAsync("api/demo/reset"); Notify(); }

    private async Task ReadRelatedAsync(string type, Guid id)
    {
        var notices = await api.GetAsync<List<StudentNoticeDetail>>("api/student/notifications");
        foreach (var notice in notices.Where(x => !x.IsRead && x.RelatedType == type && x.RelatedId == id))
            await api.PostAsync($"api/student/notifications/{notice.Id}/read");
        Notify();
    }
}
