using AwesomeAssertions;
using FlyleafLib.Plugins;

namespace FlyleafLibTests.Plugins;

public class YouTubeVerificationTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=irVNGjRFZGk", true)]
    [InlineData("https://youtu.be/irVNGjRFZGk", true)]
    [InlineData("https://music.youtube.com/watch?v=x", true)]
    [InlineData("https://youtube.com.evil.test/watch?v=x", false)]
    [InlineData("https://notyoutube.com/watch?v=x", false)]
    [InlineData("https://youtube.com@evil.test/", false)]
    [InlineData("http://youtube.com/watch?v=x", false)]
    [InlineData("https://youtube.com:8443/watch?v=x", false)]
    public void SessionIsScopedToHttpsYouTube(string url, bool allowed) =>
        YouTubeVerification.IsYouTubeUrl(url).Should().Be(allowed);

    [Theory]
    [InlineData("Sign in to confirm you're not a bot", true)]
    [InlineData("Sign in to confirm you’re not a bot", true)]
    [InlineData("This video is unavailable", false)]
    [InlineData("Connection timeout", false)]
    public void OnlyVerificationErrorsTriggerTheBrowser(string message, bool expected) =>
        YouTubeVerification.IsVerificationMessage(message).Should().Be(expected);

    [Fact]
    public void VerificationErrorRoundTripsOnlyAnAllowedVideoUrl()
    {
        const string url = "https://youtu.be/irVNGjRFZGk";
        YouTubeVerification.TryGetUrl(YouTubeVerification.CreateError(url), out string parsed).Should().BeTrue();
        parsed.Should().Be(url);
        YouTubeVerification.TryGetUrl(YouTubeVerification.CreateError("https://evil.test/"), out _).Should().BeFalse();
        YouTubeVerification.TryGetUrl("network failed", out _).Should().BeFalse();
    }

    [Fact]
    public void ExportContainsOnlyValidYouTubeCookiesAndKeepsHttpOnlyAndSessionFlags()
    {
        var now = DateTimeOffset.UtcNow;
        var valid = new YouTubeVerification.BrowserCookie(".youtube.com", "/", "session", "test-value", true, true, true, now.AddDays(-1));
        var expires = valid with { Domain = "www.youtube.com", Name = "preference", IsHttpOnly = false, IsSession = false, Expires = now.AddDays(1) };
        var text = YouTubeVerification.FormatCookies([
            valid, expires, valid with { Domain = ".google.com" }, valid with { Domain = "youtube.com.evil.test" },
            valid with { IsSession = false }, valid with { Value = "injected\trow\nvalue" }
        ], now);

        text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(3);
        text.Should().Contain("#HttpOnly_.youtube.com\tTRUE\t/\tTRUE\t0\tsession\ttest-value");
        text.Should().Contain($"www.youtube.com\tFALSE\t/\tTRUE\t{expires.Expires.ToUnixTimeSeconds()}\tpreference\ttest-value");
        text.Should().NotContain("google.com").And.NotContain("evil.test").And.NotContain("injected");
        new YouTubeVerification.BrowserSession(text, "Agent").ToString().Should().NotContain("test-value");
        valid.ToString().Should().NotContain("test-value");
    }

    [Theory]
    [InlineData("https://youtu.be/irVNGjRFZGk", true)]
    [InlineData("https://example.test/video", false)]
    public void SessionArgumentsAreScopedAndCannotEscape(string url, bool allowed)
    {
        var info = YoutubeDLProcess.Create("yt-dlp.exe", "--js-runtimes=deno", "", "C:\\temp", url, true,
            "C:\\session folder\\cookies.txt", "Browser Agent With Spaces");
        var args = info.ArgumentList.ToArray();
        args.Contains("C:\\session folder\\cookies.txt").Should().Be(allowed);
        args.Contains("Browser Agent With Spaces").Should().Be(allowed);
        args.Should().ContainSingle(argument => argument.StartsWith("--js-runtimes"));
        args[^2].Should().Be("--");
        args[^1].Should().Be(url);
    }
}
