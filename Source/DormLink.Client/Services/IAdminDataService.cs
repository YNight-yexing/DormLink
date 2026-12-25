using DormLink.Contracts;

namespace DormLink.Client.Services;

public enum AdminDataScope { All, Home, Dorms, Roster, Announcements, Repairs, Violations, Feedback }

// Deliberately contains no access to affairs, expenses, moments, rotations or resources.
public interface IAdminDataService
{
    event EventHandler? Changed;
    Task<AdminSnapshot> GetSnapshotAsync(AdminDataScope scope = AdminDataScope.All);
    Task<AdminOverviewDto> GetOverviewAsync();
    Task<BuildingDto> GetBuildingAsync();
    Task<IReadOnlyList<DormInfoDto>> GetDormsAsync();
    Task CreateDormAsync(CreateDormRequest request);
    Task BatchCreateDormsAsync(BatchCreateDormRequest request);
    Task<IReadOnlyList<DormImportBatchDto>> GetDormImportsAsync();
    Task RevokeDormImportAsync(Guid id);
    Task DeleteDormAsync(Guid id);
    Task DeleteDormsAsync(IReadOnlyList<Guid> ids);
    Task<IReadOnlyList<StudentAccountDto>> GetStudentAccountsAsync();
    Task<DormInfoDto> GetDormAsync(Guid id);
    Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid dormId);
    Task<IReadOnlyList<MemberDto>> GetStudentsAsync(string? keyword = null, string? room = null);
    Task UpdateDormAsync(UpdateDormRequest request);
    Task AddMemberAsync(CreateMemberRequest request);
    Task UpdateMemberAsync(UpdateMemberRequest request);
    Task RemoveMemberAsync(Guid id);
    Task<IReadOnlyList<AnnouncementDto>> GetAnnouncementsAsync();
    Task<AnnouncementDto> GetAnnouncementAsync(Guid id);
    Task PublishAnnouncementAsync(PublishAnnouncementRequest request);
    Task DeleteAnnouncementAsync(Guid id);
    Task<IReadOnlyList<AnnouncementRecipientDto>> GetAnnouncementRecipientsAsync(Guid id);
    Task<IReadOnlyList<AnnouncementReadDto>> GetAnnouncementReadsAsync(Guid id);
    Task<IReadOnlyList<RepairOrderDto>> GetRepairsAsync();
    Task<RepairOrderDto> GetRepairAsync(Guid id);
    Task AddRepairProgressAsync(AddRepairProgressRequest request);
    Task<IReadOnlyList<RepairProgressDto>> GetRepairProgressAsync(Guid id);
    Task<IReadOnlyList<ViolationRecordDto>> GetViolationsAsync();
    Task AddViolationAsync(CreateViolationRequest request);
    Task UpdateViolationAsync(UpdateViolationRequest request);
    Task DeleteViolationAsync(Guid id);
    Task<IReadOnlyList<FeedbackDto>> GetFeedbacksAsync();
    Task<FeedbackDto> GetFeedbackAsync(Guid id);
    Task ReplyFeedbackAsync(Guid id, string reply);
    Task ResetAsync();
}
