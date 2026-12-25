using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202611060004_DormImportHistory")]
public sealed class DormImportHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE TABLE DormImportBatches (Id TEXT NOT NULL PRIMARY KEY, BuildingId TEXT NOT NULL, ImportedBy TEXT NOT NULL, ImportedAt TEXT NOT NULL, FOREIGN KEY (BuildingId) REFERENCES Buildings(Id) ON DELETE RESTRICT, FOREIGN KEY (ImportedBy) REFERENCES Users(Id) ON DELETE RESTRICT)");
        migrationBuilder.Sql("CREATE TABLE DormImportItems (Id TEXT NOT NULL PRIMARY KEY, BatchId TEXT NOT NULL, DormId TEXT NOT NULL, StudentId TEXT NULL, FOREIGN KEY (BatchId) REFERENCES DormImportBatches(Id) ON DELETE CASCADE)");
        migrationBuilder.Sql("CREATE INDEX IX_DormImportItems_DormId ON DormImportItems(DormId)");
        migrationBuilder.Sql("CREATE INDEX IX_DormImportItems_BatchId ON DormImportItems(BatchId)");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE DormImportItems");
        migrationBuilder.Sql("DROP TABLE DormImportBatches");
    }
}
