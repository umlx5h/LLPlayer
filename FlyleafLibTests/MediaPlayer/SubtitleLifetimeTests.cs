using System.Drawing;
using System.Reflection;
using AwesomeAssertions;
using FlyleafLib;
using FlyleafLib.MediaPlayer;

namespace FlyleafLibTests.MediaPlayer;

public class SubtitleLifetimeTests
{
    [Fact]
    public async Task ReaderQueuedBehindDisposeChecksStateAfterAcquiringLock()
    {
        using var bitmap = new SubtitleBitmapData(default);
        var gate = (ReaderWriterLockSlim)typeof(SubtitleBitmapData).GetField("_rwLock", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bitmap)!;
        // 用空字幕安排锁交错，不分配或解引用真实原生数据。
        gate.EnterReadLock();
        Task dispose;
        Task read;
        try
        {
            dispose = Task.Run(bitmap.Dispose, TestContext.Current.CancellationToken);
            SpinWait.SpinUntil(() => gate.WaitingWriteCount == 1, TimeSpan.FromSeconds(5)).Should().BeTrue();
            read = Task.Run(() => Assert.Throws<ObjectDisposedException>(() => bitmap.SubToWritableBitmap(false)), TestContext.Current.CancellationToken);
            SpinWait.SpinUntil(() => gate.WaitingReadCount == 1, TimeSpan.FromSeconds(5)).Should().BeTrue();
        }
        finally { gate.ExitReadLock(); }
        await Task.WhenAll(dispose, read).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void EmptyRectangleIsRejectedAndLocksAreReleased()
    {
        using var bitmap = new SubtitleBitmapData(default);
        bitmap.TrySubToBitmap(false, out _).Should().BeFalse();
        Assert.Throws<InvalidOperationException>(() => bitmap.SubToWritableBitmap(false));
        bitmap.Dispose();
        bitmap.TrySubToBitmap(false, out _).Should().BeFalse();
        Assert.Throws<ObjectDisposedException>(() => bitmap.SubToWritableBitmap(false));
        Parallel.For(0, 100, _ => bitmap.Dispose());
    }

    [Fact]
    public void OcrTracksOwnSeparateServicesAndRecreateConsumedEngines()
    {
        Utils.IsTesting = true;
        var created = new List<FakeOcr>();
        using var ocr = new SubtitlesOCR(new Config(true).Subtitles, 2, _ =>
        {
            var service = new FakeOcr();
            created.Add(service);
            return service;
        });
        ocr.TryInitialize(0, Language.English, out _).Should().BeTrue();
        ocr.TryInitialize(1, Language.Get("de"), out _).Should().BeTrue();
        ocr.Reset(0); // Refresh 必须保留已验证的语言和准备好的引擎。
        ocr.Do(0, [new SubtitleData { IsBitmap = true }]);
        created[0].Language.Should().Be("en");
        created[0].Disposals.Should().Be(1);
        created[1].Disposals.Should().Be(0);
        ocr.Do(1, [new SubtitleData { IsBitmap = true }]);
        ocr.Do(0, [new SubtitleData { IsBitmap = true }]);
        created.Should().HaveCount(3);
        created[2].Language.Should().Be("en");
        created.Should().OnlyContain(s => s.Disposals == 1);
        ocr.Dispose();
        created.Should().OnlyContain(s => s.Disposals == 1);
    }

    [Fact]
    public void OcrFailureReplacementAndShutdownDisposeOnlyOwnedInstances()
    {
        var created = new List<FakeOcr>();
        using var ocr = new SubtitlesOCR(new Config(true).Subtitles, 2, _ =>
        {
            var service = new FakeOcr { CanInitialize = created.Count != 1 };
            created.Add(service);
            return service;
        });
        ocr.TryInitialize(0, Language.English, out _).Should().BeTrue();
        ocr.TryInitialize(1, Language.Get("de"), out _).Should().BeFalse();
        created[1].Disposals.Should().Be(1);
        created[0].Disposals.Should().Be(0);
        ocr.TryInitialize(0, Language.Get("de"), out _).Should().BeTrue();
        created[0].Disposals.Should().Be(1);
        ocr.Reset(0, true);
        created[2].Disposals.Should().Be(1);
        ocr.Dispose();
        created.Should().OnlyContain(s => s.Disposals == 1);
        Assert.Throws<ObjectDisposedException>(() => ocr.TryInitialize(0, Language.English, out _));
    }

    private sealed class FakeOcr : IOCRService
    {
        public bool CanInitialize { get; init; } = true;
        public int Disposals { get; private set; }
        public string? Language { get; private set; }
        public bool TryInitialize(Language language, out string error) { Language = language.ISO6391; error = "test"; return CanInitialize; }
        public Task<string> RecognizeTextAsync(Bitmap bitmap) => throw new InvalidOperationException("This lifecycle test must not call an OCR engine");
        public string PostProcess(string text) => text;
        public void Dispose() => ++Disposals;
    }
}
