using System.Text;
using System.Linq;

namespace FlyleafLib.MediaPlayer;

public sealed record SubtitleArticleParagraph(TimeSpan StartTime, TimeSpan EndTime, string Text);

public static class SubtitleArticleBuilder
{
    private static readonly TimeSpan CaptionGap = TimeSpan.FromSeconds(2.5);
    private static readonly TimeSpan DuplicateGap = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ParagraphGap = TimeSpan.FromSeconds(5);
    private const int MaxParagraphCharacters = 500;
    private const int MaxParagraphSentences = 4;

    public static List<SubtitleArticleParagraph> Build(IEnumerable<SubtitleData> subtitles)
    {
        ArgumentNullException.ThrowIfNull(subtitles);

        // 保留字幕时间映射，按时间排序后再去重和分段。
        List<SubtitleData> cues = subtitles
            // OCR 成功后仍保留位图来源标记，只需判断是否已有文字。
            .Where(sub => sub.IsText)
            .Select(sub => new SubtitleData
            {
                Text = SubtitleTextUtil.FlattenText(sub.Text!).Trim(),
                StartTime = sub.StartTime,
                EndTime = sub.EndTime
            })
            .Where(sub => !string.IsNullOrWhiteSpace(sub.Text) && sub.EndTime >= sub.StartTime)
            .OrderBy(sub => sub.StartTime)
            .ThenBy(sub => sub.EndTime)
            .ToList();

        List<SubtitleData> uniqueCues = RemoveAdjacentDuplicates(cues);
        List<SubtitleArticleParagraph> sentences = BuildSentences(uniqueCues);
        return GroupParagraphs(sentences);
    }

    private static List<SubtitleData> RemoveAdjacentDuplicates(List<SubtitleData> cues)
    {
        List<SubtitleData> result = [];
        foreach (SubtitleData cue in cues)
        {
            if (result.Count > 0)
            {
                SubtitleData previous = result[^1];
                if (cue.StartTime <= previous.EndTime + DuplicateGap &&
                    NormalizeForComparison(cue.Text!) == NormalizeForComparison(previous.Text!))
                {
                    previous.EndTime = cue.EndTime > previous.EndTime ? cue.EndTime : previous.EndTime;
                    continue;
                }
            }

            result.Add(cue);
        }

        return result;
    }

    private static List<SubtitleArticleParagraph> BuildSentences(List<SubtitleData> cues)
    {
        List<SubtitleArticleParagraph> sentences = [];
        StringBuilder text = new();
        TimeSpan start = TimeSpan.Zero;
        TimeSpan end = TimeSpan.Zero;

        void Flush()
        {
            string value = text.ToString().Trim();
            if (value.Length > 0)
                sentences.Add(new(start, end, value));
            text.Clear();
        }

        foreach (SubtitleData cue in cues)
        {
            if (text.Length > 0 && cue.StartTime - end > CaptionGap)
                Flush();

            if (text.Length == 0)
                start = cue.StartTime;

            AppendCaption(text, cue.Text!);
            end = cue.EndTime;

            if (EndsSentence(cue.Text!))
                Flush();
        }

        Flush();
        return sentences;
    }

    private static List<SubtitleArticleParagraph> GroupParagraphs(List<SubtitleArticleParagraph> sentences)
    {
        List<SubtitleArticleParagraph> paragraphs = [];
        StringBuilder text = new();
        TimeSpan start = TimeSpan.Zero;
        TimeSpan end = TimeSpan.Zero;
        int sentenceCount = 0;

        void Flush()
        {
            string value = text.ToString().Trim();
            if (value.Length > 0)
                paragraphs.Add(new(start, end, value));
            text.Clear();
            sentenceCount = 0;
        }

        foreach (SubtitleArticleParagraph sentence in sentences)
        {
            bool separated = sentence.StartTime - end > ParagraphGap;
            bool tooLong = text.Length > 0 && text.Length + sentence.Text.Length > MaxParagraphCharacters;
            bool tooManySentences = sentenceCount >= MaxParagraphSentences;
            if (text.Length > 0 && (separated || tooLong || tooManySentences))
                Flush();

            if (text.Length == 0)
                start = sentence.StartTime;

            AppendCaption(text, sentence.Text);
            end = sentence.EndTime;
            sentenceCount++;
        }

        Flush();
        return paragraphs;
    }

    private static void AppendCaption(StringBuilder target, string value)
    {
        if (target.Length > 0 && NeedsSpace(target[^1], value[0]))
            target.Append(' ');
        target.Append(value.Trim());
    }

    private static bool NeedsSpace(char previous, char next)
    {
        if (char.IsWhiteSpace(previous) || char.IsWhiteSpace(next) || char.IsPunctuation(next))
            return false;
        return !IsCjk(previous) || !IsCjk(next);
    }

    private static bool IsCjk(char value) => value is >= '\u2E80' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF';

    private static bool EndsSentence(string text)
    {
        for (int i = text.Length - 1; i >= 0; i--)
        {
            char value = text[i];
            if (char.IsWhiteSpace(value) || value is '"' or '\'' or ')' or ']' or '}' or '”' or '’' or '》' or '」' or '』')
                continue;
            return value is '.' or '!' or '?' or '…' or '。' or '！' or '？';
        }

        return false;
    }

    private static string NormalizeForComparison(string text)
    {
        StringBuilder normalized = new(text.Length);
        foreach (char value in text)
        {
            if (!char.IsWhiteSpace(value) && !char.IsPunctuation(value))
                normalized.Append(char.ToLowerInvariant(value));
        }
        return normalized.ToString();
    }
}
