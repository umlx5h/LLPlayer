using FlyleafLib.Plugins;

namespace LLPlayer.Services;

internal static class PlaybackFeedback
{
    internal static string DescribeError(string? error, bool operation = false)
    {
        if (string.IsNullOrWhiteSpace(error))
            return "";
        string message = error.ToLowerInvariant();
        string key;
        if (message.Contains("without video") || message.Contains("require opened video"))
            key = "Open a video before loading subtitles.";
        else if (message.Contains("yt-dlp") || message.Contains("no plugin found"))
            key = "The online-video parser is unavailable. Check the plugin files and reopen the video.";
        else if (message.Contains("403") || message.Contains("401") || message.Contains("412") || message.Contains("forbidden"))
            key = "The website refused access. Check that the video is available in your browser, then try again.";
        else if (message.Contains("404") || message.Contains("not found") || message.Contains("no such file"))
            key = "The media or subtitle was not found. Check its path or address and select it again.";
        else if (message.Contains("permission") || message.Contains("access is denied") || message.Contains("unauthorizedaccess") || message.Contains("拒绝访问"))
            key = "The file or folder cannot be accessed. Check its permissions or select another location.";
        else if (message.Contains("timeout") || message.Contains("timed out") || message.Contains("超时"))
            key = "The connection timed out. Check the network and retry, or open a local video.";
        else if (message.Contains("credential") || message.Contains("0x8009030e") || message.Contains("certificate") || message.Contains("tls"))
            key = "A secure connection could not be established. Check the system network environment and try again.";
        else if (message.Contains("api key") || message.Contains("apikey") || message.Contains("api_key") || message.Contains("service is not configured"))
            key = "The translation service is not ready. Check the selected provider, address and credentials in settings.";
        else if (message.Contains("model") || message.Contains("whisper") || message.Contains("traineddata") || message.Contains("ocr"))
            key = "The recognition engine or language model is not ready. Check the ASR or OCR settings.";
        else if (message.Contains("invalid data") || message.Contains("-1094995529") || message.Contains("failed to open"))
            key = "The media could not be read. Check for a damaged file or a webpage link that needs the online-video parser.";
        else
            key = operation
                ? "The operation could not be completed. Check the settings and try again. Hover over this message to view technical details."
                : "The media or subtitle could not be opened. Try another source or check the playback settings.";
        return UiLocalization.TranslateText(key);
    }

    internal static string DescribePreferenceMismatch(string? primary, string? secondary)
    {
        if (primary != null && secondary != null)
            return string.Format(UiLocalization.TranslateText("No subtitles matched the primary ({0}) or secondary ({1}) preference. Select subtitles manually from the subtitle menu."),
                UiLocalization.TranslateText(primary), UiLocalization.TranslateText(secondary));
        if (primary != null)
            return string.Format(UiLocalization.TranslateText("No subtitles matched the primary preference ({0}). Select subtitles manually from the subtitle menu."), UiLocalization.TranslateText(primary));
        if (secondary != null)
            return string.Format(UiLocalization.TranslateText("No subtitles matched the secondary preference ({0}). Select subtitles manually from the subtitle menu."), UiLocalization.TranslateText(secondary));
        return "";
    }

    internal static string DescribeSearch(int added, int total, IReadOnlyList<LocalSubtitleSearchIssue>? issues)
    {
        string summary = added > 0
            ? string.Format(UiLocalization.TranslateText("Found {0} local subtitle candidate(s). Select from the subtitle menu."), added)
            : total > 0
                ? UiLocalization.TranslateText("No new local subtitles were found. Existing candidates remain available in the subtitle menu.")
                : issues?.Count > 0
                    ? UiLocalization.TranslateText("Local subtitle search was incomplete.")
                    : UiLocalization.TranslateText("No local subtitle candidates were found.");
        if (issues == null || issues.Count == 0)
            return summary;
        // 保留可用候选，同时说明未能读取的目录，不把无权限当成没有字幕。
        return summary + Environment.NewLine + string.Join(Environment.NewLine, issues.Distinct().Select(issue =>
            string.Format(UiLocalization.TranslateText(issue.Kind switch
            {
                LocalSubtitleSearchIssueKind.AccessDenied => "No permission to read subtitle folder: {0}",
                LocalSubtitleSearchIssueKind.MissingDirectory => "Subtitle search folder does not exist: {0}",
                LocalSubtitleSearchIssueKind.InvalidPath => "Subtitle search needs a valid local media path or folder: {0}",
                _ => "Subtitle folder could not be read: {0}"
            }), issue.Directory)));
    }
}
