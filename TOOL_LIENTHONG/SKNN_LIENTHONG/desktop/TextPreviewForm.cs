using System.Text;
using System.Text.Json;

namespace SknnLienthong;

internal sealed class TextPreviewForm : Form
{
    public TextPreviewForm(string title, string content, string? directory = null, string? fileName = null)
    {
        Text = title; Width = 1050; Height = 740; StartPosition = FormStartPosition.CenterParent;
        var output = new TextBox { Text = content, Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10) };
        var save = new Button { Text = "Lưu tệp…", Dock = DockStyle.Bottom, Height = 40, Visible = fileName is not null };
        save.Click += (_, _) =>
        {
            try
            {
                if (directory is not null) Directory.CreateDirectory(directory);
                using var picker = new SaveFileDialog { FileName = fileName, InitialDirectory = directory,
                    Filter = "XML (*.xml)|*.xml|Tất cả tệp (*.*)|*.*" };
                if (picker.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(picker.FileName))
                    File.WriteAllText(picker.FileName, content, new UTF8Encoding(false));
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Không lưu được tệp"); }
        };
        Controls.Add(output); Controls.Add(save);
    }
}

internal sealed class AuditHistoryForm : Form
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    public AuditHistoryForm(AppSettings settings, string channel)
    {
        Text = "Nhật ký liên thông " + channel.ToUpperInvariant(); Width = 1100; Height = 700;
        StartPosition = FormStartPosition.CenterParent;
        var output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10) };
        var reload = new Button { Text = "Tải lại nhật ký", Dock = DockStyle.Bottom, Height = 40 };
        async Task LoadHistory()
        {
            reload.Enabled = false;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get,
                    settings.ApiBaseUrl.TrimEnd('/') + "/api/v1/lien-thong/batches?limit=100&channel=" + channel);
                request.Headers.Add("X-API-Key", settings.BatchApiKey);
                using var response = await _http.SendAsync(request);
                response.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                output.Text = JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions { WriteIndented = true });
            }
            catch (Exception ex) { output.Text = "Không tải được nhật ký: " + ex.Message; }
            finally { reload.Enabled = true; }
        }
        Shown += async (_, _) => await LoadHistory(); reload.Click += async (_, _) => await LoadHistory();
        Controls.Add(output); Controls.Add(reload); FormClosed += (_, _) => _http.Dispose();
    }
}
