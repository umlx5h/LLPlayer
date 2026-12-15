using System.Net.Http;

namespace FlyleafLib.MediaPlayer.Translation.Services;

#nullable enable

public class BingTranslateService : ITranslateService
{
    private static readonly Lazy<BingWebSession> GlobalSession = new(() => new(new Uri("https://www.bing.com/")));
    private static readonly Lazy<BingWebSession> ChinaSession = new(() => new(new Uri("https://cn.bing.com/")));
    private readonly BingTranslateSettings _settings;
    private readonly BingWebSession? _session;
    private readonly EdgeBingTranslateService? _edgeService;
    private readonly bool _ownsSession;
    private string? _source, _target;

    public BingTranslateService(BingTranslateSettings settings)
    {
        ValidateTimeout(settings);
        _settings = settings;
        var origin = NormalizeEndpoint(settings.Endpoint);
        // Edge 默认走上游接口，已有 Bing 网页配置继续使用对应会话。
        if (string.Equals(origin.Host, "edge.microsoft.com", StringComparison.OrdinalIgnoreCase))
            _edgeService = new EdgeBingTranslateService(settings);
        else
            (_session, _ownsSession) = SelectSession(origin);
    }

    internal BingTranslateService(BingTranslateSettings settings, BingWebSession session)
    {
        ValidateTimeout(settings);
        _settings = settings;
        _session = session;
    }

    private static void ValidateTimeout(BingTranslateSettings settings)
    {
        if (settings.TimeoutMs <= 0) throw new TranslationConfigException("Bing translation timeout must be greater than zero.");
    }

    public TranslateServiceType ServiceType => TranslateServiceType.Bing;

    public void Initialize(Language src, TargetLanguage target)
    {
        if (_edgeService != null)
        {
            _edgeService.Initialize(src, target);
            return;
        }

        var (source, _) = this.TryGetLanguage(src, target);
        _source = AzureTranslateService.ToSourceCode(source.ISO6391, _settings);
        _target = AzureTranslateService.ToTargetCode(target);
    }

    public async Task<string> TranslateAsync(string text, CancellationToken token)
    {
        if (_edgeService != null)
            return await _edgeService.TranslateAsync(text, token).ConfigureAwait(false);
        if (_session == null || _source == null || _target == null) throw new InvalidOperationException("must be initialized");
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

    private static (BingWebSession, bool) SelectSession(Uri origin)
    {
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
        _edgeService?.Dispose();
        if (_ownsSession) _session?.Dispose();
    }
}
