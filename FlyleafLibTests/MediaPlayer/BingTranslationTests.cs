using System.Net;
using System.Net.Http;
using System.Text.Json;
using AwesomeAssertions;
using FlyleafLib;
using FlyleafLib.MediaPlayer.Translation;
using FlyleafLib.MediaPlayer.Translation.Services;

namespace FlyleafLibTests.MediaPlayer;

public class BingTranslationTests
{
    private const string Page = "<html><script>var _G={IG:\"test-ig\"};var params_AbusePreventionHelper = [123,\"private-session-token\",3600000];</script><div data-iid=\"translator.5023\"></div></html>";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WebSessionUsesFormProtocolAndIsSharedAcrossSourceLanguages()
    {
        int pages = 0, posts = 0;
        using var client = new HttpClient(new Handler(async request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                ++pages;
                request.RequestUri!.AbsolutePath.Should().Be("/translator");
                request.RequestUri.Query.Should().Contain("_=");
                return Reply(Page);
            }
            ++posts;
            request.RequestUri!.Host.Should().Be("www.bing.com");
            request.RequestUri.AbsolutePath.Should().Be("/ttranslatev3");
            request.Headers.Authorization.Should().BeNull();
            request.Headers.Referrer!.Host.Should().Be("www.bing.com");
            request.Content!.Headers.ContentType!.MediaType.Should().Be("application/x-www-form-urlencoded");
            var form = (await request.Content.ReadAsStringAsync(Token)).Split('&')
                .Select(p => p.Split('=', 2)).ToDictionary(p => WebUtility.UrlDecode(p[0]), p => WebUtility.UrlDecode(p[1]));
            form["token"].Should().Be("private-session-token");
            form["text"].Should().Be("gift & <word>");
            return Translated(form["fromLang"] + ":" + form["to"]);
        }));
        using var session = new BingWebSession(new Uri("https://www.bing.com/"), client, TimeSpan.Zero);
        using var first = new BingTranslateService(new(), session);
        first.Initialize(Language.English, TargetLanguage.ChineseSimplified);
        (await first.TranslateAsync("gift & <word>", Token)).Should().Be("en:zh-Hans");
        first.Dispose();
        using var second = new BingTranslateService(new(), session);
        second.Initialize(Language.Get("de"), TargetLanguage.French);
        (await second.TranslateAsync("gift & <word>", Token)).Should().Be("de:fr");
        pages.Should().Be(1);
        posts.Should().Be(2);
    }

    [Theory]
    [InlineData("https://api-edge.cognitive.microsofttranslator.com", "https://www.bing.com/")]
    [InlineData("https://api.cognitive.microsofttranslator.com/", "https://www.bing.com/")]
    [InlineData("https://cn.bing.com/translator", "https://cn.bing.com/")]
    [InlineData("https://custom.test/proxy", "https://custom.test/proxy/")]
    public void OldDefaultsMigrateAndConfiguredOriginsArePreserved(string configured, string expected) =>
        BingTranslateService.NormalizeEndpoint(configured).AbsoluteUri.Should().Be(expected);

    [Theory]
    [InlineData("http://www.bing.com")]
    [InlineData("https://user:password@www.bing.com")]
    [InlineData("not-a-url")]
    public void UnsafeEndpointsAreRejected(string configured) =>
        Assert.Throws<TranslationConfigException>(() => BingTranslateService.NormalizeEndpoint(configured));

    [Fact]
    public async Task RegionalRedirectUsesTheOriginThatServedThePage()
    {
        using var client = new HttpClient(new Handler(request =>
        {
            if (request.RequestUri!.Host == "www.bing.com")
            {
                var response = new HttpResponseMessage(HttpStatusCode.Redirect);
                response.Headers.Location = new Uri("https://cn.bing.com/translator");
                return response;
            }
            request.RequestUri.Host.Should().Be("cn.bing.com");
            return request.Method == HttpMethod.Get ? Reply(Page) : Translated("你好");
        }));
        using var session = new BingWebSession(new Uri("https://www.bing.com/"), client, TimeSpan.Zero);
        (await session.TranslateAsync("hello", "en", "zh-Hans", Token)).Should().Be("你好");
    }

    [Theory]
    [InlineData("https://evil.test/translator")]
    [InlineData("http://cn.bing.com/translator")]
    public async Task UnsafeRedirectDoesNotSendASecondRequest(string location)
    {
        int calls = 0;
        using var client = new HttpClient(new Handler(_ =>
        {
            ++calls;
            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri(location);
            return response;
        }));
        using var session = new BingWebSession(new Uri("https://www.bing.com/"), client, TimeSpan.Zero);
        await Assert.ThrowsAsync<TranslationServiceException>(() => session.TranslateAsync("hello", "en", "zh-Hans", Token));
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(429)]
    public async Task WebFailuresPreserveStatusWithoutLeakingSessionOrRetrying(int status)
    {
        int posts = 0;
        using var client = new HttpClient(new Handler(request =>
        {
            if (request.Method == HttpMethod.Get) return Reply(Page);
            ++posts;
            return new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("private-session-token secret server body") };
        }));
        using var session = new BingWebSession(new Uri("https://www.bing.com/"), client, TimeSpan.Zero);
        var exception = await Assert.ThrowsAsync<TranslationServiceException>(() => session.TranslateAsync("hello", "en", "zh-Hans", Token));
        exception.StatusCode.Should().Be((HttpStatusCode)status);
        exception.Data["status_code"].Should().Be(status.ToString());
        exception.ToString().Should().NotContain("private-session-token").And.NotContain("secret server body");
        posts.Should().Be(1);
    }

    [Theory]
    [InlineData("{\"ShowCaptcha\":true}")]
    [InlineData("{\"statusCode\":429}")]
    [InlineData("[]")]
    [InlineData("[42]")]
    [InlineData("[{\"translations\":[]}]")]
    [InlineData("<html>server error</html>")]
    public async Task InvalidOrChallengeResponsesAreHandled(string json)
    {
        using var client = new HttpClient(new Handler(request => Reply(request.Method == HttpMethod.Get ? Page : json)));
        using var session = new BingWebSession(new Uri("https://www.bing.com/"), client, TimeSpan.Zero);
        await Assert.ThrowsAsync<TranslationServiceException>(() => session.TranslateAsync("hello", "en", "zh-Hans", Token));
    }

    [Fact]
    public async Task CallerCancellationPropagatesAndTimeoutIsReadable()
    {
        using var client = new HttpClient(new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Reply(Page);
        }));
        using var session = new BingWebSession(new Uri("https://www.bing.com/"), client, TimeSpan.Zero);
        using var service = new BingTranslateService(new() { TimeoutMs = 20 }, session);
        service.Initialize(Language.English, TargetLanguage.ChineseSimplified);
        var timeout = await Assert.ThrowsAsync<TranslationServiceException>(() => service.TranslateAsync("hello", Token));
        timeout.Message.Should().Contain("timed out");
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.TranslateAsync("hello", canceled.Token));
    }

    [Fact]
    public async Task MicrosoftTokenFailureKeepsRealHttpStatusAndOmitsBody()
    {
        using var client = new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("private-token-must-not-be-logged")
        }));
        using var service = new TokenProbe(client);
        service.Initialize(Language.English, TargetLanguage.French);
        var exception = await Assert.ThrowsAsync<TranslationException>(() => service.TranslateAsync("hello", Token));
        exception.Data["status_code"].Should().Be("404");
        exception.ToString().Should().NotContain("private-token-must-not-be-logged");
    }

    private sealed class TokenProbe(HttpClient client) : MicrosoftTranslateServiceBase(new AzureTranslateSettings(), client)
    {
        protected override async Task<string> GetAccessTokenAsync(HttpClient http, CancellationToken token)
        {
            using var response = await http.GetAsync("https://example.test/auth", token);
            return await ReadTokenResponseAsync(response, token);
        }
    }

    private static HttpResponseMessage Reply(string value) => new(HttpStatusCode.OK) { Content = new StringContent(value) };
    private static HttpResponseMessage Translated(string text) => Reply(JsonSerializer.Serialize(new[] { new { translations = new[] {new {text}} } }));
    private sealed class Handler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handle;
        public Handler(Func<HttpRequestMessage, HttpResponseMessage> handle) => _handle = (request, _) => Task.FromResult(handle(request));
        public Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) => _handle = (request, _) => handle(request);
        public Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handle) => _handle = handle;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => _handle(request, token);
    }
}
