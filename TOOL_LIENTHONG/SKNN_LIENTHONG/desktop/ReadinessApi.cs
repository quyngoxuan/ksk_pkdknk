using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SknnLienthong;

internal sealed class ReadinessApi : IDisposable
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ReadinessApi(AppSettings settings, HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/");
        _http.Timeout = TimeSpan.FromSeconds(90);
        if (!string.IsNullOrWhiteSpace(settings.BatchApiKey)) _http.DefaultRequestHeaders.Add("X-API-Key", settings.BatchApiKey);
    }

    public Task<List<SourceCompany>> CompaniesAsync(CancellationToken token) => PagesAsync<SourceCompany>("companies", token);
    public Task<List<SourceSession>> SessionsAsync(long companyId, CancellationToken token) =>
        PagesAsync<SourceSession>($"examination-sessions?company_id={companyId}", token);
    public Task<List<SourceRecord>> RecordsAsync(long companyId, long sessionId, CancellationToken token, Action<int>? progress = null) =>
        PagesAsync<SourceRecord>($"health-records?company_id={companyId}&exam_id={sessionId}", token, progress);

    private async Task<List<T>> PagesAsync<T>(string path, CancellationToken token, Action<int>? progress = null)
    {
        var result = new List<T>();
        for (var page = 1; ; page++)
        {
            if (page > 10000) throw new InvalidOperationException("Danh sách quá lớn. Hãy chọn lại đơn vị và đợt khám.");
            var separator = path.Contains('?') ? '&' : '?';
            var response = await GetAsync<ApiPage<T>>($"{path}{separator}page={page}&page_size=200", token);
            if (response.Pagination.Page != page || response.Pagination.PageSize is < 1 or > 200 ||
                response.Pagination.TotalPages < 0 || response.Data.Count > response.Pagination.PageSize ||
                (response.Pagination.TotalPages > page && response.Data.Count == 0))
                throw new InvalidOperationException("Thông tin phân trang không hợp lệ. Hãy tải lại danh sách.");
            result.AddRange(response.Data);
            progress?.Invoke(result.Count);
            if (page >= response.Pagination.TotalPages) return result;
        }
    }

    public async Task<CheckResult> CheckAsync(SourceRecord record, string channel, CancellationToken token)
    {
        var response = await GetAsync<ApiResult<CheckResult>>($"health-records/{record.PhrId}/linkage-readiness?channel={channel}", token);
        var data = response.Data;
        ValidateCheck(record, channel, data);
        return data;
    }

    internal static void ValidateCheck(SourceRecord record, string channel, CheckResult result)
    {
        if (result.PhrId != record.PhrId || result.SessionId != record.SessionId || result.Channel != channel ||
            result.SourceHash.Length != 64 || result.SourceHash.Any(c => !Uri.IsHexDigit(c)) ||
            result.Ready != (result.Errors.Count == 0) ||
            result.CanPush != (result.Ready && result.DeliveryStatus == "NotSent") ||
            !new[] { "NotSent", "Pending", "Signing", "Signed", "Sending", "Success", "Uncertain", "Rejected" }.Contains(result.DeliveryStatus))
            throw new InvalidOperationException("Kết quả kiểm tra không khớp hồ sơ, đợt khám hoặc luồng liên thông.");
    }

    public async Task<PayloadCheck> PreviewAsync(SourceRecord record, string channel, CancellationToken token)
    {
        var type = channel == "hssk" ? "xml" : "json";
        var response = await GetAsync<ApiResult<PayloadCheck>>($"health-records/{record.PhrId}/{type}-preview", token);
        ValidateCheck(record, channel, response.Data);
        return response.Data;
    }

    public Task<JsonElement> DetailAsync(long phrId, CancellationToken token) => GetAsync<JsonElement>($"health-records/{phrId}", token);

    private async Task<T> GetAsync<T>(string path, CancellationToken token)
    {
        using var response = await _http.GetAsync(path, token);
        if (!response.IsSuccessStatusCode)
        {
            var text = await response.Content.ReadAsStringAsync(token);
            var message = $"API trả lỗi HTTP {(int)response.StatusCode}.";
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                    message = detail.GetString() ?? message;
                if (doc.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("request_id", out var id))
                    message += " Mã tra cứu: " + id.GetString();
            }
            catch (JsonException) { }
            if ((int)response.StatusCode == 401) message = "API key thiếu hoặc không đúng. Mở Cài đặt để kiểm tra khóa truy cập.";
            throw new HttpRequestException(message, null, response.StatusCode);
        }
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, token)
                ?? throw new InvalidOperationException("API trả dữ liệu rỗng.");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("API trả dữ liệu không đúng cấu trúc đã chuẩn hóa. Kiểm tra phiên bản backend.");
        }
    }

    public void Dispose() => _http.Dispose();
}

internal sealed class ApiResult<T>
{
    [JsonRequired, JsonPropertyName("data")] public T Data { get; set; } = default!;
}

internal sealed class ApiPage<T>
{
    [JsonRequired, JsonPropertyName("data")] public List<T> Data { get; set; } = [];
    [JsonRequired, JsonPropertyName("pagination")] public PageInfo Pagination { get; set; } = new();
}

internal sealed class PageInfo
{
    [JsonRequired, JsonPropertyName("page")] public int Page { get; set; }
    [JsonRequired, JsonPropertyName("page_size")] public int PageSize { get; set; }
    [JsonRequired, JsonPropertyName("total_pages")] public int TotalPages { get; set; }
}

internal sealed class SourceCompany
{
    [JsonRequired, JsonPropertyName("company_id")] public long Id { get; set; }
    [JsonPropertyName("company_name")] public string? Name { get; set; }
    [JsonPropertyName("company_code")] public string? Code { get; set; }
    public override string ToString() => $"{Name} ({Code})";
}

internal sealed class SourceSession
{
    [JsonRequired, JsonPropertyName("exam_id")] public long Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    public override string ToString() => Name ?? Id.ToString();
}

internal sealed class SourceRecord
{
    [JsonRequired, JsonPropertyName("phr_id")] public long PhrId { get; set; }
    [JsonRequired, JsonPropertyName("exam_id")] public long SessionId { get; set; }
    [JsonPropertyName("company_id")] public long CompanyId { get; set; }
    [JsonPropertyName("record_code")] public string? Code { get; set; }
    [JsonPropertyName("patient_fullname")] public string? PatientName { get; set; }
    [JsonPropertyName("patient_employee_id")] public string? EmployeeId { get; set; }
    [JsonPropertyName("exam_date")] public string? ExamDate { get; set; }
    [JsonPropertyName("status")] public int? SourceStatus { get; set; }
}

internal class CheckResult
{
    [JsonRequired, JsonPropertyName("phr_id")] public long PhrId { get; set; }
    [JsonRequired, JsonPropertyName("examination_session_id")] public long SessionId { get; set; }
    [JsonRequired, JsonPropertyName("channel")] public string Channel { get; set; } = "";
    [JsonRequired, JsonPropertyName("ready")] public bool Ready { get; set; }
    [JsonRequired, JsonPropertyName("can_push")] public bool CanPush { get; set; }
    [JsonRequired, JsonPropertyName("delivery_status")] public string DeliveryStatus { get; set; } = "";
    [JsonRequired, JsonPropertyName("errors")] public List<CheckIssue> Errors { get; set; } = [];
    [JsonRequired, JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = [];
    [JsonRequired, JsonPropertyName("source_hash")] public string SourceHash { get; set; } = "";
}

internal sealed class PayloadCheck : CheckResult
{
    [JsonPropertyName("xml")] public string? Xml { get; set; }
    [JsonPropertyName("payload")] public JsonElement? Payload { get; set; }
}

internal sealed class CheckIssue
{
    [JsonPropertyName("field_name")] public string FieldName { get; set; } = "";
    [JsonPropertyName("field_code")] public string? FieldCode { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    public string Code => FieldCode ?? FieldName;
}
