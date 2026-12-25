using DormLink.Contracts;

namespace DormLink.Client.Services;

public sealed class ApiAdminDataService(ApiTransport api, DemoIdentity identity) : IAdminDataService
{
    public event EventHandler? Changed;
    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);

    public async Task<AdminSnapshot> GetSnapshotAsync(AdminDataScope scope = AdminDataScope.All)
    {
        var dorms = await GetDormsAsync();
        var announcements = scope is AdminDataScope.All or AdminDataScope.Home or AdminDataScope.Announcements
            ? await GetAnnouncementsAsync() : [];
        var repairs = scope is AdminDataScope.All or AdminDataScope.Home or AdminDataScope.Repairs
            ? await GetRepairsAsync() : [];
        var feedback = scope is AdminDataScope.All or AdminDataScope.Home or AdminDataScope.Feedback
            ? await GetFeedbacksAsync() : [];
        var violations = scope is AdminDataScope.All or AdminDataScope.Violations
            ? await GetViolationsAsync() : [];
        var recipients = new List<AnnouncementRecipientDto>();
        var reads = new List<AnnouncementReadDto>();
        foreach (var announcement in scope is AdminDataScope.All or AdminDataScope.Announcements ? announcements : [])
        {
            var detail = await api.GetAsync<ApiAnnouncementDetail>($"api/admin/announcements/{announcement.Id}");
            recipients.AddRange(detail.DormIds.Select(id => new AnnouncementRecipientDto(announcement.Id, id)));
            reads.AddRange(await GetAnnouncementReadsAsync(announcement.Id));
        }
        var buildingId = (await api.GetAsync<List<DemoUser>>("api/demo/users"))
            .FirstOrDefault(x => x.Id == identity.UserId)?.BuildingId ?? Guid.Empty;
        var building = new BuildingDto(buildingId, dorms.FirstOrDefault()?.BuildingName ?? "宿舍楼", "宿管");
        var progress = new List<RepairProgressDto>();
        foreach (var repair in scope is AdminDataScope.All or AdminDataScope.Repairs ? repairs : [])
        {
            var detail = await api.GetAsync<ApiRepairDetail>($"api/admin/repairs/{repair.Id}");
            progress.AddRange(detail.Progress);
        }
        return new(building, dorms, announcements, recipients, reads, repairs, progress, feedback, violations);
    }

    public async Task<AdminOverviewDto> GetOverviewAsync()
    {
        var snapshot = await GetSnapshotAsync();
        return new(snapshot.Dorms.Count, snapshot.Dorms.Sum(x => x.Members.Count),
            snapshot.Repairs.Count(x => x.Status == RepairStatus.Pending),
            snapshot.Repairs.Count(x => x.Status == RepairStatus.InProgress),
            snapshot.Feedbacks.Count(x => x.Status == FeedbackStatus.Pending));
    }
    public async Task<BuildingDto> GetBuildingAsync() => (await GetSnapshotAsync()).Building;
    public async Task<IReadOnlyList<DormInfoDto>> GetDormsAsync() => await api.GetAsync<List<DormInfoDto>>("api/admin/dorms");
    public async Task CreateDormAsync(CreateDormRequest request) { await api.PostAsync("api/admin/dorms", request); Notify(); }
    public async Task BatchCreateDormsAsync(BatchCreateDormRequest request) { await api.PostAsync("api/admin/dorms/batch", request); Notify(); }
    public Task<IReadOnlyList<DormImportBatchDto>> GetDormImportsAsync() => api.GetAsync<IReadOnlyList<DormImportBatchDto>>("api/admin/dorms/imports");
    public async Task RevokeDormImportAsync(Guid id) { await api.DeleteAsync($"api/admin/dorms/imports/{id}"); Notify(); }
    public async Task DeleteDormAsync(Guid id) { await api.DeleteAsync($"api/admin/dorms/{id}"); Notify(); }
    public async Task DeleteDormsAsync(IReadOnlyList<Guid> ids) { await api.PostAsync("api/admin/dorms/delete-batch", ids); Notify(); }
    public async Task<IReadOnlyList<StudentAccountDto>> GetStudentAccountsAsync() =>
        await api.GetAsync<List<StudentAccountDto>>("api/admin/students/accounts");
    public Task<DormInfoDto> GetDormAsync(Guid id) => api.GetAsync<DormInfoDto>($"api/admin/dorms/{id}");
    public async Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid dormId) => (await GetDormAsync(dormId)).Members;
    public async Task<IReadOnlyList<MemberDto>> GetStudentsAsync(string? keyword = null, string? room = null) =>
        await api.GetAsync<List<MemberDto>>($"api/admin/students?keyword={Uri.EscapeDataString(keyword ?? "")}&room={Uri.EscapeDataString(room ?? "")}");
    public async Task UpdateDormAsync(UpdateDormRequest request) { await api.PutAsync($"api/admin/dorms/{request.DormId}", request); Notify(); }
    public async Task AddMemberAsync(CreateMemberRequest request) { await api.PostAsync($"api/admin/dorms/{request.DormId}/members", request); Notify(); }
    public async Task UpdateMemberAsync(UpdateMemberRequest request) { await api.PutAsync($"api/admin/students/{request.MemberId}", request); Notify(); }
    public async Task RemoveMemberAsync(Guid id) { await api.DeleteAsync($"api/admin/students/{id}/dorm"); Notify(); }
    public async Task<IReadOnlyList<AnnouncementDto>> GetAnnouncementsAsync() => await api.GetAsync<List<AnnouncementDto>>("api/admin/announcements");
    public async Task<AnnouncementDto> GetAnnouncementAsync(Guid id) =>
        (await api.GetAsync<ApiAnnouncementDetail>($"api/admin/announcements/{id}")).Announcement;
    public async Task PublishAnnouncementAsync(PublishAnnouncementRequest request) { await api.PostAsync("api/admin/announcements", request); Notify(); }
    public async Task DeleteAnnouncementAsync(Guid id) { await api.DeleteAsync($"api/admin/announcements/{id}"); Notify(); }
    public async Task<IReadOnlyList<AnnouncementRecipientDto>> GetAnnouncementRecipientsAsync(Guid id) =>
        (await api.GetAsync<ApiAnnouncementDetail>($"api/admin/announcements/{id}")).DormIds
            .Select(x => new AnnouncementRecipientDto(id, x)).ToArray();
    public async Task<IReadOnlyList<AnnouncementReadDto>> GetAnnouncementReadsAsync(Guid id) =>
        await api.GetAsync<List<AnnouncementReadDto>>($"api/admin/announcements/{id}/reads");
    public async Task<IReadOnlyList<RepairOrderDto>> GetRepairsAsync() => await api.GetAsync<List<RepairOrderDto>>("api/admin/repairs");
    public async Task<RepairOrderDto> GetRepairAsync(Guid id) => (await api.GetAsync<ApiRepairDetail>($"api/admin/repairs/{id}")).Order;
    public async Task AddRepairProgressAsync(AddRepairProgressRequest request)
    {
        var path = $"api/admin/repairs/{request.RepairId}";
        if (request.Status == RepairStatus.InProgress)
        {
            var repair = await GetRepairAsync(request.RepairId);
            if (repair.Status == RepairStatus.Pending) await api.PostAsync($"{path}/accept");
            if (!string.IsNullOrWhiteSpace(request.Note)) await api.PostAsync($"{path}/progress", new { request.Note });
        }
        else if (request.Status == RepairStatus.Completed)
        {
            if (!string.IsNullOrWhiteSpace(request.Note)) await api.PostAsync($"{path}/progress", new { request.Note });
            await api.PostAsync($"{path}/complete");
        }
        else throw new ClientApiException(ClientErrorKind.Conflict, "不能将报修退回待受理状态。");
        Notify();
    }
    public async Task<IReadOnlyList<RepairProgressDto>> GetRepairProgressAsync(Guid id) =>
        (await api.GetAsync<ApiRepairDetail>($"api/admin/repairs/{id}")).Progress;
    public async Task<IReadOnlyList<ViolationRecordDto>> GetViolationsAsync() => await api.GetAsync<List<ViolationRecordDto>>("api/admin/violations");
    public async Task AddViolationAsync(CreateViolationRequest request) { await api.PostAsync("api/admin/violations", request); Notify(); }
    public async Task UpdateViolationAsync(UpdateViolationRequest request) { await api.PutAsync($"api/admin/violations/{request.Id}", request); Notify(); }
    public async Task DeleteViolationAsync(Guid id) { await api.DeleteAsync($"api/admin/violations/{id}"); Notify(); }
    public async Task<IReadOnlyList<FeedbackDto>> GetFeedbacksAsync() => await api.GetAsync<List<FeedbackDto>>("api/admin/feedback");
    public Task<FeedbackDto> GetFeedbackAsync(Guid id) => api.GetAsync<FeedbackDto>($"api/admin/feedback/{id}");
    public async Task ReplyFeedbackAsync(Guid id, string reply) { await api.PostAsync($"api/admin/feedback/{id}/reply", new { Content = reply }); Notify(); }
    public async Task ResetAsync() { await api.PostAsync("api/demo/reset"); Notify(); }

    private static Task Unsupported(string message) => Task.FromException(new ClientApiException(ClientErrorKind.NotFound, message));
}

public sealed record ApiAnnouncementDetail(AnnouncementDto Announcement, IReadOnlyList<Guid> DormIds, int ReadCount, int RecipientCount);
public sealed record ApiRepairDetail(RepairOrderDto Order, IReadOnlyList<RepairProgressDto> Progress);
