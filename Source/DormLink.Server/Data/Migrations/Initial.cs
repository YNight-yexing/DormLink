using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202610300001_Initial")]
public sealed class Initial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var sql in new[]
        {
            "CREATE TABLE IF NOT EXISTS Buildings (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, Description TEXT NOT NULL, CreatedAt INTEGER NOT NULL)",
            "CREATE TABLE IF NOT EXISTS Dorms (Id TEXT NOT NULL PRIMARY KEY, BuildingId TEXT NOT NULL, RoomNumber TEXT NOT NULL, Floor INTEGER NOT NULL, Description TEXT NOT NULL, Capacity INTEGER NOT NULL, Status TEXT NOT NULL, CreatedAt INTEGER NOT NULL, FOREIGN KEY (BuildingId) REFERENCES Buildings(Id) ON DELETE RESTRICT)",
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_Dorms_BuildingId_RoomNumber ON Dorms(BuildingId, RoomNumber)",
            "CREATE TABLE IF NOT EXISTS Users (Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, StudentNumber TEXT NULL, Role INTEGER NOT NULL, BuildingId TEXT NOT NULL, DormId TEXT NULL, MoveInDate INTEGER NULL, Status TEXT NOT NULL, CreatedAt INTEGER NOT NULL, FOREIGN KEY (BuildingId) REFERENCES Buildings(Id) ON DELETE RESTRICT, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT)",
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_Users_StudentNumber ON Users(StudentNumber)",
            "CREATE INDEX IF NOT EXISTS IX_Users_BuildingId ON Users(BuildingId)",
            "CREATE INDEX IF NOT EXISTS IX_Users_DormId ON Users(DormId)",
            "CREATE TABLE IF NOT EXISTS Announcements (Id TEXT NOT NULL PRIMARY KEY, Title TEXT NOT NULL, Content TEXT NOT NULL, PublisherId TEXT NOT NULL, PublishedAt INTEGER NOT NULL, FOREIGN KEY (PublisherId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_Announcements_PublisherId ON Announcements(PublisherId)",
            "CREATE TABLE IF NOT EXISTS AnnouncementTargets (AnnouncementId TEXT NOT NULL, DormId TEXT NOT NULL, PRIMARY KEY (AnnouncementId, DormId), FOREIGN KEY (AnnouncementId) REFERENCES Announcements(Id) ON DELETE CASCADE, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_AnnouncementTargets_DormId ON AnnouncementTargets(DormId)",
            "CREATE TABLE IF NOT EXISTS AnnouncementReads (AnnouncementId TEXT NOT NULL, StudentId TEXT NOT NULL, ReadAt INTEGER NOT NULL, PRIMARY KEY (AnnouncementId, StudentId), FOREIGN KEY (AnnouncementId) REFERENCES Announcements(Id) ON DELETE CASCADE, FOREIGN KEY (StudentId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_AnnouncementReads_StudentId ON AnnouncementReads(StudentId)",
            "CREATE TABLE IF NOT EXISTS RepairOrders (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, StudentId TEXT NOT NULL, Location TEXT NOT NULL, RepairType TEXT NOT NULL, Description TEXT NOT NULL, Priority INTEGER NOT NULL, Status INTEGER NOT NULL, ImagePath TEXT NULL, CreatedAt INTEGER NOT NULL, UpdatedAt INTEGER NOT NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT, FOREIGN KEY (StudentId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_RepairOrders_DormId ON RepairOrders(DormId)",
            "CREATE INDEX IF NOT EXISTS IX_RepairOrders_StudentId ON RepairOrders(StudentId)",
            "CREATE TABLE IF NOT EXISTS RepairProgress (Id TEXT NOT NULL PRIMARY KEY, RepairOrderId TEXT NOT NULL, OperatorId TEXT NOT NULL, Content TEXT NOT NULL, CreatedAt INTEGER NOT NULL, FOREIGN KEY (RepairOrderId) REFERENCES RepairOrders(Id) ON DELETE CASCADE, FOREIGN KEY (OperatorId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_RepairProgress_RepairOrderId ON RepairProgress(RepairOrderId)",
            "CREATE INDEX IF NOT EXISTS IX_RepairProgress_OperatorId ON RepairProgress(OperatorId)",
            "CREATE TABLE IF NOT EXISTS Feedbacks (Id TEXT NOT NULL PRIMARY KEY, StudentId TEXT NOT NULL, Title TEXT NOT NULL, FeedbackType TEXT NOT NULL, Content TEXT NOT NULL, Status INTEGER NOT NULL, CreatedAt INTEGER NOT NULL, ReplyContent TEXT NULL, RepliedBy TEXT NULL, RepliedAt INTEGER NULL, FOREIGN KEY (StudentId) REFERENCES Users(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_Feedbacks_StudentId ON Feedbacks(StudentId)",
            "CREATE TABLE IF NOT EXISTS Violations (Id TEXT NOT NULL PRIMARY KEY, DormId TEXT NOT NULL, ViolationType TEXT NOT NULL, Description TEXT NOT NULL, OccurredAt INTEGER NOT NULL, Status INTEGER NOT NULL, CreatedBy TEXT NOT NULL, CreatedAt INTEGER NOT NULL, FOREIGN KEY (DormId) REFERENCES Dorms(Id) ON DELETE RESTRICT)",
            "CREATE INDEX IF NOT EXISTS IX_Violations_DormId ON Violations(DormId)"
        }) migrationBuilder.Sql(sql);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in new[] { "Violations", "Feedbacks", "RepairProgress", "RepairOrders", "AnnouncementReads",
            "AnnouncementTargets", "Announcements", "Users", "Dorms", "Buildings" })
            migrationBuilder.Sql($"DROP TABLE IF EXISTS {table}");
    }
}
