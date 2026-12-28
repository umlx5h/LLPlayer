using System.Runtime.CompilerServices;
using System.Text.Json;
using AwesomeAssertions;

namespace FlyleafLib.MediaPlayer.ASR;

public class VadASRServiceTests
{
    private static TimeSpan Seconds(double value) => TimeSpan.FromSeconds(value);

    private static MemoryStream Wave()
    {
        MemoryStream stream = new();
        ASRWaveUtil.WriteWavHeader(stream, 16000, 1);
        stream.SetLength(44 + 32000 * 10);
        stream.GetBuffer()[44 + 32000] = 17;
        ASRWaveUtil.UpdateWavHeader(stream);
        return stream;
    }

    [Fact]
    public async Task SilenceSkipsRecognitionAndDisposesBothServices()
    {
        var stub = new Stub();
        await using (var service = new VadASRService(stub, stub))
        {
            using var wave = Wave();
            (await service.TranscribeAsync(new AudioChunk(wave, 7, Seconds(60), Seconds(70)), TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
        }
        stub.Lengths.Should().BeEmpty();
        stub.Disposals.Should().Be(2);
    }

    [Fact]
    public async Task MergesNearbySpeechAndRestoresOffsetsAcrossSilence()
    {
        var stub = new Stub(new(Seconds(1), Seconds(2)), new(Seconds(3), Seconds(4)),
            new(Seconds(9.5), Seconds(11)));
        await using var service = new VadASRService(stub, stub, Seconds(1));
        using var wave = Wave();
        var results = await service.TranscribeAsync(new AudioChunk(wave, 7, Seconds(60), Seconds(70)), TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
        results.Select(r => (r.Start, r.End)).Should().Equal(
            (Seconds(1.1), Seconds(4)), (Seconds(9.6), Seconds(10)));
        stub.Chunks.Should().Equal((7, Seconds(61), Seconds(64)), (7, Seconds(69.5), Seconds(70)));
        stub.Lengths.Should().Equal(96044L, 32044L);
        stub.FirstBytes.Should().Equal((byte)17, (byte)0);
    }

    [Fact]
    public async Task DetectorFailureRewindsOriginalWave()
    {
        var stub = new Stub { Fail = true };
        await using var service = new VadASRService(stub, stub);
        using var wave = Wave();
        var results = await service.TranscribeAsync(new AudioChunk(wave, 7, Seconds(60), Seconds(70)), TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);
        results.Single().Start.Should().Be(Seconds(0.1));
        stub.Lengths.Should().Equal(wave.Length);
    }

    [Fact]
    public async Task CancellationDoesNotFallBackToRecognition()
    {
        var stub = new Stub();
        await using var service = new VadASRService(stub, stub);
        using var wave = Wave();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await service.TranscribeAsync(new AudioChunk(wave, 7, Seconds(60), Seconds(70)), new CancellationToken(true)).ToListAsync(TestContext.Current.CancellationToken));
        stub.Lengths.Should().BeEmpty();
    }

    private sealed class Stub(params VadSegment[] segments) : IVadDetector, IASRService
    {
        public bool Fail { get; init; }
        public int Disposals { get; private set; }
        public List<(int, TimeSpan, TimeSpan)> Chunks { get; } = [];
        public List<long> Lengths { get; } = [];
        public List<byte> FirstBytes { get; } = [];

        public Task<IReadOnlyList<VadSegment>> DetectAsync(MemoryStream wave, CancellationToken token)
        {
            wave.Position = wave.Length;
            if (Fail) throw new InvalidDataException();
            return Task.FromResult<IReadOnlyList<VadSegment>>(segments);
        }

        public async IAsyncEnumerable<ASRSegment> TranscribeAsync(AudioChunk chunk, [EnumeratorCancellation] CancellationToken token)
        {
            await Task.Yield();
            var waveStream = chunk.Stream;
            Chunks.Add((chunk.ChunkNumber, chunk.Start, chunk.End));
            waveStream.Position.Should().Be(0);
            BitConverter.ToInt32(waveStream.GetBuffer(), 40).Should().Be((int)waveStream.Length - 44);
            FirstBytes.Add(waveStream.GetBuffer()[44]);
            Lengths.Add(waveStream.Length);
            yield return new("text", Seconds(0.1), Seconds(4), "en");
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}

public class VadSegmentTests
{
    [Fact]
    public void MaximumDurationPreservesDetectorSplitsWithoutDuplicatingPadding()
    {
        var limit = TimeSpan.FromSeconds(10);
        var end = limit + limit;
        var segments = VadSegment.NormalizeAndMerge([new(TimeSpan.Zero, limit), new(limit - TimeSpan.FromMilliseconds(100), end)],
            end, TimeSpan.FromSeconds(3), limit);
        segments.Should().Equal(new VadSegment(TimeSpan.Zero, limit), new VadSegment(limit, end));
    }

    [Fact]
    public void DefaultMergeGapKeepsSeparatedSpeechDistinct()
    {
        var end = TimeSpan.FromSeconds(2);
        VadSegment.NormalizeAndMerge([new(TimeSpan.Zero, end), new(end + TimeSpan.FromMilliseconds(10), end + end)], end + end)
            .Should().HaveCount(2);
    }

    [Fact]
    public void NormalizeAndMergeClipsOverlappingIntervalsAndDropsEmptyRanges()
    {
        var zero = TimeSpan.Zero;
        var end = TimeSpan.FromSeconds(2);
        VadSegment.NormalizeAndMerge([new(-end, end), new(zero, end + end), new(end, end)], end)
            .Should().Equal(new VadSegment(zero, end));
    }
}

public class WhisperCppConfigTests
{
    [Fact]
    public void MaximumSpeechDurationPreservesMilliseconds()
    {
        var vad = new VadConfig { MaxSpeechDurationMs = 1250 };
        vad.MaxSpeechDuration.Should().Be(TimeSpan.FromMilliseconds(1250));
    }

    [Fact]
    public void VadSettingsUseSileroDefaultsAndPersistOverrides()
    {
        var config = JsonSerializer.Deserialize<WhisperCppConfig>("{}")!;
        config.Vad.Threshold.Should().Be(0.45f);
        config.Vad.MinSpeechDurationMs.Should().Be(250);
        config.Vad.MinSilenceDurationMs.Should().Be(3000);
        config.Vad.SpeechPaddingMs.Should().Be(900);
        config.Vad.MergeGapMs.Should().Be(0);
        config.Vad.UseGpu.Should().BeFalse();
        config.Vad.MaxSpeechDurationMs.Should().BeNull();
        config.Vad.Threads.Should().BeNull();
        config.Vad.GpuDevice.Should().BeNull();

        config.Vad = new VadConfig
        {
            Threshold = 0.35f,
            MinSpeechDurationMs = 100,
            MinSilenceDurationMs = 500,
            SpeechPaddingMs = 200,
            MergeGapMs = 1000,
            MaxSpeechDurationMs = 30500,
            Threads = 2,
            GpuDevice = 0,
            UseGpu = true
        };
        JsonSerializer.Deserialize<WhisperCppConfig>(JsonSerializer.Serialize(config))!.Vad.Should().BeEquivalentTo(config.Vad);
    }

    [Fact]
    public void OlderSettingsEnableVadAndExplicitOptOutPersists()
    {
        var config = JsonSerializer.Deserialize<WhisperCppConfig>("{}")!;
        config.UseVad.Should().BeTrue();
        config.UseVad = false;
        JsonSerializer.Deserialize<WhisperCppConfig>(JsonSerializer.Serialize(config))!.UseVad.Should().BeFalse();
    }
}
