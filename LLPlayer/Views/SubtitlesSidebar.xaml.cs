using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LLPlayer.Controls;
using LLPlayer.Services;
using LLPlayer.ViewModels;

namespace LLPlayer.Views;

public partial class SubtitlesSidebar : UserControl
{
    private SubtitlesSidebarVM VM => (SubtitlesSidebarVM)DataContext;
    public SubtitlesSidebar()
    {
        InitializeComponent();

        DataContext = ((App)Application.Current).Container.Resolve<SubtitlesSidebarVM>();

        Loaded += (sender, args) =>
        {
            VM.RequestScrollToTop += OnRequestScrollToTop;
            VM.FL.Config.PropertyChanged += OnConfigPropertyChanged;
            ScrollToCurrentSubtitle();
            UiLocalization.ApplyTo(this);
        };

        Unloaded += (sender, args) =>
        {
            VM.RequestScrollToTop -= OnRequestScrollToTop;
            VM.FL.Config.PropertyChanged -= OnConfigPropertyChanged;
            VM.Dispose();
        };
    }

    private void OnConfigPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VM.FL.Config.SidebarPosition))
        {
            // Wait for the list to reflow before scrolling to the selected subtitle.
            Dispatcher.InvokeAsync(ScrollToCurrentSubtitle, DispatcherPriority.Loaded);
        }
    }

    private void SidebarPositionButton_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }

    private void SidebarPositionMenu_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is MenuItem { Tag: Dock position })
            VM.FL.Config.SidebarPosition = position;
    }

    /// <summary>
    /// Scroll to the current subtitle
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="e"></param>
    private void SubtitleListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ScrollToCurrentSubtitle();
    }

    private void ScrollToCurrentSubtitle()
    {
        if (IsLoaded && SubtitleListBox.SelectedItem != null)
        {
            SubtitleListBox.ScrollIntoView(SubtitleListBox.SelectedItem);
        }
    }

    /// <summary>
    /// Scroll to the top subtitle
    /// </summary>
    /// <param name="sender"></param>
    /// <param name="args"></param>
    private void OnRequestScrollToTop(object? sender, EventArgs args)
    {
        if (SubtitleListBox.Items.Count <= 0)
            return;

        var first = SubtitleListBox.Items[0];
        if (first != null)
        {
            SubtitleListBox.ScrollIntoView(first);
        }
    }

    private void SelectableTextBox_OnWordClicked(object? sender, WordClickedEventArgs e)
    {
        _ = WordPopupControl.OnWordClicked(e);
    }

    private void SelectableTextBox_OnNonWordClicked(object? sender, EventArgs e)
    {
        // 空白区域复用字幕原有的时间跳转命令。
        if (sender is SelectableTextBox { DataContext: FlyleafLib.MediaPlayer.SubtitleData sub })
            VM.CmdSubPlay.Execute(sub.Index);
    }
}
