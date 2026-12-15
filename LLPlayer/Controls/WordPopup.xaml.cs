using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using FlyleafLib;
using FlyleafLib.MediaPlayer;
using FlyleafLib.MediaPlayer.Translation;
using FlyleafLib.MediaPlayer.Translation.Services;
using LLPlayer.Extensions;
using LLPlayer.Services;

namespace LLPlayer.Controls;

public partial class WordPopup : UserControl, INotifyPropertyChanged
{
    public FlyleafManager FL { get; }
    private readonly WordTranslationSession _translations;
    private readonly DictionaryService? _dictionary;
    private ITranslateSettings? _observedTranslateSettings;
    private TranslateChatConfig? _observedChatConfig;
    private PDICSender? _pdicSender;
    private readonly Lock _locker = new();

    private string _clickedWords = string.Empty;
    private string _clickedText = string.Empty;

    private CancellationTokenSource? _cts;
    private long _popupVersion;
    private string? _lastSearchActionUrl;

    public WordPopup() : this(((App)Application.Current).Container.Resolve<FlyleafManager>(), null, new DictionaryService()) { }

    internal WordPopup(FlyleafManager manager, WordTranslationSession? translations = null, DictionaryService? dictionary = null)
    {
        InitializeComponent();

        FL = manager;
        _dictionary = dictionary;

        FL.Player.PropertyChanged += Player_OnPropertyChanged;

        var factory = new TranslateServiceFactory(FL.PlayerConfig.Subtitles);
        _translations = translations ?? new WordTranslationSession(type => factory.GetService(type, true));

        FL.PlayerConfig.Subtitles.PropertyChanged += SubtitlesOnPropertyChanged;
        ObserveTranslationSettings();
        FL.Player.SubtitlesManager[0].PropertyChanged += SubManagerOnPropertyChanged;
        FL.Player.SubtitlesManager[1].PropertyChanged += SubManagerOnPropertyChanged;
        FL.Config.Subs.PropertyChanged += SubsOnPropertyChanged;

        InitializeContextMenu();
    }

    public bool IsLoading { get; set => Set(ref field, value); }

    public bool IsOpen { get; set => Set(ref field, value); }

    public UIElement? PopupPlacementTarget { get; set => Set(ref field, value); }

    public double PopupHorizontalOffset { get; set => Set(ref field, value); }

    public double PopupVerticalOffset { get; set => Set(ref field, value); }

    public ContextMenu? PopupContextMenu { get; set => Set(ref field, value); }
    public ContextMenu? WordContextMenu { get; set => Set(ref field, value); }

    public bool IsSidebar { get; set; }

    private void SubtitlesOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Config.SubtitlesConfig.TranslateWordServiceType):
            case nameof(Config.SubtitlesConfig.TranslateServiceSettings):
            case nameof(Config.SubtitlesConfig.TranslateChatConfig):
                ObserveTranslationSettings();
                Clear();
                break;
            case nameof(Config.SubtitlesConfig.TranslateTargetLanguage):
            case nameof(Config.SubtitlesConfig.LanguageFallbackPrimary):
            case nameof(Config.SubtitlesConfig.LanguageFallbackSecondary):
                // Apply translating settings changes
                Clear();
                break;
        }
    }

    private void ChatConfigOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Apply translating settings changes
        Clear();
    }

    private bool ObserveTranslationSettings()
    {
        var config = FL.PlayerConfig.Subtitles;
        config.TranslateServiceSettings.TryGetValue(config.TranslateWordServiceType, out var settings);
        bool changed = !ReferenceEquals(settings, _observedTranslateSettings) ||
                       !ReferenceEquals(config.TranslateChatConfig, _observedChatConfig);
        if (!changed)
            return false;
        // 服务配置也属于缓存上下文，修改端点/区域/提示词后旧请求必须失效。
        if (_observedTranslateSettings != null)
            _observedTranslateSettings.PropertyChanged -= ChatConfigOnPropertyChanged;
        if (_observedChatConfig != null)
            _observedChatConfig.PropertyChanged -= ChatConfigOnPropertyChanged;
        _observedTranslateSettings = settings;
        _observedChatConfig = config.TranslateChatConfig;
        if (_observedTranslateSettings != null)
            _observedTranslateSettings.PropertyChanged += ChatConfigOnPropertyChanged;
        _observedChatConfig.PropertyChanged += ChatConfigOnPropertyChanged;
        return true;
    }

    private void SubManagerOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SubManager.Language))
        {
            // Apply source language changes
            Clear();
        }
    }

    private void SubsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppConfigSubs.WordMenuActions))
        {
            // Apply word action settings changes
            InitializeContextMenu();
        }
    }

    private void Clear()
    {
        long version;
        lock (_locker)
        {
            version = ++_popupVersion;
            _cts?.Cancel();
            _cts = null;
            _translations.Clear();
        }
        // 语言通知可能来自工作线程；只允许当前代次更新弹窗。
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (Volatile.Read(ref _popupVersion) != version)
                return;
            IsLoading = false;
            IsOpen = false;
        });
    }

    private void InitializeContextMenu()
    {
        var contextMenuStyle = (Style)FindResource("FlyleafContextMenu");

        ContextMenu popupMenu = new()
        {
            Placement = PlacementMode.Mouse,
            Style = contextMenuStyle
        };

        SetupContextMenu(popupMenu);
        PopupContextMenu = popupMenu;

        ContextMenu wordMenu = new()
        {
            Placement = PlacementMode.Mouse,
            Style = contextMenuStyle
        };

        SetupContextMenu(wordMenu);
        WordContextMenu = wordMenu;
    }

    private void SetupContextMenu(ContextMenu contextMenu)
    {
        IEnumerable<IMenuAction> actions = FL.Config.Subs.WordMenuActions.Where(a => a.IsEnabled);
        foreach (IMenuAction action in actions)
        {
            MenuItem menuItem = new() { Header = action.Title };

            // Initialize default action at the top
            // TODO: L: want to make the default action bold.
            if (_lastSearchActionUrl == null && action is SearchMenuAction sa)
            {
                // Only word search available
                if (sa.Url.Contains("%w") || sa.Url.Contains("%lw"))
                {
                    _lastSearchActionUrl = sa.Url;
                }
            }

            menuItem.Click += (o, args) =>
            {
                if (action is SearchMenuAction searchAction)
                {
                    // Only word search available
                    if (searchAction.Url.Contains("%w") || searchAction.Url.Contains("%lw"))
                    {
                        _lastSearchActionUrl = searchAction.Url;
                    }

                    OpenWeb(searchAction.Url, _clickedWords, _clickedText);
                }
                else if (action is ClipboardMenuAction clipboardAction)
                {
                    CopyToClipboard(_clickedWords, clipboardAction.ToLower);
                }
                else if (action is ClipboardAllMenuAction clipboardAllAction)
                {
                    CopyToClipboard(_clickedText, clipboardAllAction.ToLower);
                }
            };
            contextMenu.Items.Add(menuItem);
        }
    }

    // Click on video screen to close pop-up
    private void Player_OnPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(FL.Player.Status) && FL.Player.Status == Status.Playing)
        {
            IsOpen = false;
        }
    }

    private async ValueTask<string> TranslateWithCache(string text, WordClickedEventArgs e, CancellationToken token)
    {
        // already translated by translator
        if (e.IsTranslated)
        {
            return text;
        }

        var srcLang = FL.Player.SubtitlesManager[e.SubIndex].Language;
        var targetLang = FL.PlayerConfig.Subtitles.TranslateTargetLanguage;

        // Not set language or same language
        if (srcLang == null || srcLang.ISO6391 == targetLang.ToISO6391())
        {
            return text;
        }

        try
        {
            return await _translations.TranslateAsync(text, srcLang, targetLang,
                FL.PlayerConfig.Subtitles.TranslateWordServiceType, token);
        }
        catch (TranslationConfigException ex)
        {
            token.ThrowIfCancellationRequested();
            Clear();
            ErrorDialogHelper.ShowKnownErrorPopup(ex.Message, KnownErrorType.Configuration);
            return text;
        }
        catch (TranslationException ex)
        {
            token.ThrowIfCancellationRequested();
            ErrorDialogHelper.ShowUnknownErrorPopup(ex.Message, UnknownErrorType.Translation, ex);

            return text;
        }
    }

    public async Task OnWordClicked(WordClickedEventArgs e)
    {
        _clickedWords = e.Words;
        _clickedText = e.Text;

        if (FL.Player.Status == Status.Playing && !UseDictionary(e))
        {
            FL.Player.Pause();
        }

        if (e.Mouse is MouseClick.Left or MouseClick.Middle)
        {
            switch (FL.Config.Subs.WordClickActionMethod)
            {
                case WordClickAction.Clipboard:
                    CopyToClipboard(e.Words);
                    break;

                case WordClickAction.ClipboardAll:
                    CopyToClipboard(e.Text);
                    break;

                default:
                    await Popup(e);
                    break;
            }
        }
        else if (e.Mouse == MouseClick.Right)
        {
            WordContextMenu!.IsOpen = true;
        }
    }

    private bool UseDictionary(WordClickedEventArgs e) => _dictionary != null && e.Mouse == MouseClick.Left && e.IsWord && !e.IsTranslated &&
        FL.Config.Subs.WordClickActionMethod == WordClickAction.Translation &&
        (FL.Player.SubtitlesManager[e.SubIndex].Language?.ISO6391 is "en" or null) && DictionaryService.TryNormalize(e.Words, out _);

    private async Task Popup(WordClickedEventArgs e)
    {
        if (ObserveTranslationSettings())
            Clear();
        if (FL.Config.Subs.WordCopyOnSelected)
        {
            CopyToClipboard(e.Words);
        }

        if (FL.Config.Subs.WordClickActionMethod == WordClickAction.PDIC && e.IsWord)
        {
            if (_pdicSender == null)
            {
                // Initialize PDIC lazily
                lock (_locker)
                {
                    _pdicSender ??= ((App)Application.Current).Container.Resolve<PDICSender>();
                }
            }

            _ = _pdicSender.SendWithPipe(e.Text, e.WordOffset + 1);
            return;
        }

        using var cts = new CancellationTokenSource();
        long version;
        lock (_locker)
        {
            _cts?.Cancel();
            _cts = cts;
            version = ++_popupVersion;
        }

        bool IsCurrent() => !cts.IsCancellationRequested && Volatile.Read(ref _popupVersion) == version;

        string source = e.Words;

        IsLoading = true;

        SourceText.Text = source;
        TranslationText.Text = "";

        if (IsSidebar && e.Sender is SelectableTextBox)
        {
            var listBoxItem = UIHelper.FindParent<ListBoxItem>(e.Sender);
            if (listBoxItem != null)
            {
                PopupPlacementTarget = listBoxItem;
            }
        }

        if (FL.Config.Subs.WordLastSearchOnSelected)
        {
            if (Keyboard.Modifiers == FL.Config.Subs.WordLastSearchOnSelectedModifier)
            {
                if (_lastSearchActionUrl != null)
                {
                    OpenWeb(_lastSearchActionUrl, source);
                }
            }
        }

        IsOpen = true;

        try
        {
            await UpdatePosition();
            if (!IsCurrent())
                return;
            string result = UseDictionary(e)
                ? await _dictionary!.LookupAsync(source, cts.Token)
                : await TranslateWithCache(source, e, cts.Token);
            lock (_locker)
            {
                if (!IsCurrent())
                    return;
                TranslationText.Text = result;
                IsLoading = false;
            }
            await UpdatePosition();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            lock (_locker)
            {
                if (ReferenceEquals(_cts, cts))
                    _cts = null;
            }
        }

        return;

        async Task UpdatePosition()
        {
            // ActualWidth is updated asynchronously, so it needs to be offloaded in the Dispatcher.
            await Dispatcher.BeginInvoke(() =>
            {
                if (!IsCurrent())
                    return;
                if (IsSidebar && PopupPlacementTarget != null)
                {
                    // for sidebar
                    PopupVerticalOffset = (((ListBoxItem)PopupPlacementTarget).ActualHeight - ActualHeight) / 2;
                    PopupHorizontalOffset = -ActualWidth - 10;
                    // 侧栏靠近顶部时限制弹窗位置，避免标题和关闭按钮移出窗口。
                    var window = Window.GetWindow(PopupPlacementTarget);
                    if (window != null)
                    {
                        var top = PopupPlacementTarget.TranslatePoint(new Point(0, 0), window).Y;
                        PopupVerticalOffset = Math.Max(PopupVerticalOffset, 8 - top);
                    }
                }
                else
                {
                    // for subtitle
                    PopupHorizontalOffset = e.WordsX + ((e.WordsWidth - ActualWidth) / 2);
                    PopupVerticalOffset = -ActualHeight;
                }

            }, DispatcherPriority.Background);
        }
    }

    private void CloseButton_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        IsOpen = false;
    }

    private void SourceText_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_lastSearchActionUrl != null)
        {
            OpenWeb(_lastSearchActionUrl, SourceText.Text);
        }
    }

    private static void CopyToClipboard(string text, bool toLower = false)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (toLower)
        {
            text = text.ToLower();
        }

        // copy word
        try
        {
            // slow (10ms)
            //Clipboard.SetText(text);

            WindowsClipboard.SetText(text);
        }
        catch
        {
            // ignored
        }
    }

    private static void OpenWeb(string url, string words, string sentence = "")
    {
        if (url.Contains("%lw"))
        {
            url = url.Replace("%lw", Uri.EscapeDataString(words.ToLower()));
        }

        if (url.Contains("%w"))
        {
            url = url.Replace("%w", Uri.EscapeDataString(words));
        }

        if (url.Contains("%s"))
        {
            url = url.Replace("%s", Uri.EscapeDataString(sentence));
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }

    #region INotifyPropertyChanged
    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
    #endregion
}
