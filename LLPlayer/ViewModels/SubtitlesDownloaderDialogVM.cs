using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using FlyleafLib;
using FlyleafLib.MediaFramework.MediaPlaylist;
using FlyleafLib.MediaPlayer;
using LLPlayer.Extensions;
using LLPlayer.Services;
using Microsoft.Win32;
using static FlyleafLib.MediaFramework.MediaContext.DecoderContext;

namespace LLPlayer.ViewModels;

public class SubtitlesDownloaderDialogVM : Bindable, IDialogAware
{
    public FlyleafManager FL { get; }
    private readonly OpenSubtitlesProvider _subProvider;
    private readonly Action _saveConfiguration;
    private CancellationTokenSource _requests = new();

    public SubtitlesDownloaderDialogVM(
        FlyleafManager fl,
        OpenSubtitlesProvider subProvider
        ) : this(fl, subProvider, () => fl.Config.Save(App.AppConfigPath)) { }

    internal SubtitlesDownloaderDialogVM(FlyleafManager fl, OpenSubtitlesProvider subProvider, Action saveConfiguration)
    {
        FL = fl;
        _subProvider = subProvider;
        _saveConfiguration = saveConfiguration;
        IsApiKeySetupExpanded = !fl.Config.OpenSubtitles.IsConfigured;
    }

    public ObservableCollection<SearchResponse> Subs { get; } = new();

    public SearchResponse? SelectedSub
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(CanAction));
            }
        }
    } = null;

    public string Query
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(CanSearch));
            }
        }
    } = string.Empty;

    public bool CanSearch => !string.IsNullOrWhiteSpace(Query) && !IsBusy;
    public bool CanAction => SelectedSub != null && !IsBusy;
    public bool CanConfigure => !IsBusy;
    public bool IsApiKeySetupExpanded { get; set => Set(ref field, value); }
    public string StatusMessage { get; private set => Set(ref field, value); } = "";
    public string ApiKeyStatus => UiLocalization.TranslateText(FL.Config.OpenSubtitles.IsConfigured
        ? "OpenSubtitles API key is configured."
        : "Enter an OpenSubtitles API key to search and download subtitles.");
    public bool IsBusy
    {
        get;
        private set
        {
            if (!Set(ref field, value)) return;
            OnPropertyChanged(nameof(CanSearch));
            OnPropertyChanged(nameof(CanAction));
            OnPropertyChanged(nameof(CanConfigure));
        }
    }

    public DelegateCommand CmdGetApiKey => field ??= new(() => HyperlinkHelper.OpenUrlInBrowser(OpenSubtitlesProvider.ApiKeyUrl));
    public DelegateCommand CmdRemoveApiKey => field ??= new DelegateCommand(() => SaveApiKey("", remove: true))
        .ObservesCanExecute(() => CanConfigure);

    public bool SaveApiKey(string key, bool remove = false)
    {
        if (IsBusy) return false;
        var settings = FL.Config.OpenSubtitles;
        string oldValue = settings.EncryptedApiKey;
        try
        {
            if (remove) settings.EncryptedApiKey = "";
            else settings.SetApiKey(key);
            _saveConfiguration();
            OnPropertyChanged(nameof(ApiKeyStatus));
            StatusMessage = UiLocalization.TranslateText(remove ? "Saved API key removed." : "API key saved for this Windows user.");
            return true;
        }
        catch (OpenSubtitlesException ex)
        {
            settings.EncryptedApiKey = oldValue;
            StatusMessage = UiLocalization.TranslateText(ex.Message);
        }
        catch (Exception)
        {
            settings.EncryptedApiKey = oldValue;
            StatusMessage = UiLocalization.TranslateText("Could not save the API key. Check write permissions and try again.");
        }
        return false;
    }

    public AsyncDelegateCommand CmdSearch => field ??= new AsyncDelegateCommand(async () =>
    {
        IsBusy = true;
        Subs.Clear();
        SelectedSub = null;
        StatusMessage = "";
        var token = _requests.Token;
        try
        {
            var result = await _subProvider.Search(Query, token);
            token.ThrowIfCancellationRequested();
            var query = result
                .OrderByDescending(r => FL.PlayerConfig.Subtitles.Languages.Any(l => l.Equals(Language.Get(r.ISO639))))
                .ThenBy(r => r.LanguageName)
                .ThenByDescending(r => r.SubDownloadsCnt)
                .ThenBy(r => r.SubFileName);
            foreach (var record in query) Subs.Add(record);
            StatusMessage = string.Format(UiLocalization.TranslateText("Found {0} subtitle files."), Subs.Count);
            if (_subProvider.SearchTruncated)
                StatusMessage += " " + UiLocalization.TranslateText("Only the first 500 results are shown. Refine your search for more precise matches.");
        }
        catch (OpenSubtitlesException ex) { ShowServiceError(ex); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ErrorDialogHelper.ShowUnknownErrorPopup($"Cannot search subtitles from opensubtitles.com: {ex.Message}", UnknownErrorType.Network, ex);
        }
        finally { IsBusy = false; }
    }).ObservesCanExecute(() => CanSearch);

    public AsyncDelegateCommand CmdLoad => field ??= new AsyncDelegateCommand(async () =>
    {
        var sub = SelectedSub;
        if (sub == null)
        {
            return;
        }

        string subPath;
        IsBusy = true;
        var token = _requests.Token;
        try
        {
            var (subData, _) = await _subProvider.Download(sub, token);
            token.ThrowIfCancellationRequested();
            subPath = await DownloadedSubtitleFile.SaveAsync(
                Path.Combine(Path.GetTempPath(), App.Name, "Subs"), sub.SubFileName, subData);
            ShowDownloadStatus();
        }
        catch (OpenSubtitlesException ex) { ShowServiceError(ex); return; }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            ErrorDialogHelper.ShowUnknownErrorPopup($"Cannot load the subtitle from opensubtitles.com: {ex.Message}", UnknownErrorType.Network, ex);
            return;
        }
        finally { IsBusy = false; }

        // TODO: L: Refactor to pass language directly at Open
        // TODO: L: Allow to load as a secondary subtitle
        FL.Player.decoder.OpenExternalSubtitlesStreamCompleted += DecoderOnOpenExternalSubtitlesStreamCompleted;

        void DecoderOnOpenExternalSubtitlesStreamCompleted(object? sender, OpenExternalSubtitlesStreamCompletedArgs e)
        {
            FL.Player.decoder.OpenExternalSubtitlesStreamCompleted -= DecoderOnOpenExternalSubtitlesStreamCompleted;

            if (e.Success)
            {
                var stream = e.ExtStream;
                if (stream != null && stream.Url == subPath)
                {
                    // Override if different from auto-detected language
                    stream.ManualDownloaded = true;

                    if (stream.Language.ISO6391 != sub.ISO639)
                    {
                        var lang = Language.Get(sub.ISO639);
                        if (!string.IsNullOrEmpty(lang.IdSubLanguage) && lang.IdSubLanguage != "und")
                        {
                            stream.Language = lang;
                            FL.Player.SubtitlesManager[0].LanguageSource = stream.Language;
                        }
                    }
                }
            }
        }

        FL.Player.OpenAsync(subPath);

    }).ObservesCanExecute(() => CanAction);

    public AsyncDelegateCommand CmdDownload => field ??= new AsyncDelegateCommand(async () =>
    {
        var sub = SelectedSub;
        if (sub == null)
        {
            return;
        }

        string fileName = sub.SubFileName;

        string? initDir = null;
        if (FL.Player.Playlist.Selected != null)
        {
            var url = FL.Player.Playlist.Selected.DirectUrl;
            if (File.Exists(url))
            {
                initDir = Path.GetDirectoryName(url);
            }
        }

        SaveFileDialog dialog = new()
        {
            Title = "Save subtitles to file",
            InitialDirectory = initDir,
            FileName = fileName,
            Filter = "All Files (*.*)|*.*",
        };

        if (dialog.ShowDialog() == true)
        {
            IsBusy = true;
            var token = _requests.Token;
            try
            {
                var (subData, _) = await _subProvider.Download(sub, token);
                await File.WriteAllBytesAsync(dialog.FileName, subData, token);
                ShowDownloadStatus();
            }
            catch (OpenSubtitlesException ex) { ShowServiceError(ex); }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                ErrorDialogHelper.ShowUnknownErrorPopup($"Cannot download the subtitle from opensubtitles.com: {ex.Message}", UnknownErrorType.Network, ex);
            }
            finally { IsBusy = false; }
        }
    }).ObservesCanExecute(() => CanAction);

    private void ShowServiceError(OpenSubtitlesException ex)
    {
        StatusMessage = UiLocalization.TranslateText(ex.Message);
        if (!FL.Config.OpenSubtitles.IsConfigured || ex.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
            IsApiKeySetupExpanded = true;
    }

    private void ShowDownloadStatus() => StatusMessage = _subProvider.RemainingDownloads is int remaining
        ? string.Format(UiLocalization.TranslateText("Subtitle downloaded. Downloads remaining: {0}."), remaining)
        : UiLocalization.TranslateText("Subtitle downloaded.");

    private void Playlist_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FL.Player.Playlist.Selected) &&
            FL.Player.Playlist.Selected != null)
        {
            // Update query when video changes
            UpdateQuery(FL.Player.Playlist.Selected);
        }
    }

    private void UpdateQuery(PlaylistItem selected)
    {
        string title = selected.Title;
        if (title == selected.OriginalTitle && File.Exists(selected.Url))
        {
            FileInfo fi = new(selected.Url);
            if (!string.IsNullOrEmpty(fi.Extension) && title.EndsWith(fi.Extension))
            {
                // remove extension part
                title = title[..^fi.Extension.Length];
            }
        }

        Query = title;
    }

    #region IDialogAware
    public string Title { get; set => Set(ref field, value); }
        = $"Subtitles Downloader - {App.Name}";
    public double WindowWidth { get; set => Set(ref field, value); } = 900;
    public double WindowHeight { get; set => Set(ref field, value); } = 600;

    public DialogCloseListener RequestClose { get; }

    public bool CanCloseDialog()
    {
        return true;
    }
    public void OnDialogClosed()
    {
        _requests.Cancel();
        FL.Player.Playlist.PropertyChanged -= Playlist_OnPropertyChanged;
    }
    public void OnDialogOpened(IDialogParameters parameters)
    {
        if (_requests.IsCancellationRequested)
        {
            _requests.Dispose();
            _requests = new CancellationTokenSource();
        }
        // Set query from current video
        var selected = FL.Player.Playlist.Selected;
        if (selected != null)
        {
            UpdateQuery(selected);
        }

        // Register update playlist event
        FL.Player.Playlist.PropertyChanged += Playlist_OnPropertyChanged;
    }
    #endregion
}
