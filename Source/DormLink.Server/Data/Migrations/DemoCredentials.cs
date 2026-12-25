using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202610300004_DemoCredentials")]
public sealed class DemoCredentials : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE TABLE DemoCredentials (UserId TEXT NOT NULL PRIMARY KEY, Account TEXT NOT NULL, PasswordHash TEXT NOT NULL, InitialPassword TEXT NULL, FOREIGN KEY (UserId) REFERENCES Users(Id) ON DELETE CASCADE)");
        migrationBuilder.CreateIndex(name: "IX_DemoCredentials_Account", table: "DemoCredentials", column: "Account", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("DemoCredentials");
}
