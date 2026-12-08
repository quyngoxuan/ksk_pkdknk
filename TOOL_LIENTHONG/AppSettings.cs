using System.Security.Cryptography;
using System.Text;

namespace KskLienthong;

internal sealed record AppSettings(
    string ApiBaseUrl,
    string XmlOutputDirectory,
    string XmlFileNamePattern,
    string BatchApiKey,
    string MinistryGatewayUrl,
    string MinistryUsername,
    string MinistryPassword,
    string MinistrySenderId,
    string MinistryReceiverId,
    string ChecksumPrivateKeyPath = "",
    string ChecksumPublicKeyPath = "",
    string GatewayPublicKeyPath = "",
    string ChecksumKeyGateway = "")
{
    public string ApiOrigin => new Uri(ApiBaseUrl).GetLeftPart(UriPartial.Authority).ToLowerInvariant();

    public static string IniPath => Path.Combine(AppContext.BaseDirectory, "ini.txt");

    public static AppSettings Default => new(
        "http://localhost:5500",
        Path.Combine(AppContext.BaseDirectory, "XML"),
        "KSK_{examId}.xml",
        "",
        "https://api-sandbox.emrhub.vn",
        "",
        "",
        "",
        "TDLBYT");

    public static AppSettings Load()
    {
        if (!File.Exists(IniPath)) return Default;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(IniPath))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#')) continue;
            var separator = trimmed.IndexOf('=');
            if (separator <= 0) continue;
            values[trimmed[..separator].Trim()] = trimmed[(separator + 1)..].Trim();
        }
        var defaults = Default;
        var protectedKey = values.GetValueOrDefault("BATCH_API_KEY_PROTECTED", "");
        var batchApiKey = "";
        var ministryUsername = "";
        var ministryPassword = "";
        if (!string.IsNullOrWhiteSpace(protectedKey))
        {
            try
            {
                batchApiKey = Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(protectedKey), null, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException) { }
            catch (FormatException) { }
        }
        var protectedGatewayUsername = values.GetValueOrDefault("MINISTRY_USERNAME_PROTECTED", "");
        var protectedGatewayPassword = values.GetValueOrDefault("MINISTRY_PASSWORD_PROTECTED", "");
        try
        {
            if (!string.IsNullOrWhiteSpace(protectedGatewayUsername))
                ministryUsername = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedGatewayUsername), null, DataProtectionScope.CurrentUser));
            if (!string.IsNullOrWhiteSpace(protectedGatewayPassword))
                ministryPassword = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedGatewayPassword), null, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException) { }
        catch (FormatException) { }
        return new AppSettings(
            values.GetValueOrDefault("API_BASE_URL", defaults.ApiBaseUrl),
            values.GetValueOrDefault("XML_OUTPUT_DIRECTORY", defaults.XmlOutputDirectory),
            values.GetValueOrDefault("XML_FILE_NAME_PATTERN", defaults.XmlFileNamePattern), batchApiKey,
            values.GetValueOrDefault("MINISTRY_GATEWAY_URL", defaults.MinistryGatewayUrl), ministryUsername, ministryPassword,
            values.GetValueOrDefault("MINISTRY_SENDER_ID", defaults.MinistrySenderId),
            values.GetValueOrDefault("MINISTRY_RECEIVER_ID", defaults.MinistryReceiverId),
            values.GetValueOrDefault("CHECKSUM_PRIVATE_KEY_PATH", ""),
            values.GetValueOrDefault("CHECKSUM_PUBLIC_KEY_PATH", ""),
            values.GetValueOrDefault("GATEWAY_PUBLIC_KEY_PATH", ""),
            values.GetValueOrDefault("CHECKSUM_KEY_GATEWAY", ""));
    }

    public void Save()
    {
        var directory = Path.GetDirectoryName(IniPath)!;
        Directory.CreateDirectory(directory);
        var protectedKey = Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(BatchApiKey), null, DataProtectionScope.CurrentUser));
        var protectedGatewayUsername = Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(MinistryUsername), null, DataProtectionScope.CurrentUser));
        var protectedGatewayPassword = Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(MinistryPassword), null, DataProtectionScope.CurrentUser));
        File.WriteAllText(IniPath,
            "; Cấu hình KSK Liên thông Desktop. Không lưu PIN hoặc private key tại đây.\r\n" +
            $"API_BASE_URL={ApiBaseUrl}\r\n" +
            $"XML_OUTPUT_DIRECTORY={XmlOutputDirectory}\r\n" +
            $"XML_FILE_NAME_PATTERN={XmlFileNamePattern}\r\n" +
            $"BATCH_API_KEY_PROTECTED={protectedKey}\r\n" +
            $"MINISTRY_GATEWAY_URL={MinistryGatewayUrl}\r\n" +
            $"MINISTRY_SENDER_ID={MinistrySenderId}\r\n" +
            $"MINISTRY_RECEIVER_ID={MinistryReceiverId}\r\n" +
            $"CHECKSUM_PRIVATE_KEY_PATH={ChecksumPrivateKeyPath}\r\n" +
            $"CHECKSUM_PUBLIC_KEY_PATH={ChecksumPublicKeyPath}\r\n" +
            $"GATEWAY_PUBLIC_KEY_PATH={GatewayPublicKeyPath}\r\n" +
            $"CHECKSUM_KEY_GATEWAY={ChecksumKeyGateway}\r\n" +
            $"MINISTRY_USERNAME_PROTECTED={protectedGatewayUsername}\r\n" +
            $"MINISTRY_PASSWORD_PROTECTED={protectedGatewayPassword}\r\n",
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public object ToWebConfig() => new
    {
        apiBaseUrl = ApiBaseUrl,
        xmlFileNamePattern = XmlFileNamePattern
    };
}
