using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using System.Globalization;

namespace KskLienthong;

internal static class BytExcelExporter
{
    private static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static int Export(string template, string destination, JsonElement payload)
    {
        if (Path.GetFullPath(template).Equals(Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Không ghi đè lên tệp mẫu gốc.");
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var files = payload.GetProperty("khamsuckhoe").GetProperty("thongtinhoso").GetProperty("danhsachhoso").GetProperty("hoso").GetProperty("filehoso");
        foreach (var file in files.EnumerateArray())
        {
            var content = file.GetProperty("noidungfile");
            foreach (var group in content.EnumerateObject())
                if (group.Value.ValueKind == JsonValueKind.Object)
                    foreach (var field in group.Value.EnumerateObject())
                        if (field.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number && !string.IsNullOrWhiteSpace(field.Value.ToString()))
                            fields[field.Name] = field.Value.ToString().Trim();
        }
        string Field(string key) => fields.GetValueOrDefault(key, "");
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.Copy(template, temp);
        int count = 0;
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Update))
            {
                XDocument Read(string name) { using var s = zip.GetEntry(name)?.Open() ?? throw new InvalidOperationException("Mẫu thiếu " + name); return XDocument.Load(s, LoadOptions.PreserveWhitespace); }
                var shared = Read("xl/sharedStrings.xml").Root!.Elements(X + "si").Select(si => string.Concat(si.Descendants(X + "t").Select(t => t.Value))).ToArray();
                string CellValue(XElement cell) { var value = cell.Element(X + "v")?.Value ?? ""; return (string?)cell.Attribute("t") == "s" && int.TryParse(value, out var i) && i < shared.Length ? shared[i] : value; }
                string Lookup(string sheet, string keyColumn, string valueColumn, string code)
                {
                    if (string.IsNullOrWhiteSpace(code)) return "";
                    string Canon(string v) => v.Trim().TrimStart('0') is string n && n.Length > 0 ? n : "0";
                    foreach (var r in Read(sheet).Descendants(X + "row").Skip(1))
                    {
                        var cells = r.Elements(X + "c").ToDictionary(c => new string(((string)c.Attribute("r")!).TakeWhile(char.IsLetter).ToArray()), CellValue);
                        if (cells.TryGetValue(keyColumn, out var k) && Canon(k) == Canon(code)) return cells.GetValueOrDefault(valueColumn, "");
                    }
                    return "";
                }
                var sheet = Read("xl/worksheets/sheet6.xml");
                var headers = sheet.Descendants(X + "row").First(r => (int?)r.Attribute("r") == 2).Elements(X + "c").ToDictionary(c => new string(((string)c.Attribute("r")!).TakeWhile(char.IsLetter).ToArray()), CellValue);
                var row4 = sheet.Descendants(X + "row").First(r => (int?)r.Attribute("r") == 4);
                var cells4 = row4.Elements(X + "c").ToDictionary(c => new string(((string)c.Attribute("r")!).TakeWhile(char.IsLetter).ToArray()));
                var aliases = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) { ["noi_khoa_than_tn_sd"] = "noi_khoa_than_tietnieu" };
                var yesNo = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TSGD_MAC_BENH", "TSBT_DANG_DIEU_TRI_BENH", "TSBT_THAI_SAN" };
                void Write(string col, string value)
                {
                    if (string.IsNullOrWhiteSpace(value) || !cells4.TryGetValue(col, out var cell)) return;
                    cell.SetAttributeValue("t", "inlineStr"); cell.RemoveNodes();
                    cell.Add(new XElement(X + "is", new XElement(X + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), value)));
                    count++;
                }
                string Date(string value) => DateTime.TryParseExact(value, new[]{"yyyyMMddHHmm", "yyyyMMdd", "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss"}, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy") : "";
                Write("A", "1");
                foreach (var (col, key) in headers)
                {
                    if (string.IsNullOrWhiteSpace(key) || col is "M" or "O" or "CV") continue;
                    var source = aliases.GetValueOrDefault(key, key);
                    var value = Field(source);
                    if (key is "NGAY_VAO" or "NGAY_SINH" or "NGAYCAP_CCCD") value = Date(value);
                    else if (key == "GIOI_TINH") value = value switch { "1" => "Nam", "2" => "Nữ", "3" => "Chưa xác định", _ => "" };
                    else if (key == "MA_DAN_TOC") value = Lookup("xl/worksheets/sheet4.xml", "A", "B", value);
                    else if (key == "MATINH_CU_TRU") value = Lookup("xl/worksheets/sheet1.xml", "C", "A", value);
                    else if (key == "MAXA_CU_TRU") value = Lookup("xl/worksheets/sheet2.xml", "E", "B", value);
                    else if (key == "MA_NGHE_NGHIEP") value = Lookup("xl/worksheets/sheet5.xml", "B", "A", value);
                    else if (key == "DOI_TUONG") value = Lookup("xl/worksheets/sheet8.xml", "A", "B", value);
                    else if (key == "NGUON_CHI_TRA") value = value switch { "1" => "Ngân sách Trung ương", "2" => "Ngân sách Địa phương", "3" => "Quỹ Bảo hiểm y tế", "4" => "Người sử dụng lao động", "5" => "Xã hội hóa", "9" => "Khác", _ => "" };
                    else if (key == "MA_LOAI_KCB") value = ""; // Template lists labels, but does not provide a verified code mapping.
                    else if (key.StartsWith("TSBT_") && (value == "0" || value == "1") || yesNo.Contains(key) && (value == "0" || value == "1")) value = value == "1" ? "Có" : "Không";
                    Write(col, value);
                }
                void Formula(string col, string formula, string cached)
                {
                    var cell = cells4[col]; cell.SetAttributeValue("t", string.IsNullOrEmpty(cached) ? "str" : null); cell.RemoveNodes(); cell.Add(new XElement(X + "f", formula), new XElement(X + "v", cached));
                }
                var provinceId = Lookup("xl/worksheets/sheet1.xml", "C", "B", Field("MATINH_CU_TRU"));
                var wardProvinceId = Lookup("xl/worksheets/sheet2.xml", "E", "A", Field("MAXA_CU_TRU"));
                var wardId = provinceId.Length > 0 && provinceId == wardProvinceId ? Lookup("xl/worksheets/sheet2.xml", "E", "D", Field("MAXA_CU_TRU")) : "";
                Formula("M", "IFERROR(INDEX(dmtinh!$A:$B,MATCH(L4,dmtinh!$A:$A,0),2),\"\")", provinceId);
                Formula("O", "IFERROR(INDEX(dmhuyen!$C:$D,MATCH(M4&N4,dmhuyen!$C:$C,0),2),\"\")", wardId);
                var entry = zip.GetEntry("xl/worksheets/sheet6.xml")!; entry.Delete();
                using var output = zip.CreateEntry("xl/worksheets/sheet6.xml", CompressionLevel.Optimal).Open();
                sheet.Save(output, SaveOptions.DisableFormatting);
            }
            File.Move(temp, destination, true);
            return count;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
