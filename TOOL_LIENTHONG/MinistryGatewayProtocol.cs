using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KskLienthong;

internal static class MinistryGatewayProtocol
{
    public static List<string> AddBiochemistryDetails(JsonNode root, JsonElement exam, JsonElement mappings)
    {
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "GLUCOSE", "UREA", "CREATININE", "AST", "ALT", "CHEST_XRAY", "ECG", "ELECTROCARDIOGRAM", "ELECTROCARDIOGRAPHY" };
        var trialMappings = new Dictionary<string, (string Service, string Indicator)>(StringComparer.OrdinalIgnoreCase)
        {
            ["GLUCOSE"] = ("23.0075.1494", "1010103"),
            ["UREA"] = ("23.0166.1494", "1010207"),
            ["CREATININE"] = ("23.0051.1494", "1010068"),
            ["AST"] = ("23.0020.1493", "1010023"),
            ["ALT"] = ("23.0019.1493", "1010022")
        };
        var files = root["khamsuckhoe"]?["thongtinhoso"]?["danhsachhoso"]?["hoso"]?["filehoso"] as JsonArray
            ?? throw new InvalidOperationException("JSON thiếu danh sách hồ sơ.");
        var xml11 = files.OfType<JsonObject>().FirstOrDefault(f => (string?)f["loaihoso"] == "XML11")
            ?? throw new InvalidOperationException("JSON thiếu XML11 cận lâm sàng.");
        var labs = xml11["noidungfile"]?["kham_can_lam_sang"] as JsonArray
            ?? throw new InvalidOperationException("JSON thiếu danh sách kết quả cận lâm sàng.");
        static string Read(JsonElement node, string name) => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number ? v.ToString().Trim() : "";
        if (!exam.TryGetProperty("results", out var parents) || parents.ValueKind != JsonValueKind.Array || mappings.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("API CLS trả dữ liệu không hợp lệ.");
        var warnings = new List<string>();
        foreach (var parent in parents.EnumerateArray())
        {
            var code = Read(parent, "test_code").ToUpperInvariant();
            if (!codes.Contains(code)) continue;
            var name = Read(parent, "test_name");
            var value = Read(parent, "result_value"); var unit = Read(parent, "unit"); var conclusion = "";
            if (parent.TryGetProperty("indicators", out var indicators) && indicators.ValueKind == JsonValueKind.Array)
                foreach (var item in indicators.EnumerateArray())
                    if (Read(item, "component_code").Equals("RESULT", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(value)) value = Read(item, "result_value");
                        if (string.IsNullOrWhiteSpace(unit)) unit = Read(item, "unit");
                        conclusion = Read(item, "conclusion"); break;
                    }
            if (string.IsNullOrWhiteSpace(value) && string.IsNullOrWhiteSpace(conclusion)) continue;
            string service = "", indicator = "";
            foreach (var mapping in mappings.EnumerateArray())
                if (Read(mapping, "test_code").Equals(code, StringComparison.OrdinalIgnoreCase) &&
                    Read(mapping, "component_code").Equals("RESULT", StringComparison.OrdinalIgnoreCase) &&
                    mapping.TryGetProperty("is_approved", out var approved) && approved.ValueKind == JsonValueKind.True)
                { service = Read(mapping, "ma_dich_vu"); indicator = Read(mapping, "ma_chi_so"); break; }
            if (service.Length == 0 || indicator.Length == 0)
            {
                if (trialMappings.TryGetValue(code, out var candidate))
                {
                    (service, indicator) = candidate;
                    warnings.Add($"{name}: dùng mã thử {service}/{indicator}; cần đối chiếu phương pháp xét nghiệm trước khi dùng chính thức.");
                }
                else
                {
                    if (code == "CHEST_XRAY" && indicator.Length == 0)
                    {
                        indicator = "1070058";
                        warnings.Add($"{name}: mã chỉ số thử 1070058 là PA đứng; xác nhận tư thế đứng và kích thước phim để chọn mã dịch vụ.");
                    }
                    else warnings.Add($"{name}: chưa xác nhận đủ mã dịch vụ/mã chỉ số BYT; gửi thử các mã hiện có.");
                }
            }
            for (int i = labs.Count - 1; i >= 0; i--)
                if (labs[i] is JsonObject lab && string.Equals((string?)lab["mo_ta"], name, StringComparison.OrdinalIgnoreCase)) labs.RemoveAt(i);
            if (code is "CHEST_XRAY" or "ECG" or "ELECTROCARDIOGRAM" or "ELECTROCARDIOGRAPHY")
            { if (string.IsNullOrWhiteSpace(conclusion)) conclusion = value; value = ""; }
            labs.Add(new JsonObject { ["ma_dich_vu"] = service, ["ma_chi_so"] = indicator, ["gia_tri"] = value,
                ["don_vi_do"] = unit, ["mo_ta"] = name, ["ket_luan"] = conclusion, ["ckdt_ket_qua_cls"] = "" });
        }
        return warnings;
    }

    public static void SignTrialDocument(JsonNode root, X509Certificate2 certificate, JsonSerializerOptions options)
    {
        var signatures = root["khamsuckhoe"]?["chukydonvi"] as JsonObject
            ?? throw new InvalidOperationException("JSON thiếu chukydonvi.");
        using var privateKey = certificate.GetRSAPrivateKey() ?? throw new CryptographicException("Không truy cập được khóa RSA của USB Token.");
        using var publicKey = certificate.GetRSAPublicKey() ?? throw new CryptographicException("Chứng thư không có khóa công khai RSA.");
        string SignCurrent()
        {
            var bytes = Encoding.UTF8.GetBytes(root.ToJsonString(options));
            var signature = privateKey.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            if (!publicKey.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new CryptographicException("Không xác minh được chữ ký vừa tạo từ USB Token.");
            return Convert.ToBase64String(signature);
        }
        signatures["cks_nguoi_ket_luan"] = "";
        signatures["cks_benh_vien"] = "";
        signatures["cks_nguoi_ket_luan"] = SignCurrent();
        signatures["cks_benh_vien"] = SignCurrent();
    }

    public static void EnsureAdultExamType(JsonNode root)
    {
        var files = root["khamsuckhoe"]?["thongtinhoso"]?["danhsachhoso"]?["hoso"]?["filehoso"] as JsonArray
            ?? throw new InvalidOperationException("JSON thiếu danh sách file hồ sơ.");
        var xml2 = files.OfType<JsonObject>().FirstOrDefault(file => file["loaihoso"]?.GetValue<string>() == "XML2")
            ?? throw new InvalidOperationException("JSON thiếu XML2 - thông tin chung về lần khám.");
        var visit = xml2["noidungfile"]?["thong_tin_chung_ve_lan_kham"] as JsonObject
            ?? throw new InvalidOperationException("JSON XML2 thiếu thông tin chung về lần khám.");
        var existing = visit["type"]?.GetValue<string>();
        if (!string.IsNullOrWhiteSpace(existing) && existing != "Adult")
            throw new InvalidOperationException("Loại hồ sơ không phù hợp mẫu người lớn: " + existing);
        visit["type"] = "Adult";
    }

    public static bool IsSuccessCode(string? code) => code is not null &&
        (code.Equals("CM_SUCCESS", StringComparison.OrdinalIgnoreCase) ||
         code.Equals("PS_SYNC_SUCCESS", StringComparison.OrdinalIgnoreCase) ||
         code.Equals("PS_FILE_SYNC_SUCCESS", StringComparison.OrdinalIgnoreCase));

    public static string ChecksumText(object header, string data)
    {
        var headerJson = JsonSerializer.Serialize(header, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var headerHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(headerJson)));
        var dataHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data.Trim())));
        return headerHash + "." + dataHash;
    }

    public static string MapAuditState(string? responseCode, string? dataState)
    {
        if (dataState == "3") return "Rejected";
        if (dataState == "2") return "Success";
        if (dataState == "1") return "Processing";
        if (dataState == "0") return "Accepted";
        if (responseCode == "PS_FILE_SYNC_FAIL") return "Rejected";
        if (responseCode is "PS_FILE_SYNC_SUCCESS" or "PS_SYNC_SUCCESS") return "Success";
        if (responseCode == "PS_FILE_PROCESSING") return "Processing";
        if (responseCode is "CM_SUCCESS" or "PS_FILE_ALREADY_EXIST") return "Accepted";
        return "Uncertain";
    }
}
