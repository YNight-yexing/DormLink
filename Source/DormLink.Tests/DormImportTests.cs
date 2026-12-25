using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Xml;
using DormLink.Client.Services;
using DormLink.Contracts;
using DormLink.Server.Data;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DormLink.Tests;

public sealed class DormImportTests
{
    private static readonly string[] Headers = ["宿舍号", "楼层", "宿舍简介", "学生姓名", "学号", "手机号", "备注"];

    [Fact]
    public void Template_parser_groups_students_by_dorm_and_keeps_phone_and_remark()
    {
        var path = Workbook([
            Headers,
        ["501", "5", "东侧", "张甲", "2025001", "10000000001", "班长"],
            ["501", "5", "东侧", "李乙", "2025002", "", ""],
            ["502", "5", "西侧", "", "", "", ""]
        ]);
        try
        {
            var request = DormImportWorkbook.Read(path);
            Assert.Equal(2, request.Dorms.Count);
            Assert.Equal(2, request.Dorms[0].Students.Count);
        Assert.Equal("10000000001", request.Dorms[0].Students[0].PhoneNumber);
            Assert.Equal("班长", request.Dorms[0].Students[0].Remark);
            Assert.Empty(request.Dorms[1].Students);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Template_parser_rejects_duplicate_student_numbers()
    {
        var path = Workbook([Headers, ["501", "5", "", "张甲", "2025001", "", ""],
            ["502", "5", "", "李乙", "2025001", "", ""]]);
        try { Assert.Throws<ArgumentException>(() => DormImportWorkbook.Read(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Import_with_later_business_record_can_be_revoked()
    {
        using var factory = new ServerTestFactory();
        using var manager = factory.CreateClient();
        manager.DefaultRequestHeaders.Add("X-DormLink-UserId", DemoSeeder.ManagerId.ToString());
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("/api/admin/dorms/batch",
            new BatchCreateDormRequest([new CreateDormRequest("510", 5, "测试", [new("测试学生", "2026510")])]))).StatusCode);
        var batch = Assert.Single((await manager.GetFromJsonAsync<List<DormImportBatchDto>>("/api/admin/dorms/imports"))!);
        var dorm = (await manager.GetFromJsonAsync<List<DormInfoDto>>("/api/admin/dorms"))!.Single(x => x.RoomNumber == "510");
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync("/api/admin/announcements",
            new PublishAnnouncementRequest("测试", "内容", [dorm.Id]))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/admin/dorms/imports/{batch.Id}")).StatusCode);
        Assert.DoesNotContain((await manager.GetFromJsonAsync<List<DormInfoDto>>("/api/admin/dorms"))!, x => x.RoomNumber == "510");
    }

    [Fact]
    public async Task Managers_share_import_history_and_revoke_deletes_created_accounts()
    {
        using var factory = new ServerTestFactory();
        using var first = factory.CreateClient();
        first.DefaultRequestHeaders.Add("X-DormLink-UserId", DemoSeeder.ManagerId.ToString());
        using var second = factory.CreateClient();
        second.DefaultRequestHeaders.Add("X-DormLink-UserId", DemoSeeder.ManagerId2.ToString());
        var request = new BatchCreateDormRequest([new CreateDormRequest("509", 5, "测试", [new("测试学生", "2026509")])]);
        Assert.Equal(HttpStatusCode.Created, (await first.PostAsJsonAsync("/api/admin/dorms/batch", request)).StatusCode);
        var history = await second.GetFromJsonAsync<List<DormImportBatchDto>>("/api/admin/dorms/imports");
        var batch = Assert.Single(history!);
        Assert.Equal(1, batch.StudentCount);
        Assert.Equal(HttpStatusCode.NoContent, (await second.DeleteAsync($"/api/admin/dorms/imports/{batch.Id}")).StatusCode);
        Assert.Empty((await first.GetFromJsonAsync<List<DormImportBatchDto>>("/api/admin/dorms/imports"))!);
        Assert.DoesNotContain((await first.GetFromJsonAsync<List<DormInfoDto>>("/api/admin/dorms"))!, x => x.RoomNumber == "509");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DormLinkDbContext>();
        Assert.False(db.DemoCredentials.Any(x => x.Account == "2026509"));
    }

    [Fact]
    public async Task Batch_api_is_atomic_and_contact_fields_are_manager_editable()
    {
        using var factory = new ServerTestFactory();
        using var manager = factory.CreateClient();
        manager.DefaultRequestHeaders.Add("X-DormLink-UserId", DemoSeeder.ManagerId.ToString());
        var request = new BatchCreateDormRequest([
        new CreateDormRequest("501", 5, "东侧", [new("张甲", "2025001", "10000000001", "班长")]),
            new CreateDormRequest("502", 5, "西侧", [])
        ]);
        var created = await manager.PostAsJsonAsync("/api/admin/dorms/batch", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dorms = await manager.GetFromJsonAsync<List<DormInfoDto>>("/api/admin/dorms");
        var added = dorms!.Single(x => x.RoomNumber == "501");
        var student = Assert.Single(added.Members);
        Assert.Equal("10000000001", student.PhoneNumber);
        Assert.Equal("班长", student.Remark);
        var updated = await manager.PutAsJsonAsync($"/api/admin/students/{student.Id}",
        new UpdateMemberRequest(student.Id, "张甲", "2025001", student.MoveInAt, "在住", "10000000002", "已更新"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("X-DormLink-UserId", student.Id.ToString());
        var ownDorm = await owner.GetFromJsonAsync<DormInfoDto>("/api/student/dorm");
        Assert.Equal("10000000002", ownDorm!.Members.Single().PhoneNumber);
        var invalid = await manager.PostAsJsonAsync("/api/admin/dorms/batch", new BatchCreateDormRequest([
            new CreateDormRequest("503", 5, "", []),
            new CreateDormRequest("501", 5, "", [])
        ]));
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        Assert.DoesNotContain((await manager.GetFromJsonAsync<List<DormInfoDto>>("/api/admin/dorms"))!, x => x.RoomNumber == "503");
    }

    private static string Workbook(IReadOnlyList<string[]> rows)
    {
        var path = Path.Combine(Path.GetTempPath(), $"dorm-import-{Guid.NewGuid()}.xlsx");
        using var file = File.Create(path);
        using var archive = new ZipArchive(file, ZipArchiveMode.Create);
        using var stream = archive.CreateEntry("xl/worksheets/sheet1.xml").Open();
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        xml.WriteStartElement("worksheet", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
        xml.WriteStartElement("sheetData");
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            xml.WriteStartElement("row"); xml.WriteAttributeString("r", (rowIndex + 1).ToString());
            for (var column = 0; column < rows[rowIndex].Length; column++)
            {
                xml.WriteStartElement("c"); xml.WriteAttributeString("r", $"{(char)('A' + column)}{rowIndex + 1}");
                xml.WriteAttributeString("t", "inlineStr"); xml.WriteStartElement("is"); xml.WriteElementString("t", rows[rowIndex][column]);
                xml.WriteEndElement(); xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement(); xml.WriteEndElement();
        return path;
    }
}
