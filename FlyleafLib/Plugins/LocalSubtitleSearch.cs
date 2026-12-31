using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Globalization;

namespace FlyleafLib.Plugins;

public enum LocalSubtitleSearchIssueKind { AccessDenied, MissingDirectory, ReadFailed, InvalidPath }
public sealed record LocalSubtitleSearchIssue(string Directory, LocalSubtitleSearchIssueKind Kind);
internal sealed record LocalSubtitleCandidate(string Path, Language Language, double Similarity, int DirectoryRank);
internal sealed record LocalSubtitleSearchResult(IReadOnlyList<LocalSubtitleCandidate> Candidates, IReadOnlyList<LocalSubtitleSearchIssue> Issues);

internal static partial class LocalSubtitleSearch
{
    private static readonly HashSet<string> LanguageCodes = CultureInfo.GetCultures(CultureTypes.NeutralCultures)
        .SelectMany(culture => new[] { culture.Name, culture.TwoLetterISOLanguageName, culture.ThreeLetterISOLanguageName })
        .Concat(Language.ISO639_2B_TO_2T.Keys).Concat(["zht", "pob"])
        .Where(code => code.Length is 2 or 3).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> CultureNames = CultureInfo.GetCultures(CultureTypes.AllCultures)
        .Select(culture => culture.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> RegionCodes = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .Select(culture => culture.Name.Split('-').Last()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    internal static LocalSubtitleSearchResult Scan(string mediaPath, string configuredPaths,
        Language primary, Language secondary, Func<string, IEnumerable<string>> enumerate = null)
    {
        List<LocalSubtitleSearchIssue> issues = [];
        Dictionary<string, LocalSubtitleCandidate> candidates = new(StringComparer.OrdinalIgnoreCase);
        List<string> directories = [];
        string mediaName;
        try
        {
            if (Uri.TryCreate(mediaPath, UriKind.Absolute, out Uri uri))
            {
                if (!uri.IsFile)
                    return new([], [new(mediaPath, LocalSubtitleSearchIssueKind.InvalidPath)]);
                mediaPath = uri.LocalPath;
            }
            mediaPath = Path.GetFullPath(mediaPath);
            mediaName = Path.GetFileNameWithoutExtension(mediaPath);
            if (string.IsNullOrWhiteSpace(mediaName))
                return new([], [new(mediaPath, LocalSubtitleSearchIssueKind.InvalidPath)]);
            string mediaDirectory = Path.GetDirectoryName(mediaPath);
            directories.Add(mediaDirectory);
            foreach (string entry in (configuredPaths ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string directory = Path.GetFullPath(Path.IsPathRooted(entry) ? entry : Path.Combine(mediaDirectory, entry));
                    if (!directories.Contains(directory, StringComparer.OrdinalIgnoreCase))
                        directories.Add(directory);
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                { issues.Add(new(entry, LocalSubtitleSearchIssueKind.InvalidPath)); }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        { return new([], [new(mediaPath ?? "", LocalSubtitleSearchIssueKind.InvalidPath)]); }

        enumerate ??= directory => Directory.EnumerateFiles(directory, "*",
            new EnumerationOptions { IgnoreInaccessible = false, MatchCasing = MatchCasing.CaseInsensitive });
        string normalizedMedia = Normalize(mediaName, removeLanguageSuffix: false);
        for (int rank = 0; rank < directories.Count; rank++)
        {
            string directory = directories[rank];
            try
            {
                foreach (string path in enumerate(directory))
                {
                    if (!Utils.ExtensionsSubtitles.Contains(Path.GetExtension(path).TrimStart('.'), StringComparer.OrdinalIgnoreCase))
                        continue;
                    string stem = Path.GetFileNameWithoutExtension(path);
                    if (DifferentEpisode(mediaName, stem))
                        continue;
                    double similarity = Similarity(normalizedMedia, Normalize(stem,
                        removeLanguageSuffix: !string.Equals(stem, mediaName, StringComparison.OrdinalIgnoreCase)));
                    // 同名和语言后缀优先，格式差异由归一化匹配。
                    if (string.Equals(stem, mediaName, StringComparison.OrdinalIgnoreCase) ||
                        (stem.Length > mediaName.Length && stem.StartsWith(mediaName, StringComparison.OrdinalIgnoreCase) &&
                         " ._-[".Contains(stem[mediaName.Length])))
                        similarity = 1;
                    if (similarity < .65 || (normalizedMedia.Length < 4 && similarity < 1))
                        continue;
                    // 片名本身也可能以 It 等语言代码结尾，不把它当作字幕语言。
                    Language language = Normalize(stem, removeLanguageSuffix: false) == normalizedMedia
                        ? Language.Unknown : FilenameLanguage(stem);
                    candidates.TryAdd(Path.GetFullPath(path), new(path, language, similarity, rank));
                }
            }
            catch (UnauthorizedAccessException) { issues.Add(new(directory, LocalSubtitleSearchIssueKind.AccessDenied)); }
            catch (DirectoryNotFoundException) { issues.Add(new(directory, LocalSubtitleSearchIssueKind.MissingDirectory)); }
            catch (IOException) { issues.Add(new(directory, LocalSubtitleSearchIssueKind.ReadFailed)); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            { issues.Add(new(directory, LocalSubtitleSearchIssueKind.InvalidPath)); }
        }
        return new(candidates.Values.OrderByDescending(candidate => candidate.Similarity)
            .ThenByDescending(candidate => candidate.Language == primary)
            .ThenByDescending(candidate => candidate.Language == secondary)
            .ThenBy(candidate => candidate.DirectoryRank)
            .ThenBy(candidate => candidate.Path, StringComparer.OrdinalIgnoreCase).ToArray(), issues);
    }

    private static Language FilenameLanguage(string stem)
    {
        string[] parts = Regex.Split(stem, @"[.\s_\-\[\]()]+");
        return LanguageSuffix(parts, TrimSubtitleMarkers(parts)).Language;
    }

    private static Language ParseLanguageCode(string token) =>
        LanguageCodes.Contains(token) ? Language.Get(token.ToLowerInvariant()) : Language.Unknown;

    private static int TrimSubtitleMarkers(string[] parts)
    {
        int count = parts.Length;
        while (count > 1 && (string.IsNullOrEmpty(parts[count - 1]) ||
               new[] { "forced", "sdh", "cc" }.Contains(parts[count - 1], StringComparer.OrdinalIgnoreCase)))
            count--;
        return count;
    }

    private static (Language Language, int Length) LanguageSuffix(string[] parts, int count)
    {
        // 先识别语言加地区或文字体系，避免把 pt-BR 中的 BR 误识别为另一种语言。
        if (count > 2)
        {
            Language language = ParseLanguageCode(parts[count - 2]);
            if (language != Language.Unknown)
            {
                string culture = language.CultureName + "-" + parts[count - 1];
                // Windows 的文化列表可能仅列出 zh-Hans-CN，仍接受常用的 zh-CN 别名。
                if (CultureNames.Contains(culture) || RegionCodes.Contains(parts[count - 1]))
                    return (Language.Get(culture), 2);
            }
        }
        if (count > 1)
        {
            Language language = ParseLanguageCode(parts[count - 1]);
            if (language != Language.Unknown)
                return (language, 1);
        }
        return (Language.Unknown, 0);
    }

    private static string Normalize(string name, bool removeLanguageSuffix)
    {
        // 忽略末尾语言和字幕标记，避免它们降低片名相似度。
        string[] parts = Regex.Split(name, @"[.\s_\-\[\]()]+");
        int count = parts.Length;
        if (removeLanguageSuffix)
        {
            count = TrimSubtitleMarkers(parts);
            count -= LanguageSuffix(parts, count).Length;
        }
        string value = string.Join(" ", parts.Take(count)).Normalize(NormalizationForm.FormKC);
        return string.Concat(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant));
    }

    private static bool DifferentEpisode(string media, string subtitle)
    {
        Match first = EpisodePattern().Match(media);
        Match second = EpisodePattern().Match(subtitle);
        return first.Success && second.Success &&
               (int.Parse(first.Groups["episode"].Value) != int.Parse(second.Groups["episode"].Value) ||
                (first.Groups["season"].Success && second.Groups["season"].Success &&
                 int.Parse(first.Groups["season"].Value) != int.Parse(second.Groups["season"].Value)));
    }

    private static double Similarity(string first, string second)
    {
        if (first == second) return 1;
        if (first.Length == 0 || second.Length == 0) return 0;
        int[] previous = Enumerable.Range(0, second.Length + 1).ToArray();
        int[] current = new int[second.Length + 1];
        for (int i = 1; i <= first.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= second.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + (first[i - 1] == second[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return 1 - (double)previous[second.Length] / Math.Max(first.Length, second.Length);
    }

    [GeneratedRegex(@"(?i)(?:(?<![\p{L}\p{N}])(?:S(?<season>\d{1,3})[ ._-]*)?E(?:P(?:ISODE)?)?[ ._-]*|第)(?<episode>\d{1,4})(?:集|话)?(?!\d)")]
    private static partial Regex EpisodePattern();
}
