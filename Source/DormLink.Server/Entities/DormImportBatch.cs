namespace DormLink.Server.Entities;

public sealed class DormImportBatch
{
    public Guid Id { get; set; }
    public Guid BuildingId { get; set; }
    public Guid ImportedBy { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public List<DormImportItem> Items { get; set; } = [];
}

public sealed class DormImportItem
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public Guid DormId { get; set; }
    public Guid? StudentId { get; set; }
    public DormImportBatch Batch { get; set; } = null!;
}
