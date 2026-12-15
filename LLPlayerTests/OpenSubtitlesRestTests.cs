using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using LLPlayer.Services;

namespace LLPlayerTests;

public class OpenSubtitlesRestTests
{
    private const string Key = "unit-test-key-never-real";
    private const string Srt = "1\n00:00:00,000 --> 00:00:01,000\nHello, world.\n";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SearchUsesNewApiHeadersPaginationAndAllFiles()
    {
        int calls = 0;
        using var handler = new Handler(request =>
        {
            request.RequestUri!.GetLeftPart(UriPartial.Path).Should().Be("https://api.opensubtitles.com/api/v1/subtitles");
            request.Headers.GetValues("Api-Key").Should().Equal(Key);
            request.Headers.UserAgent.ToString().Should().StartWith("LLPlayer v");
            request.Headers.Accept.ToString().Should().Be("application/json");
            request.Method.Should().Be(HttpMethod.Get);
            ++calls;
            request.RequestUri.Query.Should().Be(calls == 1 ? "?query=tom+%26+jerry" : "?page=2&query=tom+%26+jerry");
            return Json(new
            {
                total_pages = 2,
                data = new[] { new { attributes = new
                {
                    subtitle_id = "123", language = "en", ratings = "7.5", download_count = 25,
                    feature_details = new { title = "Tom & Jerry", year = 2021, feature_type = "Movie" },
                    files = calls == 1 ? new[] { new {file_id = 34567890123L, file_name = "../movie.ass"}, new {file_id = 456L, file_name = "movie2.srt"} }
                        : new[] {new {file_id = 456L, file_name = "duplicate.srt"}, new {file_id = 789L, file_name = "third.srt"}}
                } } }
            });
        });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        var results = await provider.Search("Tom & Jerry", Token);
        results.Should().HaveCount(3);
        results[0].IDSubtitleFile.Should().Be("34567890123");
        results[0].SubFileName.Should().Be("movie.srt");
        results[0].ISO639.Should().Be("en");
        results[0].SubFormat.Should().Be("srt");
        results[0].SubRating.Should().Be(7.5);
        results[0].MovieYear.Should().Be("2021");
        calls.Should().Be(2);
        provider.SearchTruncated.Should().BeFalse();
    }

    [Fact]
    public async Task SearchStopsAtPageLimitAndReportsTruncation()
    {
        int calls = 0;
        using var handler = new Handler(_ => { ++calls; return Json(new { total_pages = 20, data = System.Array.Empty<object>() }); });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        (await provider.Search("movie", Token)).Should().BeEmpty();
        calls.Should().Be(10);
        provider.SearchTruncated.Should().BeTrue();
    }

    [Fact]
    public async Task DownloadConvertsToUtf8AndNeverSendsKeyToFileServer()
    {
        int calls = 0;
        using var handler = new Handler(async request =>
        {
            ++calls;
            if (request.RequestUri!.Host == "api.opensubtitles.com")
            {
                request.Method.Should().Be(HttpMethod.Post);
                request.RequestUri.AbsolutePath.Should().Be("/api/v1/download");
                using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Token));
                json.RootElement.GetProperty("file_id").GetInt64().Should().Be(123);
                json.RootElement.GetProperty("sub_format").GetString().Should().Be("srt");
                request.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
                return Json(new {link = "https://dl.opensubtitles.com/download/test", remaining = 3});
            }
            request.Method.Should().Be(HttpMethod.Get);
            request.Headers.Should().NotContain(h => h.Key == "Api-Key" || h.Key == "Authorization");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Srt)).ToArray()) };
        });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        var download = await provider.Download(new SearchResponse {IDSubtitleFile = "123"}, Token);
        Encoding.UTF8.GetString(download.data).Should().Be(Srt);
        download.isBitmap.Should().BeFalse();
        provider.RemainingDownloads.Should().Be(3);
        calls.Should().Be(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DownloadRespectsBomPreference(bool bom)
    {
        using var handler = new Handler(request => request.RequestUri!.Host == "api.opensubtitles.com"
            ? Json(new { link = "https://dl.opensubtitles.com/test" })
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("\uFEFF" + Srt) });
        using var client = new HttpClient(handler);
        using var provider = new OpenSubtitlesProvider(() => Key, client, client, () => bom, TimeSpan.Zero);
        var download = await provider.Download(new SearchResponse {IDSubtitleFile = "123"}, Token);
        download.data.Take(3).SequenceEqual(Encoding.UTF8.GetPreamble()).Should().Be(bom);
        Encoding.UTF8.GetString(download.data).TrimStart('\uFEFF').Should().Be(Srt);
    }

    [Theory]
    [InlineData("http://dl.opensubtitles.com/file")]
    [InlineData("https://127.0.0.1/file")]
    [InlineData("https://opensubtitles.com.evil.test/file")]
    [InlineData("https://user@dl.opensubtitles.com/file")]
    [InlineData("https://dl.opensubtitles.com:8443/file")]
    [InlineData("file:///C:/test.srt")]
    public async Task UnsafeDownloadLinksAreBlockedBeforeFileRequest(string link)
    {
        int calls = 0;
        using var handler = new Handler(_ => { ++calls; return Json(new {link}); });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Download(new SearchResponse {IDSubtitleFile = "123"}, Token));
        calls.Should().Be(1);
    }

    [Fact]
    public async Task ApiKeyMayFollowOnlySameOriginHttpsSearchRedirects()
    {
        int calls = 0;
        using var handler = new Handler(request =>
        {
            ++calls;
            request.Headers.GetValues("Api-Key").Should().Equal(Key);
            return calls == 1 ? Redirect("/api/v1/subtitles?query=movie") : Json(new {data = System.Array.Empty<object>()});
        });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        (await provider.Search("movie", Token)).Should().BeEmpty();
        calls.Should().Be(2);
    }

    [Theory]
    [InlineData("http://api.opensubtitles.com/api/v1/subtitles")]
    [InlineData("https://evil.test/api/v1/subtitles")]
    [InlineData("https://api.opensubtitles.com/other")]
    public async Task UnsafeApiRedirectNeverReceivesKey(string link)
    {
        int calls = 0;
        using var handler = new Handler(_ => { ++calls; return Redirect(link); });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Search("movie", Token));
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(406)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task ApiFailuresAreReadableAndNeverRetryQuotaConsumingPost(int status)
    {
        int calls = 0;
        using var handler = new Handler(_ =>
        {
            ++calls;
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(Key + " private server body") };
        });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        var error = await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Download(new SearchResponse {IDSubtitleFile = "123"}, Token));
        error.StatusCode.Should().Be((HttpStatusCode)status);
        error.ToString().Should().NotContain(Key).And.NotContain("private server body");
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData("<html>Error</html>")]
    [InlineData("[]")]
    [InlineData("{\"message\":\"missing data\"}")]
    public async Task InvalidSearchResponsesAreReportedAsServiceErrors(string body)
    {
        using var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent(body)});
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Search("movie", Token));
    }

    [Fact]
    public async Task DownloadRejectsOversizedResponseBeforeReadingIt()
    {
        using var handler = new Handler(request =>
        {
            if (request.RequestUri!.Host == "api.opensubtitles.com") return Json(new {link = "https://dl.opensubtitles.com/file"});
            var content = new ByteArrayContent([1]);
            content.Headers.ContentLength = OpenSubtitlesProvider.MaxSubtitleBytes + 1L;
            return new HttpResponseMessage(HttpStatusCode.OK) {Content = content};
        });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        (await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Download(new SearchResponse {IDSubtitleFile = "123"}, Token)))
            .Message.Should().Contain("too large");
    }

    [Fact]
    public async Task CallerCancellationPropagatesWithoutBecomingNetworkError()
    {
        using var handler = new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Json(new {data = System.Array.Empty<object>()});
        });
        using var client = new HttpClient(handler);
        using var provider = Create(client);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var pending = provider.Search("movie", cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task MissingKeyFailsBeforeAnyNetworkRequest()
    {
        using var handler = new Handler((_, _) => throw new InvalidOperationException("Must not contact the network"));
        using var client = new HttpClient(handler);
        using var provider = new OpenSubtitlesProvider(() => "", client, client, requestInterval: TimeSpan.Zero);
        (await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Search("movie", Token))).Message.Should().Contain("API key");
    }

    [Fact]
    public void ApiKeyRoundTripsThroughUserEncryptionWithoutPlaintextJson()
    {
        var settings = new OpenSubtitlesSettings();
        settings.SetApiKey(Key);
        var json = JsonSerializer.Serialize(settings);
        json.Should().NotContain(Key).And.NotContain("IsConfigured");
        JsonSerializer.Deserialize<OpenSubtitlesSettings>(json)!.GetApiKey().Should().Be(Key);
        new OpenSubtitlesSettings {EncryptedApiKey = "broken"}.Invoking(s => s.GetApiKey()).Should().Throw<OpenSubtitlesException>();
    }

    private static OpenSubtitlesProvider Create(HttpClient client) => new(() => Key, client, client, requestInterval: TimeSpan.Zero);
    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) {Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")};
    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.MovedPermanently);
        response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
        return response;
    }

    private sealed class Handler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handle;
        public Handler(Func<HttpRequestMessage, HttpResponseMessage> handle) => _handle = (request, _) => Task.FromResult(handle(request));
        public Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) => _handle = (request, _) => handle(request);
        public Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handle) => _handle = handle;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => _handle(request, token);
    }
}
