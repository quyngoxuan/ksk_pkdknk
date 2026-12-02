using System.Net.Http.Json;
using System.Text.Json;

namespace SknnLienthong;

internal sealed class LinkageFieldsForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AllowUserToAddRows = true, AllowUserToDeleteRows = true };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 55, Padding = new Padding(8),
        Text = "Các trường bổ sung được lưu riêng cho liên thông. Nhập mã trường chuẩn ở cột bên trái." };
    private string _sourceHash = "";

    public LinkageFieldsForm(AppSettings settings, long phrId)
    {
        Text = $"Bổ sung dữ liệu liên thông — hồ sơ {phrId}"; Width = 1000; Height = 750;
        StartPosition = FormStartPosition.CenterParent;
        _http.BaseAddress = new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/");
        _http.DefaultRequestHeaders.Add("X-API-Key", settings.BatchApiKey);
        _grid.Columns.Add("field", "Mã trường chuẩn"); _grid.Columns.Add("value", "Giá trị");
        _grid.Columns[0].FillWeight = 40; _grid.Columns[1].FillWeight = 60;
        var save = new Button { Text = "Lưu dữ liệu bổ sung", Dock = DockStyle.Bottom, Height = 42, Enabled = false };
        async Task LoadFields()
        {
            try
            {
                using var response = await _http.GetAsync($"health-records/{phrId}/linkage-fields");
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var root = json.RootElement;
                _sourceHash = root.GetProperty("source_hash").GetString()!;
                var fields = new SortedDictionary<string, string>();
                foreach (var item in root.GetProperty("required_fields").EnumerateArray()) fields[item.GetString()!] = "";
                foreach (var item in root.GetProperty("fields").EnumerateObject()) fields[item.Name] = item.Value.GetString() ?? "";
                if (root.GetProperty("source_changed").GetBoolean())
                {
                    _status.Text = "Dữ liệu nguồn đã đổi. Kiểm tra lại các giá trị cũ dưới đây trước khi lưu xác nhận.";
                    foreach (var item in root.GetProperty("saved_fields").EnumerateObject()) fields[item.Name] = item.Value.GetString() ?? "";
                }
                foreach (var item in fields) _grid.Rows.Add(item.Key, item.Value);
                save.Enabled = true;
            }
            catch (Exception ex) { _status.Text = "Không tải được dữ liệu: " + ex.Message; }
        }
        save.Click += async (_, _) =>
        {
            save.Enabled = false;
            try
            {
                _grid.EndEdit();
                var fields = new Dictionary<string, string>();
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.IsNewRow) continue;
                    var key = Convert.ToString(row.Cells[0].Value)?.Trim();
                    if (string.IsNullOrEmpty(key)) continue;
                    if (!fields.TryAdd(key, Convert.ToString(row.Cells[1].Value) ?? ""))
                        throw new InvalidOperationException("Trùng mã trường " + key);
                }
                using var response = await _http.PutAsJsonAsync($"health-records/{phrId}/linkage-fields", new { source_hash = _sourceHash, fields });
                if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Chưa lưu được dữ liệu"); }
            finally { if (!IsDisposed) save.Enabled = true; }
        };
        Controls.Add(_grid); Controls.Add(_status); Controls.Add(save);
        Shown += async (_, _) => await LoadFields(); FormClosed += (_, _) => _http.Dispose();
    }
}
