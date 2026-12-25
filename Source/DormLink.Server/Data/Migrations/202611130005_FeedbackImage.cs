using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202611130005_FeedbackImage")]
public sealed class FeedbackImage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "ImageDataUrl", table: "Feedbacks", type: "TEXT", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "ImageDataUrl", table: "Feedbacks");
}
