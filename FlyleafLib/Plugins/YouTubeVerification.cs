using System.Globalization;
using System.Text;
using System.Linq;

namespace FlyleafLib.Plugins;

/// <summary>在播放器与解析插件之间传递用户确认过的 YouTube 会话。</summary>
public static class YouTubeVerification
{
    private const string ErrorPrefix = "YouTube browser verification required: ";
    private static BrowserSession session;
    public static BrowserSession Session
    {
        get => Volatile.Read(ref session);
        set => Volatile.Write(ref session, value);
    }

    public static bool IsYouTubeUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        string.IsNullOrEmpty(uri.UserInfo) && uri.IsDefaultPort &&
        (uri.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) || IsYouTubeDomain(uri.Host));

    public static bool IsYouTubeDomain(string domain)
    {
        string host = domain?.TrimStart('.') ?? "";
        return host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) ||
               host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsVerificationMessage(string message) => message != null &&
        (message.Contains("confirm you're not a bot", StringComparison.OrdinalIgnoreCase) ||
         message.Contains("confirm you’re not a bot", StringComparison.OrdinalIgnoreCase));

    public static string CreateError(string url) => ErrorPrefix + url;
    public static bool TryGetUrl(string error, out string url)
    {
        url = null;
        int index = error?.IndexOf(ErrorPrefix, StringComparison.Ordinal) ?? -1;
        if (index < 0)
            return false;
        string candidate = error[(index + ErrorPrefix.Length)..].Split(['\r', '\n'])[0].Trim();
        if (!IsYouTubeUrl(candidate))
            return false;
        url = candidate;
        return true;
    }

    public static string FormatCookies(IEnumerable<BrowserCookie> cookies, DateTimeOffset now)
    {
        StringBuilder text = new("# Netscape HTTP Cookie File\n");
        foreach (var cookie in cookies)
        {
            // 只交付 YouTube 域的 Cookie，不导出 Google 账户和其他网站的会话。
            if (!IsYouTubeDomain(cookie.Domain) || string.IsNullOrEmpty(cookie.Name) ||
                new[] { cookie.Domain, cookie.Path, cookie.Name, cookie.Value }.Any(value =>
                    value == null || value.IndexOfAny(['\r', '\n', '\t', '\0']) >= 0) ||
                (!cookie.IsSession && cookie.Expires <= now))
                continue;
            text.Append(cookie.IsHttpOnly ? "#HttpOnly_" : "").Append(cookie.Domain).Append('\t')
                .Append(cookie.Domain.StartsWith('.') ? "TRUE" : "FALSE").Append('\t')
                .Append(cookie.Path).Append('\t').Append(cookie.IsSecure ? "TRUE" : "FALSE").Append('\t')
                .Append(cookie.IsSession ? "0" : cookie.Expires.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture))
                .Append('\t').Append(cookie.Name).Append('\t').Append(cookie.Value).Append('\n');
        }
        return text.ToString();
    }

    public sealed record BrowserCookie(string Domain, string Path, string Name, string Value,
        bool IsSecure, bool IsHttpOnly, bool IsSession, DateTimeOffset Expires)
    {
        public override string ToString() => "YouTube browser cookie";
    }

    public sealed record BrowserSession(string CookieText, string UserAgent)
    {
        // 避免记录对象时意外把登录凭据写入日志。
        public override string ToString() => "YouTube browser session";
    }
}
