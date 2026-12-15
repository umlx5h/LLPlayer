using System.Net.Http;

namespace FlyleafLib.MediaPlayer.Translation.Services;

#nullable enable

public class BingTranslateService : ITranslateService
{
    private static readonly Lazy<BingWebSession> GlobalSession = new(() => new(new Uri("https://www.bing.com/")));
    private static readonly Lazy<BingWebSession> ChinaSession = new(() => new(new Uri("https://cn.bing.com/")));
    private readonly BingTranslateSettings _settings;
    private readonly BingWebSession _session;
    private readonly bool _ownsSession;
    private string? _source, _target;

    public BingTranslateService(BingTranslateSettings settings) : this(settings, SelectSession(settings)) { }

    private BingTranslateService(BingTranslateSettings settings, (BingWebSession Session, bool Owned) selection)
        : this(settings, selection.Session) => _ownsSession = selection.Owned;

    internal BingTranslateService(BingTranslateSettings settings, BingWebSession session)
    {
        if (settings.TimeoutMs <= 0) throw new TranslationConfigException("Bing translation timeout must be greater than zero.");
        _settings = settings;
        _session = session;
    }

    public TranslateServiceType ServiceType => TranslateServiceType.Bing;

    public void Initialize(Language src, TargetLanguage target)
    {
        var (source, _) = this.TryGetLanguage(src, target);
        _source = MicrosoftTranslateServiceBase.ToSourceCode(source.ISO6391, _settings.Regions);
        _target = MicrosoftTranslateServiceBase.ToTargetCode(target);
    }

    public async Task<string> TranslateAsync(string text, CancellationToken token)
    {
        if (_source == null || _target == null) throw new InvalidOperationException("must be initialized");
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text)) return text;
        if (text.Length > 1000)
            throw new TranslationServiceException("Bing translation supports up to 1000 characters per request. Select a shorter passage.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(_settings.TimeoutMs);
        try
        {
            return await _session.TranslateAsync(text, _source, _target, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TranslationServiceException("Bing translation timed out. Check the network and try again.");
        }
        catch (HttpRequestException)
        {
            throw new TranslationServiceException("Could not connect to Bing translation. Check the network and try again.");
        }
    }

    internal static Uri NormalizeEndpoint(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new TranslationConfigException("Bing translation endpoint must be a valid HTTPS address.");
        // 已保存的旧默认地址透明迁移；不改写用户配置，也不切换翻译提供方。
        if ((uri.Host is "api-edge.cognitive.microsofttranslator.com" or "api.cognitive.microsofttranslator.com") && uri.AbsolutePath == "/")
            return new Uri("https://www.bing.com/");
        if (uri.AbsolutePath.TrimEnd('/') == "/translator")
            return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    private static (BingWebSession, bool) SelectSession(BingTranslateSettings settings)
    {
        var origin = NormalizeEndpoint(settings.Endpoint);
        // 共享的仅是同一站点公开网页会话，语言和文本仍由每个请求独立持有。
        return origin.AbsoluteUri switch
        {
            "https://www.bing.com/" => (GlobalSession.Value, false),
            "https://cn.bing.com/" => (ChinaSession.Value, false),
            _ => (new BingWebSession(origin), true)
        };
    }

    public void Dispose()
    {
        if (_ownsSession) _session.Dispose();
    }
}
