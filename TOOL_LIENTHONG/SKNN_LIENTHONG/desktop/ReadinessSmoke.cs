namespace SknnLienthong;

internal static class ReadinessSmoke
{
    public static async Task RunAsync()
    {
        var settings = AppSettings.Load();
        using var api = new ReadinessApi(settings);
        var companyId = long.Parse(Environment.GetEnvironmentVariable("SKNN_CHECK_COMPANY")!);
        var sessionId = long.Parse(Environment.GetEnvironmentVariable("SKNN_CHECK_SESSION")!);
        var phrId = long.Parse(Environment.GetEnvironmentVariable("SKNN_CHECK_RECORD")!);
        var companies = await api.CompaniesAsync(CancellationToken.None);
        if (!companies.Any(c => c.Id == companyId)) throw new Exception("Không tìm thấy đơn vị kiểm thử.");
        var sessions = await api.SessionsAsync(companyId, CancellationToken.None);
        if (!sessions.Any(c => c.Id == sessionId)) throw new Exception("Không tìm thấy đợt kiểm thử.");
        var records = await api.RecordsAsync(companyId, sessionId, CancellationToken.None);
        var record = records.Single(r => r.PhrId == phrId);
        foreach (var channel in new[] { "hssk", "byt" })
        {
            var result = await api.CheckAsync(record, channel, CancellationToken.None);
            var preview = await api.PreviewAsync(record, channel, CancellationToken.None);
            if (result.SourceHash != preview.SourceHash || result.Ready != preview.Ready) throw new Exception("Preview không khớp readiness.");
            if (channel == "hssk" && string.IsNullOrWhiteSpace(preview.Xml)) throw new Exception("Thiếu XML.");
            if (channel == "byt" && preview.Payload is null) throw new Exception("Thiếu JSON.");
            var wrongRecord = new SourceRecord { PhrId = record.PhrId + 1, SessionId = record.SessionId };
            var rejected = false;
            try { ReadinessApi.ValidateCheck(wrongRecord, channel, result); }
            catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new Exception("Không chặn kết quả sai mã hồ sơ.");
        }
        if (!ReadinessForm.TryExamDate("03/11/2026", out var day) || day.Month != 11 || day.Day != 3)
            throw new Exception("Sai bộ lọc ngày khám.");
        if (!ReadinessForm.CsvCell("=1+1").Contains("'=1+1")) throw new Exception("CSV không chặn công thức.");
        // No write, signature or push endpoint is invoked by this smoke test.
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"readiness-smoke.txt"),
            "PASS: authenticated pagination, company/session/record mapping, XML and JSON readiness/preview, wrong-ID rejection, date filter, CSV protection.");
    }
}
