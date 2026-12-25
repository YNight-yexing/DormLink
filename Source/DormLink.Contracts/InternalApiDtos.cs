namespace DormLink.Contracts;

public enum PublicExpenseStatus { Active, Settled }
public sealed record AffairCreate(string Title, string Description, DateTimeOffset? Deadline);
public sealed record AffairComplete(bool HasExpense, PublicExpenseCreate? Expense);
public sealed record AffairDetail(Guid Id, Guid DormId, string Title, string Description, Guid PublisherId,
    DateTimeOffset PublishedAt, DateTimeOffset? Deadline, AffairStatus Status, Guid? HandlerId,
    DateTimeOffset? CompletedAt, bool HasExpense, Guid? ExpenseId);
public sealed record PublicExpenseCreate(string Name, decimal Amount, Guid PayerId, IReadOnlyList<Guid> ParticipantIds,
    string Category, DateTimeOffset SpentAt, string? Note, Guid? AffairId);
public sealed record PublicExpenseUpdate(string Name, decimal Amount, Guid PayerId, IReadOnlyList<Guid> ParticipantIds,
    string Category, DateTimeOffset SpentAt, string? Note);
public sealed record PublicExpenseShare(Guid Id, Guid MemberId, decimal Amount, bool IsSettled, DateTimeOffset? SettledAt);
public sealed record PublicExpenseDetail(Guid Id, Guid DormId, string Name, decimal Amount, Guid PayerId, Guid CreatorId,
    string Category, DateTimeOffset SpentAt, string? Note, DateTimeOffset CreatedAt, Guid? AffairId,
    PublicExpenseStatus Status, IReadOnlyList<PublicExpenseShare> Shares);
public sealed record PersonalLedgerSummary(decimal Share, decimal Advanced, decimal ToRepay, decimal ToReceive);
public sealed record MemberLedgerSummary(Guid MemberId, string Name, decimal Share, decimal Advanced,
    decimal ToRepay, decimal ToReceive);
public sealed record DormMomentCreate(string Content, string? ImagePath);
public sealed record DormMomentDetail(Guid Id, Guid DormId, Guid PublisherId, string PublisherName, string Content,
    string? ImagePath, DateTimeOffset PublishedAt, DateTimeOffset? UpdatedAt);
public sealed record RotationPlanCreate(string Name, string Description, DateOnly StartDate, IReadOnlyList<Guid> MemberIds);
public sealed record RotationTaskDetail(Guid Id, Guid MemberId, DateOnly Date, bool IsCompleted, DateTimeOffset? CompletedAt);
public sealed record RotationPlanDetail(Guid Id, Guid DormId, string Name, string Description, Guid CreatorId,
    DateOnly StartDate, bool IsEnabled, DateTimeOffset CreatedAt, IReadOnlyList<RotationTaskDetail> Tasks);
public sealed record SharedResourceCreate(string Name, string Type, string Description, string? LinkOrPath);
public sealed record SharedResourceDetail(Guid Id, Guid DormId, Guid CreatorId, string CreatorName, string Name,
    string Type, string Description, string? LinkOrPath, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt);
public sealed record StudentNoticeDetail(Guid Id, Guid RecipientId, NotificationType Type, string Title, string Content,
    string RelatedType, Guid? RelatedId, bool IsRead, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
