using DormLink.Contracts;

namespace DormLink.Client.Services;

public sealed class MockAdminDataService(MockDataStore store) : IAdminDataService
{
    public event EventHandler? Changed { add => store.Changed += value; remove => store.Changed -= value; }
    public Task<AdminSnapshot> GetSnapshotAsync(AdminDataScope scope = AdminDataScope.All) => store.GetAdminSnapshotAsync();
    public Task<AdminOverviewDto> GetOverviewAsync() => store.GetAdminOverviewAsync();
    public Task<BuildingDto> GetBuildingAsync() => store.GetBuildingAsync();
    public Task<IReadOnlyList<DormInfoDto>> GetDormsAsync() => store.GetDormsAsync();
    public Task CreateDormAsync(CreateDormRequest request) => store.CreateDormAsync(request);
    public Task BatchCreateDormsAsync(BatchCreateDormRequest request) => store.BatchCreateDormsAsync(request);
    public Task<IReadOnlyList<DormImportBatchDto>> GetDormImportsAsync() => Task.FromResult<IReadOnlyList<DormImportBatchDto>>([]);
    public Task RevokeDormImportAsync(Guid id) => Task.CompletedTask;
    public Task DeleteDormAsync(Guid id) => store.DeleteDormAsync(id);
    public async Task DeleteDormsAsync(IReadOnlyList<Guid> ids) { foreach (var id in ids) await store.DeleteDormAsync(id); }
    public Task<IReadOnlyList<StudentAccountDto>> GetStudentAccountsAsync() => store.GetStudentAccountsAsync();
    public Task<DormInfoDto> GetDormAsync(Guid id) => store.GetDormAsync(id);
    public Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid dormId) => store.GetMembersAsync(dormId);
    public Task<IReadOnlyList<MemberDto>> GetStudentsAsync(string? keyword = null, string? room = null) => store.GetStudentsAsync(keyword, room);
    public Task UpdateDormAsync(UpdateDormRequest request) => store.UpdateDormAsync(request);
    public Task AddMemberAsync(CreateMemberRequest request) => store.AddMemberAsync(request);
    public Task UpdateMemberAsync(UpdateMemberRequest request) => store.UpdateMemberAsync(request);
    public Task RemoveMemberAsync(Guid id) => store.RemoveMemberAsync(id);
    public Task<IReadOnlyList<AnnouncementDto>> GetAnnouncementsAsync() => store.GetAnnouncementsAsync();
    public Task<AnnouncementDto> GetAnnouncementAsync(Guid id) => store.GetAnnouncementAsync(id);
    public Task PublishAnnouncementAsync(PublishAnnouncementRequest request) => store.PublishAnnouncementAsync(request);
    public Task DeleteAnnouncementAsync(Guid id) => store.DeleteAnnouncementAsync(id);
    public Task<IReadOnlyList<AnnouncementRecipientDto>> GetAnnouncementRecipientsAsync(Guid id) => store.GetAnnouncementRecipientsAsync(id);
    public Task<IReadOnlyList<AnnouncementReadDto>> GetAnnouncementReadsAsync(Guid id) => store.GetAnnouncementReadsAsync(id);
    public Task<IReadOnlyList<RepairOrderDto>> GetRepairsAsync() => store.GetRepairsAsync();
    public Task<RepairOrderDto> GetRepairAsync(Guid id) => store.GetRepairAsync(id);
    public Task AddRepairProgressAsync(AddRepairProgressRequest request) => store.AddRepairProgressAsync(request);
    public Task<IReadOnlyList<RepairProgressDto>> GetRepairProgressAsync(Guid id) => store.GetRepairProgressAsync(id);
    public Task<IReadOnlyList<ViolationRecordDto>> GetViolationsAsync() => store.GetViolationsAsync();
    public Task AddViolationAsync(CreateViolationRequest request) => store.AddViolationAsync(request);
    public Task UpdateViolationAsync(UpdateViolationRequest request) => store.UpdateViolationAsync(request);
    public Task DeleteViolationAsync(Guid id) => store.DeleteViolationAsync(id);
    public Task<IReadOnlyList<FeedbackDto>> GetFeedbacksAsync() => store.GetFeedbacksAsync();
    public Task<FeedbackDto> GetFeedbackAsync(Guid id) => store.GetFeedbackAsync(id);
    public Task ReplyFeedbackAsync(Guid id, string reply) => store.ReplyFeedbackAsync(id, reply);
    public Task ResetAsync() => store.ResetAsync();
}
