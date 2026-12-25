using System.IO.Compression;
using System.Xml.Linq;
using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class DormAccountManagementTests
{
    private static (MockStudentDataService Student, MockAdminDataService Admin) Create()
    {
        var store = new MockDataStore();
        return (new MockStudentDataService(store), new MockAdminDataService(store));
    }

    [Fact]
    public async Task CreatingDormCreatesEnteredAccountsAndRosterEntriesAtomically()
    {
        var (student, admin) = Create();
        await admin.CreateDormAsync(new("414", 4, "新宿舍", Students()));
        var dorm = (await admin.GetDormsAsync()).Single(x => x.RoomNumber == "414");
        Assert.Equal(4, dorm.Capacity);
        Assert.Equal(4, dorm.Members.Count);

        var account = Assert.Single(await admin.GetStudentAccountsAsync(), x => x.StudentNumber == "2024999001");
        Assert.Equal("新同学1", account.Name);
        Assert.Equal("414", account.RoomNumber);
        Assert.Equal(4, (await admin.GetStudentsAsync()).Count(x => x.DormId == dorm.Id));
        await student.LoginStudentAsync(account.StudentNumber, account.Password);
        var snapshot = await student.GetSnapshotAsync();
        Assert.Equal("2024999001", snapshot.CurrentAccount);
        Assert.Equal(dorm.Id, snapshot.Dorm.Id);
    }

    [Fact]
    public async Task DormCannotBeCreatedWithDuplicateRoomOrInvalidCapacity()
    {
        var (_, admin) = Create();
        await Assert.ThrowsAsync<ArgumentException>(() => admin.CreateDormAsync(new("412", 4, "", Students())));
        await Assert.ThrowsAsync<ArgumentException>(() => admin.CreateDormAsync(new("414", 0, "", Students())));
        await Assert.ThrowsAsync<ArgumentException>(() => admin.CreateDormAsync(new("414", 4, "",
            [.. Students(), new("超员", "2024999005")])));
        var duplicates = Students();
        duplicates[1] = duplicates[0];
        await Assert.ThrowsAsync<ArgumentException>(() => admin.CreateDormAsync(new("414", 4, "", duplicates)));
        Assert.DoesNotContain(await admin.GetDormsAsync(), x => x.RoomNumber == "414");
    }

    [Fact]
    public async Task EmptySlotsCreateNoAccountsAndCanBeFilledLaterUntilCapacity()
    {
        var (_, admin) = Create();
        await admin.CreateDormAsync(new("416", 4, "", [Students()[0], Students()[1]]));
        var dorm = (await admin.GetDormsAsync()).Single(x => x.RoomNumber == "416");
        Assert.Equal(4, dorm.Capacity);
        Assert.Equal(2, dorm.Members.Count);
        Assert.Equal(2, (await admin.GetStudentAccountsAsync()).Count(x => x.RoomNumber == "416"));
        await admin.AddMemberAsync(new(dorm.Id, "后加入甲", "2024999007", DateTimeOffset.Now));
        await admin.AddMemberAsync(new(dorm.Id, "后加入乙", "2024999008", DateTimeOffset.Now));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            admin.AddMemberAsync(new(dorm.Id, "超员", "2024999009", DateTimeOffset.Now)));
        Assert.Equal(4, (await admin.GetDormAsync(dorm.Id)).Members.Count);
        await admin.RemoveMemberAsync((await admin.GetDormAsync(dorm.Id)).Members[0].Id);
        Assert.Equal(3, (await admin.GetDormAsync(dorm.Id)).Members.Count);
    }

    [Fact]
    public async Task AllFourBlankSlotsCreateEmptyDorm()
    {
        var (_, admin) = Create();
        var page = new AdminPageViewModel(AdminPageKind.Dorms, admin, _ => { }, _ => { });
        await page.LoadAsync();
        var editor = Assert.IsType<EditorDialogViewModel>(page.CreateEditor());
        editor.Fields.Single(x => x.Key == "room").Value = "417";
        editor.Fields.Single(x => x.Key == "floor").Value = "4";
        Assert.True(await editor.SubmitAsync());
        Assert.Empty((await admin.GetDormsAsync()).Single(x => x.RoomNumber == "417").Members);
        Assert.DoesNotContain(await admin.GetStudentAccountsAsync(), x => x.RoomNumber == "417");
    }

    [Fact]
    public async Task HalfFilledStudentSlotIsRejectedWithoutCreatingDorm()
    {
        var (_, admin) = Create();
        var page = new AdminPageViewModel(AdminPageKind.Dorms, admin, _ => { }, _ => { });
        await page.LoadAsync();
        var editor = Assert.IsType<EditorDialogViewModel>(page.CreateEditor());
        editor.Fields.Single(x => x.Key == "room").Value = "418";
        editor.Fields.Single(x => x.Key == "floor").Value = "4";
        editor.Fields.Single(x => x.Key == "name1").Value = "只有姓名";
        Assert.False(await editor.SubmitAsync());
        Assert.Contains("同时填写", editor.Error);
        Assert.DoesNotContain(await admin.GetDormsAsync(), x => x.RoomNumber == "418");
    }

    [Fact]
    public async Task DeletingDormRemovesItsMembersAccountsAndRosterEntries()
    {
        var (student, admin) = Create();
        var dorm = (await admin.GetDormsAsync()).Single(x => x.RoomNumber == "412");
        var account = (await admin.GetStudentAccountsAsync()).First(x => x.StudentNumber == dorm.Members[0].StudentNumber);
        await admin.DeleteDormAsync(dorm.Id);

        Assert.DoesNotContain(await admin.GetDormsAsync(), x => x.Id == dorm.Id);
        Assert.DoesNotContain(await admin.GetStudentsAsync(), x => x.StudentNumber == account.StudentNumber);
        Assert.DoesNotContain(await admin.GetStudentAccountsAsync(), x => x.StudentNumber == account.StudentNumber);
        await Assert.ThrowsAsync<InvalidOperationException>(() => student.LoginStudentAsync(account.StudentNumber, account.Password));
    }

    [Fact]
    public async Task StudentCanChangePasswordButNotAccount()
    {
        var (student, admin) = Create();
        var account = (await admin.GetStudentAccountsAsync())[0];
        await Assert.ThrowsAsync<InvalidOperationException>(() => student.LoginStudentAsync(account.StudentNumber, "wrong"));
        await student.LoginStudentAsync(account.StudentNumber, account.Password);
        await Assert.ThrowsAsync<ArgumentException>(() => student.ChangeMyPasswordAsync("wrong", "NewPass77"));
        await student.ChangeMyPasswordAsync(account.Password, "NewPass77");
        await Assert.ThrowsAsync<InvalidOperationException>(() => student.LoginStudentAsync(account.StudentNumber, account.Password));
        await student.LoginStudentAsync(account.StudentNumber, "NewPass77");
        Assert.Equal(account.StudentNumber, (await student.GetSnapshotAsync()).CurrentAccount);
        Assert.Equal("NewPass77", (await admin.GetStudentAccountsAsync()).First(x => x.StudentNumber == account.StudentNumber).Password);
    }

    [Fact]
    public async Task DormListOffersCreateAndPerDormDelete()
    {
        var (_, admin) = Create();
        var page = new AdminPageViewModel(AdminPageKind.Dorms, admin, _ => { }, _ => { });
        await page.LoadAsync();
        Assert.True(page.CanCreate);
        Assert.Equal("添加宿舍", page.CreateLabel);
        Assert.All(page.Rows, x => Assert.True(x.CanDelete));
        var editor = Assert.IsType<EditorDialogViewModel>(page.CreateEditor());
        editor.Fields.Single(x => x.Key == "room").Value = "415";
        editor.Fields.Single(x => x.Key == "floor").Value = "4";
        for (var i = 1; i <= 4; i++)
        {
            editor.Fields.Single(x => x.Key == $"name{i}").Value = $"测试学生{i}";
            editor.Fields.Single(x => x.Key == $"number{i}").Value = $"202488800{i}";
        }
        Assert.True(await editor.SubmitAsync());
        Assert.Contains(page.Rows, x => x.Title == "415宿舍");
    }

    [Fact]
    public void ExportIsValidXlsxWithTextStudentNumbers()
    {
        using var memory = new MemoryStream();
        StudentAccountWorkbook.Write(memory, [new StudentAccountDto("测试", "001234", "DL@123456", "412")]);
        memory.Position = 0;
        using var zip = new ZipArchive(memory, ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        Assert.NotNull(zip.GetEntry("xl/styles.xml"));
        using var reader = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var doc = XDocument.Load(reader);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cells = doc.Descendants(ns + "c").ToArray();
        Assert.Equal(6, cells.Length);
        Assert.All(cells, x => Assert.Equal("inlineStr", (string?)x.Attribute("t")));
        Assert.Equal("姓名", cells[0].Value);
        Assert.Equal("学号", cells[1].Value);
        Assert.Equal("密码", cells[2].Value);
        Assert.Equal("测试", cells[3].Value);
        Assert.Equal("001234", cells[4].Value);
        Assert.Equal("DL@123456", cells[5].Value);
    }

    private static CreateDormStudentRequest[] Students() =>
    [
        new("新同学1", "2024999001"),
        new("新同学2", "2024999002"),
        new("新同学3", "2024999003"),
        new("新同学4", "2024999004")
    ];
}
