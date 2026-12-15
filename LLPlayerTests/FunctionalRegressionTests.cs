using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AwesomeAssertions;
using FlyleafLib;
using FlyleafLib.Controls;
using FlyleafLib.MediaFramework.MediaContext;
using FlyleafLib.MediaFramework.MediaDemuxer;
using FlyleafLib.MediaFramework.MediaPlaylist;
using FlyleafLib.MediaFramework.MediaStream;
using FlyleafLib.MediaPlayer;
using FlyleafLib.Plugins;
using LLPlayer.Services;
using LLPlayer.ViewModels;
using LLPlayer.Controls;
using FlyleafLib.MediaPlayer.Translation;
using FlyleafLib.MediaPlayer.Translation.Services;

namespace LLPlayerTests;

public sealed class FunctionalRegressionTests(WpfTestHost host) : IClassFixture<WpfTestHost>
{
    [Fact]
    public Task YouTubeWindowCanBeCreatedAndClosedWithoutStartingTheBrowser() => host.Run(() =>
    {
        bool retried = false;
        var window = new LLPlayer.Views.YouTubeVerificationWindow("https://youtu.be/irVNGjRFZGk", _ => retried = true);
        ((TextBox)window.FindName("VideoUrl")).Text.Should().Be("https://youtu.be/irVNGjRFZGk");
        ((Button)window.FindName("RetryButton")).IsEnabled.Should().BeFalse();
        ((System.Windows.Controls.Grid)window.FindName("BrowserHost")).Children.Count.Should().Be(0);
        window.Close();
        retried.Should().BeFalse();
    });

    [Fact]
    public Task YouTubeWindowRejectsAnUnrelatedOrInsecureUrl() => host.Run(() =>
    {
        var window = new LLPlayer.Views.YouTubeVerificationWindow(null, _ => throw new Exception("Unexpected retry"));
        ((TextBox)window.FindName("VideoUrl")).Text = "https://youtube.com.evil.test/";
        Reflection.Invoke(window, "OpenPage_Click", window, new RoutedEventArgs());
        ((TextBlock)window.FindName("Status")).Text.Should().Be(UiLocalization.TranslateText("Enter a valid HTTPS YouTube video URL."));
        window.Close();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("und")]
    public Task ExplicitPreferredLanguageDoesNotFallBackToUnmatchedSubtitles(string language) => host.Run(() =>
    {
        var context = new PlayerContext();
        SubtitlesStream available = context.AddEmbedded(language);

        context.SelectPair(allowFallback: false).Primary.Should().BeNull();
        var pair = context.SelectPair(allowFallback: true);

        pair.Primary.Should().BeNull();
        pair.Secondary.Should().Be(language == "en" ? available : null);
    });

    [Fact]
    public Task MissingPreferencesAreReportedWithoutReplacingManualChoices() => host.Run(() =>
    {
        var context = new PlayerContext();
        context.AddEmbedded("en");
        DecoderContext.PreferredSubtitlesUnavailableEventArgs? notice = null;
        context.Decoder.PreferredSubtitlesUnavailable += (_, result) => notice = result;
        long revision = context.Decoder.SubtitleSelectionRevision;

        Reflection.Invoke(context.Decoder, "NotifyMissingSubtitlePreferences", 0L, revision);
        notice.Should().NotBeNull();
        notice!.Primary.Should().Be(Language.Get("zh"));
        notice.Secondary.Should().BeNull();

        notice = null;
        context.Decoder.NotifyManualSubtitleSelection();
        Reflection.Invoke(context.Decoder, "NotifyMissingSubtitlePreferences", 0L, revision);
        notice.Should().BeNull();
    });

    [Fact]
    public Task CompletePreferencesAndOldSessionsDoNotRaiseMissingNotices() => host.Run(() =>
    {
        var context = new PlayerContext();
        context.AddEmbedded("zh");
        context.AddEmbedded("en");
        int notices = 0;
        context.Decoder.PreferredSubtitlesUnavailable += (_, _) => notices++;
        Reflection.Invoke(context.Decoder, "NotifyMissingSubtitlePreferences", 0L, 0L);
        Reflection.Set(context.Decoder, "OpenItemCounter", 1L);
        Reflection.Invoke(context.Decoder, "NotifyMissingSubtitlePreferences", 0L, 0L);
        notices.Should().Be(0);
    });

    [Fact]
    public Task UnknownSubtitleCanStillBeSuggestedWithoutAnExplicitPreference() => host.Run(() =>
    {
        var context = new PlayerContext();
        context.Config.Subtitles.Languages = [];
        context.Config.Subtitles.PreferredPrimaryLanguage = null!;
        context.Config.Subtitles.PreferredSecondaryLanguage = null!;
        SubtitlesStream available = context.AddEmbedded("und");
        context.SelectPair(allowFallback: true).Primary.Should().BeSameAs(available);
    });

    [Fact]
    public Task EmbeddedPrimaryCanPairWithExternalSecondary() => host.Run(() =>
    {
        var context = new PlayerContext();
        SubtitlesStream primary = context.AddEmbedded("zh");
        var secondary = new ExternalSubtitlesStream { Language = Language.Get("en") };
        context.Playlist.Selected.ExternalSubtitlesStreamsAll.Add(secondary);

        var pair = context.SelectPair(allowFallback: true);

        pair.Primary.Should().BeSameAs(primary);
        pair.Secondary.Should().BeSameAs(secondary);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task LocalSearchRespectsSettingsEvenWhenEmbeddedPrimaryExists(bool searchLocal) => host.Run(() =>
    {
        var context = new PlayerContext();
        context.AddEmbedded("zh");
        context.Config.Subtitles.SearchLocal = searchLocal;
        context.Config.Subtitles.SearchLocalOnInputType = [];
        var search = new LocalSearchProbe(context.Playlist.Selected);
        Reflection.Set(context.Decoder, "PluginsSearchLocalSubtitles",
            new Dictionary<string, ISearchLocalSubtitles> { ["test"] = search });

        // 不启动原生解码器，只检查命中内嵌字幕之前是否执行本地候选搜索。
        context.Decoder.OpenSuggestedSubtitles();

        search.Calls.Should().Be(searchLocal ? 1 : 0);
        context.Playlist.Selected.SearchedLocal.Should().Be(searchLocal);
        if (searchLocal)
            context.SelectPair(allowFallback: false).Secondary.Should().BeSameAs(search.Secondary);
    });

    [Fact]
    public Task AutomaticSubtitleSettingAndEmptyCandidatesAreRespected() => host.Run(() =>
    {
        var context = new PlayerContext();
        context.SelectPair(allowFallback: true).Primary.Should().BeNull();
        var automatic = new ExternalSubtitlesStream { Language = Language.Get("zh"), Automatic = true };
        context.Playlist.Selected.ExternalSubtitlesStreamsAll.Add(automatic);

        context.SelectPair(allowFallback: true).Primary.Should().BeNull();
        context.Config.Subtitles.OpenAutomaticSubs = true;
        context.SelectPair(allowFallback: true).Primary.Should().BeSameAs(automatic);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public Task DoubleClickChangesFullscreenWithoutChangingPlayback(bool playing, bool fullscreen) => host.Run(() =>
    {
        var context = new PlayerContext();
        Reflection.Set(context.Player, "status", playing ? Status.Playing : Status.Paused);
        context.Host.FullScreen = fullscreen;
        var overlay = new FlyleafOverlayVM(context.Manager);
        Reflection.Invoke(overlay, "QueueSingleClickAction");
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = Control.MouseDoubleClickEvent
        };

        Reflection.Invoke(overlay, "SurfaceOnMouseDoubleClick", new object(), args);

        context.Player.IsPlaying.Should().Be(playing);
        context.Host.FullScreen.Should().Be(!fullscreen);
        Reflection.Get<int>(overlay, "_pendingSingleClicks").Should().Be(0);
        Reflection.Get<DispatcherTimer>(overlay, "_singleClickTimer").IsEnabled.Should().BeFalse();
        // 第二次抬键被消费，不进入下一轮单击计时。
        Reflection.Invoke(overlay, "MouseLeftButtonUpAction", new Point(), 0L);
        Reflection.Get<bool>(overlay, "_suppressNextMouseUp").Should().BeFalse();
    });

    [Fact]
    public Task SingleClickStillPausesAfterItsTimerExpires() => host.Run(async () =>
    {
        var context = new PlayerContext();
        var overlay = new FlyleafOverlayVM(context.Manager);
        TaskCompletionSource paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Player.Status) && !context.Player.IsPlaying)
                paused.TrySetResult();
        };
        Reflection.Invoke(overlay, "QueueSingleClickAction");
        Reflection.Get<DispatcherTimer>(overlay, "_singleClickTimer").Interval = TimeSpan.FromMilliseconds(1);

        await paused.Task.WaitAsync(TimeSpan.FromSeconds(5));

        context.Player.IsPlaying.Should().BeFalse();
    });

    [Fact]
    public Task ContainerResolvedArticleCommandCompletesWithLoadedSubtitles() => host.Run(async () =>
    {
        var context = new PlayerContext();
        var container = new Prism.Container.DryIoc.DryIocContainerExtension();
        container.RegisterInstance(typeof(FlyleafManager), context.Manager);
        var article = (SubtitleArticleDialogVM)container.Resolve(typeof(SubtitleArticleDialogVM));
        try
        {
            // 覆盖窗口实际使用的容器构造与按钮命令，避免只验证手工 new 的路径。
            article.CmdBuildArticle.Execute();
            var deadline = DateTime.UtcNow.AddSeconds(3);
            while (article.IsBuilding && DateTime.UtcNow < deadline)
                await Task.Delay(20);

            article.IsBuilding.Should().BeFalse();
            article.Paragraphs.Should().ContainSingle().Which.Text.Should().Be("Video A text.");
        }
        finally { article.OnDialogClosed(); }
    });

    [Fact]
    public Task ArticleJumpRequiresItsOriginalMediaSessionAndKeepsItsExportName() => host.Run(async () =>
    {
        var context = new PlayerContext();
        var article = new SubtitleArticleDialogVM(context.Manager);
        await article.BuildArticleAsync();
        var paragraph = article.Paragraphs.Single();
        article.CmdJumpToParagraph.CanExecute(paragraph).Should().BeTrue();
        article.CmdJumpToParagraph.Execute(paragraph);
        context.Player.CurTime.Should().Be(TimeSpan.FromSeconds(42).Ticks);

        context.SwitchMedia("Video B", "C:/audit/video-b.mp4");
        Reflection.Set(context.Player, "_CurTime", 0L);
        Reflection.Set(context.Player, "curTime", 0L);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        article.CmdJumpToParagraph.CanExecute(paragraph).Should().BeFalse();
        article.CmdJumpToParagraph.Execute(paragraph);
        context.Player.CurTime.Should().Be(0);
        article.MediaTitle.Should().Be("Video A");
        Reflection.Invoke(article, "GetExportBaseName").Should().Be("video-a");
        article.StatusText.Should().Contain("video changed");
        article.OnDialogClosed();
    });

    [Fact]
    public Task ReopeningTheSamePlaylistItemInvalidatesOldArticleJumps() => host.Run(async () =>
    {
        var context = new PlayerContext();
        var article = new SubtitleArticleDialogVM(context.Manager);
        await article.BuildArticleAsync();
        Reflection.Set(context.Decoder, "OpenItemCounter", 1L);

        article.CmdJumpToParagraph.CanExecute(article.Paragraphs[0]).Should().BeFalse();
        article.OnDialogClosed();
    });

    [Theory]
    [InlineData("media")]
    [InlineData("subtitle")]
    [InlineData("close")]
    public Task BackgroundArticleResultsAreDiscardedAfterTheirContextChanges(string change) => host.Run(async () =>
    {
        var context = new PlayerContext();
        TaskCompletionSource<List<SubtitleArticleParagraph>> generated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var article = new SubtitleArticleDialogVM(context.Manager) { ArticleBuilder = _ => generated.Task };
        Task build = article.BuildArticleAsync();
        article.IsBuilding.Should().BeTrue();
        article.CmdBuildArticle.CanExecute().Should().BeFalse();

        if (change == "media")
            context.SwitchMedia("Video B", "C:/audit/video-b.mp4");
        else if (change == "subtitle")
            article.SelectedSource = article.SubtitleSources[1];
        else
            article.OnDialogClosed();

        generated.SetResult([new(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Old video text.")]);
        await build;

        article.Paragraphs.Should().BeEmpty();
        article.IsBuilding.Should().BeFalse();
        article.OnDialogClosed();
    });

    [Fact]
    public Task RebuildingAfterMediaSwitchUsesTheNewVideo() => host.Run(async () =>
    {
        var context = new PlayerContext();
        var article = new SubtitleArticleDialogVM(context.Manager);
        await article.BuildArticleAsync();
        context.SwitchMedia("Video B", "C:/audit/video-b.mp4");
        context.Player.SubtitlesManager[0].Load([new() { Text = "Video B text.", StartTime = TimeSpan.FromSeconds(3), EndTime = TimeSpan.FromSeconds(4) }]);

        await article.BuildArticleAsync();

        article.MediaTitle.Should().Be("Video B");
        article.Paragraphs.Single().Text.Should().Be("Video B text.");
        article.CmdJumpToParagraph.CanExecute(article.Paragraphs[0]).Should().BeTrue();
        Reflection.Invoke(article, "GetExportBaseName").Should().Be("video-b");
        article.OnDialogClosed();
    });

    private sealed class LocalSearchProbe(PlaylistItem item) : PluginBase, ISearchLocalSubtitles
    {
        public int Calls;
        public ExternalSubtitlesStream Secondary { get; } = new() { Language = Language.Get("en") };
        public void SearchLocalSubtitles()
        {
            Calls++;
            item.ExternalSubtitlesStreamsAll.Add(Secondary);
        }
    }

    [Fact]
    public Task WordPopupRejectsOlderSelectionAfterNewSelectionCompletes() => host.Run(async () =>
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = new PlayerContext();
        var popup = CreateWordPopup(context, new WordTranslationSession(_ => new PopupTranslator((text, _) =>
        {
            if (text != "old") return Task.FromResult("new result");
            started.SetResult();
            return pending.Task;
        })));
        Task old = popup.OnWordClicked(Word("old"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await popup.OnWordClicked(Word("new"));
        pending.SetResult("stale result");
        await old;
        popup.TranslationText.Text.Should().Be("new result");
        popup.SourceText.Text.Should().Be("new");
        popup.IsLoading.Should().BeFalse();
    });

    [Fact]
    public Task WordPopupInvalidatesCompletedResultWhenTargetChanges() => host.Run(async () =>
    {
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = new PlayerContext();
        int requests = 0;
        var popup = CreateWordPopup(context, new WordTranslationSession(_ => new PopupTranslator((_, target) =>
        {
            if (++requests != 1) return Task.FromResult(target.ToString());
            started.SetResult();
            return pending.Task;
        })));
        Task old = popup.OnWordClicked(Word("gift"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        pending.SetResult("stale result");
        context.Config.Subtitles.TranslateTargetLanguage = TargetLanguage.French;
        await popup.OnWordClicked(Word("gift"));
        await old;
        popup.TranslationText.Text.Should().Be(nameof(TargetLanguage.French));
        popup.IsLoading.Should().BeFalse();
        requests.Should().Be(2);
    });

    [Fact]
    public Task WordPopupInvalidatesCacheWhenProviderSettingsChange() => host.Run(async () =>
    {
        var context = new PlayerContext();
        var settings = new GoogleV1TranslateSettings();
        context.Config.Subtitles.TranslateWordServiceType = TranslateServiceType.GoogleV1;
        context.Config.Subtitles.TranslateServiceSettings[TranslateServiceType.GoogleV1] = settings;
        int requests = 0;
        var popup = CreateWordPopup(context, new WordTranslationSession(_ => new PopupTranslator((_, _) => Task.FromResult((++requests).ToString()))));
        await popup.OnWordClicked(Word("gift"));
        await popup.OnWordClicked(Word("gift"));
        requests.Should().Be(1);
        settings.Endpoint = "https://example.test/translate";
        await popup.OnWordClicked(Word("gift"));
        popup.TranslationText.Text.Should().Be("2");
        requests.Should().Be(2);
    });

    private static WordPopup CreateWordPopup(PlayerContext context, WordTranslationSession session)
    {
        // 只构造未挂载窗口的控件并运行 Dispatcher，不启动或操作播放器界面。
        var resources = Application.Current.Resources;
        resources["MaterialDesignToolButton"] = new Style(typeof(Button));
        resources["MaterialDesignCircularProgressBar"] = new Style(typeof(ProgressBar));
        resources["BooleanToVisibilityConv"] = new BooleanToVisibilityConverter();
        resources["FlyleafContextMenu"] = new Style(typeof(ContextMenu));
        Reflection.Set(context.Player, "status", Status.Paused);
        context.Player.SubtitlesManager[0].LanguageSource = Language.English;
        context.Config.Subtitles.TranslateTargetLanguage = TargetLanguage.ChineseSimplified;
        context.Manager.Config.Subs.WordCopyOnSelected = false;
        context.Manager.Config.Subs.WordLastSearchOnSelected = false;
        context.Manager.Config.Subs.WordClickActionMethod = WordClickAction.Translation;
        return new WordPopup(context.Manager, session);
    }

    private static WordClickedEventArgs Word(string text) => new(FrameworkElement.LoadedEvent)
    {
        Mouse = MouseClick.Left, Words = text, IsWord = true, Text = text,
        IsTranslated = false, SubIndex = 0, WordOffset = 0
    };

    private sealed class PopupTranslator(Func<string, TargetLanguage, Task<string>> translate) : ITranslateService
    {
        public TranslateServiceType ServiceType => TranslateServiceType.GoogleV1;
        private TargetLanguage _target;
        public void Initialize(Language source, TargetLanguage target) => _target = target;
        public Task<string> TranslateAsync(string text, CancellationToken token) => translate(text, _target);
        public void Dispose() { }
    }

    [Fact]
    public Task SubtitleApiKeyViewSavesEncryptedKeyAndClearsPasswordInput() => host.Run(() =>
    {
        Application.Current.Resources["MaterialDesignCircularProgressBar"] = new Style(typeof(ProgressBar));
        Application.Current.Resources["BooleanToVisibilityConv"] = new BooleanToVisibilityConverter();
        var context = new PlayerContext();
        using var provider = new OpenSubtitlesProvider(context.Manager);
        string saved = "";
        var vm = new SubtitlesDownloaderDialogVM(context.Manager, provider,
            () => saved = System.Text.Json.JsonSerializer.Serialize(context.Manager.Config.OpenSubtitles));
        var view = new LLPlayer.Views.SubtitlesDownloaderDialog(vm);
        vm.IsApiKeySetupExpanded.Should().BeTrue();
        view.ApiKeyInput.Password = "unit-test-secret";
        Reflection.Invoke(view, "SaveApiKey_OnClick", view, new RoutedEventArgs());
        view.ApiKeyInput.Password.Should().BeEmpty();
        saved.Should().Contain("EncryptedApiKey").And.NotContain("unit-test-secret");
        context.Manager.Config.OpenSubtitles.GetApiKey().Should().Be("unit-test-secret");
        vm.CmdRemoveApiKey.Execute();
        context.Manager.Config.OpenSubtitles.EncryptedApiKey.Should().BeEmpty();
    });

    [Fact]
    public Task SubtitleApiKeySaveFailureRestoresPreviousKeyAndSearchGivesSetupHint() => host.Run(() =>
    {
        var context = new PlayerContext();
        using var provider = new OpenSubtitlesProvider(context.Manager);
        var vm = new SubtitlesDownloaderDialogVM(context.Manager, provider,
            () => throw new System.IO.IOException("test-only"));
        vm.SaveApiKey("unit-test-secret").Should().BeFalse();
        context.Manager.Config.OpenSubtitles.EncryptedApiKey.Should().BeEmpty();
        vm.StatusMessage.Should().NotContain("unit-test-secret");
        vm.Query = "Tom & Jerry";
        vm.CmdSearch.Execute(null);
        vm.IsBusy.Should().BeFalse();
        vm.IsApiKeySetupExpanded.Should().BeTrue();
        vm.StatusMessage.Should().Be(UiLocalization.TranslateText("Enter an OpenSubtitles API key to search and download subtitles."));
        vm.Subs.Should().BeEmpty();
    });

    private sealed class PlayerContext
    {
        public Config Config { get; } = new(true);
        public Playlist Playlist { get; } = new(123) { InputType = FlyleafLib.InputType.File };
        public DecoderContext Decoder { get; } = Reflection.Shell<DecoderContext>();
        public Player Player { get; } = Reflection.Shell<Player>();
        public FlyleafManager Manager { get; } = Reflection.Shell<FlyleafManager>();
        public FakeHost Host { get; } = new();
        private Demuxer Demuxer { get; } = Reflection.Shell<Demuxer>();

        public PlayerContext()
        {
            Config.Subtitles.Languages = [Language.Get("zh"), Language.Get("en")];
            Config.Subtitles.PreferredPrimaryLanguage = Language.Get("zh");
            Config.Subtitles.PreferredSecondaryLanguage = Language.Get("en");
            Config.Subtitles.SearchOnline = false;
            Reflection.Set(Demuxer, "SubtitlesStreamsAll", new ObservableCollection<SubtitlesStream>());
            Reflection.Set(Decoder, "Config", Config);
            Reflection.Set(Decoder, "Playlist", Playlist);
            Reflection.Set(Decoder, "VideoDemuxer", Demuxer);
            Reflection.Set(Decoder, "Log", new LogHandler());
            typeof(PluginHandler).GetField("Log", Reflection.Any)!.SetValue(Decoder, new LogHandler());
            Reflection.Set(Decoder, "PluginsSearchLocalSubtitles", new Dictionary<string, ISearchLocalSubtitles>());
            var suggester = new StreamSuggester();
            Reflection.Set(suggester, "Handler", Decoder);
            Reflection.Set(Decoder, "PluginsSuggestSubtitles", new Dictionary<string, ISuggestSubtitles> { ["default"] = suggester });
            SwitchMedia("Video A", "C:/audit/video-a.mp4");
            Player.Host = Host;
            Reflection.Set(Player, "decoder", Decoder);
            Reflection.Set(Player, "Config", Config);
            Reflection.Set(Player, "Playlist", Playlist);
            Reflection.Set(Player, "canPlay", true);
            Reflection.Set(Player, "status", Status.Playing);
            Reflection.Set(Player, "lockActions", new object());
            Reflection.Set(Player, "seeks", Activator.CreateInstance(typeof(Player).GetField("seeks", Reflection.Any)!.FieldType));
            Player.SubtitlesManager = new SubtitlesManager(Config, 2);
            Player.SubtitlesManager[0].Load([new() { Text = "Video A text.", StartTime = TimeSpan.FromSeconds(42), EndTime = TimeSpan.FromSeconds(44) }]);
            Reflection.Set(Manager, "Player", Player);
            Reflection.Set(Manager, "Config", new AppConfig { MouseSingleClickToPlay = true, MouseDoubleClickToFullScreen = true });
        }

        public void SwitchMedia(string title, string url) =>
            Reflection.Set(Playlist, "Selected", new PlaylistItem { Title = title, Url = url });

        public SubtitlesStream AddEmbedded(string language)
        {
            var stream = Reflection.Shell<SubtitlesStream>();
            Reflection.Set(stream, "Language", Language.Get(language));
            Demuxer.SubtitlesStreamsAll.Add(stream);
            return stream;
        }

        public (ISubtitlesStream Primary, ISubtitlesStream Secondary) SelectPair(bool allowFallback) =>
            ((ISubtitlesStream, ISubtitlesStream))Reflection.Invoke(Decoder, "SuggestPreferredSubtitlePair", allowFallback)!;
    }

    private sealed class FakeHost : IHostPlayer
    {
        public bool FullScreen;
        public bool Player_CanHideCursor() => false;
        public bool Player_GetFullScreen() => FullScreen;
        public void Player_SetFullScreen(bool value) => FullScreen = value;
        public void Player_RatioChanged(double value) { }
        public bool Player_HandlesRatioResize(int width, int height) => false;
        public void Player_Disposed() { }
    }

    private static class Reflection
    {
        public const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        // 跳过原生解码器初始化，测试仍调用实际的选择、鼠标和文章业务方法。
        public static T Shell<T>() where T : class
        {
            var value = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
            GC.SuppressFinalize(value);
            return value;
        }

        public static T Get<T>(object obj, string name) => (T)obj.GetType().GetField(name, Any)!.GetValue(obj)!;
        public static object? Invoke(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, args);
        public static void Set(object obj, string name, object? value)
        {
            for (Type? type = obj.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, Any | BindingFlags.DeclaredOnly) ?? type.GetField($"<{name}>k__BackingField", Any | BindingFlags.DeclaredOnly);
                if (field != null) { field.SetValue(obj, value); return; }
                var property = type.GetProperty(name, Any | BindingFlags.DeclaredOnly);
                if (property?.SetMethod != null) { property.SetValue(obj, value); return; }
            }
            throw new InvalidOperationException(name);
        }
    }
}

public sealed class WpfTestHost : IDisposable
{
    private readonly Thread _thread;
    private readonly Dispatcher _dispatcher;

    public WpfTestHost()
    {
        TaskCompletionSource<Dispatcher> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() =>
        {
            try
            {
                // 测试使用独立 WPF 线程，不打开窗口或读写播放器配置。
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Utils.IsTesting = true;
                typeof(Engine).GetProperty(nameof(Engine.Config))!.SetValue(null, new EngineConfig { LogLevel = LogLevel.Quiet });
                // 上游在启动引擎时注册调度器，测试只补做这一步。
                var dispatcherField = typeof(Utils).GetField("uiDispatcher", BindingFlags.NonPublic | BindingFlags.Static)!;
                var previousDispatcher = dispatcherField.GetValue(null);
                dispatcherField.SetValue(null, application.Dispatcher);
                try
                {
                    ready.SetResult(application.Dispatcher);
                    Dispatcher.Run();
                }
                finally
                {
                    dispatcherField.SetValue(null, previousDispatcher);
                }
            }
            catch (Exception exception)
            {
                ready.TrySetException(exception);
            }
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    public Task Run(Action action) => _dispatcher.InvokeAsync(action).Task;
    public Task Run(Func<Task> action) => _dispatcher.InvokeAsync(action).Task.Unwrap();
    public void Dispose()
    {
        _dispatcher.Invoke(() => Application.Current.Shutdown());
        _thread.Join(TimeSpan.FromSeconds(5));
    }
}
