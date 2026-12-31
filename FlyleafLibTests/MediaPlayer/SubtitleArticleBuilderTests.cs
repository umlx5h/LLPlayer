using AwesomeAssertions;
using FlyleafLib.MediaPlayer;

namespace FlyleafLibTests.MediaPlayer;

public class SubtitleArticleBuilderTests
{
    [Fact]
    public void Build_PreservesRecognizedOcrTextAndSkipsUnrecognizedBitmaps()
    {
        SubtitleData recognized = Cue("OCR sentence.", 42, 44);
        recognized.IsBitmap = true;
        // 模拟 OCR 成功后释放图片，再通过快照复制字幕的实际流程。
        recognized.Dispose();
        SubtitleData emptyBitmap = new() { IsBitmap = true };
        SubtitleData blankBitmap = Cue(" \n ", 45, 46);
        blankBitmap.IsBitmap = true;

        var result = SubtitleArticleBuilder.Build([recognized.Clone(), emptyBitmap, blankBitmap]);

        result.Should().ContainSingle();
        result[0].Text.Should().Be("OCR sentence.");
        result[0].StartTime.Should().Be(TimeSpan.FromSeconds(42));
        result[0].EndTime.Should().Be(TimeSpan.FromSeconds(44));
    }

    [Fact]
    public void Build_SortsCuesAndPreservesTimeMapping()
    {
        SubtitleArticleParagraph[] result = SubtitleArticleBuilder.Build(
        [
            Cue("World.", 2, 3),
            Cue("Hello", 0, 1)
        ]).ToArray();

        result.Should().ContainSingle();
        result[0].Text.Should().Be("Hello World.");
        result[0].StartTime.Should().Be(TimeSpan.Zero);
        result[0].EndTime.Should().Be(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Build_RemovesAdjacentDuplicateCaptions()
    {
        SubtitleArticleParagraph[] result = SubtitleArticleBuilder.Build(
        [
            Cue("We can do this.", 0, 2),
            Cue("We can do this", 1, 3)
        ]).ToArray();

        result.Should().ContainSingle();
        result[0].Text.Should().Be("We can do this.");
        result[0].EndTime.Should().Be(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Build_SplitsParagraphsAcrossLongGaps()
    {
        SubtitleArticleParagraph[] result = SubtitleArticleBuilder.Build(
        [
            Cue("First sentence.", 0, 1),
            Cue("Second part.", 10, 11)
        ]).ToArray();

        result.Should().HaveCount(2);
        result[0].Text.Should().Be("First sentence.");
        result[1].Text.Should().Be("Second part.");
    }

    [Fact]
    public void Build_FlattensMultilineCuesAndSkipsEmptyText()
    {
        SubtitleArticleParagraph[] result = SubtitleArticleBuilder.Build(
        [
            Cue("  ", 0, 1),
            Cue("Good morning.\nHow are you?", 1, 3)
        ]).ToArray();

        result.Should().ContainSingle();
        result[0].Text.Should().Be("Good morning. How are you?");
    }

    private static SubtitleData Cue(string text, int start, int end) => new()
    {
        Text = text,
        StartTime = TimeSpan.FromSeconds(start),
        EndTime = TimeSpan.FromSeconds(end)
    };
}
