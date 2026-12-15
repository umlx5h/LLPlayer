using System.Diagnostics;
using System.Text.Json;
using AwesomeAssertions;
using FlyleafLib.MediaFramework.MediaStream;
using FlyleafLib.Plugins;

namespace FlyleafLibTests.Plugins;

public class YoutubeDLSecurityTests
{
    [Theory]
    [InlineData("https://example.test/watch?v=x\" --audit-marker \"")]
    [InlineData("https://example.test/a path/\\\"quoted?x=1&y=2")]
    [InlineData("https://example.test/trailing\\")]
    public async Task UrlCannotEscapeIntoAnOption(string url)
    {
        // 仅让 PowerShell 回显子进程实际收到的参数，不执行网址中的任何内容。
        var info = YoutubeDLProcess.Create("powershell.exe", "--user-agent \"Agent With Spaces\" --cookies \"C:\\Folder With Spaces\\cookie.txt\"",
            "--extractor-args \"generic:impersonate\"", "C:\\temp folder\\", url, true);
        var expected = info.ArgumentList.ToArray();
        expected.Should().NotContain("--no-check-certificate");
        expected[^2].Should().Be("--");
        expected[^1].Should().Be(url);
        expected.Should().Contain("Agent With Spaces").And.Contain("C:\\Folder With Spaces\\cookie.txt");

        var script = Path.Combine(Path.GetTempPath(), $"llplayer-args-{Guid.NewGuid():N}.ps1");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(script, "ConvertTo-Json -Compress -InputObject @($args)", token);
        try
        {
            info.ArgumentList.Clear();
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script }.Concat(expected))
                info.ArgumentList.Add(arg);
            using var child = Process.Start(info)!;
            var output = await child.StandardOutput.ReadToEndAsync(token);
            var errors = await child.StandardError.ReadToEndAsync(token);
            await child.WaitForExitAsync(token);
            child.ExitCode.Should().Be(0, errors);
            JsonSerializer.Deserialize<string[]>(output).Should().Equal(expected);
        }
        finally { File.Delete(script); }
    }

    [Fact]
    public void CookiesAreMergedWithoutMutatingSharedHeaders()
    {
        var format = new Format
        {
            url = "https://example.test/media/movie.mp4",
            http_headers = new() { ["user-agent"] = "agent", ["referer"] = "https://example.test/", ["cookie"] = "a=1", ["Accept"] = "*/*" },
            cookies = "a=2; Domain=example.test; Path=/; b=2; Domain=example.test; Path=/media"
        };
        var stream = new ExternalAudioStream();
        new YoutubeDL().AddHeaders(stream, format);
        stream.UserAgent.Should().Be("agent");
        stream.Referrer.Should().Be("https://example.test/");
        stream.Cookies.Should().Contain("a=2; Domain=example.test; Path=/").And.Contain("b=2; Domain=example.test; Path=/media");
        stream.Cookies.Should().NotContain("a=1");
        stream.HTTPHeaders.Should().NotContainKey("Cookies").And.NotContainKey("Cookie");
        format.http_headers.Should().ContainKey("user-agent").And.ContainKey("referer");
        format.http_headers["cookie"].Should().Be("a=1");
    }

    [Fact]
    public void CookieIsPreservedWhenOtherHeadersAreMissing()
    {
        var stream = new ExternalAudioStream();
        new YoutubeDL().AddHeaders(stream, new Format { url = "https://example.test/media", cookies = "session=test; Domain=example.test; Path=/; Secure" });
        stream.Cookies.Should().Be("session=test; Domain=example.test; Path=/");
        stream.CookiesRequireHttps.Should().BeTrue();
    }

    [Theory]
    [InlineData("other=value; Domain=other.test; Path=/")]
    [InlineData("old=value; Domain=example.test; Path=/; Expires=1")]
    [InlineData("hidden=value; Domain=example.test; Path=/private")]
    public void OutOfScopeOrExpiredCookiesAreOmitted(string metadata)
    {
        YoutubeDLCookies.Convert("https://example.test/media", null!, metadata).Cookies.Should().BeEmpty();
    }

    [Fact]
    public void SecureCookieIsNotSentOverPlaintext()
    {
        YoutubeDLCookies.Convert("http://example.test/media", null!, "session=test; Domain=example.test; Path=/; Secure").Cookies.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://example.test:443/media", "443")]
    [InlineData("http://example.test:8080/media", "8080")]
    public void ExplicitPortIsRetainedForNativeDomainMatching(string url, string port)
    {
        YoutubeDLCookies.Convert(url, null!, "session=test; Domain=example.test; Path=/").Cookies
            .Should().Contain($"Domain=example.test:{port};");
    }
}
