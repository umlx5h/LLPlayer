using System.Windows;
using System.Windows.Controls;
using LLPlayer.ViewModels;

namespace LLPlayer.Resources;

public partial class PopupMenu : ResourceDictionary
{
    public PopupMenu()
    {
        InitializeComponent();
    }

    private void PopUpMenu_OnOpened(object sender, RoutedEventArgs e)
    {
        // TODO: L: should validate that the clipboard content is a video file?
        bool canPaste = !string.IsNullOrEmpty(Clipboard.GetText());
        MenuPasteUrl.IsEnabled = canPaste;

        if (sender is ContextMenu menu)
        {
            // 显示右键菜单时保持进度栏可见。
            if (menu.DataContext is FlyleafOverlayVM vm)
            {
                vm.FL.Player.Activity.IsEnabled = false;
            }
        }
    }

    private void PopUpMenu_OnClosed(object sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu menu && menu.DataContext is FlyleafOverlayVM vm)
        {
            vm.FL.Player.Activity.IsEnabled = true;
        }
    }
}
