using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using DormLink.Contracts;

namespace DormLink.Client.Services;

// A small, dependency-free OOXML writer for the three text columns in the demo export.
public static class StudentAccountWorkbook
{
    private const string SpreadsheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static void Write(Stream output, IReadOnlyList<StudentAccountDto> accounts)
    {
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, true);
        Add(archive, "[Content_Types].xml", """
            <?xml version="1.0" encoding="utf-8"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
            </Types>
            """);
        Add(archive, "_rels/.rels", """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);
        Add(archive, "xl/workbook.xml", """
            <?xml version="1.0" encoding="utf-8"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                      xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <sheets><sheet name="学生账号" sheetId="1" r:id="rId1"/></sheets>
            </workbook>
            """);
        Add(archive, "xl/_rels/workbook.xml.rels", """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
              <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
            </Relationships>
            """);
        Add(archive, "xl/styles.xml", """
            <?xml version="1.0" encoding="utf-8"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <fonts count="2"><font><sz val="11"/><name val="Arial"/></font><font><b/><sz val="11"/><name val="Arial"/></font></fonts>
              <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
              <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="2"><xf numFmtId="49" fontId="0" fillId="0" borderId="0" applyNumberFormat="1"/>
                                  <xf numFmtId="49" fontId="1" fillId="0" borderId="0" applyFont="1" applyNumberFormat="1"/></cellXfs>
            </styleSheet>
            """);

        using var stream = archive.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal).Open();
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true });
        xml.WriteStartDocument();
        xml.WriteStartElement("worksheet", SpreadsheetNs);
        xml.WriteStartElement("cols", SpreadsheetNs);
        Column(xml, 1, 18); Column(xml, 2, 22); Column(xml, 3, 24);
        xml.WriteEndElement();
        xml.WriteStartElement("sheetData", SpreadsheetNs);
        Row(xml, 1, ["姓名", "学号", "密码"], true);
        for (var i = 0; i < accounts.Count; i++)
            Row(xml, i + 2, [accounts[i].Name, accounts[i].StudentNumber, accounts[i].Password], false);
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    private static void Column(XmlWriter xml, int index, int width)
    {
        xml.WriteStartElement("col", SpreadsheetNs);
        xml.WriteAttributeString("min", index.ToString());
        xml.WriteAttributeString("max", index.ToString());
        xml.WriteAttributeString("width", width.ToString());
        xml.WriteAttributeString("customWidth", "1");
        xml.WriteEndElement();
    }

    private static void Row(XmlWriter xml, int number, IReadOnlyList<string> values, bool header)
    {
        xml.WriteStartElement("row", SpreadsheetNs);
        xml.WriteAttributeString("r", number.ToString());
        for (var i = 0; i < values.Count; i++)
        {
            xml.WriteStartElement("c", SpreadsheetNs);
            xml.WriteAttributeString("r", $"{(char)('A' + i)}{number}");
            xml.WriteAttributeString("s", header ? "1" : "0");
            xml.WriteAttributeString("t", "inlineStr");
            xml.WriteStartElement("is", SpreadsheetNs);
            xml.WriteElementString("t", SpreadsheetNs, values[i]);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name, CompressionLevel.Optimal).Open(),
            new UTF8Encoding(false));
        writer.Write(content);
    }
}
