using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.VisualBasic.FileIO;
using SevenZip;

namespace LLPlayer.Services;

// 只下载固定版本的 ECDICT，在临时目录构建并检查后再安装。
internal sealed class DictionaryInstaller
{
    internal const string Commit = "39cfb9672c0906b63569e0453c2e6abfb9ab182a";
    internal const string Repository = "https://github.com/skywind3000/ECDICT";
    private const string BaseUrl = "https://raw.githubusercontent.com/skywind3000/ECDICT/" + Commit + "/";
    private const string ArchiveHash = "f370a0ecb58ada758d9dfe739db1667fd4ed87ed3055a4a7cb6c7054ecdf83d6";
    private const string LemmaHash = "e255b097404e3e0052060e2ddf6e15a1414f577071d63d51d2ca0ce9dacee0fc";
    private const long ArchiveSize = 51577449;
    private const long CsvSize = 232668349;
    private static readonly string[] Fields = ["word", "phonetic", "definition", "translation", "pos", "collins", "oxford", "tag", "bnc", "frq", "exchange", "detail", "audio"];
    private static readonly SemaphoreSlim InstallGate = new(1, 1);
    private readonly string _directory;
    internal static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LLPlayer", "Dictionary");
    internal string DatabasePath => Path.Combine(_directory, "dictionary.db");

    internal DictionaryInstaller(string? directory = null) => _directory = directory ?? DefaultDirectory;

    internal Task InstallAsync(IProgress<string>? progress, CancellationToken token) => InstallAsync(progress, token, null);

    internal async Task InstallAsync(IProgress<string>? progress, CancellationToken token, HttpClient? suppliedClient)
    {
        await InstallGate.WaitAsync(token);
        string? staging = null;
        try
        {
            Directory.CreateDirectory(_directory);
            if (File.Exists(DatabasePath)) throw new IOException("词典文件已存在，不会自动覆盖。请先检查现有文件。");
            staging = Path.Combine(_directory, ".ecdict-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            string archive = Path.Combine(staging, "stardict.7z");
            string lemma = Path.Combine(staging, "lemma.en.txt");
            using var ownedClient = suppliedClient == null ? new HttpClient { Timeout = TimeSpan.FromMinutes(15) } : null;
            var client = suppliedClient ?? ownedClient!;
            await DownloadAsync(client, BaseUrl + "stardict.7z", archive, ArchiveHash, ArchiveSize, progress, token);
            await DownloadAsync(client, BaseUrl + "lemma.en.txt", lemma, LemmaHash, 2318694, progress, token);
            progress?.Report("正在解压词库……");
            string csv = Path.Combine(staging, "stardict.csv");
            await Task.Run(() => Extract(archive, csv, token), token);
            string database = Path.Combine(staging, "dictionary.db");
            await Task.Run(() => BuildDatabase(csv, lemma, database, progress, token), token);
            token.ThrowIfCancellationRequested();
            foreach (string name in new[] { "ECDICT-LICENSE", "ECDICT-lemma-NOTICE.txt", "source-manifest.json" })
            {
                string source = Path.Combine(AppContext.BaseDirectory, "DictionaryNotices", name);
                string destination = Path.Combine(_directory, name);
                if (File.Exists(source) && !File.Exists(destination)) File.Copy(source, destination, false);
            }
            token.ThrowIfCancellationRequested();
            // 目标已存在时保留现有词库；不允许两个下载任务相互覆盖。
            File.Move(database, DatabasePath, false);
            progress?.Report("词典安装完成。");
        }
        finally
        {
            if (staging != null)
            {
                try { Directory.Delete(staging, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            InstallGate.Release();
        }
    }

    internal static async Task DownloadAsync(HttpClient client, string url, string path, string expectedHash, long expectedSize, IProgress<string>? progress, CancellationToken token)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(token);
        await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[131072];
        long total = 0;
        int lastPercent = -1;
        int count;
        while ((count = await source.ReadAsync(buffer, token)) != 0)
        {
            total += count;
            if (total > expectedSize) throw new InvalidDataException("下载文件大小不符合预期。");
            hash.AppendData(buffer, 0, count);
            await target.WriteAsync(buffer.AsMemory(0, count), token);
            int percent = (int)(total * 100 / expectedSize);
            if (percent != lastPercent) { progress?.Report($"正在下载 {Path.GetFileName(path)}：{percent}%"); lastPercent = percent; }
        }
        if (total != expectedSize || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("下载文件校验失败，请重试。");
    }

    private static void Extract(string archive, string csv, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        SevenZipBase.SetLibraryPath(Path.Combine(AppContext.BaseDirectory, "lib", "7z.dll"));
        using var extractor = new SevenZipExtractor(archive);
        if (extractor.ArchiveFileNames.Count != 1 || extractor.ArchiveFileNames[0] != "stardict.csv")
            throw new InvalidDataException("词典压缩包内容不符合预期。");
        using var output = new FileStream(csv, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        extractor.ExtractFile("stardict.csv", output);
        if (output.Length != CsvSize) throw new InvalidDataException("解压后的词典大小不符合预期。");
        token.ThrowIfCancellationRequested();
    }

    internal static void BuildDatabase(string csv, string lemma, string output, IProgress<string>? progress, CancellationToken token)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = output, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
        db.Open();
        using var setup = db.CreateCommand();
        setup.CommandText = "PRAGMA journal_mode=DELETE; PRAGMA synchronous=OFF; CREATE TABLE stardict(" + string.Join(",", Fields.Select(f => $"\"{f}\" TEXT")) + "); CREATE TABLE llplayer_word_forms(form TEXT COLLATE NOCASE NOT NULL,lemma TEXT COLLATE NOCASE NOT NULL,kind TEXT NOT NULL,priority INTEGER NOT NULL,PRIMARY KEY(form,lemma,kind)) WITHOUT ROWID;";
        setup.ExecuteNonQuery();
        using var transaction = db.BeginTransaction();
        using var insert = db.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO stardict VALUES(" + string.Join(",", Fields.Select((_, i) => "$p" + i)) + ")";
        foreach (int i in Enumerable.Range(0, Fields.Length)) insert.Parameters.AddWithValue("$p" + i, "");
        using var form = db.CreateCommand();
        form.Transaction = transaction;
        form.CommandText = "INSERT OR IGNORE INTO llplayer_word_forms VALUES($form,$lemma,$kind,$priority)";
        foreach (string p in new[] { "$form", "$lemma", "$kind", "$priority" }) form.Parameters.AddWithValue(p, "");
        void AddForm(string word, string root, string kind, int priority)
        {
            if (string.IsNullOrWhiteSpace(word) || string.IsNullOrWhiteSpace(root) || word.Equals(root, StringComparison.OrdinalIgnoreCase)) return;
            form.Parameters[0].Value = word.Trim(); form.Parameters[1].Value = root.Trim(); form.Parameters[2].Value = kind; form.Parameters[3].Value = priority;
            form.ExecuteNonQuery();
        }
        using var parser = new TextFieldParser(csv, System.Text.Encoding.UTF8) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        parser.SetDelimiters(",");
        if (!(parser.ReadFields() ?? []).SequenceEqual(Fields)) throw new InvalidDataException("词库字段不符合预期。");
        long rows = 0;
        while (!parser.EndOfData)
        {
            token.ThrowIfCancellationRequested();
            string[] values = parser.ReadFields() ?? throw new InvalidDataException("词库行为空。");
            if (values.Length != Fields.Length) throw new InvalidDataException("词库字段数量不正确。");
            for (int i = 0; i < values.Length; i++) insert.Parameters[i].Value = values[i];
            insert.ExecuteNonQuery();
            foreach (string item in values[10].Split('/'))
            {
                int separator = item.IndexOf(':');
                if (separator < 1) continue;
                string kind = item[..separator];
                if (kind is not ("0" or "p" or "d" or "i" or "3" or "r" or "t" or "s")) continue;
                foreach (string value in item[(separator + 1)..].Split(','))
                    if (kind == "0") AddForm(values[0], value, kind, 0); else AddForm(value, values[0], kind, 1);
            }
            if (++rows % 50000 == 0) progress?.Report($"正在建立词典索引：已处理 {rows:N0} 条……");
        }
        foreach (string line in File.ReadLines(lemma))
        {
            token.ThrowIfCancellationRequested();
            int arrow = line.IndexOf("->", StringComparison.Ordinal);
            if (line.StartsWith(';') || arrow < 0) continue;
            string root = line[..arrow].Trim().Split('/')[0];
            foreach (string word in line[(arrow + 2)..].Split(',')) AddForm(word.Trim(), root, "lemma", 2);
        }
        transaction.Commit();
        token.ThrowIfCancellationRequested();
        progress?.Report("正在建立查询索引并检查数据库……");
        using var finish = db.CreateCommand();
        finish.CommandText = "PRAGMA synchronous=FULL; CREATE INDEX llplayer_word_exact ON stardict(word COLLATE NOCASE); CREATE INDEX llplayer_forms_lemma ON llplayer_word_forms(lemma COLLATE NOCASE); CREATE TABLE llplayer_metadata(key TEXT PRIMARY KEY,value TEXT NOT NULL); INSERT INTO llplayer_metadata VALUES('schema_version','1'),('source_commit','" + Commit + "'),('source_archive_sha256','" + ArchiveHash + "'),('lemma_sha256','" + LemmaHash + "'),('word_count','" + rows + "');";
        finish.ExecuteNonQuery();
        token.ThrowIfCancellationRequested();
        finish.CommandText = "PRAGMA integrity_check";
        if ((string?)finish.ExecuteScalar() != "ok" || rows == 0) throw new InvalidDataException("词典完整性检查失败。");
    }
}
