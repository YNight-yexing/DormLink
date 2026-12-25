using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202610300002_InternalBusiness")]
public sealed class InternalBusiness : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var sql in new[]
        {
            "CREATE TABLE PublicAffairs (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, Title TEXT NOT NULL, Description TEXT NOT NULL, PublisherId TEXT NOT NULL, PublishedAt INTEGER NOT NULL, Deadline INTEGER NULL, Status INTEGER NOT NULL, HandlerId TEXT NULL, CompletedAt INTEGER NULL, HasExpense INTEGER NOT NULL, ExpenseId TEXT NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT, FOREIGN KEY (PublisherId) REFERENCES Users(Id) ON DELETE RESTRICT, FOREIGN KEY (HandlerId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IX_PublicAffairs_DormId_Status ON PublicAffairs(DormId, Status)",
            "CREATE TABLE PublicExpenses (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, Name TEXT NOT NULL, Amount TEXT NOT NULL, PayerId TEXT NOT NULL, CreatorId TEXT NOT NULL, Category TEXT NOT NULL, SpentAt INTEGER NOT NULL, Note TEXT NULL, CreatedAt INTEGER NOT NULL, AffairId TEXT NULL, Status INTEGER NOT NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT, FOREIGN KEY (PayerId) REFERENCES Users(Id) ON DELETE RESTRICT, FOREIGN KEY (CreatorId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IX_PublicExpenses_DormId_SpentAt ON PublicExpenses(DormId, SpentAt)",
            "CREATE TABLE PublicExpenseAllocations (Id TEXT NOT NULL PRIMARY KEY, ExpenseId TEXT NOT NULL, MemberId TEXT NOT NULL, Amount TEXT NOT NULL, IsSettled INTEGER NOT NULL, SettledAt INTEGER NULL, FOREIGN KEY (ExpenseId) REFERENCES PublicExpenses(Id) ON DELETE CASCADE, FOREIGN KEY (MemberId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE UNIQUE INDEX IX_PublicExpenseAllocations_ExpenseId_MemberId ON PublicExpenseAllocations(ExpenseId, MemberId)",
            "CREATE TABLE DormMoments (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, PublisherId TEXT NOT NULL, Content TEXT NOT NULL, ImagePath TEXT NULL, PublishedAt INTEGER NOT NULL, UpdatedAt INTEGER NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT, FOREIGN KEY (PublisherId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IX_DormMoments_DormId_PublishedAt ON DormMoments(DormId, PublishedAt)",
            "CREATE TABLE RotationPlans (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, Name TEXT NOT NULL, Description TEXT NOT NULL, CreatorId TEXT NOT NULL, StartDate TEXT NOT NULL, IsEnabled INTEGER NOT NULL, CreatedAt INTEGER NOT NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT, FOREIGN KEY (CreatorId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE UNIQUE INDEX IX_RotationPlans_DormId ON RotationPlans(DormId)",
            "CREATE TABLE RotationTasks (Id TEXT NOT NULL PRIMARY KEY, PlanId TEXT NOT NULL, MemberId TEXT NOT NULL, Sequence INTEGER NOT NULL, Date TEXT NOT NULL, IsCompleted INTEGER NOT NULL, CompletedAt INTEGER NULL, FOREIGN KEY (PlanId) REFERENCES RotationPlans(Id) ON DELETE CASCADE, FOREIGN KEY (MemberId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE UNIQUE INDEX IX_RotationTasks_PlanId_Date ON RotationTasks(PlanId, Date)",
            "CREATE TABLE SharedResources (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, CreatorId TEXT NOT NULL, Name TEXT NOT NULL, Type TEXT NOT NULL, Description TEXT NOT NULL, LinkOrPath TEXT NULL, CreatedAt INTEGER NOT NULL, UpdatedAt INTEGER NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT, FOREIGN KEY (CreatorId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IX_SharedResources_DormId_Type ON SharedResources(DormId, Type)",
            "CREATE TABLE StudentNotices (Id TEXT NOT NULL PRIMARY KEY, RecipientId TEXT NOT NULL, Type INTEGER NOT NULL, Title TEXT NOT NULL, Content TEXT NOT NULL, RelatedType TEXT NOT NULL, RelatedId TEXT NULL, IsRead INTEGER NOT NULL, CreatedAt INTEGER NOT NULL, ReadAt INTEGER NULL, FOREIGN KEY (RecipientId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IX_StudentNotices_RecipientId_IsRead_CreatedAt ON StudentNotices(RecipientId, IsRead, CreatedAt)"
        }) migrationBuilder.Sql(sql);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in new[] { "StudentNotices", "SharedResources", "RotationTasks", "RotationPlans",
            "DormMoments", "PublicExpenseAllocations", "PublicExpenses", "PublicAffairs" })
            migrationBuilder.Sql($"DROP TABLE IF EXISTS {table}");
    }
}
