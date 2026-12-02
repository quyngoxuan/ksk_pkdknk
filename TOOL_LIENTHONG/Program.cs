using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using System.Drawing.Drawing2D;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KskLienthong;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new NativeHomeForm());
    }
}

internal sealed class NativeHomeForm : Form
{
    private AppSettings _settings = AppSettings.Load();

    public NativeHomeForm()
    {
        Text = "KSK Liên thông dữ liệu — Desktop";
        Width = 880;
        Height = 605;
        MinimumSize = new Size(770, 528);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(248, 250, 255);
        if (!File.Exists(AppSettings.IniPath)) _settings.Save();

        var header = new DashboardHeader { Dock = DockStyle.Top, Height = 140 };
        var title = new Label
        {
            Text = "LIÊN THÔNG HỒ SƠ KHÁM SỨC KHỎE", Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = Color.White, BackColor = Color.Transparent, AutoSize = true, Location = new Point(135, 38)
        };
        var subtitle = new Label
        {
            Text = "Ký số USB Token và gửi dữ liệu an toàn", Font = new Font("Segoe UI", 10),
            ForeColor = Color.FromArgb(230, 243, 255), BackColor = Color.Transparent, AutoSize = true, Location = new Point(137, 74)
        };
        var settingsIcon = new SettingsIconButton { Size = new Size(60, 64), Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(725, 35) };
        header.SizeChanged += (_, _) => settingsIcon.Left = header.ClientSize.Width - settingsIcon.Width - 20;
        header.Controls.Add(title); header.Controls.Add(subtitle); header.Controls.Add(settingsIcon);

        var batch = new DashboardCard("Liên thông nhiều hồ sơ", "Ký và gửi theo danh sách hồ sơ", Color.FromArgb(18, 181, 140), Color.FromArgb(24, 132, 107), DashboardCardKind.Batch) { Dock = DockStyle.Fill, Margin = new Padding(14) };
        var ministryJson = new DashboardCard("CSDL sức khỏe BYT (JSON)", "Luồng JSON/base64 theo Phụ lục 02", Color.FromArgb(46, 137, 240), Color.FromArgb(29, 101, 207), DashboardCardKind.Json) { Dock = DockStyle.Fill, Margin = new Padding(14) };
        batch.Click += (_, _) => { using var form = new BatchLinkageForm(_settings); form.ShowDialog(this); };
        ministryJson.Click += (_, _) => { using var form = new MinistryJsonLinkageForm(_settings); form.ShowDialog(this); };
        settingsIcon.Click += (_, _) =>
        {
            using var dialog = new SettingsForm(_settings);
            if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } updated)
            {
                updated.Save(); _settings = updated;
            }
        };
        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 22, 22, 18), ColumnCount = 2, RowCount = 1, BackColor = Color.FromArgb(248, 250, 255) };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        cards.Controls.Add(batch, 0, 0); cards.Controls.Add(ministryJson, 1, 0);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom, Height = 42, BackColor = Color.FromArgb(241, 245, 253)
        };
        var copyright = new Label
        {
            Text = "◈  © 2026 Phòng khám đa khoa Ngọc Khánh · Hệ thống liên thông hồ sơ khám sức khỏe",
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(60, 81, 116), BackColor = Color.Transparent, Font = new Font("Segoe UI", 8)
        };
        var apiStatus = new Label
        {
            Text = "● Đang kiểm tra...", AutoSize = true, Anchor = AnchorStyles.Right | AnchorStyles.Top,
            ForeColor = Color.FromArgb(105, 116, 136), BackColor = Color.Transparent, Font = new Font("Segoe UI", 8, FontStyle.Bold),
            Location = new Point(Width - 135, 13)
        };
        footer.SizeChanged += (_, _) => apiStatus.Left = footer.ClientSize.Width - apiStatus.Width - 18;
        footer.Controls.Add(copyright); footer.Controls.Add(apiStatus);
        var content = new Panel { Dock = DockStyle.Fill };
        content.Controls.Add(cards);
        Controls.Add(content); Controls.Add(footer); Controls.Add(header);
        Shown += async (_, _) => await UpdateApiConnectionStatusAsync(apiStatus);
    }

    private async Task UpdateApiConnectionStatusAsync(Label apiStatus)
    {
        SetApiStatus(apiStatus, "● Đang kiểm tra...", Color.FromArgb(105, 116, 136));
        // API nội bộ thường phản hồi rất nhanh. Giữ trạng thái này một nhịp ngắn
        // để người dùng luôn nhìn thấy ứng dụng đang kiểm tra kết nối.
        await Task.Delay(800);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync($"{_settings.ApiBaseUrl.TrimEnd('/')}/health");
            if (response.IsSuccessStatusCode)
            {
                SetApiStatus(apiStatus, "● Sẵn sàng", Color.FromArgb(17, 180, 119));
            }
            else
            {
                SetApiStatus(apiStatus, "● Chưa sẵn sàng", Color.FromArgb(210, 54, 63));
            }
        }
        catch
        {
            SetApiStatus(apiStatus, "● Chưa sẵn sàng", Color.FromArgb(210, 54, 63));
        }
    }

    private static void SetApiStatus(Label apiStatus, string text, Color color)
    {
        apiStatus.Text = text;
        apiStatus.ForeColor = color;
        if (apiStatus.Parent is { } parent)
            apiStatus.Left = parent.ClientSize.Width - apiStatus.Width - 18;
    }

    private enum DashboardCardKind { Batch, Json }

    private sealed class DashboardHeader : Panel
    {
        public DashboardHeader()
        {
            DoubleBuffered = true;
            Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var background = new LinearGradientBrush(ClientRectangle, Color.FromArgb(31, 147, 249), Color.FromArgb(12, 91, 204), 20f);
                e.Graphics.FillRectangle(background, ClientRectangle);
                using var wave = new SolidBrush(Color.FromArgb(38, 255, 255, 255));
                e.Graphics.FillEllipse(wave, Width - 480, -200, 620, 390);
                e.Graphics.FillEllipse(wave, Width - 260, 90, 500, 220);
                using var white = new SolidBrush(Color.White);
                e.Graphics.FillEllipse(white, 33, 51, 42, 39); e.Graphics.FillEllipse(white, 52, 35, 42, 55); e.Graphics.FillEllipse(white, 79, 51, 42, 39); e.Graphics.FillRectangle(white, 52, 68, 43, 23);
                using var uploadPen = new Pen(Color.FromArgb(17, 122, 226), 7) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                e.Graphics.DrawLine(uploadPen, 73, 81, 73, 57); e.Graphics.DrawLine(uploadPen, 73, 57, 62, 68); e.Graphics.DrawLine(uploadPen, 73, 57, 84, 68);
            };
        }
    }

    private sealed class SettingsIconButton : Control
    {
        private bool _hover;
        public SettingsIconButton()
        {
            DoubleBuffered = true; SetStyle(ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent;
            Cursor = Cursors.Hand; AccessibleName = "Cấu hình kết nối";
            MouseEnter += (_, _) => { _hover = true; Invalidate(); }; MouseLeave += (_, _) => { _hover = false; Invalidate(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var box = new SolidBrush(_hover ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(30, 255, 255, 255));
            using var border = new Pen(Color.FromArgb(120, 220, 240, 255), 2);
            using var path = RoundedPath(new Rectangle(6, 3, 48, 48), 10);
            e.Graphics.FillPath(box, path); e.Graphics.DrawPath(border, path);
            using var gear = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            e.Graphics.DrawEllipse(gear, 22, 17, 16, 16);
            for (var i = 0; i < 8; i++) { var a = i * Math.PI / 4; var cx = 30 + (float)Math.Cos(a) * 13; var cy = 25 + (float)Math.Sin(a) * 13; var ex = 30 + (float)Math.Cos(a) * 17; var ey = 25 + (float)Math.Sin(a) * 17; e.Graphics.DrawLine(gear, cx, cy, ex, ey); }
            TextRenderer.DrawText(e.Graphics, "Cài đặt", new Font("Segoe UI", 7, FontStyle.Bold), new Rectangle(0, 52, Width, 12), Color.White, TextFormatFlags.HorizontalCenter);
        }
        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            var path = new GraphicsPath(); var diameter = radius * 2;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90); path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90); path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90); path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure(); return path;
        }
    }

    private sealed class DashboardCard : Control
    {
        private readonly string _title;
        private readonly string _description;
        private readonly Color _start;
        private readonly Color _end;
        private readonly DashboardCardKind _kind;
        private bool _hover;
        public DashboardCard(string title, string description, Color start, Color end, DashboardCardKind kind)
        {
            _title = title; _description = description; _start = start; _end = end; _kind = kind;
            DoubleBuffered = true; Cursor = Cursors.Hand; MinimumSize = new Size(250, 230);
            MouseEnter += (_, _) => { _hover = true; Invalidate(); }; MouseLeave += (_, _) => { _hover = false; Invalidate(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(2, 2, Width - 5, Height - 5);
            using var path = RoundedPath(bounds, 24);
            using var brush = new LinearGradientBrush(bounds, _start, _end, 35f);
            e.Graphics.FillPath(brush, path);
            using var wave = new SolidBrush(Color.FromArgb(35, 255, 255, 255)); e.Graphics.FillEllipse(wave, Width - 260, Height - 110, 410, 210);
            using var line = new Pen(Color.FromArgb(_hover ? 230 : 135, 255, 255, 255), _hover ? 3 : 1.5f); e.Graphics.DrawPath(line, path);
            var contentX = 42;
            var iconY = 30;
            var titleY = Math.Max(100, (int)(Height * .37));
            var descriptionY = titleY + 35;
            var buttonWidth = Math.Min(220, Width - 84);
            var buttonHeight = 50;
            var buttonY = Math.Max(descriptionY + 38, Height - 70);
            DrawDocumentIcon(e.Graphics, new Point(contentX, iconY), _kind == DashboardCardKind.Batch);
            TextRenderer.DrawText(e.Graphics, _title, new Font("Segoe UI", 13, FontStyle.Bold), new Rectangle(contentX, titleY, Width - 72, 30), Color.White, TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, _description, new Font("Segoe UI", 9), new Rectangle(contentX, descriptionY, Width - 72, 28), Color.FromArgb(240, 255, 255, 255), TextFormatFlags.Left);
            var button = new Rectangle(contentX, buttonY, buttonWidth, buttonHeight);
            using var buttonBrush = new SolidBrush(Color.FromArgb(248, 252, 255)); using var buttonPath = RoundedPath(button, 32); e.Graphics.FillPath(buttonBrush, buttonPath);
            var iconCenterX = button.X + button.Width / 2 - 38;
            using var blue = new SolidBrush(Color.FromArgb(21, 119, 210)); e.Graphics.FillEllipse(blue, iconCenterX - 12, button.Y + 13, 24, 24);
            using var arrow = new Pen(Color.White, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round }; e.Graphics.DrawLine(arrow, iconCenterX, button.Y + 34, iconCenterX, button.Y + 22); e.Graphics.DrawLine(arrow, iconCenterX, button.Y + 22, iconCenterX - 5, button.Y + 27); e.Graphics.DrawLine(arrow, iconCenterX, button.Y + 22, iconCenterX + 5, button.Y + 27);
            TextRenderer.DrawText(e.Graphics, "Bắt đầu", new Font("Segoe UI", 11, FontStyle.Bold), new Rectangle(iconCenterX + 22, button.Y + 12, 90, 26), Color.FromArgb(17, 105, 180), TextFormatFlags.Left);
        }
        private static void DrawDocumentIcon(Graphics graphics, Point location, bool check)
        {
            using var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            graphics.DrawRectangle(pen, location.X, location.Y, 44, 58); graphics.DrawLine(pen, location.X + 29, location.Y, location.X + 44, location.Y + 15); graphics.DrawLine(pen, location.X + 29, location.Y, location.X + 29, location.Y + 15); graphics.DrawLine(pen, location.X + 29, location.Y + 15, location.X + 44, location.Y + 15);
            graphics.DrawLine(pen, location.X + 11, location.Y + 27, location.X + 30, location.Y + 27); graphics.DrawLine(pen, location.X + 11, location.Y + 40, location.X + 28, location.Y + 40);
            if (check) { graphics.DrawEllipse(pen, location.X + 34, location.Y + 40, 28, 28); graphics.DrawLine(pen, location.X + 40, location.Y + 54, location.X + 46, location.Y + 60); graphics.DrawLine(pen, location.X + 46, location.Y + 60, location.X + 57, location.Y + 47); }
            else { graphics.DrawEllipse(pen, location.X + 34, location.Y + 40, 28, 28); TextRenderer.DrawText(graphics, "</>", new Font("Segoe UI", 7, FontStyle.Bold), new Rectangle(location.X + 37, location.Y + 49, 22, 15), Color.White, TextFormatFlags.HorizontalCenter); }
        }
        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            var path = new GraphicsPath(); var diameter = radius * 2;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90); path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90); path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90); path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure(); return path;
        }
    }
}

internal sealed class MainForm : Form
{
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill };
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(8), Text = "Đang khởi động Local Signer…" };
    private AppSettings _settings = AppSettings.Default;
    private WebApplication? _signer;

    public MainForm()
    {
        Text = "KSK – Liên thông HSSK Hà Nội";
        Width = 1440;
        Height = 920;
        MinimumSize = new Size(1000, 700);
        StartPosition = FormStartPosition.CenterScreen;
        var settingsItem = new ToolStripMenuItem("Cấu hình…");
        settingsItem.Click += (_, _) => Configure();
        var signatureImageItem = new ToolStripMenuItem("Mã hóa ảnh chữ ký Base64…");
        signatureImageItem.Click += (_, _) =>
        {
            using var form = new SignatureImageForm();
            form.ShowDialog(this);
        };
        var menu = new MenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Thiết lập", null, settingsItem));
        menu.Items.Add(new ToolStripMenuItem("Công cụ", null, signatureImageItem));
        MainMenuStrip = menu;
        Controls.Add(menu);
        Controls.Add(_webView);
        Controls.Add(new StatusStrip { Items = { new ToolStripControlHost(_status) } });
        Shown += async (_, _) => await StartAsync();
        FormClosing += async (_, _) => await StopSignerAsync();
    }

    private async Task StartAsync()
    {
        try
        {
            _settings = AppSettings.Load();
            if (!File.Exists(AppSettings.IniPath)) _settings.Save();
            await StartSignerAsync();
            await _webView.EnsureCoreWebView2Async();
            _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            var startupConfig = System.Text.Json.JsonSerializer.Serialize(_settings.ToWebConfig());
            await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                $"window.KSK_DESKTOP_CONFIG={startupConfig};");
            _webView.CoreWebView2.DownloadStarting += HandleDownloadStarting;
            _webView.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                _status.Text = e.IsSuccess
                    ? $"Đã tải giao diện. API: {_settings.ApiBaseUrl} · XML: {_settings.XmlOutputDirectory}"
                    : $"Không tải được giao diện/API tại {_settings.ApiBaseUrl}. Kiểm tra kết nối máy chủ.";
            };
            _webView.CoreWebView2.Navigate(AppUrl(_settings));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                $"Không thể khởi động ứng dụng.\n\n{ex.Message}\n\n" +
                "Đảm bảo WebView2 Runtime đã cài, API theo ini.txt đang chạy và cổng 18181 chưa bị Local Signer khác sử dụng.",
                "KSK Liên thông", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    private async Task StartSignerAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:18181");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            var origin = context.Request.Headers.Origin.ToString();
            if (context.Request.Path == "/health" && string.IsNullOrEmpty(origin))
            {
                await next();
                return;
            }
            if (origin != _settings.ApiOrigin)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { detail = "Origin không được phép sử dụng chữ ký số." });
                return;
            }
            context.Response.Headers.AccessControlAllowOrigin = _settings.ApiOrigin;
            context.Response.Headers.AccessControlAllowMethods = "GET, POST, OPTIONS";
            context.Response.Headers.AccessControlAllowHeaders = "Content-Type";
            if (HttpMethods.IsOptions(context.Request.Method))
            {
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;
            }
            await next();
        });

        app.MapGet("/health", () => Results.Ok(new { status = "ok", store = "CurrentUser/My", algorithm = "RSA-SHA256" }));
        // Certificate selection is deliberately performed in the native Windows process,
        // never by the browser.  Token CSP/KSP remains responsible for private-key access
        // and for presenting any provider PIN prompt when the signature is created.
        app.MapPost("/select-certificate", async () => await SelectCertificateFromNativeUiAsync());
        app.MapPost("/sign", (SignRequest request) => Sign(request));
        await app.StartAsync();
        _signer = app;
    }

    private static string AppUrl(AppSettings settings) => $"{settings.ApiBaseUrl.TrimEnd('/')}/lienthong.html";

    private void HandleDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_settings.XmlOutputDirectory);
            var safeName = Path.GetFileName(e.ResultFilePath);
            if (string.IsNullOrWhiteSpace(safeName)) safeName = $"KSK_{DateTime.Now:yyyyMMdd_HHmmss}.xml";
            if (!safeName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) safeName += ".xml";
            e.ResultFilePath = Path.Combine(_settings.XmlOutputDirectory, safeName);
            _status.Text = $"File XML sẽ lưu tại: {e.ResultFilePath}";
        }
        catch (Exception ex)
        {
            e.Cancel = true;
            MessageBox.Show(this, $"Không thể lưu file XML vào thư mục đã cấu hình.\n\n{ex.Message}",
                "Lỗi lưu XML", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void Configure()
    {
        using var dialog = new SettingsForm(_settings);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Result is not { } updated) return;
        var apiChanged = !string.Equals(_settings.ApiBaseUrl, updated.ApiBaseUrl, StringComparison.OrdinalIgnoreCase);
        if (apiChanged && MessageBox.Show(this,
                "Thay đổi API sẽ tải lại giao diện và xóa dữ liệu chưa lưu trên trang. Tiếp tục?",
                "Đổi máy chủ API", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        try
        {
            updated.Save();
            _settings = updated;
            if (_webView.CoreWebView2 is not null)
            {
                if (apiChanged)
                {
                    _webView.CoreWebView2.Navigate(AppUrl(_settings));
                }
                else
                {
                    var config = System.Text.Json.JsonSerializer.Serialize(_settings.ToWebConfig());
                    await _webView.CoreWebView2.ExecuteScriptAsync($"window.applyKskDesktopSettings?.({config});");
                    _status.Text = $"Đã lưu cấu hình. API: {_settings.ApiBaseUrl} · XML: {_settings.XmlOutputDirectory}";
                }
            }
            MessageBox.Show(this, $"Đã lưu cấu hình vào:\n{AppSettings.IniPath}", "Cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không lưu được ini.txt.\n\n{ex.Message}", "Lỗi cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private Task<IResult> SelectCertificateFromNativeUiAsync()
    {
        var completion = new TaskCompletionSource<IResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        BeginInvoke(new Action(() =>
        {
            try
            {
                using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                var available = new X509Certificate2Collection();
                foreach (var certificate in store.Certificates)
                {
                    try
                    {
                        using var rsa = certificate.GetRSAPublicKey();
                        if (rsa is not null && certificate.HasPrivateKey) available.Add(certificate);
                    }
                    catch (CryptographicException)
                    {
                        // Ignore certificates that cannot be used by an RSA CSP/KSP.
                    }
                }

                if (available.Count == 0)
                {
                    completion.TrySetResult(Results.NotFound(new { detail = "KhÃ´ng tÃ¬m tháº¥y chá»©ng thÆ° RSA trong CurrentUser\\My. HÃ£y kiá»ƒm tra Token Manager NC-CA." }));
                    return;
                }

                var selected = X509Certificate2UI.SelectFromCollection(
                    available,
                    "Chá»n chá»©ng thÆ° sá»‘",
                    "Chá»n chá»©ng thÆ° trÃªn USB Token Ä‘á»ƒ kÃ½. MÃ£ PIN chá»‰ Ä‘Æ°á»£c nháº­p trong cá»­a sá»• CSP/Token Manager.",
                    X509SelectionFlag.SingleSelection);
                if (selected.Count == 0)
                {
                    completion.TrySetResult(Results.Ok(new { cancelled = true }));
                    return;
                }

                var chosenCertificate = selected[0];
                completion.TrySetResult(Results.Ok(new
                {
                    certificate = new CertificateInfo(
                        chosenCertificate.Thumbprint ?? string.Empty,
                        chosenCertificate.Subject,
                        chosenCertificate.Issuer,
                        chosenCertificate.SerialNumber,
                        chosenCertificate.NotBefore.ToUniversalTime().ToString("O"),
                        chosenCertificate.NotAfter.ToUniversalTime().ToString("O"),
                        string.IsNullOrWhiteSpace(chosenCertificate.FriendlyName) ? null : chosenCertificate.FriendlyName)
                }));
            }
            catch (CryptographicException)
            {
                completion.TrySetResult(Results.Json(new { detail = "Windows CSP/KSP khÃ´ng thá»ƒ má»Ÿ danh sÃ¡ch chá»©ng thÆ°. Kiá»ƒm tra Token vÃ  Token Manager." }, statusCode: StatusCodes.Status503ServiceUnavailable));
            }
            catch (Exception ex)
            {
                completion.TrySetResult(Results.Json(new { detail = $"KhÃ´ng thá»ƒ chá»n chá»©ng thÆ°: {ex.Message}" }, statusCode: StatusCodes.Status500InternalServerError));
            }
        }));
        return completion.Task;
    }

    private static IResult Sign(SignRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CertificateId) || request.CertificateId.Length > 128 ||
            request.CertificateId.Any(c => !Uri.IsHexDigit(c)))
            return Results.BadRequest(new { detail = "certificate_id không hợp lệ." });
        if (string.IsNullOrEmpty(request.Content)) return Results.BadRequest(new { detail = "Nội dung ký rỗng." });
        if (Encoding.UTF8.GetByteCount(request.Content) > 2 * 1024 * 1024)
            return Results.Json(new { detail = "Nội dung ký vượt quá 2 MiB." }, statusCode: StatusCodes.Status413PayloadTooLarge);
        if (request.ContentEncoding != "utf-8") return Results.BadRequest(new { detail = "Chỉ chấp nhận nội dung UTF-8." });

        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            var thumbprint = request.CertificateId.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
            var certificate = store.Certificates.Cast<X509Certificate2>()
                .FirstOrDefault(cert => string.Equals(cert.Thumbprint?.Replace(" ", "", StringComparison.Ordinal), thumbprint, StringComparison.OrdinalIgnoreCase));
            if (certificate is null) return Results.NotFound(new { detail = "Không tìm thấy chứng thư đã chọn trong CurrentUser\\My." });

            using (certificate)
            using (var rsa = certificate.GetRSAPrivateKey())
            {
                if (rsa is null) return Results.BadRequest(new { detail = "Chứng thư không có khóa RSA hoặc Windows không truy cập được Token." });
                // The key operation is delegated to the Windows CSP/KSP. Any Token PIN prompt is owned by its provider.
                var signature = rsa.SignData(Encoding.UTF8.GetBytes(request.Content), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                return Results.Ok(new SignResponse(Convert.ToBase64String(signature), certificate.Thumbprint ?? thumbprint));
            }
        }
        catch (CryptographicException)
        {
            return Results.Json(new { detail = "Windows CSP/KSP không thể ký. Kiểm tra Token, chứng thư và hộp thoại PIN của nhà cung cấp." }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private async Task StopSignerAsync()
    {
        if (_signer is null) return;
        await _signer.StopAsync();
        await _signer.DisposeAsync();
        _signer = null;
    }
}

internal sealed record CertificateInfo(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("issuer")] string Issuer,
    [property: JsonPropertyName("serial_number")] string SerialNumber,
    [property: JsonPropertyName("valid_from")] string ValidFrom,
    [property: JsonPropertyName("valid_to")] string ValidTo,
    [property: JsonPropertyName("friendly_name")] string? FriendlyName);

internal sealed record SignRequest(
    [property: JsonPropertyName("certificate_id")] string CertificateId,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("content_encoding")] string ContentEncoding = "utf-8",
    [property: JsonPropertyName("purpose")] string Purpose = "hssk-kham-suc-khoe");

internal sealed record SignResponse(
    [property: JsonPropertyName("signature")] string Signature,
    [property: JsonPropertyName("certificate_id")] string CertificateId,
    [property: JsonPropertyName("algorithm")] string Algorithm = "RSA-SHA256");
