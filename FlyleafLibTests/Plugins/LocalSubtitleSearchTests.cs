using AwesomeAssertions;
using FlyleafLib;
using FlyleafLib.Plugins;

namespace FlyleafLibTests.Plugins;

public sealed class LocalSubtitleSearchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "llplayer-search-tests-" + Guid.NewGuid());

    public LocalSubtitleSearchTests() => Directory.CreateDirectory(_root);
    private string FileAt(string name)
    {
        string path = Path.GetFullPath(Path.Combine(_root, name));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "1\n00:00:00,000 --> 00:00:01,000\nSample\n");
        return path;
    }

    [Fact]
    public void SimilarNamesAreFoundButExactNamesRankFirst()
    {
        string exact = FileAt("The.Silent.Forest.en.srt");
        string similar = FileAt("The Silent Forst.zh.srt");
        FileAt("Completely Different Film.en.srt");
        FileAt("The Silent Forest.txt");

        var result = LocalSubtitleSearch.Scan(Path.Combine(_root, "The Silent Forest.mp4"), "",
            Language.Get("zh"), Language.Get("en"));

        result.Candidates.Select(candidate => candidate.Path).Should().Equal(exact, similar);
        result.Candidates[0].Language.Should().Be(Language.Get("en"));
        result.Issues.Should().BeEmpty();
    }

    [Fact]
    public void LanguageAndDirectoryRelationBreakEqualNameScores()
    {
        string local = FileAt("Lesson.en.srt");
        string secondary = FileAt("subs/Lesson.zh.srt");
        string distant = FileAt("subs/Lesson.en.srt");

        var result = LocalSubtitleSearch.Scan(Path.Combine(_root, "Lesson.mp4"), "subs;subs",
            Language.Get("en"), Language.Get("zh"));

        result.Candidates.Select(candidate => candidate.Path).Should().Equal(local, distant, secondary);
    }

    [Fact]
    public void OtherEpisodesAreExcludedEvenWhenTheirNamesAreSimilar()
    {
        string expected = FileAt("Show.S01E02.en.srt");
        FileAt("Show.S01E03.en.srt");
        FileAt("Show.S02E02.en.srt");

        var result = LocalSubtitleSearch.Scan(Path.Combine(_root, "Show S01E02.mp4"), "",
            Language.Get("en"), Language.Get("zh"));

        result.Candidates.Should().ContainSingle().Which.Path.Should().Be(expected);
    }

    [Fact]
    public void PermissionAndMissingFoldersDoNotDiscardHealthyResults()
    {
        string expected = FileAt("Lesson.en.srt");
        string denied = Path.Combine(_root, "denied");
        string missing = Path.Combine(_root, "missing");

        // 注入目录读取失败，不依赖测试账户是否拥有管理员权限。
        IEnumerable<string> Enumerate(string directory) => directory == denied
            ? throw new UnauthorizedAccessException()
            : Directory.GetFiles(directory);
        var result = LocalSubtitleSearch.Scan(Path.Combine(_root, "Lesson.mp4"), "denied;missing",
            Language.Get("en"), Language.Get("zh"), Enumerate);

        result.Candidates.Should().ContainSingle().Which.Path.Should().Be(expected);
        result.Issues.Should().Contain(new LocalSubtitleSearchIssue(denied, LocalSubtitleSearchIssueKind.AccessDenied));
        result.Issues.Should().Contain(new LocalSubtitleSearchIssue(missing, LocalSubtitleSearchIssueKind.MissingDirectory));
    }

    [Fact]
    public void EmptyFolderDiffersFromInvalidMediaSource()
    {
        var empty = LocalSubtitleSearch.Scan(Path.Combine(_root, "Lesson.mp4"), "", Language.English, Language.Unknown);
        var web = LocalSubtitleSearch.Scan("https://example.test/video/123", "", Language.English, Language.Unknown);

        empty.Candidates.Should().BeEmpty();
        empty.Issues.Should().BeEmpty();
        web.Issues.Should().ContainSingle().Which.Kind.Should().Be(LocalSubtitleSearchIssueKind.InvalidPath);
    }

    [Theory]
    [InlineData("课程第1集", "课程第2集.zh.srt")]
    [InlineData("Lesson E01", "Lesson E02.en.srt")]
    [InlineData("Lesson Episode 01", "Lesson Episode 02.en.srt")]
    public void OtherEpisodeNotationCannotBecomeAnAutomaticMatch(string media, string wrongSubtitle)
    {
        FileAt(wrongSubtitle);
        LocalSubtitleSearch.Scan(Path.Combine(_root, media + ".mp4"), "", Language.English, Language.Unknown)
            .Candidates.Should().BeEmpty();
    }

    [Fact]
    public void TitleWordsThatResembleLanguageCodesArePreserved()
    {
        string exact = FileAt("The Story Of It.srt");
        string language = FileAt("The.Story.Of.It.en.srt");
        var result = LocalSubtitleSearch.Scan(Path.Combine(_root, "The Story Of It.mp4"), "",
            Language.English, Language.Unknown);
        result.Candidates.Select(candidate => candidate.Path).Should().BeEquivalentTo(exact, language);
        result.Candidates.Should().OnlyContain(candidate => candidate.Similarity == 1);
        result.Candidates.Single(candidate => candidate.Path == exact).Language.Should().Be(Language.Unknown);
        result.Candidates.Single(candidate => candidate.Path == language).Language.Should().Be(Language.English);
    }

    [Theory]
    [InlineData("pt-BR", "pt")]
    [InlineData("zh-CN", "zh")]
    [InlineData("en-US", "en")]
    public void RegionalLanguageSuffixesAreRecognizedAsAWhole(string suffix, string expectedLanguage)
    {
        FileAt($"Lesson.{suffix}.sdh.srt");
        var result = LocalSubtitleSearch.Scan(Path.Combine(_root, "Lesson.mp4"), "",
            Language.Get(expectedLanguage), Language.Unknown);
        result.Candidates.Should().ContainSingle().Which.Language.Should().Be(Language.Get(expectedLanguage));
        result.Candidates[0].Similarity.Should().Be(1);
    }

    public void Dispose()
    {
        // 仅清理本测试创建的临时目录。
        string fullPath = Path.GetFullPath(_root);
        if (fullPath.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(fullPath).StartsWith("llplayer-search-tests-", StringComparison.Ordinal))
            Directory.Delete(fullPath, recursive: true);
    }
}
