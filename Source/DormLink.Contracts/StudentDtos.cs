namespace DormLink.Contracts;

public enum AffairStatus { Unhandled, InProgress, Completed, Cancelled }
public enum RepairStatus { Pending, InProgress, Completed }
public enum FeedbackStatus { Pending, Replied }
public enum NotificationType { Announcement, Repair, Feedback, Rotation, Affair, Expense, Hygiene }
public enum RepairUrgency { Low, Normal, High }

public sealed record MemberDto(Guid Id, string Name, string StudentNumber, string AvatarColor, DateTimeOffset MoveInAt, Guid DormId = default,
    string AccommodationStatus = "在住", string? PhoneNumber = null, string? Remark = null);
public sealed record DormInfoDto(string BuildingName, string RoomNumber, string Description, IReadOnlyList<MemberDto> Members,
    Guid Id = default, int Floor = 0, int Capacity = 4, string Status = "正常");
public sealed record AffairDto(Guid Id, string Title, string Description, Guid PublisherId, DateTimeOffset PublishedAt,
    AffairStatus Status, Guid? HandlerId, Guid? CompletedById, DateTimeOffset? CompletedAt, bool HasExpense, decimal? ExpenseAmount, bool IsRead);
public sealed record ExpenseShareDto(Guid MemberId, decimal Amount, bool IsSettled = false, Guid Id = default);
public sealed record ExpenseDto(Guid Id, string Name, decimal Amount, Guid PayerId, IReadOnlyList<Guid> ParticipantIds,
    IReadOnlyList<ExpenseShareDto> Shares, DateTimeOffset SpentAt, Guid? RelatedAffairId, Guid CreatorId, bool IsRead);
public sealed record DormMomentDto(Guid Id, Guid PublisherId, string Content, DateTimeOffset PublishedAt, string? ImagePath);
public sealed record RotationScheduleDto(Guid Id, string TaskName, IReadOnlyList<Guid> MemberIds, DateTimeOffset StartDate, Guid CreatorId, bool IsRead,
    Guid DormId = default, DateOnly? EndDate = null);
public sealed record RotationEntryDto(DateTimeOffset Date, Guid MemberId);
public sealed record NotificationDto(Guid Id, string Title, string Summary, NotificationType Type, DateTimeOffset CreatedAt,
    bool IsRead, string TargetPage, Guid? TargetId, Guid? RecipientId = null);
public sealed record SharedResourceDto(Guid Id, string Name, string Description, string? LinkOrFilePath,
    Guid PublisherId, DateTimeOffset PublishedAt);
public sealed record RepairOrderDto(Guid Id, Guid StudentId, string Location, string FaultType, string Description,
    RepairUrgency Urgency, string? ImagePath, DateTimeOffset SubmittedAt, RepairStatus Status,
    string? ManagerNote, DateTimeOffset UpdatedAt, bool IsRead, Guid DormId = default);
public sealed record AnnouncementDto(Guid Id, string Title, string Body, string PublisherName, DateTimeOffset PublishedAt, bool IsRead);
public sealed record FeedbackDto(Guid Id, Guid StudentId, string Title, string Type, string Content,
    DateTimeOffset SubmittedAt, FeedbackStatus Status, string? ManagerReply, DateTimeOffset? RepliedAt, bool IsRead,
    Guid DormId = default, string? ImageDataUrl = null);
public sealed record RotationCompletionDto(Guid ScheduleId, DateOnly Date, Guid MemberId, DateTimeOffset CompletedAt);

public sealed record StudentSnapshot(Guid CurrentStudentId, DormInfoDto Dorm, IReadOnlyList<AffairDto> Affairs,
    IReadOnlyList<ExpenseDto> Expenses, IReadOnlyList<DormMomentDto> Moments,
    IReadOnlyList<RotationScheduleDto> Rotations, IReadOnlyList<NotificationDto> Notifications,
    IReadOnlyList<SharedResourceDto> Resources, IReadOnlyList<RepairOrderDto> Repairs,
    IReadOnlyList<AnnouncementDto> Announcements, IReadOnlyList<FeedbackDto> Feedbacks,
    IReadOnlyList<RotationCompletionDto> RotationCompletions, string CurrentAccount, DateOnly Today);

public sealed record CreateAffairRequest(string Title, string Description);
public sealed record CompleteAffairRequest(bool HasExpense, decimal? ExpenseAmount,
    Guid? PayerId = null, IReadOnlyList<Guid>? ParticipantIds = null);
public sealed record CreateExpenseRequest(string Name, decimal Amount, Guid PayerId, IReadOnlyList<Guid> ParticipantIds, Guid? RelatedAffairId);
public sealed record CreateMomentRequest(string Content, string? ImagePath);
public sealed record CreateRotationRequest(string TaskName, IReadOnlyList<Guid> MemberIds, DateTimeOffset StartDate);
public sealed record CreateResourceRequest(string Name, string Description, string? LinkOrFilePath);
public sealed record CreateRepairRequest(string Location, string FaultType, string Description, RepairUrgency Urgency, string? ImagePath);
public sealed record CreateFeedbackRequest(string Title, string Type, string Content, string? ImageDataUrl = null);
