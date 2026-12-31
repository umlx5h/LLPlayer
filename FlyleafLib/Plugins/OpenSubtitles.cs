using System.Linq;
using FlyleafLib.MediaFramework.MediaStream;
using FlyleafLib.MediaFramework.MediaPlaylist;
using Lingua;

namespace FlyleafLib.Plugins;

public class OpenSubtitles : PluginBase, IOpenSubtitles, ISearchLocalSubtitles, ILocalSubtitleSearchDiagnostics
{
    public new int Priority { get; set; } = 3000;

    private static readonly Lazy<LanguageDetector> LanguageDetector = new(() =>
    {
        LanguageDetector detector = LanguageDetectorBuilder
            .FromAllLanguages()
            .Build();

        return detector;
    }, true);

    public OpenSubtitlesResults Open(string url)
    {
        foreach (var extStream in Selected.ExternalSubtitlesStreamsAll)
            if (extStream.Url == url)
                return new(extStream);

        string title;

        if (File.Exists(url))
        {
            Selected.FillMediaParts();

            FileInfo fi = new(url);
            title       = fi.Name;
        }
        else
        {
            try
            {
                Uri uri = new(url);
                title = Path.GetFileName(uri.LocalPath);

                if (title == null || title.Trim().Length == 0)
                    title = url;

            } catch
            {
                title = url;
            }
        }

        ExternalSubtitlesStream newExtStream = new()
        {
            Url         = url,
            Title       = title,
            Downloaded  = true,
            IsBitmap    = IsSubtitleBitmap(url),
        };

        if (Config.Subtitles.LanguageAutoDetect && !newExtStream.IsBitmap)
        {
            newExtStream.Language = DetectLanguage(url);
            newExtStream.LanguageDetected = true;
        }

        AddExternalStream(newExtStream);

        return new(newExtStream);
    }

    public OpenSubtitlesResults Open(Stream iostream) => null;

    public IReadOnlyList<LocalSubtitleSearchIssue> LastSearchIssues { get; private set; } = [];

    public void SearchLocalSubtitles()
    {
        var item = Selected;
        long session = Handler.OpenItemCounter;
        LastSearchIssues = [];
        if (item == null)
            return;

        var result = LocalSubtitleSearch.Scan(Playlist.Url, Config.Subtitles.SearchLocalPaths,
            Config.Subtitles.PreferredPrimaryLanguage, Config.Subtitles.PreferredSecondaryLanguage);
        LastSearchIssues = result.Issues;
        foreach (LocalSubtitleCandidate candidate in result.Candidates)
        {
            // 搜索中切换视频后，不把旧目录的结果加到新会话。
            if (session != Handler.OpenItemCounter || !ReferenceEquals(item, Selected))
                return;
            if (item.ExternalSubtitlesStreamsAll.Any(sub => string.Equals(sub.Url, candidate.Path, StringComparison.OrdinalIgnoreCase)))
                continue;

            ExternalSubtitlesStream sub = new()
            {
                Url = candidate.Path,
                Title = Path.GetFileName(candidate.Path),
                Downloaded = true,
                IsBitmap = IsSubtitleBitmap(candidate.Path),
                Language = candidate.Language
            };
            if (Config.Subtitles.LanguageAutoDetect && !sub.IsBitmap && sub.Language == Language.Unknown)
            {
                sub.Language = DetectLanguage(candidate.Path);
                sub.LanguageDetected = true;
            }
            AddExternalStream(sub, candidate, item);
        }
    }

    // TODO: L: To check the contents of a file by determining the bitmap.
    private static bool IsSubtitleBitmap(string path)
    {
        try
        {
            FileInfo fi = new(path);

            return ExtensionsSubtitlesBitmap.Contains(fi.Extension.TrimStart('.').ToLower());
        }
        catch
        {
            return false;
        }
    }

    // TODO: L: Would it be better to check with SubtitlesManager for network subtitles?
    private static Language DetectLanguage(string path)
    {
        if (!File.Exists(path))
        {
            return Language.Unknown;
        }

        Encoding encoding = Encoding.Default;
        Encoding detected = TextEncodings.DetectEncoding(path);

        if (detected != null)
        {
            encoding = detected;
        }

        // TODO: L: refactor: use the code for reading subtitles in Demuxer
        byte[] data = new byte[100 * 1024];

        try
        {
            using FileStream fs = new(path, FileMode.Open, FileAccess.Read);
            int bytesRead = fs.Read(data, 0, data.Length);
            Array.Resize(ref data, bytesRead);
        }
        catch
        {
            return Language.Unknown;
        }

        string content = encoding.GetString(data);

        var detectedLanguage = LanguageDetector.Value.DetectLanguageOf(content);

        if (detectedLanguage == Lingua.Language.Unknown)
        {
            return Language.Unknown;
        }

        return Language.Get(detectedLanguage.IsoCode6391().ToString().ToLower());
    }
}
