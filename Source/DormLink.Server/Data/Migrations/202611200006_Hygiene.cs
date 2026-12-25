using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace DormLink.Server.Data.Migrations;
[DbContext(typeof(DormLinkDbContext))]
[Migration("202611200006_Hygiene")]
public sealed class Hygiene : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("CREATE TABLE HygieneRecords (Id TEXT PRIMARY KEY NOT NULL, DormId TEXT NOT NULL REFERENCES Dorms(Id) ON DELETE CASCADE, Title TEXT NOT NULL, Content TEXT NOT NULL, At TEXT NOT NULL, Images TEXT NOT NULL)");
    protected override void Down(MigrationBuilder m) => m.DropTable("HygieneRecords");
}
