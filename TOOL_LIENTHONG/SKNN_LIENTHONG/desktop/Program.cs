using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using System.Drawing.Drawing2D;

namespace SknnLienthong;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--readiness-smoke"))
        {
            ReadinessSmoke.RunAsync().GetAwaiter().GetResult();
            return;
        }
        if (args.Contains("--self-test"))
        {
            BatchLinkageForm.RunSelfTest();
            Console.WriteLine("PASS: RSA-SHA256, tamper detection, gateway response classification");
            return;
        }
        if (args.Contains("--configure-local"))
        {
            var key = Environment.GetEnvironmentVariable("SKNN_SETUP_API_KEY");
            if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Thiếu API key để cấu hình.");
            (AppSettings.Default with { ApiBaseUrl = "http://127.0.0.1:8012", BatchApiKey = key }).Save();
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new NativeHomeForm());
    }
}

internal sealed class NativeHomeForm : Form
{
    private AppSettings _settings = AppSettings.Load();

    public NativeHomeForm()
    {
        Text = "SKNN Liên thông dữ liệu — Desktop";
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
            Text = "Bước 2 · Kiểm tra điều kiện dữ liệu liên thông", Font = new Font("Segoe UI", 10),
            ForeColor = Color.FromArgb(230, 243, 255), BackColor = Color.Transparent, AutoSize = true, Location = new Point(137, 74)
        };
        var settingsIcon = new SettingsIconButton { Size = new Size(60, 64), Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(725, 35) };
        header.SizeChanged += (_, _) => settingsIcon.Left = header.ClientSize.Width - settingsIcon.Width - 20;
        header.Controls.Add(title); header.Controls.Add(subtitle); header.Controls.Add(settingsIcon);

        var batch = new DashboardCard("Kiểm tra HSSK (XML)", "Kiểm tra thông tin trước khi ký và gửi", Color.FromArgb(18, 181, 140), Color.FromArgb(24, 132, 107), DashboardCardKind.Batch) { Dock = DockStyle.Fill, Margin = new Padding(14) };
        var ministryJson = new DashboardCard("Kiểm tra BYT (JSON)", "Xem thông tin còn thiếu của từng hồ sơ", Color.FromArgb(46, 137, 240), Color.FromArgb(29, 101, 207), DashboardCardKind.Json) { Dock = DockStyle.Fill, Margin = new Padding(14) };
        batch.Click += (_, _) => { using var form = new ReadinessForm(_settings, "hssk"); form.ShowDialog(this); };
        ministryJson.Click += (_, _) => { using var form = new ReadinessForm(_settings, "byt"); form.ShowDialog(this); };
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
        var menu = new MenuStrip();
        var signatures = new ToolStripMenuItem("Ảnh chữ ký → Base64");
        signatures.Click += (_, _) => { using var form = new SignatureImageForm(); form.ShowDialog(this); };
        menu.Items.Add(signatures);
        var mapping = new ToolStripMenuItem("Danh mục & mã liên thông");
        mapping.Click += (_, _) => { using var form = new MappingConfigForm(_settings); form.ShowDialog(this); };
        menu.Items.Add(mapping);
        var content = new Panel { Dock = DockStyle.Fill };
        content.Controls.Add(cards);
        Controls.Add(content); Controls.Add(footer); Controls.Add(header); Controls.Add(menu); MainMenuStrip = menu;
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
            client.DefaultRequestHeaders.Add("X-API-Key", _settings.BatchApiKey);
            using var response = await client.GetAsync($"{_settings.ApiBaseUrl.TrimEnd('/')}/api/v1/health/ready");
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


