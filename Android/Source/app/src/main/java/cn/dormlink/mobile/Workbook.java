package cn.dormlink.mobile;

import android.util.Xml;
import org.json.*;
import org.xmlpull.v1.XmlPullParser;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.zip.*;

final class Workbook {
    private static final String[] HEADER = {"宿舍号","楼层","宿舍简介","学生姓名","学号","手机号","备注"};

    static JSONObject importDorms(byte[] file) throws Exception {
        Map<String, byte[]> parts = new HashMap<>();
        try (ZipInputStream zip = new ZipInputStream(new ByteArrayInputStream(file))) {
            for (ZipEntry entry; (entry = zip.getNextEntry()) != null;) {
                String name = entry.getName();
                if (!name.equals("xl/sharedStrings.xml") && !name.equals("xl/worksheets/sheet1.xml")) continue;
                ByteArrayOutputStream data = new ByteArrayOutputStream();
                byte[] block = new byte[8192];
                for (int count; (count = zip.read(block)) != -1;) {
                    if (data.size() + count > 8 * 1024 * 1024) throw new IOException("表格内容过大");
                    data.write(block, 0, count);
                }
                parts.put(name, data.toByteArray());
            }
        }
        if (!parts.containsKey("xl/worksheets/sheet1.xml")) throw new IOException("找不到模板工作表");
        List<String> strings = new ArrayList<>();
        if (parts.containsKey("xl/sharedStrings.xml")) {
            XmlPullParser parser = parse(parts.get("xl/sharedStrings.xml"));
            StringBuilder text = null;
            for (int token; (token = parser.next()) != XmlPullParser.END_DOCUMENT;) {
                if (token == XmlPullParser.START_TAG && parser.getName().equals("si")) text = new StringBuilder();
                if (token == XmlPullParser.START_TAG && parser.getName().equals("t") && text != null) text.append(parser.nextText());
                if (token == XmlPullParser.END_TAG && parser.getName().equals("si") && text != null) {
                    strings.add(text.toString()); text = null;
                }
            }
        }
        XmlPullParser parser = parse(parts.get("xl/worksheets/sheet1.xml"));
        Map<String, JSONObject> rooms = new LinkedHashMap<>();
        Set<String> numbers = new HashSet<>();
        String[] row = null;
        int rowNumber = 0;
        boolean header = false;
        for (int token; (token = parser.next()) != XmlPullParser.END_DOCUMENT;) {
            if (token == XmlPullParser.START_TAG && parser.getName().equals("row")) {
                row = new String[7]; Arrays.fill(row,""); rowNumber++;
            }
            if (token == XmlPullParser.START_TAG && parser.getName().equals("c") && row != null) {
                String position = parser.getAttributeValue(null,"r"), type = parser.getAttributeValue(null,"t");
                int depth = parser.getDepth();
                StringBuilder cell = new StringBuilder();
                while (!(parser.next() == XmlPullParser.END_TAG && parser.getDepth() == depth)) {
                    if (parser.getEventType() == XmlPullParser.END_DOCUMENT) throw new IOException("表格内容不完整");
                    if (parser.getEventType() == XmlPullParser.START_TAG && ("v".equals(parser.getName()) || "t".equals(parser.getName())))
                        cell.append(parser.nextText());
                }
                if (position != null && position.matches("[A-G][0-9]+")) {
                    String value = cell.toString();
                    if ("s".equals(type) && !value.isEmpty()) value = strings.get(Integer.parseInt(value));
                    row[position.charAt(0)-'A'] = value.trim();
                }
            }
            if (token == XmlPullParser.END_TAG && parser.getName().equals("row") && row != null) {
                if (!header) {
                    if (!Arrays.equals(row, HEADER)) throw new IOException("请使用宿联批量导入模板");
                    header = true;
                } else if (!Arrays.stream(row).allMatch(String::isEmpty)) {
                    int floor;
                    try { floor = Integer.parseInt(row[1]); } catch (NumberFormatException error) { throw new IOException("第"+rowNumber+"行楼层无效"); }
                    if (row[0].isEmpty() || floor < 1 || row[3].isEmpty() != row[4].isEmpty())
                        throw new IOException("第"+rowNumber+"行宿舍或成员信息不完整");
                    JSONObject dorm = rooms.get(row[0]);
                    if (dorm == null) {
                        dorm = new JSONObject().put("roomNumber", row[0]).put("floor", floor).put("description",row[2]).put("students",new JSONArray());
                        rooms.put(row[0],dorm);
                    } else if (dorm.getInt("floor") != floor || !dorm.getString("description").equals(row[2])) {
                        throw new IOException("第"+rowNumber+"行同宿舍信息不一致");
                    }
                    JSONArray members = dorm.getJSONArray("students");
                    if (!row[3].isEmpty()) {
                        if (members.length() >= 4 || !numbers.add(row[4])) throw new IOException("第"+rowNumber+"行宿舍已满或学号重复");
                        members.put(new JSONObject().put("name",row[3]).put("studentNumber",row[4]).put("phoneNumber",row[5]).put("remark",row[6]));
                    } else if (!row[5].isEmpty() || !row[6].isEmpty()) throw new IOException("第"+rowNumber+"行缺少学生信息");
                    if (rooms.size() > 200) throw new IOException("单次最多导入200间宿舍");
                }
                row = null;
            }
        }
        if (rooms.isEmpty()) throw new IOException("模板里没有宿舍数据");
        return new JSONObject().put("dorms",new JSONArray(rooms.values()));
    }

    private static XmlPullParser parse(byte[] bytes) throws Exception {
        XmlPullParser parser = Xml.newPullParser();
        parser.setFeature(XmlPullParser.FEATURE_PROCESS_DOCDECL, false);
        parser.setInput(new ByteArrayInputStream(bytes), "UTF-8");
        return parser;
    }

    static byte[] exportAccounts(JSONArray accounts) throws Exception {
        ByteArrayOutputStream data = new ByteArrayOutputStream();
        try (ZipOutputStream zip = new ZipOutputStream(data)) {
            part(zip,"[Content_Types].xml","<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
            part(zip,"_rels/.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            part(zip,"xl/workbook.xml","<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"学生账号\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            part(zip,"xl/_rels/workbook.xml.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            StringBuilder sheet = new StringBuilder("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            row(sheet, 1, "姓名", "学号", "密码");
            for(int i=0;i<accounts.length();i++) {
                JSONObject account=accounts.getJSONObject(i);
                row(sheet,i+2,account.optString("name"),account.optString("studentNumber"),account.optString("password"));
            }
            part(zip,"xl/worksheets/sheet1.xml",sheet.append("</sheetData></worksheet>").toString());
        }
        return data.toByteArray();
    }

    private static void row(StringBuilder sheet,int index,String... values) {
        sheet.append("<row r=\"").append(index).append("\">");
        for(int i=0;i<values.length;i++) sheet.append("<c r=\"").append((char)('A'+i)).append(index)
            .append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
            .append(values[i].replace("&","&amp;").replace("<","&lt;").replace(">","&gt;"))
            .append("</t></is></c>");
        sheet.append("</row>");
    }

    private static void part(ZipOutputStream zip,String name,String text) throws IOException {
        zip.putNextEntry(new ZipEntry(name));
        zip.write(text.getBytes(StandardCharsets.UTF_8));
        zip.closeEntry();
    }
}
