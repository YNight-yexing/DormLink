using DormLink.Server.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DormLink.Server.Data;

public sealed class DormLinkDbContext(DbContextOptions<DormLinkDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToStringConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToStringConverter>();
    }
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Dorm> Dorms => Set<Dorm>();
    public DbSet<User> Users => Set<User>();
    public DbSet<DemoCredential> DemoCredentials => Set<DemoCredential>();
    public DbSet<DormImportBatch> DormImportBatches => Set<DormImportBatch>();
    public DbSet<DormImportItem> DormImportItems => Set<DormImportItem>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<AnnouncementTarget> AnnouncementTargets => Set<AnnouncementTarget>();
    public DbSet<AnnouncementRead> AnnouncementReads => Set<AnnouncementRead>();
    public DbSet<RepairOrder> RepairOrders => Set<RepairOrder>();
    public DbSet<RepairProgress> RepairProgress => Set<RepairProgress>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<ViolationRecord> Violations => Set<ViolationRecord>();
    public DbSet<PublicAffair> PublicAffairs => Set<PublicAffair>();
    public DbSet<PublicExpense> PublicExpenses => Set<PublicExpense>();
    public DbSet<PublicExpenseAllocation> PublicExpenseAllocations => Set<PublicExpenseAllocation>();
    public DbSet<DormMoment> DormMoments => Set<DormMoment>();
    public DbSet<RotationPlan> RotationPlans => Set<RotationPlan>();
    public DbSet<RotationTask> RotationTasks => Set<RotationTask>();
    public DbSet<SharedResource> SharedResources => Set<SharedResource>();
    public DbSet<StudentNotice> StudentNotices => Set<StudentNotice>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Dorm>().HasIndex(x => new { x.BuildingId, x.RoomNumber }).IsUnique();
        model.Entity<DormImportBatch>().HasOne<Building>().WithMany().HasForeignKey(x => x.BuildingId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DormImportBatch>().HasOne<User>().WithMany().HasForeignKey(x => x.ImportedBy).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DormImportItem>().HasOne(x => x.Batch).WithMany(x => x.Items).HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<DormImportItem>().HasIndex(x => x.DormId);
        model.Entity<Dorm>().HasOne(x => x.Building).WithMany().HasForeignKey(x => x.BuildingId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<User>().HasIndex(x => x.StudentNumber).IsUnique();
        model.Entity<DemoCredential>().HasKey(x => x.UserId);
        model.Entity<DemoCredential>().HasIndex(x => x.Account).IsUnique();
        model.Entity<DemoCredential>().HasOne(x => x.User).WithOne().HasForeignKey<DemoCredential>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<User>().HasOne(x => x.Building).WithMany().HasForeignKey(x => x.BuildingId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<User>().HasOne(x => x.Dorm).WithMany(x => x.Members).HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<AnnouncementTarget>().HasKey(x => new { x.AnnouncementId, x.DormId });
        model.Entity<AnnouncementRead>().HasKey(x => new { x.AnnouncementId, x.StudentId });
        model.Entity<AnnouncementTarget>().HasOne(x => x.Dorm).WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<AnnouncementRead>().HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Announcement>().HasOne(x => x.Publisher).WithMany().HasForeignKey(x => x.PublisherId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RepairOrder>().HasOne(x => x.Dorm).WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RepairOrder>().HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RepairProgress>().HasOne(x => x.Operator).WithMany().HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Feedback>().HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ViolationRecord>().HasOne(x => x.Dorm).WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicAffair>().HasOne(x => x.Dorm).WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicAffair>().HasOne<User>().WithMany().HasForeignKey(x => x.PublisherId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicAffair>().HasOne<User>().WithMany().HasForeignKey(x => x.HandlerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicAffair>().HasIndex(x => new { x.DormId, x.Status });
        model.Entity<PublicAffair>().Property(x => x.Title).HasMaxLength(120).IsRequired();
        model.Entity<PublicAffair>().Property(x => x.Description).HasMaxLength(2000).IsRequired();
        model.Entity<PublicExpense>().HasOne(x => x.Dorm).WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicExpense>().HasOne<User>().WithMany().HasForeignKey(x => x.PayerId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicExpense>().HasOne<User>().WithMany().HasForeignKey(x => x.CreatorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicExpense>().Property(x => x.Amount).HasPrecision(18, 2);
        model.Entity<PublicExpense>().Property(x => x.Name).HasMaxLength(120).IsRequired();
        model.Entity<PublicExpense>().Property(x => x.Category).HasMaxLength(40).IsRequired();
        model.Entity<PublicExpense>().HasIndex(x => new { x.DormId, x.SpentAt });
        model.Entity<PublicExpenseAllocation>().HasOne(x => x.Expense).WithMany(x => x.Shares).HasForeignKey(x => x.ExpenseId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<PublicExpenseAllocation>().HasOne<User>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PublicExpenseAllocation>().Property(x => x.Amount).HasPrecision(18, 2);
        model.Entity<PublicExpenseAllocation>().HasIndex(x => new { x.ExpenseId, x.MemberId }).IsUnique();
        model.Entity<DormMoment>().HasIndex(x => new { x.DormId, x.PublishedAt });
        model.Entity<DormMoment>().Property(x => x.Content).HasMaxLength(2000).IsRequired();
        model.Entity<DormMoment>().HasOne<Dorm>().WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<DormMoment>().HasOne<User>().WithMany().HasForeignKey(x => x.PublisherId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RotationPlan>().HasIndex(x => x.DormId).IsUnique();
        model.Entity<RotationPlan>().Property(x => x.Name).HasMaxLength(120).IsRequired();
        model.Entity<RotationPlan>().HasOne<Dorm>().WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RotationPlan>().HasOne<User>().WithMany().HasForeignKey(x => x.CreatorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RotationTask>().HasOne(x => x.Plan).WithMany(x => x.Tasks).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<RotationTask>().HasOne<User>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<RotationTask>().HasIndex(x => new { x.PlanId, x.Date }).IsUnique();
        model.Entity<SharedResource>().HasIndex(x => new { x.DormId, x.Type });
        model.Entity<SharedResource>().Property(x => x.Name).HasMaxLength(120).IsRequired();
        model.Entity<SharedResource>().Property(x => x.Type).HasMaxLength(40).IsRequired();
        model.Entity<SharedResource>().HasOne<Dorm>().WithMany().HasForeignKey(x => x.DormId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SharedResource>().HasOne<User>().WithMany().HasForeignKey(x => x.CreatorId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<StudentNotice>().HasIndex(x => new { x.RecipientId, x.IsRead, x.CreatedAt });
        model.Entity<StudentNotice>().Property(x => x.Title).HasMaxLength(120).IsRequired();
        model.Entity<StudentNotice>().Property(x => x.RelatedType).HasMaxLength(40).IsRequired();
        model.Entity<StudentNotice>().HasOne<User>().WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
    }
}
