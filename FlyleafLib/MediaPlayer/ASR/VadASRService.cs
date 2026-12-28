using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using Whisper.net;

namespace FlyleafLib.MediaPlayer.ASR;

#nullable enable

internal interface IVadDetector : IAsyncDisposable
{
    /// <summary>
    /// Returns padded speech intervals in chronological order relative to the start of this WAV chunk.
    /// An empty result means the entire chunk can be skipped. The caller owns the stream.
    /// </summary>
    Task<IReadOnlyList<VadSegment>> DetectAsync(MemoryStream wave, CancellationToken token);
}

/// <summary>Reuses one Silero model across the independently decoded chunks of an ASR session.</summary>
internal sealed class SileroVadDetector : IVadDetector
{
    private readonly WhisperVadFactory _factory;
    private readonly WhisperVadProcessor _processor;

    public SileroVadDetector(VadConfig config)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", SileroVadModel.FileName);
        if (!File.Exists(path))
            throw new FileNotFoundException("Silero VAD model missing", path);

        _factory = WhisperVadFactory.FromPath(path);
        try
        {
            var builder = _factory.CreateBuilder()
                .WithUseGpu(config.UseGpu)
                .WithThreshold(config.Threshold)
                .WithMinSpeechDuration(TimeSpan.FromMilliseconds(config.MinSpeechDurationMs))
                .WithMinSilenceDuration(TimeSpan.FromMilliseconds(config.MinSilenceDurationMs))
                .WithSpeechPadding(TimeSpan.FromMilliseconds(config.SpeechPaddingMs));

            // Leave omitted options to the loaded Whisper.net runtime.
            if (config.MaxSpeechDuration is TimeSpan maxDuration)
                builder.WithMaxSpeechDuration(maxDuration);
            if (config.Threads is int threads)
                builder.WithThreads(threads);
            if (config.UseGpu && config.GpuDevice is int device)
                builder.WithGpuDevice(device);

            _processor = builder.Build();
        }
        catch
        {
            _factory.Dispose();
            throw;
        }
    }

    public async Task<IReadOnlyList<VadSegment>> DetectAsync(MemoryStream wave, CancellationToken token)
    {
        var segments = await _processor.DetectSpeechAsync(wave, token).ConfigureAwait(false);
        return segments.Select(s => new VadSegment(s.Start, s.End)).ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        try { await _processor.DisposeAsync(); }
        finally { _factory.Dispose(); }
    }
}

/// <summary>
/// Transcribes each merged speech interval separately and returns timestamps relative to the original chunk.
/// Owns and disposes both the detector and the wrapped ASR service.
/// </summary>
internal sealed class VadASRService(IASRService innerService, IVadDetector detector,
    TimeSpan mergeGap = default, TimeSpan? maxSpeechDuration = null) : IASRService
{
    private readonly LogHandler _log = new("[#1]".PadRight(8, ' ') + " [VAD           ] ");

    public async IAsyncEnumerable<ASRSegment> TranscribeAsync(AudioChunk chunk, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        TimeSpan duration = ASRWaveUtil.Duration(chunk.Stream);
        Stopwatch timer = Stopwatch.StartNew();
        IReadOnlyList<VadSegment> detected = [];
        List<VadSegment>? segments;
        try
        {
            detected = await detector.DetectAsync(chunk.Stream, token).ConfigureAwait(false);
            segments = VadSegment.NormalizeAndMerge(detected, duration, mergeGap, maxSpeechDuration);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fall back only before transcription starts. Retrying after yielding subtitles would duplicate them.
            if (Engine.Config != null && CanWarn) _log.Warn($"Detection failed, using original audio: {ex}");
            segments = null;
        }

        token.ThrowIfCancellationRequested();
        chunk.Stream.Position = 0;
        if (Engine.Config != null && CanDebug && segments != null && duration > TimeSpan.Zero)
        {
            TimeSpan retained = TimeSpan.FromTicks(segments.Sum(s => (s.End - s.Start).Ticks));
            _log.Debug($"Chunk {chunk.ChunkNumber} ({chunk.Start} -> {chunk.Start + duration}), detected: {detected.Count}, merged: {segments.Count}, audio: {duration}, retained: {retained}, skipped: {1 - retained.TotalSeconds / duration.TotalSeconds:P1}, elapsed: {timer.Elapsed}");
            LogSegments("Detected", detected);
            if (!detected.SequenceEqual(segments))
                LogSegments("Merged", segments);

            void LogSegments(string stage, IReadOnlyList<VadSegment> intervals)
            {
                for (int i = 0; i < intervals.Count; i++)
                {
                    var (start, end) = intervals[i];
                    _log.Debug($"Chunk {chunk.ChunkNumber} {stage} [{i + 1}/{intervals.Count}] {chunk.Start + start} -> {chunk.Start + end} (relative: {start} -> {end}, duration: {end - start})");
                }
            }
        }

        // Reuse the original WAV on detection failure or when the entire chunk needs no slicing or padding.
        if (segments == null || (segments.Count == 1 && segments[0] == new VadSegment(TimeSpan.Zero, duration)
            && duration >= TimeSpan.FromSeconds(1)))
        {
            await foreach (var result in innerService.TranscribeAsync(chunk, token).ConfigureAwait(false))
                yield return result;
            yield break;
        }

        using MemoryStream slice = new();
        foreach (var segment in segments)
        {
            token.ThrowIfCancellationRequested();
            ASRWaveUtil.Slice(chunk.Stream, slice, segment.Start, segment.End);
            var speech = new AudioChunk(slice, chunk.ChunkNumber, chunk.Start + segment.Start, chunk.Start + segment.End);
            await foreach (var result in innerService.TranscribeAsync(speech, token).ConfigureAwait(false))
            {
                // AudioReader adds the chunk's media offset later. Clamp here so a subtitle cannot
                // extend into skipped silence or the zero-filled tail of a short slice.
                var start = segment.Start + result.Start;
                var end = segment.Start + result.End;
                if (start < segment.Start) start = segment.Start;
                if (end > segment.End) end = segment.End;
                if (end > start)
                    yield return result with { Start = start, End = end };
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { await detector.DisposeAsync(); }
        finally { await innerService.DisposeAsync(); }
    }
}
