using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SknnLienthong;

/// <summary>
/// Separate workflow for the Ministry data gateway described in Appendix 02.
/// It intentionally does not replace the legacy XML/VTS workflow.
/// </summary>
internal sealed class MinistryJsonLinkageForm : Form
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AppSettings _settings;
    private readonly HttpClient _api = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly HttpClient _gateway = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly ComboBox _companies = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _campaigns = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Enabled = false };
    private readonly DateTimePicker _examDate = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", ShowCheckBox = true, Checked = false, Width = 125 };
    private readonly ComboBox _certificates = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 680, DropDownWidth = 1000 };
    private readonly Button _load = new() { Text = "Tải hồ sơ", AutoSize = true };
    private readonly Button _send = new() { Text = "Ký và đẩy JSON", AutoSize = true, Enabled = false };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly BindingList<Row> _rows = [];
    private readonly List<X509Certificate2> _ownedCertificates = [];
    private readonly Label _status = new() { AutoSize = true, Text = "Chọn đơn vị và đợt khám để tải hồ sơ JSON." };
    private bool _busy;

    public MinistryJsonLinkageForm(AppSettings settings)
    {
        _settings = settings;
        Text = "Liên thông CSDL sức khỏe BYT - JSON";
        Width = 1280;
        Height = 780;
        MinimumSize = new Size(1000, 600);
        StartPosition = FormStartPosition.CenterParent;
        WindowState = FormWindowState.Maximized;
        _api.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/");
        _gateway.BaseAddress = new Uri(settings.MinistryGatewayUrl.TrimEnd('/') + "/");

        ConfigureGrid();
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        filters.Controls.Add(new Label { Text = "Đơn vị", AutoSize = true, Padding = new Padding(0, 8, 0, 0) }); filters.Controls.Add(_companies);
        filters.Controls.Add(new Label { Text = "Đợt khám", AutoSize = true, Padding = new Padding(6, 8, 0, 0) }); filters.Controls.Add(_campaigns);
        filters.Controls.Add(new Label { Text = "Ngày khám", AutoSize = true, Padding = new Padding(6, 8, 0, 0) }); filters.Controls.Add(_examDate);
        filters.Controls.Add(_load);

        var certificates = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        certificates.Controls.Add(new Label { Text = "Chứng thư ký", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });
        certificates.Controls.Add(_certificates);
        certificates.Controls.Add(new Label { Text = "Ký SHA256-RSA trên gói header + data; PIN chỉ nhập trong CSP/KSP.", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6) };
        var editFields = new Button { Text = "Bổ sung dữ liệu chuẩn", AutoSize = true };
        editFields.Click += async (_, _) =>
        {
            if (_grid.CurrentRow?.DataBoundItem is not Row row) return;
            using var dialog = new LinkageFieldsForm(_settings, row.ExamId);
            if (dialog.ShowDialog(this) == DialogResult.OK) await LoadExamsAsync();
        };
        actions.Controls.Add(editFields);
        var selectReady = new Button { Text = "Chọn hồ sơ đủ điều kiện", AutoSize = true };
        var clear = new Button { Text = "Bỏ chọn", AutoSize = true };
        var preview = new Button { Text = "Xem JSON hồ sơ đang chọn", AutoSize = true };
        var history = new Button { Text = "Nhật ký BYT", AutoSize = true };
        history.Click += (_, _) => { using var dialog = new AuditHistoryForm(_settings, "byt"); dialog.ShowDialog(this); };
        actions.Controls.Add(history); actions.Controls.Add(selectReady); actions.Controls.Add(clear); actions.Controls.Add(_send); actions.Controls.Add(preview);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(filters, 0, 0); layout.Controls.Add(certificates, 0, 1); layout.Controls.Add(_grid, 0, 2); layout.Controls.Add(actions, 0, 3); layout.Controls.Add(_status, 0, 4);
        Controls.Add(layout);

        _companies.SelectedIndexChanged += async (_, _) => await LoadCampaignsAsync();
        _load.Click += async (_, _) => await LoadExamsAsync();
        selectReady.Click += (_, _) => { foreach (var row in _rows) row.Selected = row.Ready && !row.Linked; _grid.Refresh(); UpdateSendEnabled(); };
        clear.Click += (_, _) => { foreach (var row in _rows) row.Selected = false; _grid.Refresh(); UpdateSendEnabled(); };
        preview.Click += async (_, _) => await ShowJsonPreviewAsync();
        _send.Click += async (_, _) => await SendSelectedAsync();
        _certificates.SelectedIndexChanged += (_, _) => UpdateSendEnabled();
        _grid.CellValueChanged += (_, _) => UpdateSendEnabled();
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        Load += async (_, _) => { await LoadCertificatesAsync(); await LoadCompaniesAsync(); };
        FormClosed += (_, _) => { _api.Dispose(); _gateway.Dispose(); foreach (var certificate in _ownedCertificates) certificate.Dispose(); };
    }

    private void ConfigureGrid()
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.Sequence), HeaderText = "STT", Width = 48, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(Row.Selected), HeaderText = "Gửi", Width = 45 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.ExamId), HeaderText = "Mã hồ sơ", Width = 78, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.PatientName), HeaderText = "Họ tên", Width = 210, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.Shs), HeaderText = "SHS", Width = 75, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.ExamCode), HeaderText = "Mã lần khám", Width = 180, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.ReadinessText), HeaderText = "Điều kiện", Width = 105, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(Row.Linked), HeaderText = "Đã đẩy OK", Width = 82, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.State), HeaderText = "Trạng thái", Width = 110, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.Detail), HeaderText = "Lỗi / phản hồi", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
        _grid.DataSource = _rows;
    }

    private async Task LoadCompaniesAsync()
    {
        try
        {
            var companies = await ApiAsync<List<CompanyDto>>("linkage/companies", HttpMethod.Get, null, false);
            _companies.DataSource = companies; _companies.DisplayMember = nameof(CompanyDto.Name); _companies.ValueMember = nameof(CompanyDto.CompanyId);
        }
        catch (Exception ex) { SetStatus("Không tải được đơn vị: " + ex.Message); }
    }

    private async Task LoadCampaignsAsync()
    {
        _campaigns.DataSource = null; _campaigns.Enabled = false; _rows.Clear();
        if (_companies.SelectedItem is not CompanyDto company) return;
        try
        {
            var campaigns = await ApiAsync<List<CampaignDto>>($"exam-campaigns?company_id={company.CompanyId}&limit=1000", HttpMethod.Get, null, false);
            _campaigns.DataSource = campaigns; _campaigns.DisplayMember = nameof(CampaignDto.CampaignName); _campaigns.ValueMember = nameof(CampaignDto.CampaignId); _campaigns.Enabled = campaigns.Count > 0;
        }
        catch (Exception ex) { SetStatus("Không tải được đợt khám: " + ex.Message); }
    }

    private async Task LoadExamsAsync()
    {
        if (_companies.SelectedItem is not CompanyDto company || _campaigns.SelectedItem is not CampaignDto campaign) return;
        SetBusy(true, "Đang tải hồ sơ và kiểm tra điều kiện dữ liệu JSON…");
        try
        {
            var dateFilter = _examDate.Checked ? "&exam_date=" + Uri.EscapeDataString(_examDate.Value.ToString("yyyy-MM-dd")) : "";
            var exams = new List<ExamDto>();
            for (var page = 1; ; page++)
            {
                var items = await ApiAsync<List<ExamDto>>($"exam-campaigns/{campaign.CampaignId}/exams?company_id={company.CompanyId}{dateFilter}&channel=byt&page={page}&page_size=200", HttpMethod.Get, null, false);
                exams.AddRange(items);
                if (items.Count < 200) break;
            }
            _rows.Clear();
            var sequence = 0;
            foreach (var exam in exams.OrderBy(item => SortShs(item.Shs).Missing).ThenBy(item => SortShs(item.Shs).Numeric).ThenBy(item => SortShs(item.Shs).Text, StringComparer.OrdinalIgnoreCase))
            {
                var errors = exam.ReadinessErrors?.Select(item => item.FieldName).ToArray() ?? [];
                _rows.Add(new Row { Sequence = ++sequence, ExamId = exam.ExamId, PatientName = exam.PatientName, Shs = exam.Shs ?? "", ExamCode = exam.ExamCode,
                    Ready = exam.Ready, Linked = string.Equals(exam.LienThongStatus, "Linked", StringComparison.OrdinalIgnoreCase),
                    ReadinessText = exam.Ready ? "Đủ điều kiện" : "Thiếu dữ liệu", Detail = exam.Ready ? "" : string.Join(", ", errors) });
            }
            SetStatus($"Đã tải {_rows.Count} hồ sơ. Chỉ hồ sơ đủ điều kiện và chưa liên thông được chọn gửi.");
        }
        catch (Exception ex) { SetStatus("Không tải được hồ sơ: " + ex.Message); }
        finally { SetBusy(false); }
    }

    private Task LoadCertificatesAsync()
    {
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            foreach (var original in store.Certificates)
            {
                try
                {
                    using var rsa = original.GetRSAPublicKey();
                    if (rsa is null || !original.HasPrivateKey || original.NotBefore > DateTime.Now || original.NotAfter < DateTime.Now) continue;
                    var copy = new X509Certificate2(original); _ownedCertificates.Add(copy); _certificates.Items.Add(new CertificateChoice(copy));
                }
                catch (CryptographicException) { }
            }
            if (_certificates.Items.Count > 0) _certificates.SelectedIndex = 0;
            else SetStatus("Không tìm thấy chứng thư RSA hợp lệ có khóa riêng trong CurrentUser\\My.");
        }
        catch (Exception ex) { SetStatus("Không đọc được chứng thư Windows: " + ex.Message); }
        return Task.CompletedTask;
    }

    private async Task ShowJsonPreviewAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Row row || _campaigns.SelectedItem is not CampaignDto campaign)
        {
            MessageBox.Show(this, "Chọn một hồ sơ trong danh sách trước.", "Chưa chọn hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Information); return;
        }
        try
        {
            var preview = await ApiAsync<JsonPreviewDto>($"exams/{row.ExamId}/lien-thong/json-preview?campaign_id={campaign.CampaignId}", HttpMethod.Get, null, false);
            var dialog = new Form { Text = $"JSON - {row.PatientName}", Width = 1000, Height = 720, StartPosition = FormStartPosition.CenterParent };
            var output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, ReadOnly = true, WordWrap = false, Font = new Font("Consolas", 10), Text = JsonSerializer.Serialize(preview.Payload, new JsonSerializerOptions { WriteIndented = true }) };
            var save = new Button { Text = "Lưu JSON…", Dock = DockStyle.Bottom, Height = 38 };
            save.Click += (_, _) => { using var picker = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = $"SKNN_{row.ExamId}.json" }; if (picker.ShowDialog(dialog) == DialogResult.OK) File.WriteAllText(picker.FileName, output.Text, new UTF8Encoding(false)); };
            dialog.Controls.Add(output); dialog.Controls.Add(save); dialog.ShowDialog(this); dialog.Dispose();
        }
        catch (Exception ex) { MessageBox.Show(this, "Không tạo được JSON: " + ex.Message, "Lỗi JSON", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task SendSelectedAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.BatchApiKey) || string.IsNullOrWhiteSpace(_settings.MinistryUsername) || string.IsNullOrWhiteSpace(_settings.MinistryPassword) || string.IsNullOrWhiteSpace(_settings.MinistrySenderId) || string.IsNullOrWhiteSpace(_settings.MinistryReceiverId))
        {
            MessageBox.Show(this, "Cần nhập Batch API key, Agent account, mật khẩu Agent, Sender ID và Receiver ID tại Cấu hình API.", "Thiếu cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Warning); return;
        }
        if (_companies.SelectedItem is not CompanyDto company || _campaigns.SelectedItem is not CampaignDto campaign || _certificates.SelectedItem is not CertificateChoice certificate) return;
        var selected = _rows.Where(row => row.Selected && row.Ready && !row.Linked).ToList();
        if (selected.Count == 0) { MessageBox.Show(this, "Hãy chọn ít nhất một hồ sơ đủ điều kiện.", "Chưa chọn hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        if (MessageBox.Show(this, $"Ký và đẩy {selected.Count} hồ sơ JSON lên cổng {_settings.MinistryGatewayUrl}?", "Xác nhận đẩy dữ liệu", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        SetBusy(true, "Đang xác thực Agent Account với cổng BYT…");
        try
        {
            var token = await LoginAsync();
            var batch = await ApiAsync<BatchDto>("lien-thong/batches", HttpMethod.Post, new { company_id = company.CompanyId, campaign_id = campaign.CampaignId, exam_ids = selected.Select(row => row.ExamId).ToArray(), channel = "byt" }, true);
            var items = batch.Items.ToDictionary(item => item.ExamId);
            foreach (var row in selected)
            {
                if (items.TryGetValue(row.ExamId, out var item) && item.Status != "NotReady")
                    await SendOneAsync(token, batch.BatchId, item, row, certificate.Certificate, campaign.CampaignId);
                _grid.Refresh();
            }
            SetStatus($"Đã hoàn tất batch #{batch.BatchId}. Kiểm tra phản hồi từng hồ sơ.");
        }
        catch (Exception ex) { SetStatus("Không thể đẩy dữ liệu: " + ex.Message); }
        finally { SetBusy(false); _grid.Refresh(); }
    }

    private async Task<string> LoginAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/login") { Content = new StringContent(JsonSerializer.Serialize(new { username = _settings.MinistryUsername, password = _settings.MinistryPassword }), Encoding.UTF8, "application/json") };
        using var response = await _gateway.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Đăng nhập cổng BYT lỗi HTTP {(int)response.StatusCode}: {Limit(text, 1000)}", null, response.StatusCode);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (root.TryGetProperty("header", out var header) && header.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
            throw new InvalidOperationException("Đăng nhập cổng BYT bị từ chối: " + Limit(text, 1000));
        var token = FindString(root, ["token"]);
        return !string.IsNullOrWhiteSpace(token) ? token : throw new InvalidOperationException("Cổng BYT không trả token đăng nhập: " + Limit(text, 1000));
    }

    private async Task SendOneAsync(string token, long batchId, BatchItemDto item, Row row, X509Certificate2 certificate, long campaignId)
    {
        string? hash = null;
        var pushStarted = false;
        try
        {
            row.State = "Tạo JSON"; row.Detail = "Đang lấy JSON từ API…"; _grid.Refresh();
            var preview = await ApiAsync<JsonPreviewDto>($"exams/{row.ExamId}/lien-thong/json-preview?campaign_id={campaignId}", HttpMethod.Get, null, false);
            if (!preview.Ready) throw new InvalidOperationException("Hồ sơ không còn đủ điều kiện liên thông.");
            var rawJson = JsonSerializer.Serialize(preview.Payload, JsonOptions);
            hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawJson)));
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Signing", xml_sha256 = hash, last_error = (string?)null });

            var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(rawJson));
            var now = DateTimeOffset.UtcNow;
            var header = new { version = "1.0", sender_id = _settings.MinistrySenderId, receiver_id = _settings.MinistryReceiverId, txn_type = "sync_checkup", msg_id = $"{_settings.MinistrySenderId}{now:yyMMdd}{Guid.NewGuid():N}", msg_type = "101", data_type = "json/base64", send_datetime = now.ToUnixTimeMilliseconds() };
            // Appendix 02 specifies SHA256-RSA checksum over header and data. The compact
            // serialization below has fixed property order, so the signed bytes can be reproduced.
            var signingDocument = JsonSerializer.Serialize(new { header, data }, JsonOptions);
            row.State = "Ký số"; row.Detail = "Đang ký header + dữ liệu JSON…"; _grid.Refresh();
            var signature = Sign(certificate, signingDocument);
            if (!Verify(certificate, signingDocument, signature)) throw new CryptographicException("Chữ ký JSON không xác minh được trước khi gửi.");
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Signed", xml_sha256 = hash, message_id = header.msg_id, last_error = (string?)null });

            row.State = "Đang gửi"; row.Detail = "Đang gửi JSON/base64 đến Trục dữ liệu BYT…"; _grid.Refresh();
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Sending", xml_sha256 = hash, message_id = header.msg_id, last_error = (string?)null });
            pushStarted = true;
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/platform/data-sync/push") { Content = new StringContent(JsonSerializer.Serialize(new { header, data, signature }, JsonOptions), Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("service-type", "100");
            using var response = await _gateway.SendAsync(request);
            var responseText = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(responseText) ? "{}" : responseText);
            var accepted = response.IsSuccessStatusCode && IsGatewayAccepted(document.RootElement);
            var uncertain = !accepted && (int)response.StatusCode >= 500 && !HasExplicitRejection(document.RootElement);
            var state = accepted ? "Success" : uncertain ? "Uncertain" : "Rejected";
            var transaction = FindString(document.RootElement, ["txn_id", "transaction_code", "transaction_id"]);
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = state, xml_sha256 = hash, message_id = header.msg_id, transaction_code = transaction, response_payload = Limit(responseText, 200000), last_error = accepted ? null : Limit(responseText, 2000) });
            row.State = state; row.Linked = accepted; row.Detail = transaction is null ? Limit(responseText, 1400) : $"Mã giao dịch: {transaction} · {Limit(responseText, 1000)}";
        }
        catch (Exception ex)
        {
            var state = pushStarted ? "Uncertain" : "Failed";
            row.State = state; row.Detail = ex.Message;
            try { await UpdateItemAsync(batchId, item.BatchItemId, new { status = state, xml_sha256 = hash, last_error = Limit(ex.Message, 2000) }); } catch { row.Detail += " (không ghi được trạng thái lên API)"; }
        }
    }

    private async Task UpdateItemAsync(long batchId, long itemId, object body) => _ = await ApiAsync<BatchDto>($"lien-thong/batches/{batchId}/items/{itemId}", HttpMethod.Patch, body, true);
    private async Task<T> ApiAsync<T>(string path, HttpMethod method, object? body, bool batchAuth)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        request.Headers.Add("X-API-Key", _settings.BatchApiKey);
        using var response = await _api.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"API HTTP {(int)response.StatusCode}: {Limit(text, 1500)}", null, response.StatusCode);
        return JsonSerializer.Deserialize<T>(text, JsonOptions) ?? throw new InvalidOperationException("API trả về JSON rỗng.");
    }

    private static string Sign(X509Certificate2 certificate, string payload)
    {
        using var rsa = certificate.GetRSAPrivateKey() ?? throw new CryptographicException("Không truy cập được khóa riêng của chứng thư.");
        return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }
    private static bool Verify(X509Certificate2 certificate, string payload, string signature)
    {
        using var rsa = certificate.GetRSAPublicKey() ?? throw new CryptographicException("Chứng thư không có khóa công khai.");
        return rsa.VerifyData(Encoding.UTF8.GetBytes(payload), Convert.FromBase64String(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }
    private static bool IsGatewayAccepted(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return false;
        if (!root.TryGetProperty("header", out var header) || header.ValueKind != JsonValueKind.Object) return false;
        if (header.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False) return false;
        return header.TryGetProperty("res_code", out var code) && code.ValueKind == JsonValueKind.String &&
            string.Equals(code.GetString(), "CM_SUCCESS", StringComparison.OrdinalIgnoreCase);
    }
    private static bool HasExplicitRejection(JsonElement root) => FindString(root, ["res_code"]) is string code && !string.Equals(code, "CM_SUCCESS", StringComparison.OrdinalIgnoreCase);
    private static string? FindString(JsonElement node, string[] names)
    {
        if (node.ValueKind == JsonValueKind.Object)
            foreach (var property in node.EnumerateObject())
            {
                if (names.Contains(property.Name, StringComparer.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString();
                var nested = FindString(property.Value, names); if (nested is not null) return nested;
            }
        if (node.ValueKind == JsonValueKind.Array)
            foreach (var child in node.EnumerateArray()) { var nested = FindString(child, names); if (nested is not null) return nested; }
        return null;
    }
    private static (int Missing, long Numeric, string Text) SortShs(string? shs) => long.TryParse((shs ?? "").Trim(), out var number) ? (0, number, shs ?? "") : (1, long.MaxValue, shs ?? "");
    private void UpdateSendEnabled() => _send.Enabled = !_busy && _certificates.SelectedItem is CertificateChoice && _rows.Any(row => row.Selected && row.Ready && !row.Linked);
    private void SetBusy(bool busy, string? message = null) { _busy = busy; _load.Enabled = !busy; if (message is not null) SetStatus(message); UpdateSendEnabled(); }
    private void SetStatus(string message) => _status.Text = message;
    private static string Limit(string value, int maximum) => value.Length <= maximum ? value : value[..maximum];

    private sealed class CertificateChoice(X509Certificate2 certificate)
    {
        public X509Certificate2 Certificate { get; } = certificate;
        public override string ToString() => $"{Certificate.Subject} · Serial: {Certificate.SerialNumber} · Hết hạn: {Certificate.NotAfter:dd/MM/yyyy}";
    }
    private sealed class Row { public int Sequence { get; set; } public bool Selected { get; set; } public long ExamId { get; set; } public string PatientName { get; set; } = ""; public string Shs { get; set; } = ""; public string ExamCode { get; set; } = ""; public bool Ready { get; set; } public bool Linked { get; set; } public string ReadinessText { get; set; } = ""; public string State { get; set; } = "Chưa chạy"; public string Detail { get; set; } = ""; }
    private sealed class CompanyDto { [JsonPropertyName("company_id")] public long CompanyId { get; set; } [JsonPropertyName("name")] public string Name { get; set; } = ""; }
    private sealed class CampaignDto { [JsonPropertyName("campaign_id")] public long CampaignId { get; set; } [JsonPropertyName("campaign_name")] public string CampaignName { get; set; } = ""; }
    private sealed class ReadinessErrorDto { [JsonPropertyName("field_name")] public string FieldName { get; set; } = ""; }
    private sealed class ExamDto { [JsonPropertyName("exam_id")] public long ExamId { get; set; } [JsonPropertyName("exam_code")] public string ExamCode { get; set; } = ""; [JsonPropertyName("patient_name")] public string PatientName { get; set; } = ""; [JsonPropertyName("shs")] public string? Shs { get; set; } [JsonPropertyName("ready")] public bool Ready { get; set; } [JsonPropertyName("lien_thong_status")] public string? LienThongStatus { get; set; } [JsonPropertyName("readiness_errors")] public List<ReadinessErrorDto>? ReadinessErrors { get; set; } }
    private sealed class JsonPreviewDto { [JsonPropertyName("ready")] public bool Ready { get; set; } [JsonPropertyName("payload")] public JsonElement Payload { get; set; } }
    private sealed class BatchItemDto { [JsonPropertyName("batch_item_id")] public long BatchItemId { get; set; } [JsonPropertyName("exam_id")] public long ExamId { get; set; } [JsonPropertyName("status")] public string Status { get; set; } = ""; }
    private sealed class BatchDto { [JsonPropertyName("batch_id")] public long BatchId { get; set; } [JsonPropertyName("items")] public List<BatchItemDto> Items { get; set; } = []; }
}





