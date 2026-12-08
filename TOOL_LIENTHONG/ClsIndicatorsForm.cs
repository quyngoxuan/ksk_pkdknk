using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KskLienthong;

internal sealed class ClsIndicatorsForm : Form
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly HashSet<string> PanelTestCodes = ["HEMATOLOGY", "BLOOD_BIOCHEMISTRY", "URINALYSIS"];
    private static readonly Dictionary<string, (string Service, string Indicator)> SingleResultSuggestions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GLUCOSE"] = ("23.0075.1494", "1010103"),
        ["UREA"] = ("23.0166.1494", "1010207"),
        ["AST"] = ("23.0020.1493", "1010023"),
        ["ALT"] = ("23.0019.1493", "1010022"),
    };
    private readonly AppSettings _settings;
    private readonly long _examId;
    private readonly HttpClient _api = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly ComboBox _tests = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly DataGridView _details = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoGenerateColumns = false };
    private readonly TextBox _componentCode = new() { Text = "RESULT", Width = 120 };
    private readonly TextBox _componentName = new() { Width = 270 };
    private readonly TextBox _value = new() { Width = 200 };
    private readonly TextBox _unit = new() { Width = 100 };
    private readonly TextBox _range = new() { Width = 140 };
    private readonly TextBox _conclusion = new() { Width = 360 };
    private readonly TextBox _serviceCode = new() { Width = 160 };
    private readonly TextBox _indicatorCode = new() { Width = 120 };
    private readonly CheckBox _approved = new() { Text = "Đã đối chiếu và xác nhận hai mã BYT", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Text = "Chọn xét nghiệm rồi nhập hoặc sửa chỉ số." };
    private readonly Button _save = new() { Text = "Lưu chỉ số", AutoSize = true };
    private readonly Button _new = new() { Text = "Thêm chỉ số mới", AutoSize = true };
    private readonly Button _delete = new() { Text = "Xóa chỉ số chọn", AutoSize = true };
    private readonly Button _refresh = new() { Text = "Tải lại", AutoSize = true };
    private readonly Button _fetch = new() { Text = "Lấy từ API nguồn", AutoSize = true };
    private readonly List<MappingDto> _mappings = [];
    private bool _busy;

    public ClsIndicatorsForm(AppSettings settings, long examId, string examCode)
    {
        _settings = settings;
        _examId = examId;
        _api.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/");
        Text = $"Cập nhật chỉ số CLS - {examCode}";
        Width = 1120;
        Height = 720;
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterParent;

        _details.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(IndicatorDto.ComponentCode), HeaderText = "Mã chỉ số nội bộ", Width = 150 });
        _details.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(IndicatorDto.ComponentName), HeaderText = "Tên chỉ số", Width = 260 });
        _details.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(IndicatorDto.ResultValue), HeaderText = "Kết quả", Width = 160 });
        _details.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(IndicatorDto.Unit), HeaderText = "Đơn vị", Width = 90 });
        _details.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(IndicatorDto.SourceType), HeaderText = "Nguồn", Width = 85 });
        _details.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(IndicatorDto.UpdatedAt), HeaderText = "Cập nhật", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.Controls.Add(new Label { Text = "Xét nghiệm CLS", AutoSize = true }, 0, 0);
        top.Controls.Add(_tests, 1, 0);

        var editor = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Padding = new Padding(8) };
        AddField(editor, "Mã thành phần", _componentCode);
        AddField(editor, "Tên chỉ số", _componentName);
        AddField(editor, "Giá trị", _value);
        AddField(editor, "Đơn vị", _unit);
        AddField(editor, "Khoảng tham chiếu", _range);
        AddField(editor, "Kết luận", _conclusion);
        AddField(editor, "Mã dịch vụ BYT", _serviceCode);
        var searchService = new Button { Text = "Tra dịch vụ", AutoSize = true };
        editor.Controls.Add(searchService);
        AddField(editor, "Mã chỉ số BYT", _indicatorCode);
        var searchIndicator = new Button { Text = "Tra chỉ số", AutoSize = true };
        editor.Controls.Add(searchIndicator);
        editor.Controls.Add(_approved);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), AutoSize = true };
        actions.Controls.Add(_new); actions.Controls.Add(_save); actions.Controls.Add(_delete); actions.Controls.Add(_refresh); actions.Controls.Add(_fetch);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1, Padding = new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 180));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.Controls.Add(top, 0, 0); layout.Controls.Add(_details, 0, 1);
        layout.Controls.Add(editor, 0, 2); layout.Controls.Add(actions, 0, 3); layout.Controls.Add(_status, 0, 4);
        Controls.Add(layout);

        Shown += async (_, _) => await LoadAsync();
        _tests.SelectedIndexChanged += (_, _) => SelectTest();
        _details.SelectionChanged += (_, _) => SelectIndicator();
        _save.Click += async (_, _) => await SaveAsync();
        _new.Click += (_, _) =>
        {
            if (_tests.SelectedItem is not ParentDto parent) return;
            _details.ClearSelection();
            ClearEditor(parent);
            _componentCode.ReadOnly = false;
            _componentCode.Clear(); _componentName.Clear(); _value.Clear(); _unit.Clear();
            _status.Text = "Nhập mã thành phần nội bộ và giá trị chỉ số mới.";
        };
        _delete.Click += async (_, _) => await DeleteAsync();
        _refresh.Click += async (_, _) => await LoadAsync();
        _fetch.Click += async (_, _) => await ShowSourceStatusAsync();
        searchService.Click += async (_, _) => await SearchCatalogAsync("services", _serviceCode, _componentName.Text);
        searchIndicator.Click += async (_, _) => await SearchCatalogAsync("indicators", _indicatorCode, _componentName.Text);
        FormClosed += (_, _) => _api.Dispose();
    }

    private static void AddField(FlowLayoutPanel panel, string label, TextBox box)
    {
        panel.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        panel.Controls.Add(box);
    }

    private void Busy(bool value, string? message = null)
    {
        _busy = value;
        _new.Enabled = !_busy; _save.Enabled = !_busy; _delete.Enabled = !_busy; _refresh.Enabled = !_busy; _fetch.Enabled = !_busy;
        if (message is not null) _status.Text = message;
    }

    private async Task<T> ApiAsync<T>(string path, HttpMethod method, object? body = null, bool write = false)
    {
        using var request = new HttpRequestMessage(method, path);
        if (write)
        {
            if (string.IsNullOrWhiteSpace(_settings.BatchApiKey)) throw new InvalidOperationException("Cần cấu hình Batch API key trong Cài đặt.");
            request.Headers.Add("X-KSK-Batch-Key", _settings.BatchApiKey);
        }
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        using var response = await _api.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"API HTTP {(int)response.StatusCode}: {raw[..Math.Min(raw.Length, 900)]}");
        return JsonSerializer.Deserialize<T>(raw, JsonOptions) ?? throw new InvalidOperationException("API trả về nội dung rỗng.");
    }

    private async Task LoadAsync()
    {
        Busy(true, "Đang tải kết quả và ánh xạ CLS…");
        try
        {
            var response = await ApiAsync<ExamIndicatorsDto>($"exams/{_examId}/cls-indicators", HttpMethod.Get);
            var maps = await ApiAsync<List<MappingDto>>("cls/mappings", HttpMethod.Get);
            _mappings.Clear(); _mappings.AddRange(maps);
            foreach (var parent in response.Results)
            {
                if (parent.Indicators.Count == 0 && PanelTestCodes.Contains(parent.TestCode))
                    parent.MappingStatus = "Cần tách chỉ số";
                else if (parent.Indicators.Count == 0)
                    parent.MappingStatus = HasApprovedMapping(parent.TestCode, "RESULT") ? "Đã ánh xạ" : "Thiếu mã BYT";
                else
                {
                    var mapped = parent.Indicators.Count(item => HasApprovedMapping(parent.TestCode, item.ComponentCode));
                    parent.MappingStatus = mapped == parent.Indicators.Count ? "Đã ánh xạ" : $"Thiếu mã BYT ({mapped}/{parent.Indicators.Count})";
                }
            }
            _tests.DataSource = null;
            _tests.DataSource = response.Results;
            _tests.DisplayMember = nameof(ParentDto.Display);
            var pending = response.Results.Count(item => item.MappingStatus != "Đã ánh xạ");
            if (pending > 0)
                _tests.SelectedItem = response.Results.First(item => item.MappingStatus != "Đã ánh xạ");
            _status.Text = $"{response.Results.Count} kết quả CLS gốc; {pending} cần xử lý. Mã BYT chỉ dùng sau khi đối chiếu và xác nhận.";
            SelectTest();
        }
        catch (Exception ex) { _status.Text = "Không tải được chỉ số: " + ex.Message; }
        finally { Busy(false); }
    }

    private void SelectTest()
    {
        if (_tests.SelectedItem is not ParentDto parent) { _details.DataSource = null; return; }
        _details.DataSource = null;
        _details.DataSource = parent.Indicators;
        if (parent.Indicators.Count > 0) SelectIndicator();
        else ClearEditor(parent);
    }

    private void ClearEditor(ParentDto parent)
    {
        _componentCode.ReadOnly = false;
        _componentCode.Text = "RESULT";
        _componentName.Text = parent.TestName;
        _value.Text = parent.ResultValue ?? "";
        _unit.Text = parent.Unit ?? "";
        _range.Clear(); _conclusion.Clear(); _serviceCode.Clear(); _indicatorCode.Clear();
        _approved.Checked = false;
        FillMapping(parent.TestCode, "RESULT");
    }

    private void SelectIndicator()
    {
        if (_tests.SelectedItem is not ParentDto parent || _details.CurrentRow?.DataBoundItem is not IndicatorDto item) return;
        _componentCode.ReadOnly = true;
        _componentCode.Text = item.ComponentCode; _componentName.Text = item.ComponentName;
        _value.Text = item.ResultValue ?? ""; _unit.Text = item.Unit ?? "";
        _range.Text = item.ReferenceRange ?? ""; _conclusion.Text = item.Conclusion ?? "";
        _serviceCode.Clear(); _indicatorCode.Clear(); _approved.Checked = false;
        FillMapping(parent.TestCode, item.ComponentCode);
    }

    private void FillMapping(string testCode, string componentCode)
    {
        var map = _mappings.FirstOrDefault(item => item.TestCode == testCode && item.ComponentCode == componentCode);
        if (map is null)
        {
            if (componentCode == "RESULT" && SingleResultSuggestions.TryGetValue(testCode, out var suggestion))
            {
                _serviceCode.Text = suggestion.Service; _indicatorCode.Text = suggestion.Indicator;
                _approved.Checked = false;
                _status.Text = "Mã ứng viên từ danh mục BYT; kiểm tra mẫu xét nghiệm, đơn vị và phương pháp trước khi phê duyệt.";
            }
            return;
        }
        _serviceCode.Text = map.MaDichVu; _indicatorCode.Text = map.MaChiSo; _approved.Checked = map.IsApproved;
    }

    private bool HasApprovedMapping(string testCode, string componentCode) =>
        _mappings.Any(item => item.TestCode == testCode && item.ComponentCode == componentCode && item.IsApproved);

    private async Task SaveAsync()
    {
        if (_busy || _tests.SelectedItem is not ParentDto parent) return;
        var component = _componentCode.Text.Trim().ToUpperInvariant();
        if (component.Length == 0 || _componentName.Text.Trim().Length == 0) { _status.Text = "Cần nhập mã và tên thành phần."; return; }
        if (_approved.Checked && (_serviceCode.Text.Trim().Length == 0 || _indicatorCode.Text.Trim().Length == 0))
        { _status.Text = "Cần nhập đủ hai mã BYT trước khi xác nhận ánh xạ."; return; }
        Busy(true, "Đang lưu chỉ số…");
        try
        {
            if (_serviceCode.Text.Trim().Length > 0 || _indicatorCode.Text.Trim().Length > 0)
            {
                if (_serviceCode.Text.Trim().Length == 0 || _indicatorCode.Text.Trim().Length == 0)
                    throw new InvalidOperationException("Cần nhập cả mã dịch vụ và mã chỉ số BYT.");
                _ = await ApiAsync<JsonElement>($"cls/mappings/{Uri.EscapeDataString(parent.TestCode)}/{Uri.EscapeDataString(component)}",
                    HttpMethod.Put, new { ma_dich_vu = _serviceCode.Text.Trim(), ma_chi_so = _indicatorCode.Text.Trim(),
                        component_name = _componentName.Text.Trim(), is_approved = _approved.Checked }, true);
            }
            _ = await ApiAsync<JsonElement>($"exams/{_examId}/cls-indicators/{parent.ParaclinicalResultId}/{Uri.EscapeDataString(component)}",
                HttpMethod.Put, new { component_name = _componentName.Text.Trim(), result_value = _value.Text.Trim(),
                    unit = _unit.Text.Trim(), reference_range = _range.Text.Trim(), conclusion = _conclusion.Text.Trim() }, true);
            await LoadAsync();
            _status.Text = "Đã lưu chỉ số. Xem lại JSON và điều kiện ký gửi trước khi đẩy.";
        }
        catch (Exception ex) { _status.Text = "Không lưu được chỉ số: " + ex.Message; }
        finally { Busy(false); }
    }

    private async Task DeleteAsync()
    {
        if (_busy || _tests.SelectedItem is not ParentDto parent || _details.CurrentRow?.DataBoundItem is not IndicatorDto item) return;
        if (MessageBox.Show(this, $"Xóa chỉ số {item.ComponentName}?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Busy(true, "Đang xóa chỉ số…");
        try
        {
            _ = await ApiAsync<JsonElement>($"exams/{_examId}/cls-indicators/{parent.ParaclinicalResultId}/{Uri.EscapeDataString(item.ComponentCode)}",
                HttpMethod.Delete, null, true);
            await LoadAsync();
            _status.Text = "Đã xóa chỉ số khỏi hồ sơ. Ánh xạ mã BYT dùng chung vẫn được giữ.";
        }
        catch (Exception ex) { _status.Text = "Không xóa được chỉ số: " + ex.Message; }
        finally { Busy(false); }
    }

    private async Task ShowSourceStatusAsync()
    {
        try
        {
            var capability = await ApiAsync<SourceCapabilityDto>("cls/source-capabilities", HttpMethod.Get);
            MessageBox.Show(this, capability.Message, "API nguồn CLS", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { _status.Text = "Không kiểm tra được API nguồn: " + ex.Message; }
    }

    private async Task SearchCatalogAsync(string kind, TextBox target, string suggested)
    {
        using var dialog = new Form { Text = kind == "services" ? "Tra mã dịch vụ BYT" : "Tra mã chỉ số BYT",
            Width = 800, Height = 520, StartPosition = FormStartPosition.CenterParent };
        var query = new TextBox { Dock = DockStyle.Top, Text = suggested, PlaceholderText = "Nhập mã hoặc tên để tìm" };
        var list = new ListBox { Dock = DockStyle.Fill, DisplayMember = nameof(CatalogDto.Display) };
        var search = new Button { Text = "Tìm", Dock = DockStyle.Top };
        var choose = new Button { Text = "Chọn mã", Dock = DockStyle.Bottom, DialogResult = DialogResult.OK };
        dialog.Controls.Add(list); dialog.Controls.Add(choose); dialog.Controls.Add(search); dialog.Controls.Add(query);
        async Task LoadMatches()
        {
            if (query.Text.Trim().Length < 2) return;
            try
            {
                var rows = await ApiAsync<List<CatalogDto>>($"cls/catalog/{kind}?q={Uri.EscapeDataString(query.Text.Trim())}", HttpMethod.Get);
                list.DataSource = rows;
            }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Lỗi tra cứu", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        search.Click += async (_, _) => await LoadMatches();
        query.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await LoadMatches(); } };
        list.DoubleClick += (_, _) => { if (list.SelectedItem is CatalogDto) dialog.DialogResult = DialogResult.OK; };
        await LoadMatches();
        if (dialog.ShowDialog(this) == DialogResult.OK && list.SelectedItem is CatalogDto selected) target.Text = selected.Code;
    }

    private sealed class ExamIndicatorsDto
    {
        public long ExamId { get; set; }
        public List<ParentDto> Results { get; set; } = [];
    }
    private sealed class ParentDto
    {
        public long ParaclinicalResultId { get; set; }
        public string TestCode { get; set; } = "";
        public string TestName { get; set; } = "";
        public string? ResultValue { get; set; }
        public string? Unit { get; set; }
        public List<IndicatorDto> Indicators { get; set; } = [];
        [JsonIgnore] public string MappingStatus { get; set; } = "";
        [JsonIgnore] public string Display => $"{TestCode} – {TestName} (#{ParaclinicalResultId}) · {MappingStatus}";
    }
    private sealed class IndicatorDto
    {
        public long IndicatorResultId { get; set; }
        public string ComponentCode { get; set; } = "";
        public string ComponentName { get; set; } = "";
        public string? ResultValue { get; set; }
        public string? Unit { get; set; }
        public string? ReferenceRange { get; set; }
        public string? Conclusion { get; set; }
        public string? SourceType { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
    private sealed class MappingDto
    {
        public string TestCode { get; set; } = "";
        public string ComponentCode { get; set; } = "";
        public string MaDichVu { get; set; } = "";
        public string MaChiSo { get; set; } = "";
        public bool IsApproved { get; set; }
    }
    private sealed class CatalogDto
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        [JsonIgnore] public string Display => $"{Code} – {Name}";
    }
    private sealed class SourceCapabilityDto
    {
        public string Message { get; set; } = "";
    }
}
