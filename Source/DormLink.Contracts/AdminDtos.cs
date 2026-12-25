namespace DormLink.Contracts;

public enum ViolationStatus { Pending, Resolved }

public sealed record BuildingDto(Guid Id, string Name, string ManagerName);
public sealed record AnnouncementRecipientDto(Guid AnnouncementId, Guid DormId);
public sealed record AnnouncementReadDto(Guid AnnouncementId, Guid StudentId, DateTimeOffset ReadAt);
public sealed record RepairProgressDto(Guid Id, Guid RepairId, RepairStatus Status, string Note,
    DateTimeOffset CreatedAt, string ManagerName);
public sealed record ViolationRecordDto(Guid Id, Guid DormId, string Type, DateTimeOffset OccurredAt,
    string Description, ViolationStatus Status);

public sealed record AdminSnapshot(BuildingDto Building, IReadOnlyList<DormInfoDto> Dorms,
    IReadOnlyList<AnnouncementDto> Announcements, IReadOnlyList<AnnouncementRecipientDto> AnnouncementRecipients,
    IReadOnlyList<AnnouncementReadDto> AnnouncementReads, IReadOnlyList<RepairOrderDto> Repairs,
    IReadOnlyList<RepairProgressDto> RepairProgress, IReadOnlyList<FeedbackDto> Feedbacks,
    IReadOnlyList<ViolationRecordDto> Violations);
public sealed record AdminOverviewDto(int DormCount, int StudentCount, int PendingRepairs,
    int ActiveRepairs, int PendingFeedback);

public sealed record UpdateDormRequest(Guid DormId, string Description, int Capacity, string Status);
public sealed record CreateDormStudentRequest(string Name, string StudentNumber, string? PhoneNumber = null, string? Remark = null);
public sealed record CreateDormRequest(string RoomNumber, int Floor, string Description,
    IReadOnlyList<CreateDormStudentRequest> Students);
public sealed record StudentAccountDto(string Name, string StudentNumber, string Password, string RoomNumber);
public sealed record CreateMemberRequest(Guid DormId, string Name, string StudentNumber, DateTimeOffset MoveInAt,
    string? PhoneNumber = null, string? Remark = null);
public sealed record UpdateMemberRequest(Guid MemberId, string Name, string StudentNumber, DateTimeOffset MoveInAt,
    string AccommodationStatus, string? PhoneNumber = null, string? Remark = null);
public sealed record BatchCreateDormRequest(IReadOnlyList<CreateDormRequest> Dorms);
public sealed record PublishAnnouncementRequest(string Title, string Body, IReadOnlyList<Guid> DormIds, bool AllDorms = false);
public sealed record AddRepairProgressRequest(Guid RepairId, RepairStatus Status, string Note);
public sealed record CreateViolationRequest(Guid DormId, string Type, DateTimeOffset OccurredAt, string Description);
public sealed record UpdateViolationRequest(Guid Id, string Description, ViolationStatus Status);
