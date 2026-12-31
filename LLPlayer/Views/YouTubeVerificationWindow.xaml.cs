using System.IO;
using System.Text.Json;
using System.Windows;
using FlyleafLib.Plugins;
using LLPlayer.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace LLPlayer.Views;

public partial class YouTubeVerificationWindow : Window
{
    private readonly Action<string> _retry;
    private WebView2? _browser;
    private string? _targetUrl;
    private bool _closed;

    public YouTubeVerificationWindow(string? url, Action<string> retry)
    {
        InitializeComponent();
        _targetUrl = url;
        _retry = retry;
        VideoUrl.Text = url ?? "";
        Loaded += InitializeBrowser;
        Closed += (_, _) =>
        {
            _closed = true;
            _browser?.Dispose();
            _browser = null;
        };
    }

    private void SetStatus(string message) => Status.Text = UiLocalization.TranslateText(message);

    private async void InitializeBrowser(object sender, RoutedEventArgs e)
    {
        Loaded -= InitializeBrowser;
        UiLocalization.ApplyTo(this);
        try
        {
            // 仅在打开验证窗口时加载系统运行环境，并使用播放器独立的浏览器资料。
            string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LLPlayer", "YouTubeVerification");
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            if (_closed) return;
            _browser = new WebView2();
            BrowserHost.Children.Add(_browser);
            await _browser.EnsureCoreWebView2Async(environment);
            if (_closed) return;

            var core = _browser.CoreWebView2;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.IsMuted = true;
            core.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, args) => args.Cancel = true;
            core.NavigationStarting += (_, args) =>
            {
                // 允许登录页的 HTTPS 跳转，拦截外部应用协议和明文地址。
                if (!IsHttps(args.Uri))
                    args.Cancel = true;
            };
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (IsHttps(args.Uri)) core.Navigate(args.Uri);
            };
            core.NavigationCompleted += (_, args) =>
            {
                if (_closed) return;
                SetStatus(args.IsSuccess ? "Complete verification, then choose Use this session and retry." :
                    "The page could not load. Check the network and reload. Embedded sign-in may be restricted by YouTube.");
            };
            ReloadButton.IsEnabled = ClearButton.IsEnabled = RetryButton.IsEnabled = true;
            core.Navigate(_targetUrl ?? "https://www.youtube.com/");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (!_closed) SetStatus("WebView2 Runtime was not found. Install Microsoft Edge WebView2 Runtime and reopen this window.");
        }
        catch (Exception)
        {
            if (!_closed) SetStatus("The verification window could not start. Close it and try again.");
        }
    }

    private static bool IsHttps(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo);

    private void OpenPage_Click(object sender, RoutedEventArgs e)
    {
        string url = VideoUrl.Text.Trim();
        if (!YouTubeVerification.IsYouTubeUrl(url))
        {
            SetStatus("Enter a valid HTTPS YouTube video URL.");
            return;
        }
        _targetUrl = url;
        _browser?.CoreWebView2?.Navigate(url);
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => _browser?.Reload();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (_browser?.CoreWebView2 is not { } core) return;
        string target = VideoUrl.Text.Trim();
        if (!YouTubeVerification.IsYouTubeUrl(target))
        {
            SetStatus("Enter a valid HTTPS YouTube video URL.");
            return;
        }
        RetryButton.IsEnabled = ClearButton.IsEnabled = false;
        try
        {
            var cookies = await core.CookieManager.GetCookiesAsync(null);
            if (_closed) return;
            string cookieText = YouTubeVerification.FormatCookies(cookies.Select(cookie =>
                new YouTubeVerification.BrowserCookie(cookie.Domain, cookie.Path, cookie.Name, cookie.Value,
                    cookie.IsSecure, cookie.IsHttpOnly, cookie.IsSession,
                    cookie.IsSession ? DateTimeOffset.MaxValue : new DateTimeOffset(cookie.Expires.ToUniversalTime()))), DateTimeOffset.UtcNow);
            if (cookieText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length <= 1)
            {
                SetStatus("No usable YouTube session was found. Open the video and complete verification first.");
                return;
            }
            string userAgent = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync("navigator.userAgent")) ?? "";
            if (_closed) return;
            YouTubeVerification.Session = new(cookieText, userAgent);
            Close();
            _retry(target);
        }
        catch (Exception)
        {
            if (!_closed) SetStatus("The session could not be read. Reload the page and try again.");
        }
        finally
        {
            if (!_closed) RetryButton.IsEnabled = ClearButton.IsEnabled = true;
        }
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_browser?.CoreWebView2 is not { } core) return;
        RetryButton.IsEnabled = ClearButton.IsEnabled = false;
        YouTubeVerification.Session = null;
        try
        {
            // 仅清除此独立资料中的登录状态，不触碰用户现有浏览器。
            await core.Profile.ClearBrowsingDataAsync();
            if (!_closed)
            {
                core.Navigate("https://www.youtube.com/");
                SetStatus("This window's saved sign-in has been cleared.");
            }
        }
        catch (Exception)
        {
            if (!_closed) SetStatus("Saved sign-in could not be cleared. Close the window and try again.");
        }
        finally
        {
            if (!_closed) RetryButton.IsEnabled = ClearButton.IsEnabled = true;
        }
    }
}
