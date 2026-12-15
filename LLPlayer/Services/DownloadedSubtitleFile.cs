using System.IO;
using FlyleafLib;

namespace LLPlayer.Services;

internal static class DownloadedSubtitleFile
{
    internal static async Task<string> SaveAsync(string directory, string remoteName, byte[] data)
    {
        string extension = Path.GetExtension(remoteName).TrimStart('.').ToLowerInvariant();
        if (!Utils.ExtensionsSubtitles.Contains(extension))
            throw new InvalidOperationException($"'{extension}' extension is not supported");

        Directory.CreateDirectory(directory);
        // 远端名称只决定允许的后缀，随机名称和 CreateNew 防止越界及覆盖。
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.{extension}");
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            4096, FileOptions.Asynchronous);
        await stream.WriteAsync(data);
        return path;
    }
}
