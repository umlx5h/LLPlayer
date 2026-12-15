using AwesomeAssertions;

namespace FlyleafLib.MediaPlayer;

public class AudioReaderConfigTests
{
    [Theory]
    [InlineData(MediaType.Audio)]
    [InlineData(MediaType.Video)]
    public void InheritsPlaybackHeadersWithoutChangingSharedConfig(MediaType type)
    {
        var config = new Config(true);
        var original = new Dictionary<string, string>(config.Demuxer.GetFormatOptPtr(type));
        Dictionary<string, string> playbackOptions = new(original)
        {
            ["user_agent"] = "PlaybackAgent",
            ["referer"] = "https://example.test/movie",
            ["headers"] = "X-Playback: required\r\nCookie: test-session\r\n"
        };

        var readerConfig = AudioReader.CreateDemuxerConfig(config, type, playbackOptions);
        var readerOptions = readerConfig.GetFormatOptPtr(type);

        readerOptions.Should().BeEquivalentTo(playbackOptions);
        config.Demuxer.GetFormatOptPtr(type).Should().BeEquivalentTo(original);
        readerConfig.config.Should().BeSameAs(config);

        // 播放器和调用者后续修改参数时，不能污染已经建立的 ASR 请求快照。
        playbackOptions["referer"] = "https://other.test/movie";
        config.Demuxer.GetFormatOptPtr(type)["user_agent"] = "NextAgent";
        readerOptions["referer"].Should().Be("https://example.test/movie");
        readerOptions["user_agent"].Should().Be("PlaybackAgent");

        // 下一次未提供请求快照时，不应继承上一个网站的请求头或凭据。
        var nextReader = AudioReader.CreateDemuxerConfig(config, type, null);
        nextReader.GetFormatOptPtr(type).Should().NotContainKey("referer");
        nextReader.GetFormatOptPtr(type).Should().NotContainKey("headers");
    }

    [Fact]
    public void LocalInputKeepsConfiguredOptionsInAnIndependentCopy()
    {
        var config = new Config(true);
        config.Demuxer.AudioFormatOpt["probesize"] = "4096";

        var readerConfig = AudioReader.CreateDemuxerConfig(config, MediaType.Audio, null);

        readerConfig.AudioFormatOpt.Should().BeEquivalentTo(config.Demuxer.AudioFormatOpt);
        readerConfig.AudioFormatOpt["probesize"] = "8192";
        config.Demuxer.AudioFormatOpt["probesize"].Should().Be("4096");
    }
}
