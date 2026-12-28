namespace FlyleafLib.MediaPlayer.ASR;

#nullable enable

internal static class SileroVadModel
{
    internal const string FileName = "ggml-silero-v6.2.0.bin";
}

/// <summary>A chunk-relative speech interval with an inclusive start and exclusive end.</summary>
internal readonly record struct VadSegment(TimeSpan Start, TimeSpan End)
{
    /// <summary>
    /// Clips chronologically ordered intervals to the chunk and joins nearby intervals.
    /// A merged interval retains the intervening audio so one offset maps all its subtitles back to the chunk.
    /// </summary>
    internal static List<VadSegment> NormalizeAndMerge(IReadOnlyList<VadSegment> segments, TimeSpan duration,
        TimeSpan mergeGap = default, TimeSpan? maxSpeechDuration = null)
    {
        List<VadSegment> result = [];
        foreach (var segment in segments)
        {
            var start = segment.Start < TimeSpan.Zero ? TimeSpan.Zero : segment.Start;
            var end = segment.End > duration ? duration : segment.End;
            if (end <= start)
                continue;

            if (result.Count > 0 && start - result[^1].End <= mergeGap)
            {
                if (end <= result[^1].End)
                    continue;

                // Preserve forced splits even when the padded intervals touch or overlap.
                if (maxSpeechDuration == null || end - result[^1].Start <= maxSpeechDuration)
                {
                    result[^1] = result[^1] with { End = end };
                    continue;
                }
                if (start < result[^1].End)
                    start = result[^1].End;
            }
            result.Add(new(start, end));
        }
        return result;
    }
}
