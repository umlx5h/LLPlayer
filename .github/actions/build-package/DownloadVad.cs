using System.Security.Cryptography;
using FlyleafLib.MediaPlayer.ASR;
using Whisper.net.Ggml;

// Run from the repository root to populate local assets using the same model as release builds:
// dotnet run --project .github/actions/build-package/DownloadVad.csproj -- LLPlayer/Assets
// Keep the filename and checksum in sync with the Silero version selected below and the app's asset path.
const string model = SileroVadModel.FileName;
const string expectedHash = "2AA269B785EEB53A82983A20501DDF7C1D9C48E33AB63A41391AC6C9F7FB6987";

string destination = Path.Combine(args.Single(), model);
for (int attempt = 1; ; attempt++)
{
    try
    {
        await using var stream = await WhisperGgmlDownloader.Default.GetGgmlSileroVadModelAsync(SileroVadType.V6_2_0);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        byte[] bytes = buffer.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (hash != expectedHash)
            throw new InvalidDataException($"Unexpected SHA-256 for {model} ({hash})");

        await File.WriteAllBytesAsync(destination, bytes);
        Console.WriteLine($"Verified and saved {destination}");
        break;
    }
    catch (Exception ex) when (attempt < 4 && ex is HttpRequestException or TaskCanceledException)
    {
        Console.Error.WriteLine($"Download failed: {ex.Message}. Retrying in 5 seconds.");
        await Task.Delay(TimeSpan.FromSeconds(5));
    }
}
