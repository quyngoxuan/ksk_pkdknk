using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace SknnLienthong;

internal sealed class MappingConfigForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private readonly DataGridView _facility = new() { Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly DataGridView _tests = new() { Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false };
    private JsonObject? _config;
    private string _hash = "";

    public MappingConfigForm(AppSettings settings)
    {
        Text = "Danh mục và mã liên thông"; Width = 1100; Height = 780; StartPosition = FormStartPosition.CenterParent;
        _http.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/");
        _http.DefaultRequestHeaders.Add("X-API-Key", settings.BatchApiKey);
        _facility.Columns.Add("code", "Mã trường chuẩn"); _facility.Columns.Add("value", "Giá trị dùng chung");
        _tests.Columns.Add("code", "Mã nội bộ"); _tests.Columns.Add("name", "Tên chỉ số");
        _tests.Columns.Add("service", "Mã dịch vụ chuẩn"); _tests.Columns.Add("indicator", "Mã chỉ số chuẩn");
        _tests.Columns[0].ReadOnly = true; _tests.Columns[1].ReadOnly = true;
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var facilityTab = new TabPage("Thông tin cơ sở / giá trị dùng chung"); facilityTab.Controls.Add(_facility);
        var testsTab = new TabPage("Ánh xạ xét nghiệm"); testsTab.Controls.Add(_tests);
        tabs.TabPages.Add(facilityTab); tabs.TabPages.Add(testsTab);
        var info = new Label { Dock = DockStyle.Top, Height = 48, Padding = new Padding(8), Text = "Nhập mã do đơn vị tiếp nhận cấp. Chỉ điền giá trị dùng chung khi áp dụng cho mọi hồ sơ." };
        var save = new Button { Text = "Lưu danh mục", Dock = DockStyle.Bottom, Height = 42, Enabled = false };
        Shown += async (_, _) =>
        {
            try
            {
                using var response = await _http.GetAsync("linkage/configuration"); response.EnsureSuccessStatusCode();
                var root = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
                _config = root["configuration"]!.AsObject(); _hash = root["version_hash"]!.GetValue<string>();
                var fields = new SortedDictionary<string, string>();
                foreach (var key in new[] { "MA_CSKCB", "MA_GTIN_CSKCB", "MA_DAN_TOC", "MA_NGHE_NGHIEP", "LY_DO_VV", "DOI_TUONG", "NGUON_CHI_TRA", "MA_LOAI_KCB", "CKS_BENH_VIEN" }) fields[key] = "";
                foreach (var p in _config["facility"]!.AsObject()) fields[p.Key] = p.Value?.GetValue<string>() ?? "";
                foreach (var f in fields) _facility.Rows.Add(f.Key,f.Value);
                var codes = new HashSet<string>();
                foreach (var item in root["test_catalog"]!.AsArray())
                {
                    var code = item!["code"]?.GetValue<string>().Trim() ?? "";
                    if (code.Length == 0 || !codes.Add(code)) continue;
                    var mapped = _config["tests"]?[code];
                    _tests.Rows.Add(code,item["name"]?.GetValue<string>(),mapped?["service_code"]?.GetValue<string>(),mapped?["indicator_code"]?.GetValue<string>());
                }
                save.Enabled = true;
            }
            catch (Exception ex) { info.Text = "Không tải được danh mục: " + ex.Message; }
        };
        save.Click += async (_, _) =>
        {
            if (_config is null) return;
            save.Enabled = false;
            try
            {
                _facility.EndEdit(); _tests.EndEdit();
                var facility = new JsonObject();
                foreach (DataGridViewRow row in _facility.Rows)
                {
                    if (row.IsNewRow) continue;
                    var code = Convert.ToString(row.Cells[0].Value)?.Trim();
                    var value = Convert.ToString(row.Cells[1].Value)?.Trim();
                    if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(value)) facility.Add(code,value);
                }
                var tests = _config["tests"]!.DeepClone().AsObject();
                foreach (DataGridViewRow row in _tests.Rows)
                {
                    var code = Convert.ToString(row.Cells[0].Value)!;
                    var service = Convert.ToString(row.Cells[2].Value)?.Trim();
                    var indicator = Convert.ToString(row.Cells[3].Value)?.Trim();
                    tests.Remove(code);
                    if (!string.IsNullOrEmpty(service) || !string.IsNullOrEmpty(indicator))
                        tests[code] = new JsonObject { ["service_code"] = service ?? "", ["indicator_code"] = indicator ?? "" };
                }
                _config["facility"] = facility; _config["tests"] = tests;
                using var response = await _http.PutAsJsonAsync("linkage/configuration",new { version_hash = _hash, configuration = _config });
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex) { MessageBox.Show(this,ex.Message,"Chưa lưu được danh mục"); }
            finally { if (!IsDisposed) save.Enabled = true; }
        };
        Controls.Add(tabs); Controls.Add(info); Controls.Add(save); FormClosed += (_, _) => _http.Dispose();
    }
}
