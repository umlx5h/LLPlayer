using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlyleafLib.MediaPlayer.Translation.Services;

#nullable enable

internal sealed class BingWebSession : IDisposable
{
    private readonly HttpClient _client;
    private readonly Uri _origin;
    private readonly SemaphoreSlim _gate = new(1);
    private readonly TimeSpan _interval;
    private Uri? _page;
    private string? _ig, _iid, _key, _token;
    private DateTimeOffset _expires;
    private DateTimeOffset _lastRequest;
    private int _count;
    private const int MaxResponseBytes = 2 * 1024 * 1024;

    internal BingWebSession(Uri origin, HttpClient? client = null, TimeSpan? interval = null)
    {
        _origin = origin;
        _interval = interval ?? TimeSpan.FromMilliseconds(300);
        _client = client ?? new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    internal async Task<string> TranslateAsync(string text, string source, string target, CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_token == null || DateTimeOffset.UtcNow >= _expires)
                await LoadPage(token).ConfigureAwait(false);
            var wait = _interval - (DateTimeOffset.UtcNow - _lastRequest);
            if (wait > TimeSpan.Zero) await Task.Delay(wait, token).ConfigureAwait(false);

            // 使用页面实际返回的同源地址与临时会话，避免旧 Edge JWT 认证路径。
            var uri = new Uri(_page!, "ttranslatev3?isVertical=1&IG=" + Uri.EscapeDataString(_ig!) +
                "&IID=" + Uri.EscapeDataString(_iid!) + "&SFX=" + (++_count).ToString(CultureInfo.InvariantCulture) +
                "&ref=TThis&edgepdftranslator=1");
            using var request = CreateRequest(uri);
            request.Method = HttpMethod.Post;
            request.Headers.Referrer = _page;
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["fromLang"] = source, ["to"] = target, ["text"] = text,
                ["key"] = _key!, ["token"] = _token!, ["tryFetchingGenderDebiasedTranslations"] = "false"
            });
            _lastRequest = DateTimeOffset.UtcNow;
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            CheckStatus(response.StatusCode);
            using var json = JsonDocument.Parse(await ReadBody(response.Content, token).ConfigureAwait(false));
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("ShowCaptcha", out var captcha) && captcha.ValueKind == JsonValueKind.True)
                    throw Failure(HttpStatusCode.Forbidden);
                if (root.TryGetProperty("statusCode", out var code) && code.ValueKind == JsonValueKind.Number && code.TryGetInt32(out int status) && status >= 400)
                    throw Failure((HttpStatusCode)status);
            }
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0 || root[0].ValueKind != JsonValueKind.Object ||
                !root[0].TryGetProperty("translations", out var translations) || translations.ValueKind != JsonValueKind.Array ||
                translations.GetArrayLength() == 0 || translations[0].ValueKind != JsonValueKind.Object || !translations[0].TryGetProperty("text", out var result) ||
                result.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(result.GetString()))
                throw InvalidResponse();
            return result.GetString()!;
        }
        catch (TranslationServiceException)
        {
            _token = null;
            throw;
        }
        catch (JsonException)
        {
            _token = null;
            throw InvalidResponse();
        }
        finally { _gate.Release(); }
    }

    private async Task LoadPage(CancellationToken token)
    {
        // 普通页面会被缓存并返回过期会话；每次重新取会话使用新查询值。
        var uri = new Uri(_origin, "translator?ref=TThis&_=" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        for (int redirects = 0; redirects <= 3; redirects++)
        {
            using var request = CreateRequest(uri);
            request.Headers.CacheControl = new() { NoCache = true };
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (redirects == 3 || response.Headers.Location == null) throw InvalidResponse();
                var next = new Uri(uri, response.Headers.Location);
                if (!IsAllowedRedirect(next)) throw InvalidResponse();
                uri = next;
                continue;
            }
            CheckStatus(response.StatusCode);
            string html = await ReadBody(response.Content, token).ConfigureAwait(false);
            string Match(string pattern) => Regex.Match(html, pattern, RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1)).Groups[1].Value;
            string ig = Match("IG\\s*:\\s*\"([^\"]+)\"");
            string iid = Match("data-iid\\s*=\\s*\"([^\"]+)\"");
            string parameters = Match(@"params_AbusePreventionHelper\s*=\s*(\[[^\]]+\])");
            if (ig.Length == 0 || iid.Length == 0 || parameters.Length == 0) throw InvalidResponse();
            using var json = JsonDocument.Parse(parameters);
            var values = json.RootElement;
            if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() < 3 ||
                values[0].ValueKind != JsonValueKind.Number || !values[0].TryGetInt64(out long key) || values[1].ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(values[1].GetString()) || values[2].ValueKind != JsonValueKind.Number || !values[2].TryGetInt64(out long ttl) || ttl <= 0)
                throw InvalidResponse();
            _ig = ig;
            _iid = iid;
            _key = key.ToString(CultureInfo.InvariantCulture);
            _token = values[1].GetString();
            _expires = DateTimeOffset.UtcNow.AddMilliseconds(Math.Clamp(ttl - Math.Min(ttl / 10, 10000), 1, 1200000));
            _page = uri;
            _count = 0;
            return;
        }
        throw InvalidResponse();
    }

    private bool IsAllowedRedirect(Uri next) => next.Scheme == "https" && next.Port == _origin.Port &&
        next.UserInfo.Length == 0 && (next.Host == _origin.Host ||
        (_origin.Host.EndsWith(".bing.com", StringComparison.OrdinalIgnoreCase) &&
         next.Host.EndsWith(".bing.com", StringComparison.OrdinalIgnoreCase)));

    private static HttpRequestMessage CreateRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/136.0.0.0 Safari/537.36 Edg/136.0.0.0");
        return request;
    }

    private static async Task<string> ReadBody(HttpContent content, CancellationToken token)
    {
        if (content.Headers.ContentLength > MaxResponseBytes) throw InvalidResponse();
        await using var source = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] block = new byte[81920];
        int count;
        while ((count = await source.ReadAsync(block, token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + count > MaxResponseBytes) throw InvalidResponse();
            buffer.Write(block, 0, count);
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static void CheckStatus(HttpStatusCode status)
    {
        if ((int)status is < 200 or >= 300) throw Failure(status);
    }

    private static TranslationServiceException Failure(HttpStatusCode status) => new(status switch
    {
        HttpStatusCode.TooManyRequests => "Too many Bing translation requests. Wait a moment and try again.",
        HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => "Bing translation requires verification or is temporarily unavailable. Try again later or choose another translation service.",
        _ => "Bing translation service is unavailable. Try again later or choose another translation service."
    }, status);

    private static TranslationServiceException InvalidResponse() => new("Bing returned an invalid translation response. Try again later or choose another translation service.");

    public void Dispose() => _client.Dispose();
}
