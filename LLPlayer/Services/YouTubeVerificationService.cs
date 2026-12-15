using System.Windows;
using FlyleafLib.Plugins;
using LLPlayer.Views;

namespace LLPlayer.Services;

public static class YouTubeVerificationService
{
    private static YouTubeVerificationWindow? _window;

    public static void Show(FlyleafManager manager, string? url = null)
    {
        Show(manager.Player.Playlist.Url, target => manager.Player.OpenAsync(target), url);
    }

    internal static void Show(string? currentUrl, Action<string> retry, string? requestedUrl = null)
    {
        if (_window != null)
        {
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = WindowState.Normal;
            _window.Activate();
            return;
        }

        string? target = YouTubeVerification.IsYouTubeUrl(requestedUrl) ? requestedUrl :
            YouTubeVerification.IsYouTubeUrl(currentUrl) ? currentUrl : null;
        _window = new YouTubeVerificationWindow(target, retry);
        if (Application.Current.MainWindow is { IsVisible: true } owner)
            _window.Owner = owner;
        _window.Closed += (_, _) => _window = null;
        _window.Show();
    }
}
