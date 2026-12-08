using KskLienthong;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

var header = new { version = "1.0.6", sender_id = "123" };
const string expected = "02A7E2B39DD8B8710AF4B4B9E5F6A730DE07F140B21784681591A07AC6B8CF50.35D95694D3F160215DB293C7899DAA5907837838FB4B8119ED713E32446C1266";
if (MinistryGatewayProtocol.ChecksumText(header, "YWJj") != expected)
    throw new Exception("Checksum does not match the independent SHA256 reference.");
const string spacedExpected = "9FAE58CD9FE49DBB01AB060C41C22BEF6AC69D1326F8651941A09E57876F9988.35D95694D3F160215DB293C7899DAA5907837838FB4B8119ED713E32446C1266";
if (MinistryGatewayProtocol.ChecksumText(new { sender_id = "a b" }, " YWJj\n") != spacedExpected)
    throw new Exception("Checksum must preserve spaces inside header strings and trim Base64 data.");
if (!MinistryGatewayProtocol.IsSuccessCode("PS_SYNC_SUCCESS") || MinistryGatewayProtocol.IsSuccessCode("PS_SIGNATURE_INVALID"))
    throw new Exception("Gateway success and rejection codes must be classified correctly.");
var doc = JsonNode.Parse("{\"khamsuckhoe\":{\"thongtinhoso\":{\"danhsachhoso\":{\"hoso\":{\"filehoso\":[{\"loaihoso\":\"XML2\",\"noidungfile\":{\"thong_tin_chung_ve_lan_kham\":{}}}]}}}}}")!;
MinistryGatewayProtocol.EnsureAdultExamType(doc);
if ((string?)doc["khamsuckhoe"]!["thongtinhoso"]!["danhsachhoso"]!["hoso"]!["filehoso"]![0]!["noidungfile"]!["thong_tin_chung_ve_lan_kham"]!["type"] != "Adult")
    throw new Exception("XML2 must contain type Adult for adult records.");
var clsDoc = JsonNode.Parse("{\"khamsuckhoe\":{\"thongtinhoso\":{\"danhsachhoso\":{\"hoso\":{\"filehoso\":[{\"loaihoso\":\"XML11\",\"noidungfile\":{\"kham_can_lam_sang\":[{\"mo_ta\":\"Đường máu\",\"ket_luan\":\"Bình thường\"},{\"mo_ta\":\"Khác\",\"ket_luan\":\"Bình thường\"}]}}]}}}}}")!;
using var clsExam = JsonDocument.Parse("{\"results\":[{\"test_code\":\"GLUCOSE\",\"test_name\":\"Đường máu\",\"result_value\":\"Bình thường\",\"unit\":null,\"indicators\":[]}]}");
using var emptyMaps = JsonDocument.Parse("[]");
var clsWarnings = MinistryGatewayProtocol.AddBiochemistryDetails(clsDoc, clsExam.RootElement, emptyMaps.RootElement);
var clsLabs = (JsonArray)clsDoc["khamsuckhoe"]!["thongtinhoso"]!["danhsachhoso"]!["hoso"]!["filehoso"]![0]!["noidungfile"]!["kham_can_lam_sang"]!;
if (clsWarnings.Count != 1 || clsLabs.Count != 2 || (string?)clsLabs[1]!["gia_tri"] != "Bình thường" || (string?)clsLabs[1]!["ma_chi_so"] != "1010103")
    throw new Exception("Biochemistry must include the source value, label trial mappings, and preserve other conclusions.");
using var approvedMap = JsonDocument.Parse("[{\"test_code\":\"GLUCOSE\",\"component_code\":\"RESULT\",\"is_approved\":true,\"ma_dich_vu\":\"S1\",\"ma_chi_so\":\"I1\"}]");
clsWarnings = MinistryGatewayProtocol.AddBiochemistryDetails(clsDoc, clsExam.RootElement, approvedMap.RootElement);
if (clsWarnings.Count != 0 || clsLabs.Count != 2 || (string?)clsLabs[1]!["ma_chi_so"] != "I1")
    throw new Exception("Approved mappings must be used without duplicating a test.");
using var clsExamWithEmptyDetail = JsonDocument.Parse("{\"results\":[{\"test_code\":\"GLUCOSE\",\"test_name\":\"Đường máu\",\"result_value\":\"Bình thường\",\"indicators\":[{\"component_code\":\"RESULT\",\"result_value\":\"\"}]}]}");
MinistryGatewayProtocol.AddBiochemistryDetails(clsDoc, clsExamWithEmptyDetail.RootElement, emptyMaps.RootElement);
if ((string?)clsLabs[1]!["gia_tri"] != "Bình thường")
    throw new Exception("An empty detail must not replace the value in the summary table.");
using var imagingExam = JsonDocument.Parse("{\"results\":[{\"test_code\":\"CHEST_XRAY\",\"test_name\":\"XQ Tim Phổi thẳng\",\"result_value\":\"Bình thường\",\"indicators\":[]},{\"test_code\":\"ECG\",\"test_name\":\"Điện tim\",\"result_value\":\"\",\"indicators\":[]}]}");
clsWarnings = MinistryGatewayProtocol.AddBiochemistryDetails(clsDoc, imagingExam.RootElement, emptyMaps.RootElement);
if (clsWarnings.Count != 1 || clsLabs.Count != 3 || (string?)clsLabs[2]!["ket_luan"] != "Bình thường" || (string?)clsLabs[2]!["ma_chi_so"] != "1070058" || (string?)clsLabs[2]!["ma_dich_vu"] != "")
    throw new Exception("Imaging must retain the conclusion, use the confirmed PA code, leave an unknown service code empty, and omit a blank ECG.");
using var imagingMaps = JsonDocument.Parse("[{\"test_code\":\"CHEST_XRAY\",\"component_code\":\"RESULT\",\"is_approved\":true,\"ma_dich_vu\":\"S2\",\"ma_chi_so\":\"I2\"}]");
clsWarnings = MinistryGatewayProtocol.AddBiochemistryDetails(clsDoc, imagingExam.RootElement, imagingMaps.RootElement);
if (clsWarnings.Count != 0 || clsLabs.Count != 3 || (string?)clsLabs[2]!["ma_chi_so"] != "I2")
    throw new Exception("An approved imaging mapping must be used without duplication.");
using var rsa = RSA.Create(2048);
var req = new CertificateRequest("CN=Local test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
var signedDoc = JsonNode.Parse("{\"khamsuckhoe\":{\"chukydonvi\":{},\"content\":\"test\"}}")!;
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
MinistryGatewayProtocol.SignTrialDocument(signedDoc, cert, jsonOptions);
var sigs = signedDoc["khamsuckhoe"]!["chukydonvi"]!;
var first = (string)sigs["cks_nguoi_ket_luan"]!;
var second = (string)sigs["cks_benh_vien"]!;
sigs["cks_benh_vien"] = "";
if (!rsa.VerifyData(Encoding.UTF8.GetBytes(signedDoc.ToJsonString(jsonOptions)), Convert.FromBase64String(second), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
    throw new Exception("Facility signature does not verify over the first signed document.");
sigs["cks_nguoi_ket_luan"] = "";
if (!rsa.VerifyData(Encoding.UTF8.GetBytes(signedDoc.ToJsonString(jsonOptions)), Convert.FromBase64String(first), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
    throw new Exception("First signature does not verify over the unsigned document.");
if (MinistryGatewayProtocol.MapAuditState("CM_SUCCESS", "0") != "Accepted" ||
    MinistryGatewayProtocol.MapAuditState("PS_FILE_PROCESSING", "1") != "Processing" ||
    MinistryGatewayProtocol.MapAuditState("PS_FILE_SYNC_SUCCESS", "2") != "Success" ||
    MinistryGatewayProtocol.MapAuditState("PS_FILE_SYNC_FAIL", "3") != "Rejected")
    throw new Exception("Gateway audit status mapping is incorrect.");
Console.WriteLine("Gateway protocol checks passed.");
if (args.Length == 1 && args[0] == "verify-cls")
{
    using var client = new HttpClient();
    using var preview = JsonDocument.Parse(await client.GetStringAsync("http://127.0.0.1:5500/api/v1/exams/51104/lien-thong/json-preview?campaign_id=30229"));
    using var exam = JsonDocument.Parse(await client.GetStringAsync("http://127.0.0.1:5500/api/v1/exams/51104/cls-indicators"));
    using var maps = JsonDocument.Parse(await client.GetStringAsync("http://127.0.0.1:5500/api/v1/cls/mappings"));
    var actual = JsonNode.Parse(preview.RootElement.GetProperty("payload").GetRawText())!;
    var warnings = MinistryGatewayProtocol.AddBiochemistryDetails(actual, exam.RootElement, maps.RootElement);
    var files = (JsonArray)actual["khamsuckhoe"]!["thongtinhoso"]!["danhsachhoso"]!["hoso"]!["filehoso"]!;
    var labs = (JsonArray)files.OfType<JsonObject>().Single(f => (string?)f["loaihoso"] == "XML11")["noidungfile"]!["kham_can_lam_sang"]!;
    var nonEmpty = labs.OfType<JsonObject>().Count(l => !string.IsNullOrWhiteSpace((string?)l["gia_tri"]));
    if (nonEmpty != 5) throw new Exception("Expected exactly five biochemistry values.");
    if (labs.OfType<JsonObject>().Where(l => !string.IsNullOrWhiteSpace((string?)l["gia_tri"]))
        .Any(l => string.IsNullOrWhiteSpace((string?)l["ma_dich_vu"]) || string.IsNullOrWhiteSpace((string?)l["ma_chi_so"])))
        throw new Exception("Every trial biochemistry result must have both codes.");
    var imaging = labs.OfType<JsonObject>().Where(l => (string?)l["mo_ta"] == "XQ Tim Phổi thẳng").ToList();
    if (imaging.Count != 1 || (string?)imaging[0]["ket_luan"] != "Bình thường")
        throw new Exception("The live X-ray conclusion must appear once.");
    Console.WriteLine($"Live preview: {nonEmpty} detailed results, {warnings.Count} trial-mapping notices.");
}
if (args.Length == 3 && args[0] == "export")
{
    using var client = new HttpClient();
    var json = await client.GetStringAsync("http://127.0.0.1:5500/api/v1/exams/51104/lien-thong/json-preview?campaign_id=30229");
    using var preview = System.Text.Json.JsonDocument.Parse(json);
    Console.WriteLine($"Exported {BytExcelExporter.Export(args[1], args[2], preview.RootElement.GetProperty("payload"))} cells.");
}
