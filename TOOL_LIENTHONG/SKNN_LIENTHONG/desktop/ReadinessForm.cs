using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SknnLienthong;

internal sealed class ReadinessForm : Form
{
    private readonly AppSettings _settings;
    private readonly string _channel;
    private readonly ReadinessApi _api;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _operation;
    private CancellationTokenSource? _sessionsRequest;
    private readonly ComboBox _companies = new() { Width = 340, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _sessions = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _companySearch = new() { Width = 190, PlaceholderText = "Tên / mã đơn vị…" };
    private readonly TextBox _search = new() { Width = 210, PlaceholderText = "Tên / mã hồ sơ…" };
    private readonly DateTimePicker _date = new() { Width = 125, Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy", ShowCheckBox = true, Checked = false };
    private readonly ComboBox _filter = new() { Width = 185, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _load = new() { Text = "Tải hồ sơ", AutoSize = true };
    private readonly Button _checkAll = new() { Text = "Kiểm tra toàn bộ", AutoSize = true };
    private readonly Button _checkSelected = new() { Text = "Kiểm tra hồ sơ đã chọn", AutoSize = true };
    private readonly Button _cancel = new() { Text = "Dừng kiểm tra", AutoSize = true, Enabled = false };
    private readonly Button _fields = new() { Text = "Bổ sung thông tin", AutoSize = true };
    private readonly Button _preview = new() { Text = "Xem dữ liệu sẽ gửi", AutoSize = true };
    private readonly Button _export = new() { Text = "Xuất kết quả CSV", AutoSize = true };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false, RowHeadersVisible = false };
    private readonly TextBox _detail = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
        ScrollBars = ScrollBars.Vertical, BackColor = Color.White, Font = new Font("Segoe UI", 10) };
    private readonly Label _summary = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ProgressBar _progress = new() { Width = 220, Height = 22 };
    private readonly List<CheckRow> _allRows = [];
    private readonly BindingList<CheckRow> _visibleRows = [];
    private List<SourceCompany> _allCompanies = [];
    private bool _busy;

    public ReadinessForm(AppSettings settings, string channel)
    {
        _settings = settings; _channel = channel; _api = new ReadinessApi(settings);
        Text = channel == "hssk" ? "Bước 2 — Kiểm tra điều kiện HSSK XML" : "Bước 2 — Kiểm tra điều kiện BYT JSON";
        Width = 1360; Height = 850; MinimumSize = new Size(1000, 650);
        StartPosition = FormStartPosition.CenterParent; WindowState = FormWindowState.Maximized;
        Font = new Font("Segoe UI", 9);
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        filters.Controls.AddRange([Caption("Tìm đơn vị"), _companySearch, _companies, Caption("Đợt khám"), _sessions, _load]);
        _filter.Items.AddRange(["Tất cả", "Chưa kiểm tra", "Đủ dữ liệu, chưa gửi", "Thiếu / sai thông tin", "Đã gửi / đang xử lý", "Lỗi kiểm tra"]);
        _filter.SelectedIndex = 0;
        var rowFilters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        rowFilters.Controls.AddRange([Caption("Ngày khám"), _date, _search, _filter]);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var selectAll = new Button { Text = "Chọn danh sách đang hiển thị", AutoSize = true };
        var clear = new Button { Text = "Bỏ chọn", AutoSize = true };
        selectAll.Click += (_, _) => { foreach (var row in _visibleRows) row.Selected = true; _grid.Refresh(); };
        clear.Click += (_, _) => { foreach (var row in _allRows) row.Selected = false; _grid.Refresh(); };
        actions.Controls.AddRange([selectAll, clear, _checkSelected, _checkAll, _cancel, _fields, _preview, _export]);
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(CheckRow.Selected), HeaderText = "Chọn", Width = 48 });
        AddColumn(nameof(CheckRow.Sequence), "STT", 45);
        AddColumn(nameof(CheckRow.PhrId), "Mã hồ sơ", 85);
        AddColumn(nameof(CheckRow.Code), "Số hồ sơ", 120);
        AddColumn(nameof(CheckRow.PatientName), "Họ tên", 185);
        AddColumn(nameof(CheckRow.EmployeeId), "Mã nhân viên", 105);
        AddColumn(nameof(CheckRow.ExamDate), "Ngày khám", 100);
        AddColumn(nameof(CheckRow.State), "Kết quả dữ liệu", 170);
        AddColumn(nameof(CheckRow.Delivery), "Trạng thái gửi", 170);
        AddColumn(nameof(CheckRow.ErrorCount), "Số lỗi", 60);
        AddColumn(nameof(CheckRow.CheckedAt), "Đã kiểm tra lúc", 115);
        var last = new DataGridViewTextBoxColumn { DataPropertyName = nameof(CheckRow.ShortDetail), HeaderText = "Thông tin cần bổ sung", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 180 };
        _grid.Columns.Add(last); _grid.DataSource = _visibleRows;
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _grid.SelectionChanged += (_, _) => ShowDetail();
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0 && !_busy && Current is { } row) await CheckAsync([row]); };
        _grid.RowPrePaint += (_, e) =>
        {
            if (_grid.Rows[e.RowIndex].DataBoundItem is not CheckRow row) return;
            _grid.Rows[e.RowIndex].DefaultCellStyle.BackColor = row.Failure is not null ? Color.MistyRose :
                row.Result is null ? Color.White : row.Result.Ready ? Color.Honeydew : Color.LemonChiffon;
        };
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 420 };
        split.Panel1.Controls.Add(_grid); split.Panel2.Controls.Add(_detail);
        var status = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        status.Controls.Add(_progress); status.Controls.Add(new Label { AutoSize = true, Text = "Chọn một dòng để xem đầy đủ lỗi và cảnh báo." });
        var notice = new Label { Dock = DockStyle.Fill, AutoSize = true, ForeColor = Color.FromArgb(43, 75, 110),
            Text = "Kiểm tra dữ liệu theo API và trạng thái gửi của từng luồng. Bước này chưa ký, chưa gửi; Token và khả năng nhận của cổng sẽ kiểm tra ở bước sau." };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 7 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(notice, 0, 0); layout.Controls.Add(filters, 0, 1); layout.Controls.Add(rowFilters, 0, 2);
        layout.Controls.Add(actions, 0, 3); layout.Controls.Add(split, 0, 4); layout.Controls.Add(_summary, 0, 5); layout.Controls.Add(status, 0, 6);
        Controls.Add(layout);
        _companySearch.TextChanged += (_, _) => FilterCompanies();
        _companies.SelectedIndexChanged += async (_, _) => await LoadSessionsAsync();
        _sessions.SelectedIndexChanged += (_, _) => ClearRows();
        _search.TextChanged += (_, _) => ApplyFilter(); _date.ValueChanged += (_, _) => ApplyFilter(); _filter.SelectedIndexChanged += (_, _) => ApplyFilter();
        _load.Click += async (_, _) => await LoadRecordsAsync();
        _checkAll.Click += async (_, _) => await CheckAsync(_allRows.ToArray());
        _checkSelected.Click += async (_, _) => { _grid.EndEdit(); var rows = _allRows.Where(r => r.Selected).ToArray(); if (rows.Length == 0 && Current is { } current) rows = [current]; await CheckAsync(rows); };
        _cancel.Click += (_, _) => _operation?.Cancel();
        _fields.Click += async (_, _) => await EditFieldsAsync(); _preview.Click += async (_, _) => await PreviewAsync();
        _export.Click += (_, _) => Export();
        Shown += async (_, _) => await InitializeAsync();
        FormClosing += (_, _) => { _lifetime.Cancel(); _operation?.Cancel(); _sessionsRequest?.Cancel(); };
        FormClosed += (_, _) => _api.Dispose();
        ClearRows();
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Padding = new Padding(0, 6, 3, 0) };
    private CheckRow? Current => _grid.CurrentRow?.DataBoundItem as CheckRow;
    private void AddColumn(string property, string title, int width) => _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = property, HeaderText = title, Width = width, ReadOnly = true });

    private async Task InitializeAsync()
    {
        SetBusy(true); _summary.Text = "Đang kết nối API và tải đơn vị…";
        try
        {
            _allCompanies = await _api.CompaniesAsync(_lifetime.Token);
            if (IsDisposed) return;
            FilterCompanies();
            _summary.Text = $"Đã tải {_allCompanies.Count} đơn vị. Chọn đợt khám và bấm Tải hồ sơ.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed) _summary.Text = "Không kết nối được API: " + ex.Message; }
        finally { if (!IsDisposed) SetBusy(false); }
    }

    private void FilterCompanies()
    {
        var keyword = _companySearch.Text.Trim();
        var matches = _allCompanies.Where(c => (c.Name ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase) || (c.Code ?? "").Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();
        _companies.DataSource = matches;
        if (matches.Count == 0) { _sessionsRequest?.Cancel(); _sessions.DataSource = null; ClearRows(); }
    }

    private async Task LoadSessionsAsync()
    {
        _sessionsRequest?.Cancel(); _sessionsRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _sessionsRequest.Token;
        _sessions.DataSource = null; _sessions.Enabled = false; _load.Enabled = false; ClearRows();
        if (_companies.SelectedItem is not SourceCompany company) return;
        try
        {
            var sessions = await _api.SessionsAsync(company.Id, token);
            if (IsDisposed || token.IsCancellationRequested) return;
            _sessions.DataSource = sessions; _sessions.Enabled = !_busy && sessions.Count > 0;
            _load.Enabled = !_busy && sessions.Count > 0;
            if (sessions.Count == 0) _summary.Text = "Đơn vị này chưa có đợt khám.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed && !token.IsCancellationRequested) _summary.Text = "Không tải được đợt khám: " + ex.Message; }
    }

    private async Task LoadRecordsAsync()
    {
        if (_companies.SelectedItem is not SourceCompany company || _sessions.SelectedItem is not SourceSession session) return;
        SetBusy(true); ClearRows(); _summary.Text = "Đang tải danh sách hồ sơ…";
        _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _cancel.Enabled = true;
        try
        {
            var records = await _api.RecordsAsync(company.Id, session.Id, _operation.Token,
                count => { if (!IsDisposed) _summary.Text = $"Đang tải: {count} hồ sơ…"; });
            if (IsDisposed) return;
            if (records.Any(r => r.CompanyId != company.Id || r.SessionId != session.Id))
                throw new InvalidOperationException("Danh sách có hồ sơ không thuộc đơn vị hoặc đợt khám đã chọn.");
            var ordered = records.DistinctBy(r => r.PhrId).OrderBy(r => long.TryParse(r.EmployeeId, out var number) ? number : long.MaxValue).ThenBy(r => r.EmployeeId).ThenBy(r => r.PhrId);
            var index = 0;
            foreach (var record in ordered) _allRows.Add(new CheckRow(record, ++index));
            ApplyFilter();
        }
        catch (OperationCanceledException) { if (!IsDisposed) _summary.Text = "Đã dừng tải hồ sơ."; }
        catch (Exception ex) { if (!IsDisposed) _summary.Text = "Không tải được hồ sơ: " + ex.Message; }
        finally { _operation.Dispose(); _operation = null; if (!IsDisposed) SetBusy(false); }
    }

    private async Task CheckAsync(IReadOnlyCollection<CheckRow> rows)
    {
        if (_busy || rows.Count == 0) return;
        SetBusy(true); _operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _cancel.Enabled = true;
        var token = _operation.Token; var completed = 0;
        _progress.Maximum = rows.Count; _progress.Value = 0;
        // Clear old assessments before rechecking so canceled/failed work never looks ready.
        foreach (var row in rows) row.Reset();
        _grid.Refresh(); ShowDetail();
        try
        {
            using var limiter = new SemaphoreSlim(2);
            await Task.WhenAll(rows.Select(async row =>
            {
                await limiter.WaitAsync(token);
                try
                {
                    row.Checking = true;
                    try { row.Result = await _api.CheckAsync(row.Record, _channel, token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { row.Failure = ex.Message; }
                    row.CheckedAt = DateTimeOffset.Now.ToString("dd/MM HH:mm:ss");
                }
                finally
                {
                    row.Checking = false; limiter.Release();
                    completed++;
                    if (!IsDisposed) { _progress.Value = completed; _summary.Text = $"Đang kiểm tra {completed}/{rows.Count} hồ sơ…"; _grid.Refresh(); ShowDetail(); }
                }
            }));
        }
        catch (OperationCanceledException) { }
        finally
        {
            var stopped = token.IsCancellationRequested;
            _operation.Dispose(); _operation = null;
            if (!IsDisposed) { SetBusy(false); ApplyFilter(); if (stopped) _summary.Text = "Đã dừng. " + _summary.Text; }
        }
    }

    private async Task EditFieldsAsync()
    {
        if (Current is not { } row || _busy) return;
        using var dialog = new LinkageFieldsForm(_settings, row.PhrId);
        if (dialog.ShowDialog(this) == DialogResult.OK) await CheckAsync([row]);
    }

    private async Task PreviewAsync()
    {
        if (Current is not { } row || _busy) return;
        SetBusy(true);
        try
        {
            var result = await _api.PreviewAsync(row.Record, _channel, _lifetime.Token);
            if (IsDisposed) return;
            row.Result = result; row.Failure = null; row.CheckedAt = DateTimeOffset.Now.ToString("dd/MM HH:mm:ss");
            var content = _channel == "hssk" ? result.Xml ?? "" : JsonSerializer.Serialize(result.Payload, new JsonSerializerOptions { WriteIndented = true });
            using var dialog = new TextPreviewForm($"{(_channel == "hssk" ? "XML" : "JSON")} — {row.PatientName}", content);
            dialog.ShowDialog(this);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed) { row.Reset(); row.Failure = ex.Message; MessageBox.Show(this, ex.Message, "Không tải được bản xem trước"); } }
        finally { if (!IsDisposed) { SetBusy(false); ApplyFilter(); } }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _companySearch.Enabled = _companies.Enabled = !busy;
        _sessions.Enabled = !busy && _sessions.Items.Count > 0;
        _load.Enabled = !busy && _sessions.SelectedItem is SourceSession;
        _checkAll.Enabled = _checkSelected.Enabled = _export.Enabled = !busy && _allRows.Count > 0;
        _fields.Enabled = _preview.Enabled = !busy && _allRows.Count > 0;
        _cancel.Enabled = busy && _operation is not null;
        _filter.Enabled = _search.Enabled = _date.Enabled = !busy;
        _grid.ReadOnly = busy;
    }

    private void ClearRows() { _allRows.Clear(); _visibleRows.Clear(); _detail.Clear(); UpdateSummary(); }
    private void ApplyFilter()
    {
        if (IsDisposed) return;
        var selectedId = Current?.PhrId;
        var keyword = _search.Text.Trim();
        _visibleRows.RaiseListChangedEvents = false; _visibleRows.Clear();
        foreach (var row in _allRows)
        {
            if (keyword.Length > 0 && !row.PatientName.Contains(keyword, StringComparison.OrdinalIgnoreCase) && !row.Code.Contains(keyword, StringComparison.OrdinalIgnoreCase) && !row.PhrId.ToString().Contains(keyword)) continue;
            if (_date.Checked && (!TryExamDate(row.ExamDate, out var day) || day != _date.Value.Date)) continue;
            var matches = _filter.SelectedIndex switch {
                1 => row.Result is null && row.Failure is null,
                2 => row.Result?.CanPush == true,
                3 => row.Result is { Ready: false },
                4 => row.Result is { DeliveryStatus: not "NotSent" },
                5 => row.Failure is not null,
                _ => true };
            if (matches) _visibleRows.Add(row);
        }
        _visibleRows.RaiseListChangedEvents = true; _visibleRows.ResetBindings();
        if (selectedId is not null)
            foreach (DataGridViewRow gridRow in _grid.Rows)
                if (gridRow.DataBoundItem is CheckRow row && row.PhrId == selectedId) { _grid.CurrentCell = gridRow.Cells[1]; break; }
        UpdateSummary(); ShowDetail();
        if (!_busy) SetBusy(false);
    }

    internal static bool TryExamDate(string raw, out DateTime day)
    {
        if (DateTime.TryParseExact(raw, new[] { "dd/MM/yyyy", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out date))
        { day = date.Date; return true; }
        day = default; return false;
    }

    private void UpdateSummary() => _summary.Text = $"Tổng {_allRows.Count} | Hiển thị {_visibleRows.Count} | Đủ dữ liệu, chưa gửi: {_allRows.Count(r => r.Result?.CanPush == true)} | Thiếu/sai: {_allRows.Count(r => r.Result is { Ready: false })} | Đã/đang xử lý: {_allRows.Count(r => r.Result is { DeliveryStatus: not "NotSent" })} | Lỗi kiểm tra: {_allRows.Count(r => r.Failure is not null)} | Chưa kiểm tra: {_allRows.Count(r => r.Result is null && r.Failure is null)}";

    private void ShowDetail()
    {
        if (Current is not { } row) { _detail.Text = "Chọn một hồ sơ để xem chi tiết."; return; }
        var text = new StringBuilder().AppendLine($"{row.PatientName} — hồ sơ {row.PhrId} — {(_channel == "hssk" ? "HSSK XML" : "BYT JSON")}")
            .AppendLine($"Đợt khám: {row.Record.SessionId} | Ngày khám: {row.ExamDate}").AppendLine($"Kết quả: {row.State} | Trạng thái gửi: {row.Delivery}");
        if (row.Failure is not null) text.AppendLine().AppendLine("Không xác định được điều kiện do lỗi kiểm tra: " + row.Failure).AppendLine("Hãy kiểm tra kết nối rồi bấm kiểm tra lại.");
        else if (row.Result is { } result)
        {
            text.AppendLine().AppendLine(result.Errors.Count == 0 ? "Không có lỗi dữ liệu bắt buộc theo cấu hình backend hiện tại." : $"Cần xử lý {result.Errors.Count} lỗi:");
            foreach (var issue in result.Errors) text.AppendLine($"• {FieldLabels.Name(issue.Code)} [{issue.Code}]: {issue.Message}");
            if (result.Warnings.Count > 0) { text.AppendLine().AppendLine("Cảnh báo cần xem lại:"); foreach (var warning in result.Warnings) text.AppendLine("• " + warning); }
            if (!result.CanPush && result.Ready) text.AppendLine().AppendLine("Dữ liệu đủ nhưng hồ sơ đã gửi, đang nằm trong batch hoặc cần đối soát. Không tạo lần gửi mới.");
            text.AppendLine().AppendLine("Kết quả tại thời điểm kiểm tra. Cần kiểm tra lại nếu dữ liệu hoặc cấu hình thay đổi.");
        }
        else text.AppendLine().AppendLine("Chưa kiểm tra. Bấm Kiểm tra hồ sơ đã chọn hoặc nhấp đúp dòng này.");
        _detail.Text = text.ToString();
    }

    private void Export()
    {
        try
        {
            using var picker = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"SKNN_KiemTra_{_channel}_{DateTime.Now:yyyyMMdd_HHmm}.csv" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            var lines = new List<string> { "Mã hồ sơ,Đợt khám,Số hồ sơ,Họ tên,Mã nhân viên,Ngày khám,Kết quả dữ liệu,Trạng thái gửi,Số lỗi,Lỗi chi tiết,Cảnh báo,Thời điểm kiểm tra" };
            foreach (var row in _visibleRows)
                lines.Add(string.Join(",", new[] { row.PhrId.ToString(), row.Record.SessionId.ToString(), row.Code, row.PatientName, row.EmployeeId, row.ExamDate, row.State, row.Delivery, row.ErrorCount.ToString(), row.Failure ?? string.Join(" | ", row.Result?.Errors.Select(e => $"{e.Code}: {e.Message}") ?? []), string.Join(" | ", row.Result?.Warnings ?? []), row.CheckedAt }.Select(CsvCell)));
            File.WriteAllLines(picker.FileName, lines, new UTF8Encoding(true));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không xuất được kết quả"); }
    }

    internal static string CsvCell(string text)
    {
        var trimmed = text.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}

internal sealed class CheckRow(SourceRecord record, int sequence)
{
    public SourceRecord Record { get; } = record;
    public int Sequence { get; } = sequence;
    public bool Selected { get; set; }
    public CheckResult? Result { get; set; }
    public string? Failure { get; set; }
    public bool Checking { get; set; }
    public string CheckedAt { get; set; } = "";
    public long PhrId => Record.PhrId;
    public string PatientName => Record.PatientName ?? "";
    public string Code => Record.Code ?? "";
    public string EmployeeId => Record.EmployeeId ?? "";
    public string ExamDate => Record.ExamDate ?? "";
    public int ErrorCount => Result?.Errors.Count ?? 0;
    public string State => Checking ? "Đang kiểm tra…" : Failure is not null ? "Lỗi kiểm tra" : Result is null ? "Chưa kiểm tra" : Result.Ready ? "Đủ dữ liệu" : "Thiếu / sai thông tin";
    public string Delivery => Result?.DeliveryStatus switch { "NotSent" => "Chưa gửi", "Success" => "Đã gửi thành công", "Uncertain" => "Cần đối soát", "Rejected" => "Cổng từ chối", "Pending" => "Đang chờ batch", "Signing" => "Đang ký", "Signed" => "Đã ký, chưa gửi", "Sending" => "Đang gửi", _ => "Chưa kiểm tra" };
    public string ShortDetail => Failure ?? string.Join("; ", Result?.Errors.Take(3).Select(e => FieldLabels.Name(e.Code)) ?? []);
    public void Reset() { Result = null; Failure = null; CheckedAt = ""; Checking = false; }
}

internal static class FieldLabels
{
    private static readonly Dictionary<string, string> Labels = new() {
        ["HO_TEN"] = "Họ tên", ["NGAY_SINH"] = "Ngày sinh", ["GIOI_TINH"] = "Giới tính", ["MA_DAN_TOC"] = "Mã dân tộc", ["SO_CCCD"] = "Số CCCD",
        ["DIA_CHI"] = "Địa chỉ", ["MATINH_CU_TRU"] = "Mã tỉnh cư trú", ["MAXA_CU_TRU"] = "Mã xã cư trú", ["MA_NGHE_NGHIEP"] = "Mã nghề nghiệp",
        ["LY_DO_VV"] = "Lý do khám", ["MA_LK"] = "Mã liên kết hồ sơ", ["MA_CSKCB"] = "Mã cơ sở khám", ["MA_GTIN_CSKCB"] = "Mã GLN cơ sở",
        ["DOI_TUONG"] = "Đối tượng khám", ["NGUON_CHI_TRA"] = "Nguồn chi trả", ["MA_LOAI_KCB"] = "Mã loại khám", ["NGAY_VAO"] = "Ngày khám",
        ["PHAN_LOAI_SK"] = "Phân loại sức khỏe", ["CKS_NGUOI_KET_LUAN"] = "Chữ ký người kết luận", ["CKS_BENH_VIEN"] = "Chữ ký cơ sở",
        ["STATUS"] = "Trạng thái hoàn tất hồ sơ", ["SOURCE_CHANGED"] = "Dữ liệu nguồn đã thay đổi", ["FORM"] = "Độ tuổi / mẫu hồ sơ" };
    public static string Name(string code) => Labels.GetValueOrDefault(code) ?? (code.StartsWith("TEST_") ? "Ánh xạ xét nghiệm " + code[5..] : code);
}
