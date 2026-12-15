using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using AwesomeAssertions;
using FlyleafLib;
using FlyleafLib.MediaPlayer.Translation;
using FlyleafLib.MediaPlayer.Translation.Services;
using LLPlayer.Services;

namespace LLPlayerTests;

public class SecurityRegressionTests
{
    [Theory]
    [InlineData("..\\..\\outside.srt")]
    [InlineData("C:\\outside.srt")]
    [InlineData("\\\\server\\share\\outside.SRT")]
    [InlineData("normal subtitle.ass")]
    public async Task DownloadedSubtitleStaysInsideDirectoryAndDoesNotOverwrite(string remoteName)
    {
        var directory = Path.Combine(Path.GetTempPath(), "llplayer-safe-sub-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var original = Path.Combine(directory, "outside.srt");
            await File.WriteAllTextAsync(original, "original", TestContext.Current.CancellationToken);
            var path = await DownloadedSubtitleFile.SaveAsync(directory, remoteName, [1, 2, 3]);
            Path.GetDirectoryName(path).Should().Be(directory);
            Path.GetFileName(path).Should().NotBe(Path.GetFileName(remoteName));
            (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(1, 2, 3);
            (await File.ReadAllTextAsync(original, TestContext.Current.CancellationToken)).Should().Be("original");
            var second = await DownloadedSubtitleFile.SaveAsync(directory, remoteName, [4]);
            second.Should().NotBe(path);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("subtitle.exe")]
    [InlineData("subtitle.srt:alternate")]
    [InlineData("subtitle")]
    public async Task UnsupportedSubtitleTypesAreRejectedBeforeWriting(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "llplayer-reject-sub-" + Guid.NewGuid().ToString("N"));
        var act = () => DownloadedSubtitleFile.SaveAsync(directory, name, [1]);
        await act.Should().ThrowAsync<InvalidOperationException>();
        Directory.Exists(directory).Should().BeFalse();
    }

    [Theory]
    [InlineData("Tom & Jerry")]
    [InlineData("</value><member><name>injected</name><value>test")]
    [InlineData("电影 <test> ' & \"")]
    public async Task RestSearchPreservesUntrustedValuesAndRejectsInvalidFileId(string query)
    {
        const string id = "123</value><value>456";
        using var handler = new XmlHandler(request =>
        {
            request.RequestUri!.Scheme.Should().Be("https");
            request.RequestUri.Query.Should().Be("?query=" + WebUtility.UrlEncode(query.ToLowerInvariant()));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[]}") });
        });
        using var client = new HttpClient(handler);
        using var provider = new OpenSubtitlesProvider(() => "test-key", client, client, requestInterval: TimeSpan.Zero);
        (await provider.Search(query, TestContext.Current.CancellationToken)).Should().BeEmpty();
        await Assert.ThrowsAsync<OpenSubtitlesException>(() => provider.Download(new SearchResponse { IDSubtitleFile = id }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RefusedRestServiceFailsWithoutPlaintextRetry()
    {
        int requests = 0;
        using var handler = new XmlHandler(request =>
        {
            ++requests;
            request.RequestUri!.Scheme.Should().Be("https");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        });
        using var client = new HttpClient(handler);
        using var provider = new OpenSubtitlesProvider(() => "test-key", client, client, requestInterval: TimeSpan.Zero);
        var act = () => provider.Search("test");
        (await act.Should().ThrowAsync<OpenSubtitlesException>()).Which.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        requests.Should().Be(1);
    }

    [Fact]
    public async Task TranslationCacheSeparatesSourceTargetServiceAndExactText()
    {
        var services = new List<FakeTranslator>();
        var session = new WordTranslationSession(type => { var service = new FakeTranslator(type); services.Add(service); return service; });
        async Task<string> Translate(string text, string source = "en", TargetLanguage target = TargetLanguage.ChineseSimplified,
            TranslateServiceType service = TranslateServiceType.GoogleV1) => await session.TranslateAsync(text, Language.Get(source), target, service, TestContext.Current.CancellationToken);

        (await Translate("gift")).Should().Contain("en:");
        (await Translate("gift", "de")).Should().Contain("de:");
        (await Translate("Haus", "de")).Should().Contain("de:");
        (await Translate("gift", target: TargetLanguage.French)).Should().Contain("French");
        (await Translate("gift", service: TranslateServiceType.Bing)).Should().Contain("Bing");
        (await Translate("Gift")).Should().EndWith("Gift");
        (await Translate("gift")).Should().Contain("en:");
        services.Should().HaveCount(6);
        services.Should().OnlyContain(s => s.Disposals == 1);
    }

    [Fact]
    public async Task CompletedOldTranslationCannotRepopulateCacheAfterClear()
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int requests = 0;
        var session = new WordTranslationSession(type => ++requests == 1 ? new FakeTranslator(type) { Result = completion.Task } : new FakeTranslator(type));
        var context = new QueuedContext();
        var previous = SynchronizationContext.Current;
        Task<string> old;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            old = session.TranslateAsync("gift", Language.English, TargetLanguage.ChineseSimplified, TranslateServiceType.GoogleV1, TestContext.Current.CancellationToken).AsTask();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        completion.SetResult("stale Chinese");
        await context.Posted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        // 网络结果已完成，但续体尚未运行：清理后不能再写回旧缓存。
        session.Clear();
        context.Drain();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => old);
        var current = await session.TranslateAsync("gift", Language.English, TargetLanguage.ChineseSimplified, TranslateServiceType.GoogleV1, TestContext.Current.CancellationToken);
        current.Should().NotBe("stale Chinese");
        requests.Should().Be(2);
    }

    [Fact]
    public async Task CancellationRejectsLateResultFromServiceIgnoringToken()
    {
        var completion = new TaskCompletionSource<string>();
        using var cts = new CancellationTokenSource();
        var service = new FakeTranslator(TranslateServiceType.GoogleV1) { Result = completion.Task };
        var session = new WordTranslationSession(_ => service);
        var pending = session.TranslateAsync("word", Language.English, TargetLanguage.French, service.ServiceType, cts.Token).AsTask();
        cts.Cancel();
        completion.SetResult("late");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        service.Disposals.Should().Be(1);
    }

    private sealed class XmlHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => respond(request);
    }

    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _pending = new();
        public TaskCompletionSource Posted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override void Post(SendOrPostCallback callback, object? state) { _pending.Enqueue(() => callback(state)); Posted.TrySetResult(); }
        public void Drain() { while (_pending.TryDequeue(out var action)) action(); }
    }

    private sealed class FakeTranslator(TranslateServiceType type) : ITranslateService
    {
        public TranslateServiceType ServiceType => type;
        public Task<string>? Result { get; init; }
        public int Disposals { get; private set; }
        private string _source = "";
        private TargetLanguage _target;
        public void Initialize(Language source, TargetLanguage target) { _source = source.ISO6391; _target = target; }
        public Task<string> TranslateAsync(string text, CancellationToken token) => Result ?? Task.FromResult($"{_source}:{_target}:{type}:{text}");
        public void Dispose() => ++Disposals;
    }
}
