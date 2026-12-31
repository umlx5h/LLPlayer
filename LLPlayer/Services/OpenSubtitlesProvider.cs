using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FlyleafLib;

namespace LLPlayer.Services;

public sealed class OpenSubtitlesProvider : IDisposable
{
    public const string ApiKeyUrl = "https://www.opensubtitles.com/consumers";
    private static readonly Uri ApiRoot = new("https://api.opensubtitles.com/api/v1/");
    private const int MaxSearchPages = 10;
    private const int MaxResults = 500;
    private const int MaxJsonBytes = 4 * 1024 * 1024;
    internal const int MaxSubtitleBytes = 16 * 1024 * 1024;
    private readonly HttpClient _client;
    private readonly HttpClient _downloadClient;
    private readonly Func<string> _getApiKey;
    private readonly Func<bool> _exportWithBom;
    private readonly SemaphoreSlim _apiGate = new(1);
    private readonly TimeSpan _requestInterval;
    private DateTimeOffset _lastRequest;
    public bool SearchTruncated { get; private set; }
    public int? RemainingDownloads { get; private set; }

    public OpenSubtitlesProvider(FlyleafManager fl) : this(
        () => fl.Config.OpenSubtitles.GetApiKey(), CreateClient(), CreateClient(),
        () => fl.Config.Subs.SubsExportUTF8WithBom) { }

    internal OpenSubtitlesProvider(Func<string> getApiKey, HttpClient apiClient, HttpClient downloadClient,
        Func<bool>? exportWithBom = null, TimeSpan? requestInterval = null)
    {
        _getApiKey = getApiKey;
        _client = apiClient;
        _downloadClient = downloadClient;
        _exportWithBom = exportWithBom ?? (() => false);
        _requestInterval = requestInterval ?? TimeSpan.FromMilliseconds(250);
    }

    private static HttpClient CreateClient() => new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    }) { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<IList<SearchResponse>> Search(string query, CancellationToken token = default)
    {
        string key = OpenSubtitlesSettings.ValidateApiKey(_getApiKey());
        SearchTruncated = false;
        if (string.IsNullOrWhiteSpace(query))
            return [];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var results = new List<SearchResponse>();
        var fileIds = new HashSet<long>();
        int pages = 1;
        try
        {
            for (int page = 1; page <= pages && results.Count < MaxResults; page++)
            {
                // 官方规范要求小写、按参数名排序，并把空格编码为加号。
                string path = "subtitles?" + (page == 1 ? "" : $"page={page}&") +
                              "query=" + WebUtility.UrlEncode(query.Trim().ToLowerInvariant());
                using var json = await ApiRequest(HttpMethod.Get, path, null, key, timeout.Token);
                var root = json.RootElement;
                if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                    throw UnexpectedResponse();
                if (page == 1)
                {
                    long totalPages = Number(root, "total_pages", 1);
                    pages = (int)Math.Clamp(totalPages, 1, MaxSearchPages);
                    SearchTruncated = totalPages > MaxSearchPages;
                }
                foreach (var record in data.EnumerateArray())
                {
                    if (record.ValueKind != JsonValueKind.Object || !record.TryGetProperty("attributes", out var attrs) ||
                        attrs.ValueKind != JsonValueKind.Object ||
                        !attrs.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
                        continue;
                    string language = Text(attrs, "language");
                    var lang = Language.Get(language);
                    attrs.TryGetProperty("feature_details", out var feature);
                    foreach (var file in files.EnumerateArray())
                    {
                        long id = Number(file, "file_id");
                        if (id <= 0 || !fileIds.Add(id)) continue;
                        results.Add(new SearchResponse
                        {
                            IDSubtitleFile = id.ToString(CultureInfo.InvariantCulture),
                            IDSubtitle = Text(attrs, "subtitle_id"),
                            SubFileName = SafeFileName(Text(file, "file_name"), id),
                            SubFormat = "srt",
                            ISO639 = lang.ISO6391 == "und" ? language : lang.ISO6391,
                            LanguageName = lang.TopEnglishName,
                            SubAddDate = Text(attrs, "upload_date"),
                            SubRating = Decimal(attrs, "ratings"),
                            SubDownloadsCnt = (int)Math.Clamp(Number(attrs, "download_count"), 0, int.MaxValue),
                            MovieName = Text(feature, "title"),
                            MovieYear = Text(feature, "year"),
                            MovieKind = Text(feature, "feature_type"),
                            SeriesSeason = Text(feature, "season_number"),
                            SeriesEpisode = Text(feature, "episode_number")
                        });
                        if (results.Count >= MaxResults)
                        {
                            SearchTruncated = true;
                            break;
                        }
                    }
                    if (results.Count >= MaxResults) break;
                }
            }
            return results;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw TimedOut(); }
        catch (HttpRequestException) { throw NetworkFailure(); }
        catch (JsonException) { throw UnexpectedResponse(); }
    }

    public async Task<(byte[] data, bool isBitmap)> Download(SearchResponse sub, CancellationToken token = default)
    {
        string key = OpenSubtitlesSettings.ValidateApiKey(_getApiKey());
        if (!long.TryParse(sub.IDSubtitleFile, NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0)
            throw new OpenSubtitlesException("The subtitle file ID is invalid. Please search again.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            // 下载接口计入配额，不能自动重试 POST，以免重复扣除额度。
            using var json = await ApiRequest(HttpMethod.Post, "download",
                JsonSerializer.Serialize(new { file_id = id, sub_format = "srt" }), key, timeout.Token);
            string link = Text(json.RootElement, "link");
            if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || !IsDownloadUri(uri))
                throw new OpenSubtitlesException("OpenSubtitles returned an unsafe download address.");
            long remaining = Number(json.RootElement, "remaining", -1);
            RemainingDownloads = remaining is >= 0 and <= int.MaxValue ? (int)remaining : null;

            byte[] bytes = await DownloadFile(uri, timeout.Token);
            var encoding = TextEncodings.DetectEncoding(bytes) ?? Encoding.UTF8;
            string text = encoding.GetString(bytes).TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(text) ||
                text.TrimStart().StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                text.TrimStart().StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase))
                throw UnexpectedResponse();
            byte[] data = Encoding.UTF8.GetBytes(text);
            if (_exportWithBom())
                data = Encoding.UTF8.GetPreamble().Concat(data).ToArray();
            return (data, false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw TimedOut(); }
        catch (HttpRequestException) { throw NetworkFailure(); }
        catch (JsonException) { throw UnexpectedResponse(); }
    }

    private async Task<JsonDocument> ApiRequest(HttpMethod method, string path, string? body, string key, CancellationToken token)
    {
        await _apiGate.WaitAsync(token);
        try
        {
            var pause = _requestInterval - (DateTimeOffset.UtcNow - _lastRequest);
            if (pause > TimeSpan.Zero) await Task.Delay(pause, token);
            var uri = new Uri(ApiRoot, path);
            for (int redirect = 0; redirect <= 3; redirect++)
            {
                using var request = new HttpRequestMessage(method, uri);
                request.Headers.Add("Api-Key", key);
                request.Headers.UserAgent.ParseAdd($"LLPlayer v{App.Version}");
                request.Headers.Accept.ParseAdd("application/json");
                if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                _lastRequest = DateTimeOffset.UtcNow;
                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
                if (IsRedirect(response.StatusCode))
                {
                    // 只跟随同一 HTTPS API 源的 GET 规范化跳转，密钥绝不发给文件服务器。
                    if (method != HttpMethod.Get || redirect == 3 || response.Headers.Location == null)
                        throw UnexpectedResponse();
                    var next = new Uri(uri, response.Headers.Location);
                    if (next.Scheme != "https" || next.Host != ApiRoot.Host || next.Port != 443 ||
                        next.UserInfo.Length != 0 || !next.AbsolutePath.StartsWith(ApiRoot.AbsolutePath, StringComparison.Ordinal))
                        throw new OpenSubtitlesException("OpenSubtitles returned an unsafe API redirect.");
                    uri = next;
                    continue;
                }
                CheckStatus(response.StatusCode);
                byte[] bytes = await ReadBounded(response.Content, MaxJsonBytes, token);
                var document = JsonDocument.Parse(bytes);
                if (document.RootElement.ValueKind == JsonValueKind.Object) return document;
                document.Dispose();
                throw UnexpectedResponse();
            }
            throw UnexpectedResponse();
        }
        finally { _apiGate.Release(); }
    }

    private async Task<byte[]> DownloadFile(Uri uri, CancellationToken token)
    {
        for (int redirect = 0; redirect <= 3; redirect++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            // 使用独立客户端与请求，临时下载链接不携带 Api-Key 或 Authorization。
            request.Headers.UserAgent.ParseAdd($"LLPlayer v{App.Version}");
            using var response = await _downloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (IsRedirect(response.StatusCode))
            {
                if (redirect == 3 || response.Headers.Location == null) throw UnexpectedResponse();
                uri = new Uri(uri, response.Headers.Location);
                if (!IsDownloadUri(uri))
                    throw new OpenSubtitlesException("OpenSubtitles returned an unsafe download address.");
                continue;
            }
            CheckStatus(response.StatusCode);
            return await ReadBounded(response.Content, MaxSubtitleBytes, token);
        }
        throw UnexpectedResponse();
    }

    internal static bool IsDownloadUri(Uri uri)
    {
        if (!uri.IsAbsoluteUri) return false;
        string host = uri.DnsSafeHost.TrimEnd('.');
        return uri.Scheme == "https" && uri.Port == 443 && uri.UserInfo.Length == 0 &&
               (host.Equals("opensubtitles.com", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".opensubtitles.com", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsRedirect(HttpStatusCode code) => code is HttpStatusCode.MovedPermanently or
        HttpStatusCode.Redirect or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static async Task<byte[]> ReadBounded(HttpContent content, int limit, CancellationToken token)
    {
        if (content.Headers.ContentLength > limit)
            throw new OpenSubtitlesException("The subtitle service response is too large.");
        using var result = new MemoryStream();
        await using var stream = await content.ReadAsStreamAsync(token);
        byte[] buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, token)) != 0)
        {
            if (result.Length + read > limit)
                throw new OpenSubtitlesException("The subtitle service response is too large.");
            result.Write(buffer, 0, read);
        }
        return result.ToArray();
    }

    private static void CheckStatus(HttpStatusCode status)
    {
        if ((int)status is >= 200 and <= 299) return;
        string message = status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                "OpenSubtitles rejected the API key. Check that the key is valid and enabled.",
            HttpStatusCode.NotAcceptable or HttpStatusCode.PaymentRequired =>
                "The OpenSubtitles download allowance is exhausted. Try again after the quota resets.",
            HttpStatusCode.TooManyRequests =>
                "OpenSubtitles is receiving too many requests. Wait a moment before trying again.",
            HttpStatusCode.NotFound => "This subtitle is no longer available. Please search again.",
            _ => "OpenSubtitles is temporarily unavailable. Please try again later."
        };
        // 不保留原始响应或临时签名链接，避免服务端错误回显凭据。
        throw new OpenSubtitlesException(message, status);
    }

    private static string SafeFileName(string value, long id)
    {
        string name = Path.GetFileNameWithoutExtension(value);
        name = string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(name)) name = $"subtitle-{id}";
        if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            name = "subtitle-" + name;
        if (name.Length > 180) name = name[..180];
        return name + ".srt";
    }

    private static string Text(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) &&
        value.ValueKind is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : "";

    private static long Number(JsonElement element, string key, long fallback = 0) =>
        long.TryParse(Text(element, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : fallback;

    private static double Decimal(JsonElement element, string key) =>
        double.TryParse(Text(element, key), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : 0;

    private static OpenSubtitlesException UnexpectedResponse() => new("OpenSubtitles returned an invalid subtitle response.");
    private static OpenSubtitlesException NetworkFailure() => new("Could not connect to OpenSubtitles. Check the network and try again.");
    private static OpenSubtitlesException TimedOut() => new("The OpenSubtitles request timed out. Please try again.");

    public void Dispose()
    {
        _client.Dispose();
        if (!ReferenceEquals(_client, _downloadClient)) _downloadClient.Dispose();
        _apiGate.Dispose();
    }
}

public sealed class OpenSubtitlesException(string message, HttpStatusCode? statusCode = null) : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
}

public class SearchResponse
{
    public string IDSubtitleFile { get; set; } = "";
    public string SubFileName { get; set; } = "";
    public int SubSize { get; set; } // from string
    public string SubLastTS { get; set; } = "";
    public string IDSubtitle { get; set; } = "";
    public string SubLanguageID { get; set; } = "";
    public string SubFormat { get; set; } = "";
    public string SubAddDate { get; set; } = "";
    public double SubRating { get; set; } // from string
    public string SubSumVotes { get; set; } = "";
    public int SubDownloadsCnt { get; set; } // from string
    public string MovieName { get; set; } = "";
    public string MovieYear { get; set; } = "";
    public string MovieKind { get; set; } = "";
    public string ISO639 { get; set; } = "";
    public string LanguageName { get; set; } = "";
    public string SeriesSeason { get; set; } = "";
    public string SeriesEpisode { get; set; } = "";
    public string SubEncoding { get; set; } = "";
    public string SubDownloadLink { get; set; } = "";
    public string SubtitlesLink { get; set; } = "";
    public double Score { get; set; }
}
