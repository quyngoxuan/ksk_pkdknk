using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SknnLienthong;

internal sealed class BatchLinkageForm : Form
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly AppSettings _settings;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly List<CompanyDto> _allCompanies = [];
    private bool _updatingCompanySuggestions;
    private readonly ComboBox _companies = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        AutoCompleteMode = AutoCompleteMode.None,
        AutoCompleteSource = AutoCompleteSource.None,
        Width = 260,
    };
    private readonly ComboBox _campaigns = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, Enabled = false };
    // Unchecked means the examination-date filter is not applied.
    private readonly DateTimePicker _examDateFilter = new()
    {
        Format = DateTimePickerFormat.Custom,
        CustomFormat = "dd/MM/yyyy",
        ShowCheckBox = true,
        Checked = false,
        Width = 130,
    };
    private readonly ComboBox _pushFilter = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 150,
    };
    // Certificate subjects often include a long organisation name and tax code.
    private readonly ComboBox _certificates = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 760,
        DropDownWidth = 1000,
    };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly BindingList<BatchExamRow> _rows = [];
    private readonly Label _status = new() { AutoSize = true, Text = "Chọn đơn vị và đợt khám để tải hồ sơ." };
    private readonly Button _load = new() { Text = "Tải hồ sơ", AutoSize = true };
    private readonly Button _exportErrors = new() { Text = "Xuất lỗi và phản hồi", AutoSize = true, Enabled = false };
    private readonly Button _run = new() { Text = "Tạo batch, ký và gửi hồ sơ đã chọn", AutoSize = true, Enabled = false };
    private readonly List<X509Certificate2> _ownedCertificates = [];

    public BatchLinkageForm(AppSettings settings)
    {
        _settings = settings;
        Text = "Liên thông nhiều hồ sơ — native signing";
        Width = 1280;
        Height = 780;
        MinimumSize = new Size(1000, 600);
        StartPosition = FormStartPosition.CenterParent;
        WindowState = FormWindowState.Maximized;
        _http.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/");

        ConfigureGrid();
        var filter = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        filter.Controls.Add(new Label { Text = "Đơn vị", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });
        filter.Controls.Add(_companies);
        filter.Controls.Add(new Label { Text = "Đợt khám", AutoSize = true, Padding = new Padding(6, 8, 0, 0) });
        filter.Controls.Add(_campaigns);
        filter.Controls.Add(new Label { Text = "Ngày khám", AutoSize = true, Padding = new Padding(6, 8, 0, 0) });
        filter.Controls.Add(_examDateFilter);
        filter.Controls.Add(new Label { Text = "Hồ sơ", AutoSize = true, Padding = new Padding(6, 8, 0, 0) });
        _pushFilter.Items.AddRange(["Tất cả", "Hồ sơ chưa đẩy", "Hồ sơ đã đẩy"]);
        _pushFilter.SelectedIndex = 0;
        filter.Controls.Add(_pushFilter);
        filter.Controls.Add(_load);
        filter.Controls.Add(_exportErrors);

        var certificateBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        certificateBar.Controls.Add(new Label { Text = "Chứng thư ký", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });
        certificateBar.Controls.Add(_certificates);
        certificateBar.Controls.Add(new Label { Text = "Token ký tuần tự từng XML; PIN chỉ nhập trong hộp thoại của CSP/KSP.", AutoSize = true, Padding = new Padding(0, 8, 0, 0) });

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6) };
        var editFields = new Button { Text = "Bổ sung dữ liệu chuẩn", AutoSize = true };
        editFields.Click += async (_, _) =>
        {
            if (_grid.CurrentRow?.DataBoundItem is not BatchExamRow row) return;
            using var dialog = new LinkageFieldsForm(_settings, row.ExamId);
            if (dialog.ShowDialog(this) == DialogResult.OK) await LoadExamsAsync();
        };
        actions.Controls.Add(editFields);
        var selectReady = new Button { Text = "Chọn hồ sơ đủ điều kiện", AutoSize = true };
        var clearSelection = new Button { Text = "Bỏ chọn", AutoSize = true };
        var history = new Button { Text = "Xem nhật ký batch", AutoSize = true };
        history.Click += async (_, _) => await ShowBatchHistoryAsync();
        var preview = new Button { Text = "Xem / lưu XML", AutoSize = true };
        preview.Click += async (_, _) => await PreviewXmlAsync();
        actions.Controls.Add(preview); actions.Controls.Add(selectReady); actions.Controls.Add(clearSelection); actions.Controls.Add(_run); actions.Controls.Add(history);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(filter, 0, 0); layout.Controls.Add(certificateBar, 0, 1);
        layout.Controls.Add(_grid, 0, 2); layout.Controls.Add(actions, 0, 3); layout.Controls.Add(_status, 0, 4);
        Controls.Add(layout);

        _companies.SelectedIndexChanged += async (_, _) =>
        {
            if (!_updatingCompanySuggestions) await LoadCampaignsAsync();
        };
        _companies.TextUpdate += (_, _) => FilterCompanySuggestions();
        _load.Click += async (_, _) => await LoadExamsAsync();
        _exportErrors.Click += (_, _) => ExportErrorsAndResponses();
        selectReady.Click += (_, _) => { foreach (var row in _rows) row.Selected = row.Ready && !row.IsCurrentlyLinked; _grid.Refresh(); UpdateRunEnabled(); };
        clearSelection.Click += (_, _) => { foreach (var row in _rows) row.Selected = false; _grid.Refresh(); UpdateRunEnabled(); };
        _grid.CellValueChanged += (_, _) => UpdateRunEnabled();
        _grid.CellContentClick += (_, e) => OpenPatientForm(e);
        _certificates.SelectedIndexChanged += (_, _) => UpdateRunEnabled();
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        _run.Click += async (_, _) => await RunBatchAsync();
        Load += async (_, _) => { await LoadCertificatesAsync(); await LoadCompaniesAsync(); };
        FormClosed += (_, _) => { _http.Dispose(); foreach (var cert in _ownedCertificates) cert.Dispose(); };
    }

    private void ConfigureGrid()
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.Sequence), HeaderText = "STT", Width = 48, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(BatchExamRow.Selected), HeaderText = "Gửi", Width = 45 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.ExamId), HeaderText = "Mã hồ sơ", Width = 75, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewLinkColumn { DataPropertyName = nameof(BatchExamRow.PatientName), HeaderText = "Họ tên", Width = 190, ReadOnly = true, TrackVisitedState = false, UseColumnTextForLinkValue = false });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.Shs), HeaderText = "SHS", Width = 90, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.ExamCode), HeaderText = "Mã lần khám", Width = 170, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.ReadinessText), HeaderText = "Điều kiện", Width = 100, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(BatchExamRow.SuccessfullyPushed), HeaderText = "Đã đẩy OK", Width = 82, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.State), HeaderText = "Trạng thái batch", Width = 130, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(BatchExamRow.Detail), HeaderText = "Lỗi / phản hồi", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
        _grid.DataSource = _rows;
        _grid.DataError += (_, e) => e.ThrowException = false;
    }

    private async Task LoadCompaniesAsync()
    {
        try
        {
            var items = await GetAsync<List<CompanyDto>>("linkage/companies");
            _allCompanies.Clear(); _allCompanies.AddRange(items);
            SetCompanySuggestions(_allCompanies, "", selectFirst: true);
            await LoadCampaignsAsync();
        }
        catch (Exception ex) { SetStatus("Không tải được đơn vị: " + ex.Message); }
    }

    // WinForms built-in autocomplete only matches the beginning of an item.
    // Rebuild the suggestion list as the user types so this works like SQL LIKE %key%.
    private void FilterCompanySuggestions()
    {
        if (_updatingCompanySuggestions) return;
        var keyword = _companies.Text.Trim();
        var matches = string.IsNullOrEmpty(keyword)
            ? _allCompanies
            : _allCompanies.Where(company =>
                company.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                company.Mst.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();
        SetCompanySuggestions(matches, _companies.Text);
        _companies.DroppedDown = matches.Count > 0;
    }

    private void SetCompanySuggestions(IEnumerable<CompanyDto> companies, string inputText, bool selectFirst = false)
    {
        _updatingCompanySuggestions = true;
        try
        {
            _companies.BeginUpdate();
            _companies.Items.Clear();
            _companies.Items.AddRange(companies.Cast<object>().ToArray());
            if (selectFirst && _companies.Items.Count > 0)
                _companies.SelectedIndex = 0;
            else
            {
                _companies.Text = inputText;
                _companies.SelectionStart = _companies.Text.Length;
            }
        }
        finally
        {
            _companies.EndUpdate();
            _updatingCompanySuggestions = false;
        }
    }

    private async Task LoadCampaignsAsync()
    {
        _campaigns.DataSource = null; _campaigns.Enabled = false; _rows.Clear(); UpdateRunEnabled(); UpdateExportEnabled();
        if (_companies.SelectedItem is not CompanyDto company) return;
        try
        {
            var campaigns = await GetAsync<List<CampaignDto>>($"exam-campaigns?company_id={company.CompanyId}&limit=1000");
            _campaigns.DataSource = campaigns; _campaigns.DisplayMember = nameof(CampaignDto.CampaignName); _campaigns.ValueMember = nameof(CampaignDto.CampaignId); _campaigns.Enabled = campaigns.Count > 0;
        }
        catch (Exception ex) { SetStatus("Không tải được đợt khám: " + ex.Message); }
    }

    private async Task LoadExamsAsync()
    {
        if (_campaigns.SelectedItem is not CampaignDto campaign || _companies.SelectedItem is not CompanyDto company) return;
        SetBusy(true, "Đang tải hồ sơ và kiểm tra điều kiện liên thông…");
        try
        {
            var dateFilter = _examDateFilter.Checked
                ? $"&exam_date={Uri.EscapeDataString(_examDateFilter.Value.ToString("yyyy-MM-dd"))}"
                : "";
            var exams = new List<ExamDto>();
            for (var page = 1; ; page++)
            {
                var items = await GetAsync<List<ExamDto>>($"exam-campaigns/{campaign.CampaignId}/exams?company_id={company.CompanyId}{dateFilter}&page={page}&page_size=200");
                exams.AddRange(items);
                if (items.Count < 200) break;
            }
            var historicSuccessExamIds = new HashSet<long>();
            // Compatibility with API servers that predate lien_thong_status in
            // the campaign list.  Those servers still expose the audit route.
            if (exams.Any(exam => exam.LienThongStatus is null))
            {
                using var limiter = new SemaphoreSlim(8);
                var checks = exams.Where(exam => exam.LienThongStatus is null).Select(async exam =>
                {
                    await limiter.WaitAsync();
                    try
                    {
                        var history = await GetAsync<List<BatchItemDto>>($"lien-thong/exams/{exam.ExamId}/history");
                        return (exam.ExamId, history.Any(item => string.Equals(item.Status, "Success", StringComparison.OrdinalIgnoreCase)));
                    }
                    catch
                    {
                        // The ordinary list remains usable if a legacy audit
                        // record cannot be read for one particular exam.
                        return (exam.ExamId, false);
                    }
                    finally
                    {
                        limiter.Release();
                    }
                });
                foreach (var check in await Task.WhenAll(checks))
                    if (check.Item2) historicSuccessExamIds.Add(check.ExamId);
            }
            _rows.Clear();
            var sequence = 0;
            foreach (var exam in exams.OrderBy(exam => ShsSortKey(exam.Shs).Missing)
                                      .ThenBy(exam => ShsSortKey(exam.Shs).Numeric)
                                      .ThenBy(exam => ShsSortKey(exam.Shs).Text, StringComparer.OrdinalIgnoreCase))
            {
                var successfullyPushed = exam.LienThongSuccessful || historicSuccessExamIds.Contains(exam.ExamId)
                    || string.Equals(exam.LienThongStatus, "Linked", StringComparison.OrdinalIgnoreCase);
                if ((_pushFilter.SelectedIndex == 1 && successfullyPushed)
                    || (_pushFilter.SelectedIndex == 2 && !successfullyPushed))
                    continue;
                var errors = exam.ReadinessErrors?.Select(e => e.FieldName).ToArray() ?? [];
                _rows.Add(new BatchExamRow { Sequence = ++sequence, PatientId = exam.PatientId, Mst = exam.Mst ?? "", ExamId = exam.ExamId, PatientName = exam.PatientName, Shs = exam.Shs ?? "", ExamCode = exam.ExamCode,
                    Ready = exam.Ready,
                    SuccessfullyPushed = successfullyPushed,
                    IsCurrentlyLinked = string.Equals(exam.LienThongStatus, "Linked", StringComparison.OrdinalIgnoreCase)
                        || (exam.LienThongStatus is null && historicSuccessExamIds.Contains(exam.ExamId)),
                    State = string.Equals(exam.LienThongStatus, "NeedResend", StringComparison.OrdinalIgnoreCase) ? "Cần gửi lại" : "Chưa chạy",
                    ReadinessText = exam.Ready ? "Đủ điều kiện" : "Thiếu dữ liệu", Detail = exam.Ready ? "" : string.Join(", ", errors) });
            }
            SetStatus($"Đã tải {exams.Count} hồ sơ, hiển thị {_rows.Count} theo điều kiện lọc. Hồ sơ thiếu điều kiện không thể chọn gửi.");
        }
        catch (Exception ex) { SetStatus("Không tải được hồ sơ: " + ex.Message); }
        finally { SetBusy(false); UpdateRunEnabled(); UpdateExportEnabled(); }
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
                    var copy = new X509Certificate2(original);
                    _ownedCertificates.Add(copy);
                    _certificates.Items.Add(new CertificateChoice(copy));
                }
                catch (CryptographicException) { }
            }
            if (_certificates.Items.Count > 0) _certificates.SelectedIndex = 0;
            else SetStatus("Không tìm thấy chứng thư RSA hợp lệ có khóa riêng trong CurrentUser\\My.");
        }
        catch (Exception ex) { SetStatus("Không đọc được Windows Certificate Store: " + ex.Message); }
        return Task.CompletedTask;
    }

    private async void OpenPatientForm(DataGridViewCellEventArgs eventArgs)
    {
        if (eventArgs.RowIndex < 0 || eventArgs.ColumnIndex < 0 ||
            _grid.Columns[eventArgs.ColumnIndex].DataPropertyName != nameof(BatchExamRow.PatientName) ||
            _grid.Rows[eventArgs.RowIndex].DataBoundItem is not BatchExamRow row) return;
        try
        {
            var data = await GetAsync<JsonElement>($"health-records/{row.ExamId}");
            using var dialog = new TextPreviewForm("Hồ sơ OHC — " + row.PatientName,
                System.Text.Json.JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            dialog.ShowDialog(this);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không tải được hồ sơ"); }
    }

    private async Task PreviewXmlAsync()
    {
        if (_grid.CurrentRow?.DataBoundItem is not BatchExamRow row || _campaigns.SelectedItem is not CampaignDto campaign) return;
        try
        {
            var preview = await GetAsync<XmlPreviewDto>($"exams/{row.ExamId}/lien-thong/xml-preview?campaign_id={campaign.CampaignId}");
            using var dialog = new TextPreviewForm("XML — " + row.PatientName, preview.Xml, _settings.XmlOutputDirectory,
                _settings.XmlFileNamePattern.Replace("{examId}", row.ExamId.ToString()));
            dialog.ShowDialog(this);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không tạo được XML"); }
    }
    private async Task RunBatchAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.BatchApiKey))
        {
            MessageBox.Show(this, "Cấu hình OHC_LINK_API_KEY ở API server và nhập cùng khóa trong Thiết lập → Cấu hình API.", "Thiếu khóa batch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_certificates.SelectedItem is not CertificateChoice certificate || _campaigns.SelectedItem is not CampaignDto campaign || _companies.SelectedItem is not CompanyDto company) return;
        var selected = _rows.Where(row => row.Selected && row.Ready && !row.IsCurrentlyLinked).ToList();
        if (selected.Count == 0) { MessageBox.Show(this, "Hãy chọn ít nhất một hồ sơ đủ điều kiện."); return; }
        if (MessageBox.Show(this, $"Tạo batch và tuần tự ký/gửi {selected.Count} hồ sơ lên HSSK Hà Nội? PIN Token có thể được yêu cầu trong quá trình ký.", "Xác nhận gửi batch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        SetBusy(true, "Đang tạo batch theo dõi…");
        try
        {
            var batch = await SendAsync<BatchDto>("lien-thong/batches", HttpMethod.Post,
                new { company_id = company.CompanyId, campaign_id = campaign.CampaignId, exam_ids = selected.Select(x => x.ExamId).ToArray() }, batchAuth: true);
            var itemsByExam = batch.Items.ToDictionary(x => x.ExamId);
            foreach (var row in selected)
            {
                if (!itemsByExam.TryGetValue(row.ExamId, out var item)) continue;
                if (item.Status == "NotReady") { row.State = item.Status; row.Detail = item.LastError ?? "Không đủ điều kiện."; continue; }
                await ProcessOneAsync(batch.BatchId, item, row, certificate.Certificate, campaign.CampaignId);
                _grid.Refresh();
            }
            SetStatus($"Batch #{batch.BatchId} hoàn tất xử lý. Kiểm tra trạng thái và phản hồi từng hồ sơ trong danh sách.");
        }
        catch (Exception ex) { SetStatus("Batch dừng: " + ex.Message); }
        finally { SetBusy(false); _grid.Refresh(); }
    }

    private async Task ShowBatchHistoryAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.BatchApiKey))
        {
            MessageBox.Show(this, "Nhập API key trong Thiết lập → Cấu hình API trước.", "Thiếu khóa batch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            var batches = await SendAsync<List<BatchDto>>("lien-thong/batches?limit=100&channel=hssk", HttpMethod.Get, null, batchAuth: true);
            var dialog = new Form { Text = "Nhật ký liên thông batch", Width = 1100, Height = 650, StartPosition = FormStartPosition.CenterParent };
            var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
            grid.Columns.Add("BatchId", "Batch"); grid.Columns.Add("CreatedAt", "Thời điểm tạo"); grid.Columns.Add("CampaignId", "Đợt khám");
            grid.Columns.Add("ExamId", "ExamId"); grid.Columns.Add("State", "Trạng thái"); grid.Columns.Add("MessageId", "Message ID");
            grid.Columns.Add("Transaction", "Mã giao dịch"); grid.Columns.Add("Error", "Lỗi / phản hồi");
            var search = new TextBox { Width = 360, PlaceholderText = "Batch, đợt khám, ExamId, trạng thái, Message ID..." };
            var searchBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
            searchBar.Controls.Add(new Label { Text = "Tìm kiếm", AutoSize = true, Padding = new Padding(0, 7, 6, 0) });
            searchBar.Controls.Add(search);
            var detail = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };
            var retry = new Button { Text = "Tạo batch mới cho hồ sơ Failed", AutoSize = true, Enabled = false };
            retry.Click += async (_, _) => { if (grid.CurrentRow?.Tag is BatchHistoryRow selected) await RetryFailedAsync(selected.Batch); };
            var historyRows = batches.SelectMany(batch => batch.Items.Select(item => new BatchHistoryRow(batch, item))).ToList();
            void ShowRows()
            {
                var keyword = search.Text.Trim();
                grid.Rows.Clear();
                foreach (var entry in historyRows.Where(entry => BatchHistoryMatches(entry, keyword)))
                {
                    var batch = entry.Batch;
                    var item = entry.Item;
                    var index = grid.Rows.Add(batch.BatchId, batch.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), batch.CampaignId,
                        item.ExamId, item.Status, item.MessageId, item.TransactionCode, item.LastError);
                    grid.Rows[index].Tag = entry;
                }
                detail.Text = "";
                retry.Enabled = false;
            }
            grid.SelectionChanged += (_, _) =>
            {
                var entry = grid.CurrentRow?.Tag as BatchHistoryRow;
                detail.Text = entry?.Item.ResponsePayload ?? entry?.Item.LastError ?? "Không có response được lưu cho hồ sơ này.";
                retry.Enabled = entry?.Item.Status == "Failed";
            };
            search.TextChanged += (_, _) => ShowRows();
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 410 };
            var upper = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
            upper.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); upper.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            upper.Controls.Add(searchBar, 0, 0); upper.Controls.Add(grid, 0, 1);
            split.Panel1.Controls.Add(upper);
            var lower = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
            lower.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); lower.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            lower.Controls.Add(detail, 0, 0); lower.Controls.Add(retry, 0, 1);
            split.Panel2.Controls.Add(lower); dialog.Controls.Add(split);
            ShowRows();
            if (grid.Rows.Count > 0) grid.Rows[0].Selected = true;
            dialog.ShowDialog(this); dialog.Dispose();
        }
        catch (Exception ex) { SetStatus("Không tải được nhật ký batch: " + ex.Message); }
    }

    private async Task RetryFailedAsync(BatchDto oldBatch)
    {
        var failed = oldBatch.Items.Where(item => item.Status == "Failed").Select(item => item.ExamId).ToArray();
        if (failed.Length == 0 || _certificates.SelectedItem is not CertificateChoice certificate) return;
        if (MessageBox.Show(this, $"Tạo batch mới để thử lại {failed.Length} hồ sơ đang Failed? Success/Rejected/Uncertain không bị gửi lại.",
            "Xác nhận thử lại", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            var batch = await SendAsync<BatchDto>("lien-thong/batches", HttpMethod.Post,
                new { company_id = oldBatch.CompanyId, campaign_id = oldBatch.CampaignId, exam_ids = failed }, batchAuth: true);
            var byExam = batch.Items.ToDictionary(item => item.ExamId);
            foreach (var examId in failed)
            {
                if (!byExam.TryGetValue(examId, out var item) || item.Status == "NotReady") continue;
                var row = _rows.FirstOrDefault(x => x.ExamId == examId) ?? new BatchExamRow { ExamId = examId, ExamCode = examId.ToString(), Ready = true };
                if (!_rows.Contains(row)) _rows.Add(row);
                await ProcessOneAsync(batch.BatchId, item, row, certificate.Certificate, batch.CampaignId);
                _grid.Refresh();
            }
            SetStatus($"Đã xử lý batch thử lại #{batch.BatchId}. Hồ sơ Uncertain không tự gửi lại; cần đối soát cổng.");
        }
        catch (Exception ex) { SetStatus("Không thử lại được batch: " + ex.Message); }
    }

    private async Task ProcessOneAsync(long batchId, BatchItemDto item, BatchExamRow row, X509Certificate2 certificate, long campaignId)
    {
        string? xmlHash = null;
        var pushStarted = false;
        try
        {
            row.State = "Tạo XML"; row.Detail = "Đang lấy XML từ API…"; _grid.Refresh();
            var preview = await GetAsync<XmlPreviewDto>($"exams/{row.ExamId}/lien-thong/xml-preview?campaign_id={campaignId}");
            if (!preview.Ready) throw new InvalidOperationException("Hồ sơ không còn đủ điều kiện; cần kiểm tra lại dữ liệu.");
            var xmlBytes = Encoding.UTF8.GetBytes(preview.Xml);
            xmlHash = Convert.ToHexString(SHA256.HashData(xmlBytes));
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Signing", xml_sha256 = xmlHash, last_error = (string?)null });

            row.State = "Ký số"; row.Detail = "Đang ký XML bằng Windows CSP/KSP…"; _grid.Refresh();
            var signature = SignXml(certificate, preview.Xml);
            if (!VerifyXmlSignature(certificate, preview.Xml, signature))
                throw new CryptographicException("Chữ ký vừa tạo không xác minh được trên đúng nội dung XML; đã dừng trước khi gửi.");
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Signed", xml_sha256 = xmlHash, last_error = (string?)null });

            var envelope = await SendAsync<JsonElement>("lien-thong/prepare", HttpMethod.Post,
                new { raw_data = preview.Xml, data_type = "xml/base64", signature });
            var messageId = envelope.GetProperty("header").GetProperty("msg_id").GetString();
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = "Sending", xml_sha256 = xmlHash, message_id = messageId, last_error = (string?)null });
            row.State = "Đang gửi"; row.Detail = "Đang gửi request riêng cho hồ sơ…"; _grid.Refresh();

            pushStarted = true;
            using var response = await SendRawAsync("lien-thong/push-envelope", HttpMethod.Post, envelope, batchAuth: false);
            var raw = await response.Content.ReadAsStringAsync();
            var parsed = JsonDocument.Parse(raw);
            var tx = FindString(parsed.RootElement, ["maGiaoDich", "ma_giao_dich", "transaction_code", "transaction_id", "transactionId"]);
            var remoteStatus = GetRemoteStatusCode(parsed.RootElement);
            var explicitFailure = HasExplicitFailure(parsed.RootElement);
            var externalSuccess = response.IsSuccessStatusCode && remoteStatus is >= 200 and < 300 && IsRemoteAccepted(parsed.RootElement) && !explicitFailure;
            // A gateway 5xx can be transient.  However, an explicit protocol
            // rejection (for example CM_INVALID_REQUEST) is final and must not
            // be presented as an uncertain delivery.
            var uncertain = !explicitFailure && ((int)response.StatusCode >= 500 || remoteStatus is >= 500 || (response.IsSuccessStatusCode && !externalSuccess));
            var finalState = externalSuccess ? "Success" : uncertain ? "Uncertain" : "Rejected";
            await UpdateItemAsync(batchId, item.BatchItemId, new { status = finalState, xml_sha256 = xmlHash,
                message_id = messageId, transaction_code = tx, response_payload = Limit(raw, 200000), last_error = externalSuccess ? null : Limit(raw, 2000) });
            row.State = finalState;
            row.SuccessfullyPushed = externalSuccess;
            row.IsCurrentlyLinked = externalSuccess;
            row.Detail = tx is null ? Limit(raw, 1500) : $"Mã giao dịch: {tx} · {Limit(raw, 1200)}";
        }
        catch (Exception ex)
        {
            var state = pushStarted ? "Uncertain" : "Failed";
            row.State = state; row.Detail = ex.Message;
            try { await UpdateItemAsync(batchId, item.BatchItemId, new { status = state, xml_sha256 = xmlHash, last_error = Limit(ex.Message, 2000) }); }
            catch { row.Detail += " (không ghi được trạng thái lên API; cần đối soát trước khi gửi lại)"; }
        }
    }

    private async Task UpdateItemAsync(long batchId, long itemId, object body) =>
        _ = await SendAsync<JsonElement>($"lien-thong/batches/{batchId}/items/{itemId}", HttpMethod.Patch, body, batchAuth: true);

    private async Task<T> GetAsync<T>(string path) => await SendAsync<T>(path, HttpMethod.Get, null);

    private async Task<T> SendAsync<T>(string path, HttpMethod method, object? body, bool batchAuth = false)
    {
        using var response = await SendRawAsync(path, method, body, batchAuth);
        var content = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw MakeHttpException(response.StatusCode, content);
        return JsonSerializer.Deserialize<T>(content, JsonOptions) ?? throw new InvalidOperationException("API trả về JSON rỗng.");
    }

    private async Task<HttpResponseMessage> SendRawAsync(string path, HttpMethod method, object? body, bool batchAuth)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = new StringContent(body is JsonElement element ? element.GetRawText() : JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        request.Headers.Add("X-API-Key", _settings.BatchApiKey);
        return await _http.SendAsync(request);
    }

    private static HttpRequestException MakeHttpException(HttpStatusCode status, string body) => new($"API HTTP {(int)status}: {Limit(body, 1800)}", null, status);

    private static string SignXml(X509Certificate2 certificate, string xml)
    {
        using var rsa = certificate.GetRSAPrivateKey() ?? throw new CryptographicException("Chứng thư không truy cập được khóa RSA riêng.");
        return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(xml), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private static bool VerifyXmlSignature(X509Certificate2 certificate, string xml, string signatureBase64)
    {
        using var rsa = certificate.GetRSAPublicKey() ?? throw new CryptographicException("Chứng thư không có khóa RSA công khai.");
        return rsa.VerifyData(Encoding.UTF8.GetBytes(xml), Convert.FromBase64String(signatureBase64),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    private static bool IsRemoteAccepted(JsonElement root)
    {
        if (!root.TryGetProperty("push", out var push) || !push.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object) return false;
        if (HasExplicitFailure(body)) return false;
        if (body.TryGetProperty("code", out var code)) return IsSuccessCode(code.ToString());
        if (body.TryGetProperty("res_code", out var resCode)) return IsSuccessCode(resCode.ToString());
        if (body.TryGetProperty("header", out var header) && header.ValueKind == JsonValueKind.Object && header.TryGetProperty("res_code", out var nestedCode)) return IsSuccessCode(nestedCode.ToString());
        return body.TryGetProperty("success", out var flag) && flag.ValueKind == JsonValueKind.True;
    }

    private static bool IsSuccessCode(string code) => new[] { "0", "200", "201", "success", "ok", "CM_SUCCESS" }.Contains(code.Trim(), StringComparer.OrdinalIgnoreCase);

    internal static void RunSelfTest()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=SKNN self-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(5));
        var xml = "<TREN_18><HO_TEN>Kiểm tra chữ ký</HO_TEN></TREN_18>";
        var signature = SignXml(cert, xml);
        if (!VerifyXmlSignature(cert, xml, signature) || VerifyXmlSignature(cert, xml + " ", signature))
            throw new InvalidOperationException("Kiểm thử ký số thất bại.");
        foreach (var sample in new[] {
            ("{\"push\":{\"status_code\":200,\"body\":{\"code\":200}}}", true, false),
            ("{\"push\":{\"status_code\":200,\"body\":{\"code\":500}}}", false, true),
            ("{\"push\":{\"status_code\":200,\"body\":{\"raw\":\"unknown\"}}}", false, false),
            ("{\"push\":{\"status_code\":200,\"body\":{\"header\":{\"res_code\":\"CM_INVALID_REQUEST\"}}}}", false, true) })
        {
            using var json = JsonDocument.Parse(sample.Item1);
            if (IsRemoteAccepted(json.RootElement) != sample.Item2 || HasExplicitFailure(json.RootElement) != sample.Item3)
                throw new InvalidOperationException("Kiểm thử phân loại phản hồi thất bại.");
        }
    }

    private static bool HasExplicitFailure(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return false;
        if (root.TryGetProperty("push", out var push)) return HasExplicitFailure(push);
        if (root.TryGetProperty("body", out var body) && HasExplicitFailure(body)) return true;
        if (root.TryGetProperty("header", out var header) && HasExplicitFailure(header)) return true;
        if (root.TryGetProperty("res_code", out var resultCode) && !IsSuccessCode(resultCode.ToString())) return true;
        if (root.TryGetProperty("code", out var code) && !IsSuccessCode(code.ToString())) return true;
        return root.TryGetProperty("success", out var flag) && flag.ValueKind == JsonValueKind.False;
    }

    private static int? GetRemoteStatusCode(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("push", out var push) && push.ValueKind == JsonValueKind.Object && push.TryGetProperty("status_code", out var status) && status.TryGetInt32(out var code)) return code;
        return null;
    }

    private static string? FindString(JsonElement element, string[] candidates)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (candidates.Contains(property.Name, StringComparer.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString();
                var nested = FindString(property.Value, candidates); if (nested is not null) return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) { var nested = FindString(child, candidates); if (nested is not null) return nested; }
        return null;
    }

    private void ExportErrorsAndResponses()
    {
        if (_rows.Count == 0)
        {
            MessageBox.Show(this, "Hãy tải hồ sơ trước khi xuất.", "Chưa có dữ liệu", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var campaignId = (_campaigns.SelectedItem as CampaignDto)?.CampaignId;
        using var dialog = new SaveFileDialog
        {
            Title = "Xuất lỗi và phản hồi liên thông",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            DefaultExt = "xlsx",
            AddExtension = true,
            FileName = $"Loi_phan_hoi_lien_thong_{campaignId?.ToString() ?? "danh_sach"}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var rows = _rows.Select((row, index) => new[]
            {
                (index + 1).ToString(), row.ExamId.ToString(), row.PatientName, row.Shs,
                row.ExamCode, row.ReadinessText, row.State, row.Detail,
            });
            WriteErrorsWorkbook(dialog.FileName, rows);
            SetStatus($"Đã xuất {_rows.Count} hồ sơ ra file Excel: {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không thể xuất file Excel: " + ex.Message, "Lỗi xuất file", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void WriteErrorsWorkbook(string path, IEnumerable<string[]> rows)
    {
        const string contentTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>";
        const string relationships = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>";
        const string workbook = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Loi va phan hoi\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";
        const string workbookRelationships = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>";
        const string styles = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"2\"><font><sz val=\"10\"/><name val=\"Arial\"/></font><font><b/><color rgb=\"FFFFFFFF\"/><sz val=\"10\"/><name val=\"Arial\"/></font></fonts><fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF198754\"/><bgColor indexed=\"64\"/></patternFill></fill></fills><borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs><cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/></cellXfs></styleSheet>";
        var headers = new[] { "STT", "ExamId", "Họ tên", "SHS", "Mã lần khám", "Điều kiện", "Trạng thái batch", "Lỗi / phản hồi" };
        var allRows = new[] { headers }.Concat(rows).ToList();
        var sheet = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><cols><col min=\"1\" max=\"1\" width=\"8\" customWidth=\"1\"/><col min=\"2\" max=\"2\" width=\"12\" customWidth=\"1\"/><col min=\"3\" max=\"3\" width=\"28\" customWidth=\"1\"/><col min=\"4\" max=\"4\" width=\"10\" customWidth=\"1\"/><col min=\"5\" max=\"5\" width=\"26\" customWidth=\"1\"/><col min=\"6\" max=\"6\" width=\"18\" customWidth=\"1\"/><col min=\"7\" max=\"7\" width=\"18\" customWidth=\"1\"/><col min=\"8\" max=\"8\" width=\"70\" customWidth=\"1\"/></cols><sheetData>");
        for (var rowIndex = 0; rowIndex < allRows.Count; rowIndex++)
        {
            sheet.Append($"<row r=\"{rowIndex + 1}\">");
            for (var columnIndex = 0; columnIndex < allRows[rowIndex].Length; columnIndex++)
            {
                var column = ((char)('A' + columnIndex)).ToString();
                var style = rowIndex == 0 ? " s=\"1\"" : "";
                sheet.Append($"<c r=\"{column}{rowIndex + 1}\" t=\"inlineStr\"{style}><is><t xml:space=\"preserve\">{XmlEscape(allRows[rowIndex][columnIndex])}</t></is></c>");
            }
            sheet.Append("</row>");
        }
        sheet.Append("</sheetData></worksheet>");

        using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        using var archive = new ZipArchive(file, ZipArchiveMode.Create);
        WriteZipEntry(archive, "[Content_Types].xml", contentTypes);
        WriteZipEntry(archive, "_rels/.rels", relationships);
        WriteZipEntry(archive, "xl/workbook.xml", workbook);
        WriteZipEntry(archive, "xl/_rels/workbook.xml.rels", workbookRelationships);
        WriteZipEntry(archive, "xl/styles.xml", styles);
        WriteZipEntry(archive, "xl/worksheets/sheet1.xml", sheet.ToString());
    }

    private static void WriteZipEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string XmlEscape(string? value) => System.Security.SecurityElement.Escape(value ?? "") ?? "";

    private static (int Missing, long Numeric, string Text) ShsSortKey(string? shs)
    {
        var text = (shs ?? "").Trim();
        return long.TryParse(text, out var numeric)
            ? (0, numeric, text)
            : (1, long.MaxValue, text);
    }

    private void UpdateRunEnabled() => _run.Enabled = !_busy && _rows.Any(row => row.Selected && row.Ready && !row.IsCurrentlyLinked) && _certificates.SelectedItem is CertificateChoice;
    private void UpdateExportEnabled() => _exportErrors.Enabled = !_busy && _rows.Count > 0;
    private bool _busy;
    private void SetBusy(bool busy, string? message = null) { _busy = busy; _load.Enabled = !busy; if (message is not null) SetStatus(message); UpdateRunEnabled(); UpdateExportEnabled(); }
    private void SetStatus(string message) { _status.Text = message; }
    private static string Limit(string text, int length) => text.Length <= length ? text : text[..length];

    private sealed class CertificateChoice
    {
        public CertificateChoice(X509Certificate2 certificate) => Certificate = certificate;
        public X509Certificate2 Certificate { get; }
        public override string ToString()
        {
            var subject = string.IsNullOrWhiteSpace(Certificate.Subject)
                ? Certificate.GetNameInfo(X509NameType.SimpleName, false)
                : Certificate.Subject;
            return $"{subject} · Serial: {Certificate.SerialNumber} · Hết hạn: {Certificate.NotAfter:dd/MM/yyyy}";
        }
    }

    private sealed class BatchExamRow
    {
        public int Sequence { get; set; }
        public bool Selected { get; set; }
        public long PatientId { get; set; }
        public string Mst { get; set; } = "";
        public long ExamId { get; set; }
        public string PatientName { get; set; } = "";
        public string Shs { get; set; } = "";
        public string ExamCode { get; set; } = "";
        public bool Ready { get; set; }
        public bool SuccessfullyPushed { get; set; }
        public bool IsCurrentlyLinked { get; set; }
        public string ReadinessText { get; set; } = "";
        public string State { get; set; } = "Chưa chạy";
        public string Detail { get; set; } = "";
    }

    private sealed record BatchHistoryRow(BatchDto Batch, BatchItemDto Item);

    private static bool BatchHistoryMatches(BatchHistoryRow entry, string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return true;
        var searchable = string.Join(" ", entry.Batch.BatchId, entry.Batch.CampaignId, entry.Item.ExamId,
            entry.Item.Status, entry.Item.MessageId, entry.Item.TransactionCode, entry.Item.LastError, entry.Item.ResponsePayload);
        return searchable.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class CompanyDto
    {
        [JsonPropertyName("company_id")] public long CompanyId { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("mst")] public string Mst { get; set; } = "";
        public override string ToString() => Name;
    }
    private sealed class CampaignDto { [JsonPropertyName("campaign_id")] public long CampaignId { get; set; } [JsonPropertyName("campaign_name")] public string CampaignName { get; set; } = ""; }
    private sealed class ReadinessErrorDto { [JsonPropertyName("field_name")] public string FieldName { get; set; } = ""; }
    private sealed class ExamDto
    {
        [JsonPropertyName("exam_id")] public long ExamId { get; set; }
        [JsonPropertyName("patient_id")] public long PatientId { get; set; }
        [JsonPropertyName("exam_code")] public string ExamCode { get; set; } = "";
        [JsonPropertyName("patient_name")] public string PatientName { get; set; } = "";
        [JsonPropertyName("shs")] public string? Shs { get; set; }
        [JsonPropertyName("mst")] public string? Mst { get; set; }
        [JsonPropertyName("lien_thong_status")] public string? LienThongStatus { get; set; }
        [JsonPropertyName("lien_thong_successful")] public bool LienThongSuccessful { get; set; }
        [JsonPropertyName("ready")] public bool Ready { get; set; }
        [JsonPropertyName("readiness_errors")] public List<ReadinessErrorDto>? ReadinessErrors { get; set; }
    }
    private sealed class XmlPreviewDto { [JsonPropertyName("xml")] public string Xml { get; set; } = ""; [JsonPropertyName("ready")] public bool Ready { get; set; } }
    private sealed class BatchDto
    {
        [JsonPropertyName("batch_id")] public long BatchId { get; set; }
        [JsonPropertyName("company_id")] public long CompanyId { get; set; }
        [JsonPropertyName("campaign_id")] public long CampaignId { get; set; }
        [JsonPropertyName("status")] public string Status { get; set; } = "";
        [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
        [JsonPropertyName("items")] public List<BatchItemDto> Items { get; set; } = [];
    }
    private sealed class BatchItemDto
    {
        [JsonPropertyName("batch_item_id")] public long BatchItemId { get; set; }
        [JsonPropertyName("exam_id")] public long ExamId { get; set; }
        [JsonPropertyName("status")] public string Status { get; set; } = "";
        [JsonPropertyName("last_error")] public string? LastError { get; set; }
        [JsonPropertyName("message_id")] public string? MessageId { get; set; }
        [JsonPropertyName("transaction_code")] public string? TransactionCode { get; set; }
        [JsonPropertyName("response_payload")] public string? ResponsePayload { get; set; }
    }
}





