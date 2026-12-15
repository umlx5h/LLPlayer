using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using LLPlayer.Services;
using Microsoft.Data.Sqlite;

namespace LLPlayerTests;

public sealed class DictionaryInstallerTests
{
    [Fact]
    public async Task LiveSourceIsReachableWhenExplicitlyRequested()
    {
        if (Environment.GetEnvironmentVariable("LLPLAYER_DICTIONARY_NETWORK_TEST") != "1") return;
        string output = Path.Combine(Path.GetTempPath(), "llplayer-lemma-" + Guid.NewGuid());
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            await DictionaryInstaller.DownloadAsync(client, "https://raw.githubusercontent.com/skywind3000/ECDICT/39cfb9672c0906b63569e0453c2e6abfb9ab182a/lemma.en.txt", output, "e255b097404e3e0052060e2ddf6e15a1414f577071d63d51d2ca0ce9dacee0fc", 2318694, null, TestContext.Current.CancellationToken);
        }
        finally { if (File.Exists(output)) File.Delete(output); }
    }

    [Fact]
    public async Task FullUpstreamCsvBuildsWhenExplicitlyRequested()
    {
        if (Environment.GetEnvironmentVariable("LLPLAYER_FULL_DICTIONARY_TEST") != "1") return;
        string source = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../artifacts/dictionary/source"));
        string dir = Path.Combine(Path.GetTempPath(), "llplayer-full-dictionary-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            using var client = new HttpClient(new LocalSourceHandler(source));
            var installer = new DictionaryInstaller(dir);
            await installer.InstallAsync(null, TestContext.Current.CancellationToken, client);
            string output = installer.DatabasePath;
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = output, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT value FROM llplayer_metadata WHERE key='word_count'";
            Assert.Equal("3402564", cmd.ExecuteScalar());
            string result = await new DictionaryService(output).LookupAsync("children", TestContext.Current.CancellationToken);
            Assert.Contains("原型：child", result);
        }
        finally { Directory.Delete(dir, true); }
    }

    private sealed class LocalSourceHandler(string source) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string name = Path.GetFileName(request.RequestUri!.LocalPath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(File.OpenRead(Path.Combine(source, name))) });
        }
    }

    [Fact]
    public async Task DownloadRejectsWrongChecksum()
    {
        string dir = Path.Combine(Path.GetTempPath(), "llplayer-dictionary-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string source = Path.Combine(dir, "small");
            await File.WriteAllBytesAsync(source, [1, 2, 3], TestContext.Current.CancellationToken);
            using var client = new HttpClient(new LocalSourceHandler(dir));
            await Assert.ThrowsAsync<InvalidDataException>(() => DictionaryInstaller.DownloadAsync(client, "https://example.test/small", Path.Combine(dir, "output"), new string('0', 64), 3, null, TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task BuildsReadOnlySearchableDictionaryAndPreservesDefinitions()
    {
        string dir = Path.Combine(Path.GetTempPath(), "llplayer-dictionary-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string csv = Path.Combine(dir, "stardict.csv");
            string lemma = Path.Combine(dir, "lemma.en.txt");
            string db = Path.Combine(dir, "dictionary.db");
            await File.WriteAllTextAsync(csv,
                "word,phonetic,definition,translation,pos,collins,oxford,tag,bnc,frq,exchange,detail,audio\n" +
                "go,gəʊ,go definition,走,v:100,5,1,cet4,100,120,p:went/d:gone,,\n" +
                "went,,went definition,过去式,,,,,,,0:go/1:p,,\n" +
                "appreciate,,\"first, second\",\"感谢\n欣赏\",,,,,,,,,\n", Encoding.UTF8, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(lemma, "; notice\ngo/42 -> went,gone\n", TestContext.Current.CancellationToken);
            DictionaryInstaller.BuildDatabase(csv, lemma, db, null, TestContext.Current.CancellationToken);
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT translation FROM stardict WHERE word='appreciate' COLLATE NOCASE";
            Assert.Equal("感谢\n欣赏", cmd.ExecuteScalar());
            cmd.CommandText = "SELECT count(*) FROM llplayer_word_forms WHERE form='went' AND lemma='go' COLLATE NOCASE";
            Assert.True(Convert.ToInt64(cmd.ExecuteScalar()) > 0);
            string result = await new DictionaryService(db).LookupAsync("went", TestContext.Current.CancellationToken);
            Assert.Contains("原型：go", result);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task ExistingDictionaryIsNeverOverwritten()
    {
        string dir = Path.Combine(Path.GetTempPath(), "llplayer-dictionary-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "dictionary.db");
            await File.WriteAllTextAsync(file, "existing", TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<IOException>(() => new DictionaryInstaller(dir).InstallAsync(null, TestContext.Current.CancellationToken));
            Assert.Equal("existing", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void CancelledBuildStopsBeforeImport()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        string dir = Path.Combine(Path.GetTempPath(), "llplayer-dictionary-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string csv = Path.Combine(dir, "input.csv");
            File.WriteAllText(csv, "word,phonetic,definition,translation,pos,collins,oxford,tag,bnc,frq,exchange,detail,audio\nhello,,,,,,,,,,,,\n");
            Assert.Throws<OperationCanceledException>(() => DictionaryInstaller.BuildDatabase(csv, Path.Combine(dir, "lemma"), Path.Combine(dir, "test.db"), null, cts.Token));
        }
        finally { Directory.Delete(dir, true); }
    }
}
