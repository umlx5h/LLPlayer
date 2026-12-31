using System.Windows;
using System.Windows.Controls;
using LLPlayer.ViewModels;

namespace LLPlayer.Views;

public partial class SubtitlesDownloaderDialog : UserControl
{
    public SubtitlesDownloaderDialog() : this(((App)Application.Current).Container.Resolve<SubtitlesDownloaderDialogVM>()) { }

    internal SubtitlesDownloaderDialog(SubtitlesDownloaderDialogVM vm)
    {
        InitializeComponent();

        DataContext = vm;
    }

    private void SaveApiKey_OnClick(object sender, RoutedEventArgs e)
    {
        // PasswordBox 不绑定明文凭据；仅在用户保存时交给本机加密配置。
        if (DataContext is SubtitlesDownloaderDialogVM vm && vm.SaveApiKey(ApiKeyInput.Password))
            ApiKeyInput.Clear();
    }
}
