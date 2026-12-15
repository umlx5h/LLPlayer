using System.Windows;
using System.Windows.Controls;
using LLPlayer.Services;
using LLPlayer.ViewModels;

namespace LLPlayer.Views;

public partial class SubtitleArticleDialog : UserControl
{
    public SubtitleArticleDialog()
    {
        InitializeComponent();
        DataContext = ((App)Application.Current).Container.Resolve<SubtitleArticleDialogVM>();
        Loaded += (_, _) => UiLocalization.ApplyTo(this);
    }
}
