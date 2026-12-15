using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using FlyleafLib.MediaFramework.MediaPlaylist;
using FlyleafLib.MediaPlayer;
using LLPlayer.Extensions;
using LLPlayer.Services;
using Microsoft.Win32;

namespace LLPlayer.ViewModels;

public sealed class SubtitleArticleDialogVM : Bindable, IDialogAware
{
    private ArticleSource? _articleSource;
    private ArticleSource? _buildingSource;
    private int _buildVersion;
    private bool _closed;
    // 通过属性替换测试任务，避免容器把委托参数当作待解析的任务工厂。
    internal Func<SubtitleData[], Task<List<SubtitleArticleParagraph>>> ArticleBuilder { get; init; } =
        snapshot => Task.Run(() => SubtitleArticleBuilder.Build(snapshot));

    public FlyleafManager FL { get; }
    public ObservableCollection<ArticleParagraphVM> Paragraphs { get; } = [];
    public IReadOnlyList<SubtitleSourceOption> SubtitleSources { get; } =
    [
        new(0, UiLocalization.TranslateText("Primary subtitle")),
        new(1, UiLocalization.TranslateText("Secondary subtitle"))
    ];

    public SubtitleSourceOption SelectedSource
    {
        get => field;
        set
        {
            if (Set(ref field, value))
            {
                // 切换字幕轨道后，丢弃此前仍在后台生成的结果。
                _buildVersion++;
                IsPartial = FL.Player.SubtitlesManager[value.Index].IsLoading;
                if (IsBuilding)
                    StatusText = UiLocalization.TranslateText("Subtitle source changed. Build the article again.");
            }
        }
    } = new(0, UiLocalization.TranslateText("Primary subtitle"));

    public string MediaTitle => _articleSource?.Title ?? FL.Player.Playlist.Selected?.Title ?? string.Empty;
    public string StatusText { get; private set => Set(ref field, value); } =
        UiLocalization.TranslateText("Choose a subtitle source and build an article.");
    public SubtitleArticleDialogVM(FlyleafManager fl)
    {
        FL = fl;
        IsPartial = FL.Player.SubtitlesManager[SelectedSource.Index].IsLoading;
        Title = $"{UiLocalization.TranslateText("Subtitle Article")} - {App.Name}";
        FL.Player.Playlist.PropertyChanged += OnMediaStateChanged;
        FL.Player.PropertyChanged += OnMediaStateChanged;
    }

    public bool IsBuilding
    {
        get;
        private set
        {
            if (Set(ref field, value))
                CmdBuildArticle.RaiseCanExecuteChanged();
        }
    }

    public DelegateCommand CmdBuildArticle => field ??= new(async () => await BuildArticleAsync(), () => !IsBuilding);

    internal async Task BuildArticleAsync()
    {
        if (_closed || IsBuilding)
            return;

        ArticleSource? source = CaptureSource();
        if (source == null)
        {
            StatusText = UiLocalization.TranslateText("Open a video before building an article.");
            return;
        }

        int version = ++_buildVersion;
        _buildingSource = source;
        IsBuilding = true;
        StatusText = UiLocalization.TranslateText("Building article...");
        SubManager manager = FL.Player.SubtitlesManager[SelectedSource.Index];
        bool isPartial = manager.IsLoading;
        try
        {
            SubtitleData[] snapshot = manager.Snapshot();
            List<SubtitleArticleParagraph> paragraphs = await ArticleBuilder(snapshot);

            // 视频重开、切换或窗口关闭后，不发布旧会话的后台结果。
            if (_closed || version != _buildVersion)
                return;
            if (!IsCurrentSource(source))
            {
                ShowMediaChanged();
                return;
            }

            _articleSource = source;
            Paragraphs.Clear();
            foreach (SubtitleArticleParagraph paragraph in paragraphs)
                Paragraphs.Add(new(paragraph.StartTime, paragraph.EndTime, paragraph.Text));

            IsPartial = isPartial || manager.IsLoading;
            StatusText = paragraphs.Count == 0
                ? UiLocalization.TranslateText("No text subtitles are available. Load a text subtitle or run ASR/OCR first.")
                : string.Format(UiLocalization.TranslateText("Built {0} article paragraph(s). You can edit the text and jump by timestamp."), paragraphs.Count);
            OnPropertyChanged(nameof(MediaTitle));
            CmdJumpToParagraph.RaiseCanExecuteChanged();
        }
        catch (Exception ex)
        {
            if (!_closed && version == _buildVersion)
                StatusText = string.Format(UiLocalization.TranslateText("Article building failed: {0}"), ex.Message);
        }
        finally
        {
            _buildingSource = null;
            IsBuilding = false;
        }
    }

    private ArticleSource? CaptureSource()
    {
        PlaylistItem? item = FL.Player.Playlist.Selected;
        return item == null || FL.Player.IsOpening || !FL.Player.CanPlay
            ? null
            : new(item, FL.Player.decoder.OpenItemCounter, item.Url, item.Title);
    }

    private bool IsCurrentSource(ArticleSource source) =>
        !_closed && !FL.Player.IsOpening && FL.Player.CanPlay &&
        ReferenceEquals(source.Item, FL.Player.Playlist.Selected) &&
        source.SessionId == FL.Player.decoder.OpenItemCounter;

    private void OnMediaStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(Playlist.Selected) or nameof(FL.Player.Status) or nameof(FL.Player.IsOpening)))
            return;

        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
            _ = dispatcher.InvokeAsync(RefreshMediaState);
        else
            RefreshMediaState();
    }

    private void RefreshMediaState()
    {
        if (_closed)
            return;

        OnPropertyChanged(nameof(MediaTitle));
        CmdJumpToParagraph.RaiseCanExecuteChanged();
        if ((_articleSource != null && !IsCurrentSource(_articleSource)) ||
            (_buildingSource != null && !IsCurrentSource(_buildingSource)))
            ShowMediaChanged();
    }

    private void ShowMediaChanged() =>
        StatusText = UiLocalization.TranslateText("The video changed. Build the article again to enable timestamp jumps.");

    public bool IsPartial
    {
        get;
        private set => Set(ref field, value);
    }

    public DelegateCommand<ArticleParagraphVM> CmdJumpToParagraph => field ??= new(paragraph =>
    {
        if (paragraph == null)
            return;

        if (_articleSource == null || !IsCurrentSource(_articleSource) || !Paragraphs.Contains(paragraph))
        {
            ShowMediaChanged();
            return;
        }

        int milliseconds = (int)Math.Clamp(paragraph.StartTime.TotalMilliseconds, 0, int.MaxValue);
        FL.Player.Seek(milliseconds);
    }, paragraph => paragraph != null && _articleSource != null &&
                    IsCurrentSource(_articleSource) && Paragraphs.Contains(paragraph));

    public DelegateCommand CmdExportArticle => field ??= new(() =>
    {
        if (Paragraphs.Count == 0)
        {
            StatusText = UiLocalization.TranslateText("Build an article before exporting.");
            return;
        }

        try
        {
            SaveFileDialog dialog = new()
            {
                Filter = "Markdown files (*.md)|*.md|Text files (*.txt)|*.txt|All files (*.*)|*.*",
                // 导出名称使用生成文章时的来源，不读取当前播放的视频。
                FileName = GetExportBaseName() + ".md"
            };

            if (dialog.ShowDialog() != true)
                return;

            string title = Path.GetFileNameWithoutExtension(dialog.FileName);
            StringBuilder content = new();
            content.AppendLine($"# {title}");
            content.AppendLine();
            foreach (ArticleParagraphVM paragraph in Paragraphs)
            {
                content.Append('[').Append(FormatTimestamp(paragraph.StartTime)).AppendLine("]");
                content.AppendLine(paragraph.Text.Trim());
                content.AppendLine();
            }

            File.WriteAllText(dialog.FileName, content.ToString(), new UTF8Encoding(true));
            StatusText = string.Format(UiLocalization.TranslateText("Article exported to {0}."), dialog.FileName);
        }
        catch (Exception ex)
        {
            StatusText = string.Format(UiLocalization.TranslateText("Article export failed: {0}"), ex.Message);
        }
    });

    private string GetExportBaseName()
    {
        string? name = _articleSource?.Title;
        if (Uri.TryCreate(_articleSource?.Url, UriKind.Absolute, out Uri? uri) && uri.IsFile)
            name = Path.GetFileNameWithoutExtension(uri.LocalPath);

        // 网络视频标题可能含有 Windows 文件名不允许的字符。
        string safeName = string.Concat((name ?? string.Empty)
            .Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim(' ', '.');
        return string.IsNullOrWhiteSpace(safeName) ? "subtitle-article" : safeName;
    }

    private static string FormatTimestamp(TimeSpan value) =>
        $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";

    public string Title { get; set => Set(ref field, value); } = $"Subtitle Article - {App.Name}";
    public double WindowWidth { get; set => Set(ref field, value); } = 900;
    public double WindowHeight { get; set => Set(ref field, value); } = 650;
    public DialogCloseListener RequestClose { get; }
    public bool CanCloseDialog() => true;
    public void OnDialogClosed()
    {
        _closed = true;
        _buildVersion++;
        FL.Player.Playlist.PropertyChanged -= OnMediaStateChanged;
        FL.Player.PropertyChanged -= OnMediaStateChanged;
    }
    public void OnDialogOpened(IDialogParameters parameters) { }

    public sealed record SubtitleSourceOption(int Index, string Name);
    private sealed record ArticleSource(PlaylistItem Item, long SessionId, string? Url, string Title);

    public sealed class ArticleParagraphVM(TimeSpan startTime, TimeSpan endTime, string text) : Bindable
    {
        public TimeSpan StartTime { get; } = startTime;
        public TimeSpan EndTime { get; } = endTime;
        public string StartTimeLabel => FormatTimestamp(StartTime);
        public string Text { get; set => Set(ref field, value); } = text;
    }
}
