using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using DormLink.Contracts;

namespace DormLink.Client.Services;

public static class DormImportWorkbook
{
    private static readonly string[] Headers = ["宿舍号", "楼层", "宿舍简介", "学生姓名", "学号", "手机号", "备注"];
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static BatchCreateDormRequest Read(string path)
    {
        if (!path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择 .xlsx 文件。");
        using var file = File.OpenRead(path);
        if (file.Length > 5_000_000) throw new ArgumentException("文件不能超过5 MB。");
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")
            ?? throw new ArgumentException("文件没有可读取的第一张工作表。");
        if (sheet.Length > 10_000_000) throw new ArgumentException("工作表内容过大。");
        var shared = ReadSharedStrings(archive);
        using var stream = sheet.Open();
        var document = XDocument.Load(stream);
        var rows = document.Descendants(Ns + "sheetData").Elements(Ns + "row").ToArray();
        if (rows.Length == 0) throw new ArgumentException("模板中没有标题行。");
        if (rows.Length > 1000) throw new ArgumentException("文件行数不能超过1000行。");
        var header = Cells(rows[0], shared);
        if (!Headers.SequenceEqual(header)) throw new ArgumentException("A至G列标题与模板不一致，请下载原始模板重新填写。");
        var data = new Dictionary<string, (int Floor, string Description, List<CreateDormStudentRequest> Students)>(StringComparer.OrdinalIgnoreCase);
        var studentNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.Skip(1))
        {
            var values = Cells(row, shared);
            if (values.All(string.IsNullOrWhiteSpace)) continue;
            var rowNumber = (string?)row.Attribute("r") ?? "?";
            var room = values[0].Trim();
            if (room.Length == 0 || !int.TryParse(values[1], out var floor) || floor is < 1 or > 100)
                throw new ArgumentException($"第{rowNumber}行宿舍号或楼层无效。");
            var description = values[2].Trim();
            var name = values[3].Trim();
            var number = values[4].Trim();
            var phone = values[5].Trim();
            var remark = values[6].Trim();
            if ((name.Length == 0) != (number.Length == 0))
                throw new ArgumentException($"第{rowNumber}行学生姓名与学号必须同时填写。");
            if (phone.Length > 0 && (phone.Length != 11 || !phone.All(char.IsDigit)))
                throw new ArgumentException($"第{rowNumber}行手机号须为11位数字。");
            if (remark.Length > 300) throw new ArgumentException($"第{rowNumber}行备注不能超过300字。");
            if (!data.TryGetValue(room, out var dorm))
            {
                dorm = (floor, description, []);
                data.Add(room, dorm);
            }
            else if (dorm.Floor != floor || dorm.Description != description)
                throw new ArgumentException($"第{rowNumber}行同一宿舍的楼层或简介与前面不一致。");
            if (number.Length > 0)
            {
                if (!studentNumbers.Add(number)) throw new ArgumentException($"第{rowNumber}行学号重复。");
                dorm.Students.Add(new(name, number, phone, remark));
                if (dorm.Students.Count > 4) throw new ArgumentException($"{room}宿舍超过4名学生。");
            }
            else if (phone.Length > 0 || remark.Length > 0)
                throw new ArgumentException($"第{rowNumber}行未填写学生，不能单独填写手机号或备注。");
        }
        if (data.Count is < 1 or > 200) throw new ArgumentException("模板须包含1至200间宿舍。");
        return new(data.Select(x => new CreateDormRequest(x.Key, x.Value.Floor,
            x.Value.Description, x.Value.Students)).ToArray());
    }

    private static string[] ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null) return [];
        if (entry.Length > 2_000_000) throw new ArgumentException("共享字符串内容过大。");
        using var stream = entry.Open();
        return XDocument.Load(stream).Descendants(Ns + "si")
            .Select(x => string.Concat(x.Descendants(Ns + "t").Select(t => t.Value))).ToArray();
    }

    private static string[] Cells(XElement row, IReadOnlyList<string> shared)
    {
        var result = new string[7];
        foreach (var cell in row.Elements(Ns + "c"))
        {
            var reference = (string?)cell.Attribute("r") ?? "";
            var letters = new string(reference.TakeWhile(char.IsLetter).ToArray());
            if (letters.Length != 1 || letters[0] < 'A' || letters[0] > 'G') continue;
            var value = (string?)cell.Attribute("t") switch
            {
                "inlineStr" => string.Concat(cell.Descendants(Ns + "t").Select(x => x.Value)),
                "s" when int.TryParse((string?)cell.Element(Ns + "v"), out var index) && index >= 0 && index < shared.Count => shared[index],
                _ => (string?)cell.Element(Ns + "v") ?? ""
            };
            result[letters[0] - 'A'] = value;
        }
        return result;
    }
}
