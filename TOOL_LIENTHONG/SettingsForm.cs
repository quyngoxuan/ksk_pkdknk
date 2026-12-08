using System.Net;

namespace KskLienthong;

internal sealed class SettingsForm : Form
{
    private readonly TextBox _api = new();
    private readonly TextBox _xmlDirectory = new();
    private readonly TextBox _xmlPattern = new();
    private readonly TextBox _batchApiKey = new() { UseSystemPasswordChar = true };
    private readonly TextBox _ministryGatewayUrl = new();
    private readonly TextBox _ministryUsername = new();
    private readonly TextBox _ministryPassword = new() { UseSystemPasswordChar = true };
    private readonly TextBox _ministrySenderId = new();
    private readonly TextBox _ministryReceiverId = new();
    private readonly TextBox _privateKeyPath = new();
    private readonly TextBox _publicKeyPath = new();
    private readonly TextBox _gatewayKeyPath = new();

    public AppSettings? Result { get; private set; }

    public SettingsForm(AppSettings current)
    {
        Text = "Cấu hình KSK Liên thông";
        Width = 720;
        Height = 760;
        MinimumSize = new Size(650, 570);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;

        _api.Text = current.ApiBaseUrl;
        _xmlDirectory.Text = current.XmlOutputDirectory;
        _xmlPattern.Text = current.XmlFileNamePattern;
        _batchApiKey.Text = current.BatchApiKey;
        _ministryGatewayUrl.Text = current.MinistryGatewayUrl;
        _ministryUsername.Text = current.MinistryUsername;
        _ministryPassword.Text = current.MinistryPassword;
        _ministrySenderId.Text = current.MinistrySenderId;
        _ministryReceiverId.Text = current.MinistryReceiverId;
        _privateKeyPath.Text = LooksLikeKey(current.ChecksumPrivateKeyPath) ? "" : current.ChecksumPrivateKeyPath;
        _publicKeyPath.Text = LooksLikeKey(current.ChecksumPublicKeyPath) ? "" : current.ChecksumPublicKeyPath;
        _gatewayKeyPath.Text = current.GatewayPublicKeyPath;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 3, RowCount = 14 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        AddRow(layout, 0, "API gốc (không gồm /api/v1)", _api,
            "Ví dụ: http://localhost:5500 (ứng dụng tự nối /api/v1)");
        AddRow(layout, 1, "Thư mục vật lý lưu XML", _xmlDirectory, "");
        AddRow(layout, 2, "Mẫu tên file XML ({examId})", _xmlPattern,
            "Dùng {examId} để đặt mã lần khám vào tên file.");

        var browse = new Button { Text = "Chọn thư mục…", Dock = DockStyle.Fill };
        browse.Click += (_, _) => BrowseForFolder();
        layout.Controls.Add(browse, 2, 1);
        AddRow(layout, 3, "Batch API key", _batchApiKey,
            "Cùng giá trị KSK_BATCH_API_KEY trên API server; được mã hóa theo tài khoản Windows trong ini.txt.");
        AddRow(layout, 4, "Cổng BYT mới", _ministryGatewayUrl,
            "Sandbox: https://api-sandbox.emrhub.vn; Production: https://api.emrhub.vn");
        AddRow(layout, 5, "Agent account", _ministryUsername, "Tài khoản Agent Account do Trục dữ liệu BYT cấp.");
        AddRow(layout, 6, "Mật khẩu Agent", _ministryPassword, "Được mã hóa DPAPI theo tài khoản Windows trong ini.txt.");
        AddRow(layout, 7, "Sender ID", _ministrySenderId, "Mã định danh 13 số của bên phát tin.");
        AddRow(layout, 8, "Receiver ID", _ministryReceiverId, "Mã bên nhận tin, thường là TDLBYT theo cấu hình được cấp.");
        AddRow(layout, 9, "Private key checksum", _privateKeyPath, "Đường dẫn PEM khóa riêng đơn vị.");
        AddRow(layout, 10, "Public key đơn vị", _publicKeyPath, "Đường dẫn PEM khóa công khai tương ứng.");
        AddRow(layout, 11, "Public key Trục BYT", _gatewayKeyPath, "Đường dẫn PEM khóa công khai của Trục.");
        foreach (var (field, row) in new[] { (_privateKeyPath, 9), (_publicKeyPath, 10), (_gatewayKeyPath, 11) })
        {
            var keyBrowse = new Button { Text = "Chọn file…", Dock = DockStyle.Fill };
            keyBrowse.Click += (_, _) => { using var picker = new OpenFileDialog { Filter = "Khóa PEM|*.pem;*.key;*.pub|Tất cả|*.*" }; if (picker.ShowDialog(this) == DialogResult.OK) field.Text = picker.FileName; };
            layout.Controls.Add(keyBrowse, 2, row);
        }

        var hint = new Label
        {
            Text = $"File cấu hình: {AppSettings.IniPath}\r\nChỉ lưu đường dẫn khóa; chưa xác minh chữ ký phản hồi BYT.",
            Dock = DockStyle.Fill,
            ForeColor = SystemColors.GrayText,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(hint, 0, 12);
        layout.SetColumnSpan(hint, 3);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var save = new Button { Text = "Lưu cấu hình", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Hủy", DialogResult = DialogResult.Cancel, AutoSize = true };
        save.Click += (_, e) =>
        {
            if (!TryGetSettings(out var settings, out var error))
            {
                MessageBox.Show(this, error, "Kiểm tra cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }
            Result = settings;
        };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 13);
        layout.SetColumnSpan(buttons, 3);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private static void AddRow(TableLayoutPanel layout, int row, string label, Control field, string helper)
    {
        var caption = new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
        field.Dock = DockStyle.Fill;
        layout.Controls.Add(caption, 0, row);
        layout.Controls.Add(field, 1, row);
        if (!string.IsNullOrWhiteSpace(helper))
            field.AccessibleDescription = helper;
    }

    private void BrowseForFolder()
    {
        using var picker = new FolderBrowserDialog { Description = "Chọn thư mục lưu file XML được tạo" };
        if (Directory.Exists(_xmlDirectory.Text)) picker.SelectedPath = _xmlDirectory.Text;
        if (picker.ShowDialog(this) == DialogResult.OK) _xmlDirectory.Text = picker.SelectedPath;
    }

    private bool TryGetSettings(out AppSettings settings, out string error)
    {
        settings = AppSettings.Default;
        error = "";
        var api = _api.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(api, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "Địa chỉ API phải là URL http:// hoặc https:// hợp lệ.";
            return false;
        }
        if (!string.IsNullOrWhiteSpace(_batchApiKey.Text) && uri.Scheme == Uri.UriSchemeHttp && !IsPrivateNetworkOrLoopback(uri.Host))
        {
            error = "Batch API key chỉ được gửi qua HTTPS; HTTP chỉ được dùng cho localhost hoặc máy chủ trong mạng nội bộ.";
            return false;
        }
        var xmlDirectory = _xmlDirectory.Text.Trim();
        if (string.IsNullOrWhiteSpace(xmlDirectory) || !Path.IsPathFullyQualified(xmlDirectory))
        {
            error = "Thư mục lưu XML phải là đường dẫn vật lý đầy đủ, ví dụ C:\\PKNK_KSK\\XML.";
            return false;
        }
        var pattern = _xmlPattern.Text.Trim();
        if (string.IsNullOrWhiteSpace(pattern) || pattern.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            pattern.Contains('/') || pattern.Contains('\\') || !pattern.Contains("{examId}", StringComparison.Ordinal))
        {
            error = "Tên file phải hợp lệ, không chứa đường dẫn và cần có biến {examId}, ví dụ KSK_{examId}.xml.";
            return false;
        }
        if (!pattern.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) pattern += ".xml";
        var apiPath = uri.AbsolutePath.TrimEnd('/');
        if (apiPath.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase)) apiPath = apiPath[..^7];
        var gateway = _ministryGatewayUrl.Text.Trim().TrimEnd('/');
        if (!Uri.TryCreate(gateway, UriKind.Absolute, out var gatewayUri) || gatewayUri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(gatewayUri.Query) || !string.IsNullOrEmpty(gatewayUri.Fragment) || !string.IsNullOrEmpty(gatewayUri.UserInfo))
        {
            error = "Cổng BYT mới phải là URL HTTPS hợp lệ, ví dụ https://api-sandbox.emrhub.vn.";
            return false;
        }
        foreach (var field in new[] { _privateKeyPath, _publicKeyPath, _gatewayKeyPath })
        {
            var path = field.Text.Trim();
            if (string.IsNullOrEmpty(path)) continue;
            if (LooksLikeKey(path) || !Path.IsPathFullyQualified(path) || !File.Exists(path))
            {
                error = "Ô khóa cần đường dẫn đầy đủ tới tệp có sẵn. Bấm Chọn file; không dán nội dung khóa vào ô.";
                return false;
            }
        }
        settings = new AppSettings(uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + apiPath,
            Path.GetFullPath(xmlDirectory), pattern, _batchApiKey.Text.Trim(), gatewayUri.GetLeftPart(UriPartial.Authority),
            _ministryUsername.Text.Trim(), _ministryPassword.Text, _ministrySenderId.Text.Trim(), _ministryReceiverId.Text.Trim(),
            _privateKeyPath.Text.Trim(), _publicKeyPath.Text.Trim(), _gatewayKeyPath.Text.Trim(), gatewayUri.GetLeftPart(UriPartial.Authority));
        return true;
    }

    private static bool LooksLikeKey(string value) => value.TrimStart().StartsWith("MII", StringComparison.Ordinal) || value.Contains("-----BEGIN", StringComparison.Ordinal);

    private static bool IsPrivateNetworkOrLoopback(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host, out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 &&
            (bytes[0] == 10 ||
             (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
             (bytes[0] == 192 && bytes[1] == 168));
    }
}
