using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace FlyleafLib.Plugins;

internal static class YoutubeDLCookies
{
    private static readonly HashSet<string> Attributes = new(StringComparer.OrdinalIgnoreCase)
        { "Domain", "Path", "Secure", "Expires", "Version", "HttpOnly", "SameSite", "Max-Age" };

    internal static (string Cookies, bool HttpsOnly) Convert(string url, string header, string metadata)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            return ("", false);
        var jar = new CookieContainer();
        foreach (var value in new[] { header, metadata })
        {
            if (string.IsNullOrEmpty(value)) continue;
            if (value.Any(c => c is '\r' or '\n' or '\0'))
                throw new FormatException("Invalid cookie control character");
            Cookie current = null;
            foreach (string part in Split(value))
            {
                int equals = part.IndexOf('=');
                string name = (equals < 0 ? part : part[..equals]).Trim();
                string content = equals < 0 ? "" : part[(equals + 1)..].Trim().Trim('"');
                if (!Attributes.Contains(name))
                {
                    Add(current);
                    current = equals < 1 ? null : new Cookie(name, content, "/", uri.Host);
                    continue;
                }
                if (current == null) continue;
                switch (name.ToLowerInvariant())
                {
                    case "domain": current.Domain = content; break;
                    case "path": current.Path = content; break;
                    case "secure": current.Secure = true; break;
                    case "expires":
                        if (long.TryParse(content, out long seconds))
                            current.Expires = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
                        else if (DateTime.TryParse(content, CultureInfo.InvariantCulture,
                                     DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var expires))
                            current.Expires = expires;
                        break;
                }
            }
            Add(current);
        }
        var cookies = jar.GetCookies(uri).Cast<Cookie>().ToArray();
        // FFmpeg 8 用包含显式端口的 Host 匹配域，内部参数需保留这个端口。
        string port = Regex.IsMatch(uri.OriginalString, @"://[^/?#]*:\d+(?:[/?#]|$)") ? ":" + uri.Port : "";
        // cookies 参数由 FFmpeg 按域和路径生成 Cookie 头；不要把属性当成普通请求头发送。
        return (string.Join("\n", cookies.Select(c => $"{c.Name}={c.Value}; Domain={c.Domain}{port}; Path={c.Path}" +
            (c.Expires == DateTime.MinValue ? "" : $"; Expires={c.Expires.ToUniversalTime():R}"))), cookies.Any(c => c.Secure));

        void Add(Cookie cookie)
        {
            if (cookie == null) return;
            try { jar.Add(uri, cookie); }
            catch (CookieException) { /* 不接收不适用于当前媒体域的 Cookie。 */ }
        }
    }

    private static IEnumerable<string> Split(string value)
    {
        bool quoted = false;
        int start = 0;
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '"') quoted = !quoted;
            if (value[i] != ';' || quoted) continue;
            yield return value[start..i].Trim();
            start = i + 1;
        }
        if (quoted) throw new FormatException("Unclosed cookie quote");
        yield return value[start..].Trim();
    }
}
