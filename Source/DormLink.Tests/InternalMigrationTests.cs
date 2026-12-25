using DormLink.Contracts;
using DormLink.Server.Data;
using DormLink.Server.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DormLink.Tests;

public sealed class InternalMigrationTests
{
    [Fact]
    public async Task ExistingInitialDatabaseUpgradesWithoutLosingDorms()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<DormLinkDbContext>().UseSqlite(connection).Options;
        await using var db = new DormLinkDbContext(options);
        await db.Database.MigrateAsync();
        // 在独立内存库中还原成只有首次迁移的旧结构，验证增量升级；不触碰演示数据库。
        foreach (var sql in new[] { "DROP TABLE StudentNotices", "DROP TABLE SharedResources", "DROP TABLE RotationTasks",
            "DROP TABLE RotationPlans", "DROP TABLE DormMoments", "DROP TABLE PublicExpenseAllocations",
            "DROP TABLE PublicExpenses", "DROP TABLE PublicAffairs" })
            await db.Database.ExecuteSqlRawAsync(sql);
        await db.Database.ExecuteSqlRawAsync("DELETE FROM __EFMigrationsHistory WHERE MigrationId = '202610300002_InternalBusiness'");
        var now = DateTimeOffset.UtcNow;
        db.Buildings.Add(new Building { Id = DemoSeeder.BuildingId, Name = "5栋", CreatedAt = now });
        for (var i = 1; i <= 2; i++)
            db.Dorms.Add(new Dorm { Id = DemoSeeder.DormId(i), BuildingId = DemoSeeder.BuildingId,
                RoomNumber = (411 + i).ToString(), Floor = 4, CreatedAt = now });
        for (var i = 1; i <= 4; i++)
            db.Users.Add(new User { Id = DemoSeeder.StudentId(i), BuildingId = DemoSeeder.BuildingId,
                DormId = DemoSeeder.DormId((i - 1) / 2 + 1), Name = $"旧学生{i}", StudentNumber = $"old{i}",
                Role = UserRole.Student, CreatedAt = now });
        await db.SaveChangesAsync();
        await db.Database.MigrateAsync();
        await DemoSeeder.SeedAsync(db);
        Assert.Equal(8, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal(2, await db.Dorms.CountAsync());
        Assert.Equal(5, await db.Users.CountAsync());
        Assert.Equal(2, await db.PublicAffairs.CountAsync());
        Assert.Equal(2, await db.PublicExpenses.CountAsync());
        await DemoSeeder.SeedAsync(db);
        Assert.Equal(2, await db.PublicExpenses.CountAsync());
    }
}
