using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202610300003_StudentContact")]
public sealed class StudentContact : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "PhoneNumber", table: "Users", type: "TEXT", nullable: true);
        migrationBuilder.AddColumn<string>(name: "Remark", table: "Users", type: "TEXT", nullable: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PhoneNumber", table: "Users");
        migrationBuilder.DropColumn(name: "Remark", table: "Users");
    }
}
