using DormLink.Contracts;

namespace DormLink.Server.Entities;

public sealed class PublicAffair
{
    public Guid Id { get; set; } public Guid DormId { get; set; } public Dorm Dorm { get; set; } = null!;
    public string Title { get; set; } = ""; public string Description { get; set; } = "";
    public Guid PublisherId { get; set; } public DateTimeOffset PublishedAt { get; set; }
    public DateTimeOffset? Deadline { get; set; } public AffairStatus Status { get; set; }
    public Guid? HandlerId { get; set; } public DateTimeOffset? CompletedAt { get; set; }
    public bool HasExpense { get; set; } public Guid? ExpenseId { get; set; }
}
public sealed class PublicExpense
{
    public Guid Id { get; set; } public Guid DormId { get; set; } public Dorm Dorm { get; set; } = null!;
    public string Name { get; set; } = ""; public decimal Amount { get; set; }
    public Guid PayerId { get; set; } public Guid CreatorId { get; set; }
    public string Category { get; set; } = ""; public DateTimeOffset SpentAt { get; set; }
    public string? Note { get; set; } public DateTimeOffset CreatedAt { get; set; }
    public Guid? AffairId { get; set; } public PublicExpenseStatus Status { get; set; }
    public List<PublicExpenseAllocation> Shares { get; set; } = [];
}
public sealed class PublicExpenseAllocation
{
    public Guid Id { get; set; } public Guid ExpenseId { get; set; } public PublicExpense Expense { get; set; } = null!;
    public Guid MemberId { get; set; } public decimal Amount { get; set; }
    public bool IsSettled { get; set; } public DateTimeOffset? SettledAt { get; set; }
}
public sealed class DormMoment
{
    public Guid Id { get; set; } public Guid DormId { get; set; } public Guid PublisherId { get; set; }
    public string Content { get; set; } = ""; public string? ImagePath { get; set; }
    public DateTimeOffset PublishedAt { get; set; } public DateTimeOffset? UpdatedAt { get; set; }
}
public sealed class RotationPlan
{
    public Guid Id { get; set; } public Guid DormId { get; set; } public string Name { get; set; } = "";
    public string Description { get; set; } = ""; public Guid CreatorId { get; set; }
    public DateOnly StartDate { get; set; } public bool IsEnabled { get; set; }
    public DateTimeOffset CreatedAt { get; set; } public List<RotationTask> Tasks { get; set; } = [];
}
public sealed class RotationTask
{
    public Guid Id { get; set; } public Guid PlanId { get; set; } public RotationPlan Plan { get; set; } = null!;
    public Guid MemberId { get; set; } public int Sequence { get; set; } public DateOnly Date { get; set; }
    public bool IsCompleted { get; set; } public DateTimeOffset? CompletedAt { get; set; }
}
public sealed class SharedResource
{
    public Guid Id { get; set; } public Guid DormId { get; set; } public Guid CreatorId { get; set; }
    public string Name { get; set; } = ""; public string Type { get; set; } = "";
    public string Description { get; set; } = ""; public string? LinkOrPath { get; set; }
    public DateTimeOffset CreatedAt { get; set; } public DateTimeOffset? UpdatedAt { get; set; }
}
public sealed class StudentNotice
{
    public Guid Id { get; set; } public Guid RecipientId { get; set; } public NotificationType Type { get; set; }
    public string Title { get; set; } = ""; public string Content { get; set; } = "";
    public string RelatedType { get; set; } = ""; public Guid? RelatedId { get; set; }
    public bool IsRead { get; set; } public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
