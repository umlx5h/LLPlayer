using LLPlayer.Services;
using System.IO;

namespace LLPlayerTests;

public class DictionaryServiceTests
{
    private static string Database => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../artifacts/dictionary/dictionary.db"));

    [Fact]
    public async Task InstalledDictionaryUsesDefaultLocation()
    {
        // 安装测试库时验证默认路径，避免只测试手工注入的路径。
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LLPlayer", "Dictionary", "dictionary.db");
        if (!File.Exists(path)) return;
        string result = await new DictionaryService().LookupAsync("Learned", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("尚未安装", result);
        Assert.DoesNotContain("无法读取", result);
    }

    [Theory]
    [InlineData("Really,", "Really")]
    [InlineData("don't", "don't")]
    [InlineData("don’t", "don't")]
    [InlineData("well-known", "well-known")]
    [InlineData("U.S.A.", "U.S.A.")]
    public void NormalizesSubtitleWords(string input, string expected)
    {
        Assert.True(DictionaryService.TryNormalize(input, out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    public void RejectsSentences() => Assert.False(DictionaryService.TryNormalize("I really appreciate your help.", out _));

    [Theory]
    [InlineData("went", "go")]
    [InlineData("running", "run")]
    [InlineData("children", "child")]
    [InlineData("gave", "give")]
    public async Task LooksUpRealWordForms(string word, string lemma)
    {
        Assert.True(File.Exists(Database), "需要先构建 ECDICT 数据库");
        var result = await new DictionaryService(Database).LookupAsync(word, TestContext.Current.CancellationToken);
        Assert.Contains(lemma, result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("无法读取", result);
    }

    [Fact]
    public async Task MissingAndCorruptDatabasesFailGracefully()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        Assert.Contains("尚未安装", await new DictionaryService(path).LookupAsync("help", TestContext.Current.CancellationToken));
        try
        {
            await File.WriteAllTextAsync(path, "bad database", TestContext.Current.CancellationToken);
            Assert.Contains("无法读取", await new DictionaryService(path).LookupAsync("help", TestContext.Current.CancellationToken));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task CancelledLookupDoesNotReturnAResult()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DictionaryService(Database).LookupAsync("help", cts.Token));
    }
}
