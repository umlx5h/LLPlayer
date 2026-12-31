using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FlyleafLib.MediaPlayer.Translation.Services;
using LLPlayer.Extensions;
using LLPlayer.Services;

namespace LLPlayer.Controls.Settings;

public partial class SettingsSubtitlesAction : UserControl
{
    public SettingsSubtitlesAction()
    {
        InitializeComponent();

        DataContext = ((App)Application.Current).Container.Resolve<SettingsSubtitlesActionVM>();
    }
}

public class SettingsSubtitlesActionVM : Bindable
{
    public FlyleafManager FL { get; }
    public DictionaryDownloadState DictionaryDownload { get; } = DictionaryDownloadState.Instance;

    public SettingsSubtitlesActionVM(FlyleafManager fl)
    {
        FL = fl;

        DictionaryDownload.RefreshIfIdle();

        SelectedTranslateWordServiceType = FL.PlayerConfig.Subtitles.TranslateWordServiceType;

        List<WordClickAction> wordClickActions = Enum.GetValues<WordClickAction>().ToList();
        if (string.IsNullOrEmpty(FL.Config.Subs.PDICPipeExecutablePath))
        {
            // PDIC is enabled only when exe is configured
            wordClickActions.Remove(WordClickAction.PDIC);
        }
        WordClickActions = wordClickActions;

        foreach (IMenuAction menuAction in FL.Config.Subs.WordMenuActions)
        {
            MenuActions.Add((IMenuAction)menuAction.Clone());
        }
    }

    public TranslateServiceType SelectedTranslateWordServiceType
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                FL.PlayerConfig.Subtitles.TranslateWordServiceType = value;
            }
        }
    }

    public List<WordClickAction> WordClickActions { get; }

    public List<ModifierKeys> ModifierKeys { get; } =
    [
        System.Windows.Input.ModifierKeys.Control,
        System.Windows.Input.ModifierKeys.Shift,
        System.Windows.Input.ModifierKeys.Alt,
        System.Windows.Input.ModifierKeys.None
    ];

    public ObservableCollection<IMenuAction> MenuActions { get; } = new();

    public DelegateCommand CmdApplyContextMenu => field ??= new(() =>
    {
        ObservableCollection<IMenuAction> newActions = new(MenuActions.Select(a => (IMenuAction)a.Clone()));

        // Apply to config
        FL.Config.Subs.WordMenuActions = newActions;
    });

    public DelegateCommand CmdAddSearchAction => field ??= new(() =>
    {
        MenuActions.Add(new SearchMenuAction
        {
            Title = "New Search",
            Url = "https://example.com/?q=%w"
        });
    });

    public DelegateCommand CmdAddClipboardAction => field ??= new(() =>
    {
        MenuActions.Add(new ClipboardMenuAction());
    });

    public DelegateCommand CmdAddClipboardAllAction => field ??= new(() =>
    {
        MenuActions.Add(new ClipboardAllMenuAction());
    });

    public DelegateCommand<IMenuAction> CmdRemoveAction => field ??= new((action) =>
    {
        if (action != null)
        {
            MenuActions.Remove(action);
        }
    });

    // TODO: L: SaveCommand?

    public bool IsTargetJapanese => FL.PlayerConfig.Subtitles.TranslateTargetLanguage == FlyleafLib.MediaPlayer.Translation.TargetLanguage.Japanese;

    public DelegateCommand CmdSetPdicPath => field ??= new(() =>
    {
        string pdicPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PDIC-R Unicode for EIJIRO XI",
            "pdic-pipe.exe");

        if (File.Exists(pdicPath))
        {
            FL.Config.Subs.PDICPipeExecutablePath = pdicPath;
        }
    });
}

// 设置页面重新打开时继续显示同一个下载任务。
public sealed class DictionaryDownloadState : Bindable
{
    public static DictionaryDownloadState Instance { get; } = new();
    private DictionaryDownloadState() => RefreshDictionaryStatus();
    public void RefreshIfIdle() { if (!DictionaryInstalling) RefreshDictionaryStatus(); }
    private readonly DictionaryInstaller _dictionary = new();
    private CancellationTokenSource? _dictionaryCancellation;
    private bool _dictionaryInstalling;
    private string _dictionaryStatus = "";

    public string DictionaryStatus { get => _dictionaryStatus; private set => Set(ref _dictionaryStatus, value); }
    public bool DictionaryInstalling
    {
        get => _dictionaryInstalling;
        set
        {
            if (!Set(ref _dictionaryInstalling, value)) return;
            CmdInstallDictionary.RaiseCanExecuteChanged();
            CmdCancelDictionary.RaiseCanExecuteChanged();
            CmdRefreshDictionary.RaiseCanExecuteChanged();
        }
    }
    public DelegateCommand CmdInstallDictionary => field ??= new DelegateCommand(async () => await InstallDictionaryAsync(),
        () => !DictionaryInstalling && !File.Exists(_dictionary.DatabasePath));
    public DelegateCommand CmdCancelDictionary => field ??= new DelegateCommand(() => _dictionaryCancellation?.Cancel(), () => DictionaryInstalling);
    public DelegateCommand CmdRefreshDictionary => field ??= new DelegateCommand(RefreshDictionaryStatus, () => !DictionaryInstalling);

    private void RefreshDictionaryStatus()
    {
        DictionaryStatus = File.Exists(_dictionary.DatabasePath) ? "本地词典文件已安装。" : "本地词典尚未安装。";
        CmdInstallDictionary.RaiseCanExecuteChanged();
    }

    private async Task InstallDictionaryAsync()
    {
        DictionaryInstalling = true;
        using var cancellation = new CancellationTokenSource();
        _dictionaryCancellation = cancellation;
        try
        {
            await _dictionary.InstallAsync(new Progress<string>(message => DictionaryStatus = message), cancellation.Token);
        }
        catch (OperationCanceledException) { DictionaryStatus = "词典安装已取消。"; }
        catch (Exception ex) { DictionaryStatus = "词典安装失败：" + ex.Message; }
        finally
        {
            _dictionaryCancellation = null;
            DictionaryInstalling = false;
        }
    }

}

class DataGridRowOrderBehaviorMenuAction : DataGridRowOrderBehavior<IMenuAction>;

class MenuActionTemplateSelector : DataTemplateSelector
{
    public required DataTemplate SearchTemplate { get; set; }
    public required DataTemplate ClipboardTemplate { get; set; }
    public required DataTemplate ClipboardAllTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object? item, DependencyObject container)
    {
        return item switch
        {
            SearchMenuAction => SearchTemplate,
            ClipboardMenuAction => ClipboardTemplate,
            ClipboardAllMenuAction => ClipboardAllTemplate,
            _ => null
        };
    }
}
