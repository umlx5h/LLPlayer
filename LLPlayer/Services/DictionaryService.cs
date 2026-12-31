using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace LLPlayer.Services;

// 数据库只读；SQLite 的同步 I/O 始终放在工作线程。
internal sealed class DictionaryService(string? databasePath = null)
{
    private readonly string _path = databasePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LLPlayer", "Dictionary", "dictionary.db");
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _stamp;

    internal static bool TryNormalize(string input, out string word)
    {
        // 带点缩写的句点属于词条本身，不能当作句末标点去掉。
        var abbreviation = input.Trim().Trim('"', '(', ')', '[', ']', ',', '!', '?', ':', ';');
        if (Regex.IsMatch(abbreviation, @"^(?:[a-zA-Z]\.){2,}$")) { word = abbreviation; return true; }
        word = input.Trim().Trim('\'', '’', '‘', '-', '‐', '‑', '.', ',', '!', '?', '"', '(', ')', '[', ']', ':', ';').Replace('’', '\'').Replace('‘', '\'').Replace('‐', '-').Replace('‑', '-');
        return Regex.IsMatch(word, @"^[a-zA-Z]+(?:['-][a-zA-Z]+)*$") && word.Length <= 100;
    }

    internal Task<string> LookupAsync(string input, CancellationToken token) => Task.Run(() => Lookup(input, token), token);

    private string Lookup(string input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryNormalize(input, out var word)) return "未收录";
        try
        {
            if (!File.Exists(_path)) return "本地词典尚未安装，请运行词典初始化工具。";
            var stamp = File.GetLastWriteTimeUtc(_path);
            if (stamp != _stamp) { _cache.Clear(); _stamp = stamp; }
            if (_cache.TryGetValue(word, out var cached)) return cached;
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT word,phonetic,translation,definition,pos,collins,oxford,tag,bnc,frq,exchange FROM stardict WHERE word=$word COLLATE NOCASE LIMIT 1";
            cmd.Parameters.AddWithValue("$word", word);
            string? entry = ReadEntry(cmd, token);
            using var forms = db.CreateCommand();
            forms.CommandText = "SELECT lemma FROM llplayer_word_forms WHERE form=$word COLLATE NOCASE GROUP BY lemma ORDER BY min(priority), lemma LIMIT 5";
            forms.Parameters.AddWithValue("$word", word);
            var lemmas = new List<string>();
            using (var reader = forms.ExecuteReader()) while (reader.Read()) { token.ThrowIfCancellationRequested(); lemmas.Add(reader.GetString(0)); }
            var result = new StringBuilder();
            if (entry != null) result.Append(entry);
            foreach (string lemma in lemmas)
            {
                token.ThrowIfCancellationRequested();
                cmd.Parameters["$word"].Value = lemma;
                var baseEntry = ReadEntry(cmd, token);
                if (baseEntry == null) continue;
                if (result.Length > 0) result.AppendLine().AppendLine();
                result.Append("原型：").Append(lemma).AppendLine().Append(baseEntry);
            }
            string text = result.Length == 0 ? "词典未收录此单词。" : result.ToString();
            if (_cache.Count > 512) _cache.Clear();
            _cache[word] = text;
            return text;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return "本地词典无法读取，请使用初始化工具检查或修复。";
        }
    }

    private static string? ReadEntry(SqliteCommand cmd, CancellationToken token)
    {
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        token.ThrowIfCancellationRequested();
        string Get(int i) => reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString()?.Replace("\\n", "\n") ?? "";
        var text = new StringBuilder();
        void Add(string label, string value) { if (!string.IsNullOrWhiteSpace(value) && value != "0") text.Append(label).Append(value).AppendLine(); }
        Add("音标：", Get(1)); Add("中文释义：", Get(2)); Add("英文释义：", Get(3)); Add("词性：", Get(4));
        Add("柯林斯星级：", Get(5)); if (Get(6) == "1") text.AppendLine("Oxford 3000");
        Add("考试标签：", Get(7)); Add("BNC 词频：", Get(8)); Add("现代词频：", Get(9)); Add("词形变化：", Get(10));
        return text.ToString().TrimEnd();
    }
}
