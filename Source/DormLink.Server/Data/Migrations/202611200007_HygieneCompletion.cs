using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DormLink.Server.Data.Migrations;

[DbContext(typeof(DormLinkDbContext))]
[Migration("202611200007_HygieneCompletion")]
public sealed class HygieneCompletion : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.Sql("ALTER TABLE HygieneRecords ADD COLUMN Due TEXT NULL");
        m.Sql("ALTER TABLE HygieneRecords ADD COLUMN CompletedAt TEXT NULL");
        m.Sql("ALTER TABLE HygieneRecords ADD COLUMN Note TEXT NULL");
        m.Sql("ALTER TABLE HygieneRecords ADD COLUMN AfterImages TEXT NULL");
    }

    protected override void Down(MigrationBuilder m)
    {
        foreach (var column in new[] { "AfterImages", "Note", "CompletedAt", "Due" })
            m.Sql($"ALTER TABLE HygieneRecords DROP COLUMN {column}");
    }
}
