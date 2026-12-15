using AwesomeAssertions;
using FlyleafLib.Plugins;
using LLPlayer.Services;

namespace LLPlayerTests;

public sealed class PlaybackFeedbackTests
{
    [Theory]
    [InlineData("[avformat_open_input] Invalid data found when processing input (-1094995529)", "damaged file")]
    [InlineData("No such file or directory", "not found")]
    [InlineData("Permission denied", "permissions")]
    [InlineData("Connection timed out", "timed out")]
    [InlineData("HTTP error 403 Forbidden", "website refused")]
    [InlineData("Unable to acquire security credentials (0x8009030e)", "secure connection")]
    [InlineData("yt-dlp.exe does not exist", "parser is unavailable")]
    [InlineData("Unknown internal decoder failure", "Try another source")]
    public void PlaybackFailuresHaveActionableMessages(string original, string expected)
    {
        string result = PlaybackFeedback.DescribeError(original);
        result.Should().ContainEquivalentOf(expected);
        result.Should().NotBe(original);
    }

    [Fact]
    public void PermissionFailureIsNotReportedAsAnEmptySearch()
    {
        string message = PlaybackFeedback.DescribeSearch(0, 0,
            [new("C:/blocked", LocalSubtitleSearchIssueKind.AccessDenied)]);
        message.Should().Contain("incomplete").And.Contain("No permission").And.Contain("C:/blocked");
        message.Should().NotContain("No local subtitle candidates were found");
    }

    [Fact]
    public void PartialSearchKeepsCandidatesAndExplainsMissingFolders()
    {
        string message = PlaybackFeedback.DescribeSearch(2, 2,
            [new("C:/missing", LocalSubtitleSearchIssueKind.MissingDirectory)]);
        message.Should().Contain("2 local subtitle").And.Contain("does not exist");
    }

    [Fact]
    public void RecognitionAndTranslationFailuresGiveConfigurationGuidance()
    {
        PlaybackFeedback.DescribeError("whisper.cpp model is not set", operation: true)
            .Should().Contain("recognition engine").And.Contain("settings");
        PlaybackFeedback.DescribeError("API key is empty", operation: true)
            .Should().Contain("translation service").And.Contain("credentials");
        PlaybackFeedback.DescribeError("Unexpected internal exception", operation: true)
            .Should().Contain("operation could not be completed").And.Contain("technical details");
    }

    [Theory]
    [InlineData("Japanese", null, "primary preference")]
    [InlineData(null, "Chinese", "secondary preference")]
    [InlineData("Japanese", "Chinese", "primary (Japanese) or secondary (Chinese)")]
    public void UnmatchedPreferencesExplainTheMissingTrack(string? primary, string? secondary, string expected)
    {
        PlaybackFeedback.DescribePreferenceMismatch(primary, secondary)
            .Should().Contain(expected).And.Contain("Select subtitles manually");
    }
}
