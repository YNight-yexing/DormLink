using DormLink.Contracts;
using DormLink.Server.Entities;
using DormLink.Server.Services;
using Microsoft.EntityFrameworkCore;

namespace DormLink.Server.Data;

public static class DemoSeeder
{
    public static readonly Guid BuildingId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid ManagerId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    public static readonly Guid ManagerId2 = Guid.Parse("20000000-0000-0000-0000-000000000002");
    public static Guid DormId(int n) => Guid.Parse($"30000000-0000-0000-0000-{n:000000000000}");
    public static Guid StudentId(int n) => Guid.Parse($"40000000-0000-0000-0000-{n:000000000000}");

    public static async Task SeedAsync(DormLinkDbContext db)
    {
        if (await db.Buildings.AnyAsync()) { await SeedInternalAsync(db); await SeedAccountsAsync(db); return; }
        var now = DateTimeOffset.UtcNow;
        db.Buildings.Add(new Building { Id = BuildingId, Name = "5栋", Description = "演示宿舍楼", CreatedAt = now });
        for (var i = 1; i <= 4; i++)
            db.Dorms.Add(new Dorm { Id = DormId(i), BuildingId = BuildingId, RoomNumber = (411 + i).ToString(),
                Floor = 4, Capacity = 4, Status = "正常", CreatedAt = now });
        db.Users.Add(new User { Id = ManagerId, Name = "王宿管", Role = UserRole.DormManager,
            BuildingId = BuildingId, Status = "在职", CreatedAt = now });
        var names = new[] { "林晨", "周雨", "陈宁", "王可", "李明", "赵欣", "孙悦", "吴帆" };
        for (var i = 1; i <= names.Length; i++)
            db.Users.Add(new User { Id = StudentId(i), Name = names[i - 1], StudentNumber = $"2024000{i:000}",
                Role = UserRole.Student, BuildingId = BuildingId, DormId = DormId((i - 1) / 2 + 1),
                MoveInDate = now.AddMonths(-2), Status = "在住", CreatedAt = now });
        for (var i = 1; i <= 3; i++)
        {
            var id = Guid.Parse($"50000000-0000-0000-0000-{i:000000000000}");
            db.Announcements.Add(new Announcement { Id = id, Title = $"演示公告{i}", Content = "请同学们关注宿舍通知。",
                PublisherId = ManagerId, PublishedAt = now.AddDays(-i) });
            foreach (var dorm in Enumerable.Range(1, i == 1 ? 4 : 1))
                db.AnnouncementTargets.Add(new AnnouncementTarget { AnnouncementId = id, DormId = DormId(dorm) });
            db.RepairOrders.Add(new RepairOrder { Id = Guid.Parse($"60000000-0000-0000-0000-{i:000000000000}"),
                DormId = DormId(i), StudentId = StudentId(i * 2 - 1), Location = "宿舍", RepairType = "水电",
                Description = "演示报修", Priority = RepairUrgency.Normal, Status = (RepairStatus)(i - 1),
                CreatedAt = now.AddDays(-i), UpdatedAt = now });
        }
        for (var i = 1; i <= 2; i++)
        {
            db.Feedbacks.Add(new Feedback { Id = Guid.Parse($"70000000-0000-0000-0000-{i:000000000000}"),
                StudentId = StudentId(i), Title = $"演示反馈{i}", FeedbackType = "建议", Content = "希望改善宿舍环境。",
                Status = i == 1 ? FeedbackStatus.Pending : FeedbackStatus.Replied, CreatedAt = now.AddDays(-i),
                ReplyContent = i == 2 ? "已收到" : null, RepliedBy = i == 2 ? ManagerId : null, RepliedAt = i == 2 ? now : null });
            db.Violations.Add(new ViolationRecord { Id = Guid.Parse($"80000000-0000-0000-0000-{i:000000000000}"),
                DormId = DormId(i), ViolationType = "卫生", Description = "演示记录", OccurredAt = now.AddDays(-i),
                Status = ViolationStatus.Pending, CreatedBy = ManagerId, CreatedAt = now });
        }
        await db.SaveChangesAsync();
        await SeedInternalAsync(db);
        await SeedAccountsAsync(db);
    }

    private static async Task SeedAccountsAsync(DormLinkDbContext db)
    {
        if (!await db.Users.AnyAsync(x => x.Id == ManagerId2))
        {
            db.Users.Add(new User { Id = ManagerId2, Name = "刘宿管", Role = UserRole.DormManager,
                BuildingId = BuildingId, Status = "在职", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        var credentials = await db.DemoCredentials.ToDictionaryAsync(x => x.UserId);
        const string demoPassword = "1234";
        foreach (var account in DemoCredentialService.SeedAccounts)
        {
            var user = await db.Users.FindAsync(account.UserId);
            if (user is null) continue;
            credentials.TryGetValue(account.UserId, out var credential);
            if (credential is null)
            {
                if (credentials.Values.Any(x => x.UserId != account.UserId && x.Account == account.Account) ||
                    await db.Users.AnyAsync(x => x.Id != account.UserId && x.StudentNumber == account.Account)) continue;
                var created = DemoCredentialService.Create(account.UserId, account.Account, demoPassword);
                db.DemoCredentials.Add(created);
                credentials.Add(account.UserId, created);
            }
            else if (credential.Account == account.Account &&
                     credential.InitialPassword is string initial && initial != demoPassword)
            {
                // A user password change clears InitialPassword. Only migrate untouched demo credentials.
                credential.PasswordHash = DemoCredentialService.Hash(demoPassword);
                credential.InitialPassword = demoPassword;
            }
            if (user.Role == UserRole.Student) user.StudentNumber = account.Account;
        }
        var activeStudents = await db.Users.Where(x => x.Role == UserRole.Student && x.DormId != null &&
            x.Status == "在住" && x.StudentNumber != null).Select(x => new { x.Id, x.StudentNumber }).ToListAsync();
        foreach (var student in activeStudents)
            if (!credentials.ContainsKey(student.Id))
                db.DemoCredentials.Add(DormLink.Server.Services.DemoCredentialService.Create(student.Id, student.StudentNumber!));
        await db.SaveChangesAsync();
    }

    private static async Task SeedInternalAsync(DormLinkDbContext db)
    {
        if (await db.PublicAffairs.AnyAsync()) return;
        var now = DateTimeOffset.UtcNow;
        var affair1 = Guid.Parse("90000000-0000-0000-0000-000000000001");
        var affair2 = Guid.Parse("90000000-0000-0000-0000-000000000002");
        var expense1 = Guid.Parse("91000000-0000-0000-0000-000000000001");
        var expense2 = Guid.Parse("91000000-0000-0000-0000-000000000002");
        db.PublicAffairs.AddRange(
            new PublicAffair { Id = affair1, DormId = DormId(1), Title = "整理书架", Description = "周末整理公共书架",
                PublisherId = StudentId(1), PublishedAt = now.AddDays(-1), Status = AffairStatus.Unhandled },
            new PublicAffair { Id = affair2, DormId = DormId(2), Title = "打扫阳台", Description = "清理阳台",
                PublisherId = StudentId(3), PublishedAt = now.AddDays(-2), Status = AffairStatus.InProgress, HandlerId = StudentId(4) });
        db.PublicExpenses.AddRange(
            new PublicExpense { Id = expense1, DormId = DormId(1), Name = "公共清洁用品", Amount = 10m,
                PayerId = StudentId(1), CreatorId = StudentId(1), Category = "日用品", SpentAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-1), Status = PublicExpenseStatus.Active,
                Shares = [new PublicExpenseAllocation { Id = Guid.NewGuid(), MemberId = StudentId(1), Amount = 5m, IsSettled = true, SettledAt = now.AddDays(-1) },
                    new PublicExpenseAllocation { Id = Guid.NewGuid(), MemberId = StudentId(2), Amount = 5m }] },
            new PublicExpense { Id = expense2, DormId = DormId(2), Name = "公共灯泡", Amount = 12m,
                PayerId = StudentId(3), CreatorId = StudentId(3), Category = "维修", SpentAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-1), Status = PublicExpenseStatus.Active,
                Shares = [new PublicExpenseAllocation { Id = Guid.NewGuid(), MemberId = StudentId(3), Amount = 6m, IsSettled = true, SettledAt = now.AddDays(-1) },
                    new PublicExpenseAllocation { Id = Guid.NewGuid(), MemberId = StudentId(4), Amount = 6m }] });
        db.DormMoments.AddRange(
            new DormMoment { Id = Guid.Parse("92000000-0000-0000-0000-000000000001"), DormId = DormId(1),
                PublisherId = StudentId(1), Content = "新学期宿舍合照", ImagePath = "images/demo-photo.png", PublishedAt = now.AddDays(-3) },
            new DormMoment { Id = Guid.Parse("92000000-0000-0000-0000-000000000002"), DormId = DormId(2),
                PublisherId = StudentId(3), Content = "一起打扫宿舍", PublishedAt = now.AddDays(-2) });
        var plan = new RotationPlan { Id = Guid.Parse("93000000-0000-0000-0000-000000000001"), DormId = DormId(1),
            Name = "宿舍值日", Description = "按天轮换", CreatorId = StudentId(1),
            StartDate = DateOnly.FromDateTime(now.Date), IsEnabled = true, CreatedAt = now };
        plan.Tasks = Enumerable.Range(0, 30).Select(day => new RotationTask { Id = Guid.NewGuid(), PlanId = plan.Id,
            MemberId = StudentId(day % 2 + 1), Sequence = day, Date = plan.StartDate.AddDays(day) }).ToList();
        db.RotationPlans.Add(plan);
        db.SharedResources.AddRange(
            new SharedResource { Id = Guid.Parse("94000000-0000-0000-0000-000000000001"), DormId = DormId(1),
                CreatorId = StudentId(1), Name = "共享资料", Type = "链接", Description = "课程资料入口",
                LinkOrPath = "https://example.com", CreatedAt = now.AddDays(-1) },
            new SharedResource { Id = Guid.Parse("94000000-0000-0000-0000-000000000002"), DormId = DormId(2),
                CreatorId = StudentId(3), Name = "设备说明", Type = "说明", Description = "公共设备使用说明", CreatedAt = now.AddDays(-1) });
        db.StudentNotices.AddRange(
            new StudentNotice { Id = Guid.Parse("95000000-0000-0000-0000-000000000001"), RecipientId = StudentId(1),
                Type = NotificationType.Rotation, Title = "今日轮值", Content = "今天轮到你值日", RelatedType = "rotation",
                RelatedId = plan.Tasks[0].Id, CreatedAt = now },
            new StudentNotice { Id = Guid.Parse("95000000-0000-0000-0000-000000000002"), RecipientId = StudentId(2),
                Type = NotificationType.Expense, Title = "费用分摊", Content = "请查看公共清洁用品账目", RelatedType = "expense",
                RelatedId = expense1, IsRead = true, ReadAt = now, CreatedAt = now.AddDays(-1) });
        await db.SaveChangesAsync();
    }
}
