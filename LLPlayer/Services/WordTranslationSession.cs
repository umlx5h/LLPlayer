using FlyleafLib;
using FlyleafLib.MediaPlayer.Translation;
using FlyleafLib.MediaPlayer.Translation.Services;

namespace LLPlayer.Services;

internal sealed class WordTranslationSession(Func<TranslateServiceType, ITranslateService> createService)
{
    private readonly object _gate = new();
    private readonly Dictionary<(string Source, TargetLanguage Target, TranslateServiceType Service, string Text), string> _cache = new();
    private long _generation;

    internal void Clear()
    {
        lock (_gate)
        {
            ++_generation;
            _cache.Clear();
        }
    }

    internal async ValueTask<string> TranslateAsync(string text, Language source, TargetLanguage target,
        TranslateServiceType serviceType, CancellationToken token)
    {
        var key = (source.ISO6391, target, serviceType, text);
        long generation;
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            generation = _generation;
            if (_cache.TryGetValue(key, out var cached))
                return cached;
        }

        // 每个未命中请求独占服务，语言切换和取消不会释放另一请求使用的实例。
        using var service = createService(serviceType);
        service.Initialize(source, target);
        var result = await service.TranslateAsync(text, token);
        lock (_gate)
        {
            token.ThrowIfCancellationRequested();
            if (generation != _generation)
                throw new OperationCanceledException("Translation settings changed", token);
            _cache.TryAdd(key, result);
            return result;
        }
    }
}
