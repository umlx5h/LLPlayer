using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using FlyleafLib.Controls.WPF;
using LLPlayer.Services;
using LLPlayer.ViewModels;

namespace LLPlayer.Views;

public partial class MainWindow : Window
{
    public const double SplitterThickness = 3;

    public MainWindow()
    {
        // If this is not called first, the constructor of the other control will
        // run before FlyleafHost is initialized, so it will not work.
        DataContext = ((App)Application.Current).Container.Resolve<MainWindowVM>();

        InitializeComponent();

        SetWindowSize();
        SetTitleBarDarkMode(this);
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => UiLocalization.ApplyTo(this), DispatcherPriority.Loaded);
    }

    private void SidebarPanel_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSidebarLimits();
    }

    private void Sidebar_TargetUpdated(object sender, DataTransferEventArgs e)
    {
        if (e.Property == DockPanel.DockProperty && e.TargetObject == Sidebar)
            UpdateSidebarLimits();
    }

    private void UpdateSidebarLimits()
    {
        bool horizontal = ((MainWindowVM)DataContext).FL.Config.IsSidebarLayoutHorizontal;
        double extent = horizontal ? SidebarPanel.ActualWidth : SidebarPanel.ActualHeight;

        // Keep the splitter accessible when the window shrinks below the saved sidebar size.
        double available = Math.Max(0, extent - SplitterThickness);
        Sidebar.MaxWidth = horizontal ? available : double.PositiveInfinity;
        Sidebar.MaxHeight = horizontal ? double.PositiveInfinity : available;
    }

    private void SidebarSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var config = ((MainWindowVM)DataContext).FL.Config;
        if (config.IsSidebarLayoutHorizontal)
        {
            double delta = config.SidebarPosition == Dock.Left ? e.HorizontalChange : -e.HorizontalChange;
            config.SidebarWidth = (int)Math.Clamp(Math.Round(Sidebar.ActualWidth + delta), 0, Sidebar.MaxWidth);
        }
        else
        {
            double delta = config.SidebarPosition == Dock.Top ? e.VerticalChange : -e.VerticalChange;
            config.SidebarHeight = (int)Math.Clamp(Math.Round(Sidebar.ActualHeight + delta), 0, Sidebar.MaxHeight);
        }
    }

    private void SetWindowSize()
    {
        // 16:9 size list
        List<Size> candidateSizes =
        [
            new(1280, 720),
            new(1024, 576),
            new(960, 540),
            new(800, 450),
            new(640, 360),
            new(480, 270),
            new(320, 180)
        ];

        // Get available screen width / height
        double availableWidth = SystemParameters.WorkArea.Width;
        double availableHeight = SystemParameters.WorkArea.Height;

        // Get the largest size that will fit on the screen
        Size selectedSize = candidateSizes.FirstOrDefault(
            s => s.Width <= availableWidth && s.Height <= availableHeight,
            candidateSizes[^1]);

        // Set
        Width = selectedSize.Width;
        Height = selectedSize.Height;
    }

    #region Dark Title Bar
    /// <summary>
    /// ref: <see href="https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmsetwindowattribute" />
    /// </summary>
    [DllImport("DwmApi")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, int[] attrValue, int attrSize);
    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    public static void SetTitleBarDarkMode(Window window)
    {
        // Check OS Version
        if (!(Environment.OSVersion.Version >= new Version(10, 0, 18985)))
        {
            return;
        }

        var fl = ((App)Application.Current).Container.Resolve<FlyleafManager>();
        if (!fl.Config.IsDarkTitlebar)
        {
            return;
        }

        bool darkMode = true;

        // Set title bar to dark mode
        // ref: https://stackoverflow.com/questions/71362654/wpf-window-titlebar
        IntPtr hWnd = new WindowInteropHelper(window).EnsureHandle();
        DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, [darkMode ? 1 : 0], 4);
    }
    #endregion

    #region Disable IME
    private void FlyleafHost_SurfaceCreated(object sender, EventArgs e)
    {
        FlyleafHost host = (FlyleafHost)sender;
        DisableIME(host.Surface);
    }

    private void FlyleafHost_OverlayCreated(object sender, EventArgs e)
    {
        FlyleafHost host = (FlyleafHost)sender;
        DisableIME(host.Overlay);
    }

    private static void DisableIME(Window window)
    {
        InputMethod.SetIsInputMethodEnabled(window, false);
    }
    #endregion
}
