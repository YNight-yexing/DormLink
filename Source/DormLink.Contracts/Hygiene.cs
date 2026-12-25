namespace DormLink.Contracts;
public sealed record PublishHygiene(Guid DormId, string Title, string Content, string[] Images, DateOnly? Due = null);
public sealed record CompleteHygiene(string? Note, string[] Images);
public sealed record HygieneItem(Guid Id, Guid DormId, string Room, string Title, string Content, DateTimeOffset At,
    string[] Images, DateOnly? Due, DateTimeOffset? CompletedAt, string? Note, string[] AfterImages, bool Overdue);
