namespace DormLink.Contracts;

public sealed record DormImportBatchDto(Guid Id, DateTimeOffset ImportedAt, string ImportedBy,
    int DormCount, int StudentCount, string Rooms);
