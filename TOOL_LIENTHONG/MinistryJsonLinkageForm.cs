using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KskLienthong;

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
    private readonly Button _send = new() { Text = "Ký và đẩy thử 1 hồ sơ", AutoSize = true, Enabled = false };
    private readonly Button _audit = new() { Text = "Kiểm tra trạng thái BYT", AutoSize = true };
    private readonly Button _openLogs = new() { Text = "Mở thư mục log", AutoSize = true };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly BindingList<Row> _rows = [];
    private readonly List<X509Certificate2> _ownedCertificates = [];
    private readonly Label _status = new() { AutoSize = true, Text = "Chọn đơn vị và đợt khám; xem JSON và điều kiện dữ liệu trước khi ký/gửi BYT." };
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
        certificates.Controls.Add(new Label { Text = "USB Token ký thử hồ sơ", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });
        certificates.Controls.Add(_certificates);
        certificates.Controls.Add(new Label { Text = "Checksum dùng cặp khóa RSA BYT cấp trong Cấu hình API.", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6) };
        var selectReady = new Button { Text = "Chọn hồ sơ đủ điều kiện", AutoSize = true };
        var clear = new Button { Text = "Bỏ chọn", AutoSize = true };
        var preview = new Button { Text = "Xem JSON hồ sơ đang chọn", AutoSize = true };
        var exportExcel = new Button { Text = "Xuất Excel mẫu BYT", AutoSize = true };
        var editIndicators = new Button { Text = "Cập nhật chỉ số CLS", AutoSize = true };
        var editArrival = new Button { Text = "Nhập giờ đến khám", AutoSize = true };
        var testToken = new Button { Text = "Kiểm tra USB Token", AutoSize = true };
        var testAudit = new Button { Text = "Kiểm tra giao dịch thử", AutoSize = true };
        actions.Controls.Add(selectReady); actions.Controls.Add(clear); actions.Controls.Add(_send); actions.Controls.Add(_audit); actions.Controls.Add(preview); actions.Controls.Add(editIndicators); actions.Controls.Add(editArrival); actions.Controls.Add(_openLogs);
        actions.Controls.Add(testToken);
        actions.Controls.Add(testAudit);
        actions.Controls.Add(exportExcel);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(filters, 0, 0); layout.Controls.Add(certificates, 0, 1); layout.Controls.Add(_grid, 0, 2); layout.Controls.Add(actions, 0, 3); layout.Controls.Add(_status, 0, 4);
        Controls.Add(layout);

        _companies.SelectedIndexChanged += async (_, _) => await LoadCampaignsAsync();
        _load.Click += async (_, _) => await LoadExamsAsync();
        selectReady.Click += (_, _) => { foreach (var row in _rows) row.Selected = row.CanSend; _grid.Refresh(); UpdateSendEnabled(); };
        clear.Click += (_, _) => { foreach (var row in _rows) row.Selected = false; _grid.Refresh(); UpdateSendEnabled(); };
        preview.Click += async (_, _) => await ShowJsonPreviewAsync();
        exportExcel.Click += async (_, _) => await ExportExcelAsync();
        testToken.Click += (_, _) => TestSelectedToken();
        testAudit.Click += async (_, _) => await TestAuditAsync();
        editArrival.Click += async (_, _) => await EditArrivalTimeAsync();
        editIndicators.Click += async (_, _) =>
        {
            if (_grid.CurrentRow?.DataBoundItem is not Row row)
            {
                MessageBox.Show(this, "Chọn một hồ sơ trước khi cập nhật chỉ số CLS.", "Chưa chọn hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var editor = new ClsIndicatorsForm(_settings, row.ExamId, row.ExamCode);
            editor.ShowDialog(this);
            await LoadExamsAsync();
        };
        _send.Click += async (_, _) =>
        {
            var selected = _rows.Where(item => item.Selected).ToList();
            if (selected.Count != 1)
            {
                MessageBox.Show(this, "Chỉ chọn một hồ sơ để gửi thử.", "Chọn hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var selectedRow = _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(item => ReferenceEquals(item.DataBoundItem, selected[0]));
            if (selectedRow is not null) _grid.CurrentCell = selectedRow.Cells[0];
            await TestPushAsync();
        };
        _audit.Click += async (_, _) => await AuditSelectedAsync();
        _openLogs.Click += (_, _) => OpenLogDirectory();
        _certificates.SelectedIndexChanged += (_, _) => { SaveCertificatePreference(); UpdateSendEnabled(); };
        _grid.CellValueChanged += (_, _) => UpdateSendEnabled();
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        Load += async (_, _) => { EnsureLogDirectory(); await LoadCertificatesAsync(); await LoadCompaniesAsync(); };
        FormClosed += (_, _) => { _api.Dispose(); _gateway.Dispose(); foreach (var certificate in _ownedCertificates) certificate.Dispose(); };
    }

    private void ConfigureGrid()
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.Sequence), HeaderText = "STT", Width = 48, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(Row.Selected), HeaderText = "Chọn", Width = 50 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Row.ExamId), HeaderText = "ExamId", Width = 78, ReadOnly = true });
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
            var companies = await ApiAsync<List<CompanyDto>>("companies?limit=500", HttpMethod.Get, null, false);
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
            await EnsureJsonBackendAsync();
            var dateFilter = _examDate.Checked ? "&exam_date=" + Uri.EscapeDataString(_examDate.Value.ToString("yyyy-MM-dd")) : "";
            var exams = await ApiAsync<List<ExamDto>>($"exam-campaigns/{campaign.CampaignId}/exams?company_id={company.CompanyId}{dateFilter}", HttpMethod.Get, null, false);
            _rows.Clear();
            var sequence = 0;
            foreach (var exam in exams.OrderBy(item => SortShs(item.Shs).Missing).ThenBy(item => SortShs(item.Shs).Numeric).ThenBy(item => SortShs(item.Shs).Text, StringComparer.OrdinalIgnoreCase))
            {
                var errors = exam.JsonReadinessErrors?.Select(item => item.FieldName).ToArray() ?? [];
                _rows.Add(new Row { Sequence = ++sequence, ExamId = exam.ExamId, PatientName = exam.PatientName, Shs = exam.Shs ?? "", ExamCode = exam.ExamCode,
                    ExamDate = exam.ExamDate, Ready = exam.JsonReady, Linked = exam.JsonLinked,
                    ReadinessText = exam.JsonReady ? "Đủ điều kiện" : "Thiếu dữ liệu", State = exam.JsonLienThongStatus ?? "Chưa chạy",
                    Detail = exam.JsonReady ? "" : string.Join(", ", errors) });
            }
            SetStatus($"Đã tải {_rows.Count} hồ sơ. Xem JSON và cảnh báo trước khi chọn ký/gửi. Bản tin được tiếp nhận cần kiểm tra trạng thái đồng bộ.");
        }
        catch (Exception ex) { SetStatus("Không tải được hồ sơ: " + ex.Message); }
        finally { SetBusy(false); }
    }

    private Task LoadCertificatesAsync()
    {
        foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            try
            {
                using var store = new X509Store(StoreName.My, location);
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                foreach (var original in store.Certificates)
                {
                    try
                    {
                        using var rsa = original.GetRSAPublicKey();
                        if (rsa is null || !original.HasPrivateKey || original.NotBefore > DateTime.Now || original.NotAfter < DateTime.Now) continue;
                        var copy = new X509Certificate2(original);
                        _ownedCertificates.Add(copy);
                        _certificates.Items.Add(new CertificateChoice(copy, location));
                    }
                    catch (CryptographicException) { }
                }
            }
            catch (CryptographicException) { }
            catch (UnauthorizedAccessException) { }
        }
        var preferred = ReadCertificatePreference();
        var preferredIndex = -1;
        if (!string.IsNullOrWhiteSpace(preferred))
            for (var i = 0; i < _certificates.Items.Count; i++)
                if (_certificates.Items[i] is CertificateChoice choice && string.Equals(choice.Certificate.Thumbprint, preferred, StringComparison.OrdinalIgnoreCase)) { preferredIndex = i; break; }
        if (preferredIndex >= 0) { _certificates.SelectedIndex = preferredIndex; SetStatus("Đã chọn chứng thư USB Token đã lưu để ký thử hồ sơ."); }
        else if (_certificates.Items.Count == 1) _certificates.SelectedIndex = 0;
        else if (_certificates.Items.Count > 1)
            SetStatus($"Có {_certificates.Items.Count} chứng thư RSA. Chọn USB Token phòng khám để ký thử hai trường hồ sơ.");
        else SetStatus("Không tìm thấy USB Token hợp lệ có khóa riêng; cần cắm token để ký thử hồ sơ.");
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
            var (trialPayload, clsWarnings) = await BuildTrialPayloadAsync(preview.Payload, row.ExamId);
            var dialog = new Form { Text = $"JSON gửi thử - {row.PatientName}", Width = 1000, Height = 720, StartPosition = FormStartPosition.CenterParent };
            var output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, ReadOnly = true, WordWrap = false, Font = new Font("Consolas", 10), Text = trialPayload.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) };
            var notes = new List<string>();
            notes.Add("Bản xem trước chưa ký: gửi chi tiết 5 chỉ số sinh hóa, X-quang tim phổi và điện tim khi có kết quả; CLS khác gửi kết luận tổng hợp.");
            notes.AddRange(clsWarnings);
            notes.AddRange(preview.Warnings.Where(w => !w.Contains("mã dịch vụ/mã chỉ số", StringComparison.OrdinalIgnoreCase)));
            notes.AddRange(preview.ReadinessErrors.Where(IsTrialRelevantIssue).Select(issue => $"{issue.FieldName}: {issue.Message}"));
            notes.Add("Trạng thái đủ điều kiện gửi thông thường vẫn theo API; bản thử có quy trình gửi và đối soát riêng.");
            var summary = new TextBox { Dock = DockStyle.Top, Height = 110, Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true,
                Text = notes.Count == 0 ? "Không có cảnh báo từ API." : string.Join(Environment.NewLine, notes.Distinct()) };
            dialog.Controls.Add(output); dialog.Controls.Add(summary); dialog.ShowDialog(this); dialog.Dispose();
        }
        catch (Exception ex) { MessageBox.Show(this, "Không tạo được JSON: " + ex.Message, "Lỗi JSON", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task ExportExcelAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Row row || _campaigns.SelectedItem is not CampaignDto campaign)
        {
            MessageBox.Show(this, "Chọn một hồ sơ trong danh sách trước.", "Xuất Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var template = Path.Combine(AppContext.BaseDirectory, "Mau_Import_KSK_Tren18.xlsm");
        if (!File.Exists(template)) { MessageBox.Show(this, "Không tìm thấy mẫu Excel đi kèm tool.", "Xuất Excel", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        using var dialog = new SaveFileDialog { Filter = "Excel có macro (*.xlsm)|*.xlsm", FileName = $"KSK_BYT_{row.ExamId}.xlsm", AddExtension = true, DefaultExt = "xlsm" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            SetBusy(true, "Đang xuất Excel theo mẫu BYT…");
            var preview = await ApiAsync<JsonPreviewDto>($"exams/{row.ExamId}/lien-thong/json-preview?campaign_id={campaign.CampaignId}", HttpMethod.Get, null, false);
            var count = BytExcelExporter.Export(template, dialog.FileName, preview.Payload);
            SetStatus($"Đã xuất {count} trường vào {dialog.FileName}. Kiểm tra các trường còn trống trước khi import.");
            MessageBox.Show(this, $"Đã xuất {count} trường. Kiểm tra các cột còn trống, loại hình khám và sheet CLS trước khi import.\n\n{dialog.FileName}", "Xuất Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, "Không xuất được Excel: " + ex.Message, "Xuất Excel", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { SetBusy(false); }
    }

    private static bool IsTrialRelevantIssue(ReadinessErrorDto issue) =>
        issue.FieldCode is not "CKS_NGUOI_KET_LUAN" and not "CKS_BENH_VIEN" &&
        !issue.FieldCode.StartsWith("MA_DICH_VU_", StringComparison.Ordinal) &&
        !issue.FieldCode.StartsWith("MA_CHI_SO_", StringComparison.Ordinal) &&
        !issue.FieldCode.StartsWith("CLS_INDICATORS_", StringComparison.Ordinal);

    private async Task<(JsonNode Root, List<string> Warnings)> BuildTrialPayloadAsync(JsonElement payload, long examId)
    {
        var root = BuildTrialPayload(payload);
        var exam = await ApiAsync<JsonElement>($"exams/{examId}/cls-indicators", HttpMethod.Get, null, false);
        var mappings = await ApiAsync<JsonElement>("cls/mappings", HttpMethod.Get, null, false);
        return (root, MinistryGatewayProtocol.AddBiochemistryDetails(root, exam, mappings));
    }

    private static JsonNode BuildTrialPayload(JsonElement payload)
    {
        var root = JsonNode.Parse(payload.GetRawText()) ?? throw new InvalidOperationException("JSON hồ sơ rỗng.");
        MinistryGatewayProtocol.EnsureAdultExamType(root);
        var signatures = root["khamsuckhoe"]?["chukydonvi"] as JsonObject ?? throw new InvalidOperationException("JSON thiếu chukydonvi.");
        signatures.Remove("cks_nguoi_ket_luan"); signatures.Remove("cks_benh_vien");
        var files = root["khamsuckhoe"]?["thongtinhoso"]?["danhsachhoso"]?["hoso"]?["filehoso"] as JsonArray;
        var labFile = files?.OfType<JsonObject>().FirstOrDefault(x => x["loaihoso"]?.GetValue<string>() == "XML11");
        var labs = labFile?["noidungfile"]?["kham_can_lam_sang"] as JsonArray;
        if (labs is not null)
        {
            var summaries = new JsonArray();
            foreach (var lab in labs.OfType<JsonObject>())
            {
                var textValue = lab["ket_luan"]?.ToString()?.Trim();
                var value = lab["gia_tri"]?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(textValue) && !string.IsNullOrWhiteSpace(value) && !Regex.IsMatch(value, @"\d")) textValue = value;
                if (string.IsNullOrWhiteSpace(textValue)) continue;
                summaries.Add(new JsonObject { ["ma_dich_vu"] = "", ["ma_chi_so"] = "", ["gia_tri"] = "", ["don_vi_do"] = "",
                    ["mo_ta"] = lab["mo_ta"]?.ToString() ?? "", ["ket_luan"] = textValue, ["ckdt_ket_qua_cls"] = "" });
            }
            labFile!["noidungfile"]!["kham_can_lam_sang"] = summaries;
        }
        return root;
    }

    private async Task EditArrivalTimeAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Row row)
        {
            MessageBox.Show(this, "Chọn một hồ sơ trước khi nhập giờ đến khám.", "Chưa chọn hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialog = new Form { Text = $"Thời điểm đến khám - {row.ExamCode}", Width = 470, Height = 200,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false };
        var guidance = new Label { Dock = DockStyle.Top, Height = 48,
            Text = "Nhập giờ/phút đến khám theo yyyyMMddHHmm.\nNếu chỉ có ngày, JSON dùng 00:00 theo cấu hình." };
        var value = new TextBox { Dock = DockStyle.Top, MaxLength = 12, Font = new Font("Consolas", 12),
            Text = row.ExamDate?.ToString(row.ExamDate.Value.TimeOfDay == TimeSpan.Zero ? "yyyyMMdd" : "yyyyMMddHHmm") ?? "" };
        var save = new Button { Text = "Lưu thời điểm", Dock = DockStyle.Bottom, DialogResult = DialogResult.OK };
        dialog.Controls.Add(save); dialog.Controls.Add(value); dialog.Controls.Add(guidance);
        dialog.AcceptButton = save;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var raw = value.Text.Trim();
        if (raw.Length != 12 || !DateTime.TryParseExact(raw, "yyyyMMddHHmm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var arrival) ||
            row.ExamDate is DateTime examDate && arrival.Date != examDate.Date)
        {
            MessageBox.Show(this, "Cần nhập thời điểm hợp lệ gồm 12 chữ số và cùng ngày với ngày khám của hồ sơ.",
                "Thời điểm không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            _ = await ApiAsync<JsonElement>($"exams/{row.ExamId}/lien-thong/fields", HttpMethod.Put,
                new[] { new { field_code = "NGAY_VAO", field_value = raw } }, true);
            await LoadExamsAsync();
            SetStatus($"Đã lưu giờ đến khám thực tế cho hồ sơ {row.ExamCode}. Xem lại JSON và điều kiện ký gửi.");
        }
        catch (Exception ex) { MessageBox.Show(this, "Không lưu được thời điểm đến khám: " + ex.Message, "Lỗi API", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task SendSelectedAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.BatchApiKey) || string.IsNullOrWhiteSpace(_settings.MinistryUsername) || string.IsNullOrWhiteSpace(_settings.MinistryPassword) || string.IsNullOrWhiteSpace(_settings.MinistrySenderId) || string.IsNullOrWhiteSpace(_settings.MinistryReceiverId))
        {
            MessageBox.Show(this, "Cần nhập Batch API key, Agent account, mật khẩu Agent, Sender ID và Receiver ID tại Cấu hình API.", "Thiếu cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Warning); return;
        }
        if (_companies.SelectedItem is not CompanyDto company || _campaigns.SelectedItem is not CampaignDto campaign || _certificates.SelectedItem is not CertificateChoice certificate) return;
        var selected = _rows.Where(row => row.Selected && row.CanSend).ToList();
        if (selected.Count == 0) { MessageBox.Show(this, "Hãy chọn ít nhất một hồ sơ đủ điều kiện.", "Chưa chọn hồ sơ", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        try
        {
            if (selected.Any(row => ReadTrial(row.ExamId) is TrialRecord trial && trial.State is not "Rejected"))
            {
                MessageBox.Show(this, "Có hồ sơ đã gửi thử và chưa được xác nhận từ chối. Đối soát giao dịch thử trước khi gửi lại.", "Cần đối soát", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        catch (Exception ex) { MessageBox.Show(this, "Không đọc được nhật ký gửi thử: " + ex.Message, "Cần đối soát", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        if (MessageBox.Show(this, $"Ký và đẩy {selected.Count} hồ sơ JSON lên cổng {_settings.MinistryGatewayUrl}?", "Xác nhận đẩy dữ liệu", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        SetBusy(true, "Đang xác thực Agent Account với cổng BYT…");
        try
        {
            await EnsureJsonBackendAsync(requireSafeSigning: true);
            var login = await LoginAsync();
            var batch = await ApiAsync<BatchDto>("lien-thong/batches", HttpMethod.Post, new { company_id = company.CompanyId, campaign_id = campaign.CampaignId, exam_ids = selected.Select(row => row.ExamId).ToArray(), channel = "BYT_JSON" }, true);
            var items = batch.Items.ToDictionary(item => item.ExamId);
            foreach (var row in selected)
            {
                if (items.TryGetValue(row.ExamId, out var item) && item.Status != "NotReady")
                    await SendOneAsync(login, batch.BatchId, item, row, certificate.Certificate, campaign.CampaignId);
                _grid.Refresh();
            }
            SetStatus($"Đã hoàn tất batch #{batch.BatchId}. Kiểm tra phản hồi từng hồ sơ.");
        }
        catch (Exception ex) { SetStatus("Không thể đẩy dữ liệu: " + ex.Message); }
        finally { SetBusy(false); _grid.Refresh(); }
    }

    private sealed class TrialRecord
    {
        public long ExamId { get; set; }
        public string Gateway { get; set; } = "";
        public string MessageId { get; set; } = "";
        public string? TransactionId { get; set; }
        public string State { get; set; } = "Sending";
        public string? ResponseCode { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; }
    }

    private static string TrialPath(long examId) => Path.Combine(LogDirectory, $"byt-trial-{examId}.json");
    private static void SaveTrial(TrialRecord record)
    {
        Directory.CreateDirectory(LogDirectory);
        record.UpdatedUtc = DateTimeOffset.UtcNow;
        var path = TrialPath(record.ExamId);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(record, JsonOptions), Encoding.UTF8);
        File.Move(temporary, path, true);
    }
    private static TrialRecord? ReadTrial(long examId) => File.Exists(TrialPath(examId))
        ? JsonSerializer.Deserialize<TrialRecord>(File.ReadAllText(TrialPath(examId)), JsonOptions) : null;

    private static void ArchivePreviousTrial(long examId)
    {
        var current = TrialPath(examId);
        if (!File.Exists(current)) return;
        var archive = Path.Combine(LogDirectory, $"byt-trial-{examId}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}.json");
        File.Copy(current, archive, false);
    }

    private async Task TestPushAsync()
    {
        if (_busy || _grid.CurrentRow?.DataBoundItem is not Row row ||
            _campaigns.SelectedItem is not CampaignDto campaign || _certificates.SelectedItem is not CertificateChoice certificate)
        {
            MessageBox.Show(this, "Chọn một hồ sơ, đợt khám và chứng thư USB Token.", "Gửi thử", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        TrialRecord? trial = null;
        var started = false;
        try
        {
            var preview = await ApiAsync<JsonPreviewDto>($"exams/{row.ExamId}/lien-thong/json-preview?campaign_id={campaign.CampaignId}", HttpMethod.Get, null, false);
            var (root, clsWarnings) = await BuildTrialPayloadAsync(preview.Payload, row.ExamId);
            var remaining = preview.ReadinessErrors.Where(IsTrialRelevantIssue)
                .Select(x => x.FieldName).Distinct().Take(10);
            var confirm = $"Gửi thử hồ sơ {row.ExamCode} tới {_settings.MinistryGatewayUrl}?\n\nCả hai trường chữ ký hồ sơ sẽ ký thử bằng cùng chứng thư phòng khám, không phải chứng thư cá nhân bác sĩ. Đây là chữ ký RSA/Base64 theo luồng thử, chưa được BYT xác nhận định dạng. Cổng có thể tiếp nhận hồ sơ thật.\nCảnh báo còn lại: {string.Join(", ", remaining)}\n{string.Join("\n", clsWarnings)}";
            if (MessageBox.Show(this, confirm, "Xác nhận gửi thử", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            SetBusy(true, "Đang ký và gửi thử một hồ sơ…");
            MinistryGatewayProtocol.SignTrialDocument(root, certificate.Certificate, JsonOptions);
            var login = await LoginAsync();
            var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(root.ToJsonString(JsonOptions)));
            var header = new { version = login.Version, sender_id = _settings.MinistrySenderId, receiver_id = _settings.MinistryReceiverId,
                txn_type = "sync_checkup", msg_type = "101", data_type = "json/base64", send_datetime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), msg_id = NewMessageId() };
            var signingText = MinistryGatewayProtocol.ChecksumText(header, data);
            var signature = SignChecksum(signingText);
            trial = new TrialRecord { ExamId = row.ExamId, Gateway = _settings.MinistryGatewayUrl.TrimEnd('/'), MessageId = header.msg_id };
            ArchivePreviousTrial(row.ExamId);
            SaveTrial(trial);
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/platform/data-sync/push") { Content = new StringContent(JsonSerializer.Serialize(new { header, data, signature }, JsonOptions), Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
            request.Headers.Add("service-type", "100");
            started = true;
            using var response = await _gateway.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            using var result = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            trial.ResponseCode = FindString(result.RootElement, ["res_code"]);
            var responseMessage = FindString(result.RootElement, ["res_msg"]);
            trial.TransactionId = FindString(result.RootElement, ["txn_id"]);
            trial.State = response.IsSuccessStatusCode && IsGatewayAccepted(result.RootElement) && !string.IsNullOrWhiteSpace(trial.TransactionId)
                ? "Accepted" : ((int)response.StatusCode < 500 && HasExplicitRejection(result.RootElement) ? "Rejected" : "Uncertain");
            SaveTrial(trial);
            row.State = trial.State; row.Detail = $"Gửi thử HTTP {(int)response.StatusCode}; BYT: {trial.ResponseCode ?? "không rõ"}; giao dịch: {trial.TransactionId ?? "chưa có"}. {responseMessage}";
            SetStatus(row.Detail + " Nếu có giao dịch, bấm Kiểm tra giao dịch thử.");
            MessageBox.Show(this, row.Detail, "Phản hồi BYT", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            if (trial is not null && started) { trial.State = "Uncertain"; try { SaveTrial(trial); } catch { } }
            var message = started ? "Chưa rõ kết quả gửi; cần đối soát trước khi gửi lại. " : "Chưa gửi được. ";
            SetStatus(message + ex.Message);
            MessageBox.Show(this, message + ex.Message, "Gửi thử", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { SetBusy(false); _grid.Refresh(); }
    }

    private async Task TestAuditAsync()
    {
        if (_busy || _grid.CurrentRow?.DataBoundItem is not Row row) return;
        try
        {
            var trial = ReadTrial(row.ExamId) ?? throw new InvalidOperationException("Chưa có giao dịch thử trên máy này.");
            if (trial.Gateway != _settings.MinistryGatewayUrl.TrimEnd('/')) throw new InvalidOperationException("Cổng hiện tại khác cổng đã gửi thử.");
            if (string.IsNullOrWhiteSpace(trial.TransactionId)) throw new InvalidOperationException("Chưa có mã giao dịch; liên hệ BYT đối soát bằng mã bản tin " + trial.MessageId);
            SetBusy(true, "Đang kiểm tra giao dịch thử…");
            var login = await LoginAsync();
            var header = new { version = login.Version, sender_id = _settings.MinistrySenderId, receiver_id = _settings.MinistryReceiverId,
                txn_id = trial.TransactionId, txn_type = "sync_checkup", msg_id = NewMessageId(), msg_type = "901", send_datetime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
            const string data = "";
            var toSign = MinistryGatewayProtocol.ChecksumText(header, data);
            var signature = SignChecksum(toSign);
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/platform/audit/status") { Content = new StringContent(JsonSerializer.Serialize(new { header, data, signature }, JsonOptions), Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.Token); request.Headers.Add("service-type", "900");
            using var response = await _gateway.SendAsync(request);
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var code = FindString(result.RootElement, ["res_code"]); var dataState = FindString(result.RootElement, ["data_state"]);
            var responseMessage = FindString(result.RootElement, ["res_msg", "etl_message"]);
            var state = response.IsSuccessStatusCode ? MinistryGatewayProtocol.MapAuditState(code, dataState) : "Uncertain";
            trial.State = state; trial.ResponseCode = code; SaveTrial(trial);
            row.State = state; row.Detail = $"Giao dịch thử: {trial.TransactionId}; mã {code ?? "không rõ"}; trạng thái {dataState ?? "chưa có"} ({state}). {responseMessage}";
            SetStatus(row.Detail); MessageBox.Show(this, row.Detail, "Trạng thái BYT", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Kiểm tra giao dịch thử", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { SetBusy(false); _grid.Refresh(); }
    }

    private async Task<GatewayLogin> LoginAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/login") { Content = new StringContent(JsonSerializer.Serialize(new { username = _settings.MinistryUsername, password = _settings.MinistryPassword }), Encoding.UTF8, "application/json") };
        using var response = await _gateway.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Đăng nhập cổng BYT lỗi HTTP {(int)response.StatusCode}.", null, response.StatusCode);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (!root.TryGetProperty("header", out var header) || header.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Cổng BYT không trả header xác thực.");
        if (header.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
            throw new InvalidOperationException("Đăng nhập cổng BYT bị từ chối: " + (FindString(header, ["res_code", "res_msg"]) ?? "không rõ mã lỗi"));
        var token = FindString(root, ["token"]);
        var version = FindString(header, ["version"]);
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException("Cổng BYT không trả token hoặc phiên bản giao thức.");
        return new GatewayLogin(token, version);
    }

    private async Task SendOneAsync(GatewayLogin login, long batchId, BatchItemDto item, Row row, X509Certificate2 certificate, long campaignId)
    {
        string? hash = null;
        string? messageId = null;
        string? transactionId = null;
        var pushStarted = false;
        var acceptedRecorded = false;
        try
        {
            row.State = "Tạo JSON"; row.Detail = "Đang lấy JSON từ API…"; _grid.Refresh();
            var preview = await ApiAsync<JsonPreviewDto>($"exams/{row.ExamId}/lien-thong/json-preview?campaign_id={campaignId}", HttpMethod.Get, null, false);
            if (!preview.Ready) throw new InvalidOperationException("Hồ sơ chưa đủ điều kiện JSON: " + string.Join("; ", preview.ReadinessErrors.Select(issue => issue.FieldName)));
            var rawJson = JsonSerializer.Serialize(preview.Payload, JsonOptions);
            hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawJson)));
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Signing", xml_sha256 = hash, last_error = (string?)null });
            AppendStatusLog(batchId, item.BatchItemId, row.ExamId, "Signing", null, null, null);

            var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(rawJson));
            var header = new { version = login.Version, sender_id = _settings.MinistrySenderId, receiver_id = _settings.MinistryReceiverId, txn_type = "sync_checkup", msg_id = NewMessageId(), msg_type = "101", data_type = "json/base64", send_datetime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
            messageId = header.msg_id;
            var signingText = MinistryGatewayProtocol.ChecksumText(header, data);
            row.State = "Ký số"; row.Detail = "Đang ký checksum header + dữ liệu JSON bằng khóa RSA…"; _grid.Refresh();
            var signature = SignChecksum(signingText);
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Signed", xml_sha256 = hash, message_id = header.msg_id, last_error = (string?)null });
            AppendStatusLog(batchId, item.BatchItemId, row.ExamId, "Signed", messageId, null, null);

            row.State = "Đang gửi"; row.Detail = "Đang gửi JSON/base64 đến Trục dữ liệu BYT…"; _grid.Refresh();
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Sending", xml_sha256 = hash, message_id = header.msg_id, last_error = (string?)null });
            AppendStatusLog(batchId, item.BatchItemId, row.ExamId, "Sending", messageId, null, null);
            pushStarted = true;
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/platform/data-sync/push") { Content = new StringContent(JsonSerializer.Serialize(new { header, data, signature }, JsonOptions), Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
            request.Headers.Add("service-type", "100");
            using var response = await _gateway.SendAsync(request);
            var responseText = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(responseText) ? "{}" : responseText);
            var code = FindString(document.RootElement, ["res_code"]);
            transactionId = FindString(document.RootElement, ["txn_id"]);
            var dataState = FindString(document.RootElement, ["data_state"]);
            var accepted = response.IsSuccessStatusCode && IsGatewayAccepted(document.RootElement) && !string.IsNullOrWhiteSpace(transactionId);
            var uncertain = !accepted && ((int)response.StatusCode >= 500 || (response.IsSuccessStatusCode && !HasExplicitRejection(document.RootElement)));
            var state = accepted ? MinistryGatewayProtocol.MapAuditState(code, dataState) : uncertain ? "Uncertain" : "Rejected";
            if (accepted && state == "Uncertain") state = "Accepted";
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = state, xml_sha256 = hash, message_id = messageId, transaction_code = transactionId, response_payload = Limit(responseText, 200000), last_error = state is "Rejected" or "Uncertain" ? $"BYT: {code ?? "không rõ mã"}" : null });
            acceptedRecorded = accepted;
            row.State = state; row.Linked = state == "Success"; row.Detail = $"BYT: {code ?? "không rõ mã"}; giao dịch: {transactionId ?? "chưa có"}; trạng thái: {dataState ?? "chưa có"}";
            AppendStatusLog(batchId, item.BatchItemId, row.ExamId, state, messageId, transactionId, code);
            if (accepted && state is "Accepted" or "Processing")
            {
                try { await AuditOneAsync(login, batchId, item.BatchItemId, row, certificate, transactionId!, hash, messageId); }
                catch (Exception auditError)
                {
                    row.Detail += "; chưa kiểm tra lại được: " + auditError.Message;
                    AppendStatusLog(batchId, item.BatchItemId, row.ExamId, "AuditPending", messageId, transactionId, null);
                }
            }
        }
        catch (Exception ex)
        {
            if (acceptedRecorded) { row.Detail += "; kiểm tra trạng thái lại sau: " + ex.Message; return; }
            var state = pushStarted ? "Uncertain" : "Failed";
            row.State = state; row.Detail = ex.Message;
            try { await UpdateItemAsync(batchId, item.BatchItemId, new { status = state, xml_sha256 = hash, message_id = messageId, transaction_code = transactionId, last_error = Limit(ex.Message, 2000) }); } catch { row.Detail += " (không ghi được trạng thái lên API)"; }
            AppendStatusLog(batchId, item.BatchItemId, row.ExamId, state, messageId, transactionId, null);
        }
    }

    private async Task AuditSelectedAsync()
    {
        if (_certificates.SelectedItem is not CertificateChoice certificate)
        {
            MessageBox.Show(this, "Chọn chứng thư RSA đã đăng ký với BYT để ký yêu cầu kiểm tra.", "Thiếu chứng thư", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var selected = _rows.Where(row => row.Selected).ToList();
        if (selected.Count == 0 && _grid.CurrentRow?.DataBoundItem is Row current) selected.Add(current);
        if (selected.Count == 0) return;
        SetBusy(true, "Đang kiểm tra trạng thái đồng bộ BYT…");
        try
        {
            await EnsureJsonBackendAsync();
            var login = await LoginAsync();
            var checkedCount = 0;
            foreach (var row in selected)
            {
                try
                {
                    var history = await ApiAsync<List<BatchItemDto>>($"lien-thong/exams/{row.ExamId}/history", HttpMethod.Get, null, false);
                    var item = history.FirstOrDefault(entry => entry.Status is "Accepted" or "Processing" && !string.IsNullOrWhiteSpace(entry.TransactionCode));
                    if (item is null) { row.Detail = "Không có giao dịch BYT đang chờ kiểm tra."; continue; }
                    checkedCount++;
                    await AuditOneAsync(login, item.BatchId, item.BatchItemId, row, certificate.Certificate,
                                        item.TransactionCode!, item.XmlSha256, item.MessageId);
                }
                catch (Exception ex) { row.Detail = "Kiểm tra BYT lỗi: " + ex.Message; }
                _grid.Refresh();
            }
            SetStatus(checkedCount == 0
                ? "Không có giao dịch BYT đang chờ kiểm tra; chưa có trạng thái đẩy mới để ghi log. Bấm Mở thư mục log để xem đường dẫn."
                : $"Đã kiểm tra {checkedCount} giao dịch. Xem trạng thái từng hồ sơ hoặc bấm Mở thư mục log.");
        }
        catch (Exception ex) { SetStatus("Không kiểm tra được trạng thái BYT: " + ex.Message); }
        finally { SetBusy(false); _grid.Refresh(); }
    }

    private async Task AuditOneAsync(GatewayLogin login, long batchId, long itemId, Row row, X509Certificate2 certificate,
                                     string transactionId, string? hash, string? pushMessageId)
    {
        var header = new { version = login.Version, sender_id = _settings.MinistrySenderId, receiver_id = _settings.MinistryReceiverId,
            txn_id = transactionId, txn_type = "sync_checkup", msg_id = NewMessageId(), msg_type = "901",
            send_datetime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        const string data = "";
        var checksum = MinistryGatewayProtocol.ChecksumText(header, data);
        var signature = SignChecksum(checksum);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/platform/audit/status")
            { Content = new StringContent(JsonSerializer.Serialize(new { header, data, signature }, JsonOptions), Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        request.Headers.Add("service-type", "900");
        using var response = await _gateway.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        var code = FindString(document.RootElement, ["res_code"]);
        var dataState = FindString(document.RootElement, ["data_state"]);
        var state = response.IsSuccessStatusCode ? MinistryGatewayProtocol.MapAuditState(code, dataState) : "Uncertain";
        if (state == "Uncertain")
        {
            row.Detail = $"BYT chưa xác nhận kết quả; mã: {code ?? "không rõ"}. Giao dịch: {transactionId}";
            AppendStatusLog(batchId, itemId, row.ExamId, "AuditPending", pushMessageId, transactionId, code);
            return;
        }
        await UpdateItemAsync(batchId, itemId, new { status = state, xml_sha256 = hash, message_id = pushMessageId,
            transaction_code = transactionId, response_payload = Limit(body, 200000), last_error = state == "Rejected" ? $"BYT: {code ?? "đồng bộ thất bại"}" : null });
        row.State = state; row.Linked = state == "Success";
        row.Detail = $"BYT: {code ?? "không rõ mã"}; trạng thái đồng bộ: {dataState ?? "chưa có"}; giao dịch: {transactionId}";
        AppendStatusLog(batchId, itemId, row.ExamId, state, pushMessageId, transactionId, code);
    }

    private string NewMessageId() => $"{_settings.MinistrySenderId}{DateTimeOffset.Now:yyMMdd}{Guid.NewGuid():N}";

    private static string LogDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KskLienthong", "logs");

    private static string CertificatePreferencePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KskLienthong", "signing-certificate.txt");
    private static string ReadCertificatePreference()
    {
        try { return File.Exists(CertificatePreferencePath) ? File.ReadAllText(CertificatePreferencePath).Trim() : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }
    private void SaveCertificatePreference()
    {
        if (_certificates.SelectedItem is not CertificateChoice choice) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(CertificatePreferencePath)!); File.WriteAllText(CertificatePreferencePath, choice.Certificate.Thumbprint); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("Không lưu được lựa chọn chứng thư; lần sau cần chọn lại."); }
    }

    private void EnsureLogDirectory()
    {
        try { Directory.CreateDirectory(LogDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { SetStatus("Không tạo được thư mục log: " + ex.Message); }
    }

    private void OpenLogDirectory()
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            Process.Start(new ProcessStartInfo { FileName = LogDirectory, UseShellExecute = true });
            SetStatus("Thư mục log: " + LogDirectory + " (file chỉ xuất hiện sau khi có trạng thái ký/gửi hoặc kiểm tra giao dịch).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { SetStatus("Không mở được thư mục log: " + ex.Message); }
    }

    private static void AppendStatusLog(long batchId, long itemId, long examId, string status,
                                        string? messageId, string? transactionId, string? responseCode)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var line = JsonSerializer.Serialize(new { at_utc = DateTimeOffset.UtcNow, channel = "BYT_JSON", batch_id = batchId,
                batch_item_id = itemId, exam_id = examId, status, message_id = messageId, txn_id = transactionId, res_code = responseCode });
            File.AppendAllText(Path.Combine(LogDirectory, $"byt-json-{DateTime.UtcNow:yyyyMMdd}.jsonl"), line + Environment.NewLine, Encoding.UTF8);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private async Task UpdateItemAsync(long batchId, long itemId, object body) => _ = await ApiAsync<BatchDto>($"lien-thong/batches/{batchId}/items/{itemId}", HttpMethod.Patch, body, true);
    private async Task EnsureJsonBackendAsync(bool requireSafeSigning = false)
    {
        try
        {
            var capabilities = await ApiAsync<JsonCapabilitiesDto>("lien-thong/json-capabilities", HttpMethod.Get, null, false);
            if (capabilities.Protocol == "BYT_JSON_3670_V2" && capabilities.BatchChannel && capabilities.AuditStatus)
            {
                if (!requireSafeSigning || (capabilities.PerExamSignatures && capabilities.RejectImageSignatures)) return;
                throw new InvalidOperationException("API PKNK chưa nạp kiểm tra chữ ký số theo từng hồ sơ. Khởi động lại backend trước khi ký/gửi JSON.");
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { }
        throw new InvalidOperationException("API PKNK đang dùng chưa hỗ trợ ký/gửi BYT JSON và nhật ký trạng thái. Cập nhật backend trước khi thử.");
    }
    private async Task<T> ApiAsync<T>(string path, HttpMethod method, object? body, bool batchAuth)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        if (batchAuth) request.Headers.Add("X-KSK-Batch-Key", _settings.BatchApiKey);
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
    private string SignChecksum(string payload)
    {
        if (string.IsNullOrWhiteSpace(_settings.ChecksumPrivateKeyPath) || string.IsNullOrWhiteSpace(_settings.ChecksumPublicKeyPath))
            throw new InvalidOperationException("Cần cấu hình private key và public key checksum của đơn vị trong Cấu hình API.");
        if (!string.Equals(_settings.ChecksumKeyGateway.TrimEnd('/'), _settings.MinistryGatewayUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cặp khóa checksum chưa được xác nhận cho cổng BYT hiện tại. Lưu lại cấu hình sau khi chọn đúng khóa môi trường.");
        using var privateKey = RSA.Create();
        using var publicKey = RSA.Create();
        var privateText = ReadKeyFile(_settings.ChecksumPrivateKeyPath, "private key đơn vị");
        var publicText = ReadKeyFile(_settings.ChecksumPublicKeyPath, "public key đơn vị");
        try { ImportRsaKey(privateKey, privateText, true); }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        { throw new InvalidOperationException("Không đọc được private key RSA. Kiểm tra tệp private/public có bị chọn nhầm, hoặc nội dung khóa chưa đầy đủ."); }
        try { ImportRsaKey(publicKey, publicText, false); }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        { throw new InvalidOperationException("Không đọc được public key RSA. Kiểm tra tệp private/public có bị chọn nhầm, hoặc nội dung khóa chưa đầy đủ."); }
        var bytes = Encoding.UTF8.GetBytes(payload);
        var signature = privateKey.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (!publicKey.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new CryptographicException("Private key và public key checksum của đơn vị không khớp.");
        return Convert.ToBase64String(signature);
    }
    private static string ReadKeyFile(string path, string label)
    {
        if (path.TrimStart().StartsWith("MII", StringComparison.Ordinal) || path.Contains("-----BEGIN", StringComparison.Ordinal) ||
            !Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new InvalidOperationException($"Cấu hình {label} phải là đường dẫn đến tệp. Bấm Chọn file; không dán nội dung khóa vào ô.");
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { throw new InvalidOperationException($"Không đọc được tệp {label}; kiểm tra quyền truy cập và chọn lại tệp."); }
    }
    private static void ImportRsaKey(RSA rsa, string text, bool isPrivate)
    {
        if (text.Contains("-----BEGIN", StringComparison.Ordinal)) { rsa.ImportFromPem(text); return; }
        var raw = Convert.FromBase64String(text.Trim());
        if (isPrivate)
        {
            try { rsa.ImportPkcs8PrivateKey(raw, out _); }
            catch (CryptographicException) { rsa.ImportRSAPrivateKey(raw, out _); }
        }
        else
        {
            try { rsa.ImportSubjectPublicKeyInfo(raw, out _); }
            catch (CryptographicException) { rsa.ImportRSAPublicKey(raw, out _); }
        }
    }
    private void TestSelectedToken()
    {
        if (_certificates.SelectedItem is not CertificateChoice choice)
        {
            MessageBox.Show(this, "Chọn chứng thư cơ sở trước khi kiểm tra.", "Kiểm tra USB Token", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            var challenge = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var signature = Sign(choice.Certificate, challenge);
            if (!Verify(choice.Certificate, challenge, signature))
                throw new CryptographicException("Không xác minh được chữ ký thử.");
            MessageBox.Show(this, "USB Token ký và xác minh dữ liệu thử thành công. Cần xác nhận định dạng chữ ký hồ sơ với BYT trước khi dùng cho CKS_BENH_VIEN.",
                "Kiểm tra USB Token", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không ký thử được: " + ex.Message, "Kiểm tra USB Token", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
            MinistryGatewayProtocol.IsSuccessCode(code.GetString());
    }
    private static bool HasExplicitRejection(JsonElement root) => FindString(root, ["res_code"]) is string code && !MinistryGatewayProtocol.IsSuccessCode(code);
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
    private void UpdateSendEnabled() => _send.Enabled = !_busy && _certificates.SelectedItem is CertificateChoice && _rows.Count(row => row.Selected) == 1;
    private void SetBusy(bool busy, string? message = null) { _busy = busy; _load.Enabled = !busy; _audit.Enabled = !busy; if (message is not null) SetStatus(message); UpdateSendEnabled(); }
    private void SetStatus(string message) => _status.Text = message;
    private static string Limit(string value, int maximum) => value.Length <= maximum ? value : value[..maximum];

    private sealed class CertificateChoice(X509Certificate2 certificate, StoreLocation location)
    {
        public X509Certificate2 Certificate { get; } = certificate;
        public override string ToString() => $"{location}\\My · {Certificate.Subject} · Serial: {Certificate.SerialNumber} · Hết hạn: {Certificate.NotAfter:dd/MM/yyyy}";
    }
    private sealed record GatewayLogin(string Token, string Version);
    private sealed class Row { public int Sequence { get; set; } public bool Selected { get; set; } public long ExamId { get; set; } public string PatientName { get; set; } = ""; public string Shs { get; set; } = ""; public string ExamCode { get; set; } = ""; public DateTime? ExamDate { get; set; } public bool Ready { get; set; } public bool Linked { get; set; } public bool CanSend => Ready && !Linked && (State is "NotSent" or "NotReady" or "Queued" or "Failed" or "Rejected"); public string ReadinessText { get; set; } = ""; public string State { get; set; } = "NotSent"; public string Detail { get; set; } = ""; }
    private sealed class CompanyDto { [JsonPropertyName("company_id")] public long CompanyId { get; set; } [JsonPropertyName("name")] public string Name { get; set; } = ""; }
    private sealed class CampaignDto { [JsonPropertyName("campaign_id")] public long CampaignId { get; set; } [JsonPropertyName("campaign_name")] public string CampaignName { get; set; } = ""; }
    private sealed class ReadinessErrorDto { [JsonPropertyName("field_code")] public string FieldCode { get; set; } = ""; [JsonPropertyName("field_name")] public string FieldName { get; set; } = ""; [JsonPropertyName("message")] public string Message { get; set; } = ""; }
    private sealed class ExamDto { [JsonPropertyName("exam_id")] public long ExamId { get; set; } [JsonPropertyName("exam_code")] public string ExamCode { get; set; } = ""; [JsonPropertyName("exam_date")] public DateTime? ExamDate { get; set; } [JsonPropertyName("patient_name")] public string PatientName { get; set; } = ""; [JsonPropertyName("shs")] public string? Shs { get; set; } [JsonPropertyName("json_ready")] public bool JsonReady { get; set; } [JsonPropertyName("json_lien_thong_status")] public string? JsonLienThongStatus { get; set; } [JsonPropertyName("json_linked")] public bool JsonLinked { get; set; } [JsonPropertyName("json_readiness_errors")] public List<ReadinessErrorDto>? JsonReadinessErrors { get; set; } }
    private sealed class JsonPreviewDto { [JsonPropertyName("ready")] public bool Ready { get; set; } [JsonPropertyName("payload")] public JsonElement Payload { get; set; } [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = []; [JsonPropertyName("readiness_errors")] public List<ReadinessErrorDto> ReadinessErrors { get; set; } = []; }
    private sealed class BatchItemDto { [JsonPropertyName("batch_item_id")] public long BatchItemId { get; set; } [JsonPropertyName("batch_id")] public long BatchId { get; set; } [JsonPropertyName("exam_id")] public long ExamId { get; set; } [JsonPropertyName("status")] public string Status { get; set; } = ""; [JsonPropertyName("xml_sha256")] public string? XmlSha256 { get; set; } [JsonPropertyName("message_id")] public string? MessageId { get; set; } [JsonPropertyName("transaction_code")] public string? TransactionCode { get; set; } }
    private sealed class BatchDto { [JsonPropertyName("batch_id")] public long BatchId { get; set; } [JsonPropertyName("items")] public List<BatchItemDto> Items { get; set; } = []; }
    private sealed class JsonCapabilitiesDto { [JsonPropertyName("protocol")] public string Protocol { get; set; } = ""; [JsonPropertyName("batch_channel")] public bool BatchChannel { get; set; } [JsonPropertyName("audit_status")] public bool AuditStatus { get; set; } [JsonPropertyName("per_exam_signatures")] public bool PerExamSignatures { get; set; } [JsonPropertyName("reject_image_signatures")] public bool RejectImageSignatures { get; set; } }
}
