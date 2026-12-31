using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace LLPlayer.Services;

public sealed class OpenSubtitlesSettings
{
    // 只持久化当前 Windows 用户可解密的密文，不把 API Key 写进明文配置。
    public string EncryptedApiKey { get; set; } = "";

    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrEmpty(EncryptedApiKey) ||
                                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENSUBTITLES_API_KEY"));

    public void SetApiKey(string value)
    {
        value = ValidateApiKey(value);
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        try
        {
            EncryptedApiKey = Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public string GetApiKey()
    {
        if (string.IsNullOrEmpty(EncryptedApiKey))
            return ValidateApiKey(Environment.GetEnvironmentVariable("OPENSUBTITLES_API_KEY") ?? "");
        byte[]? bytes = null;
        try
        {
            bytes = ProtectedData.Unprotect(Convert.FromBase64String(EncryptedApiKey), null, DataProtectionScope.CurrentUser);
            return ValidateApiKey(Encoding.UTF8.GetString(bytes));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new OpenSubtitlesException("The saved OpenSubtitles API key cannot be read. Please save it again.");
        }
        finally { if (bytes != null) CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static string ValidateApiKey(string value)
    {
        value = value.Trim();
        if (value.Length == 0)
            throw new OpenSubtitlesException("Enter an OpenSubtitles API key to search and download subtitles.");
        if (value.Length > 1024 || value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
            throw new OpenSubtitlesException("The OpenSubtitles API key contains invalid characters.");
        return value;
    }
}
