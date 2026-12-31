using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FlyleafLibTests")]

namespace FlyleafLib.Plugins;

internal static class YoutubeDLProcess
{
    internal static ProcessStartInfo Create(string executable, string extraArguments, string dynamicOptions,
        string directory, string url, bool debug, string cookieFile = null, string userAgent = null)
    {
        var info = new ProcessStartInfo(executable)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true,
            RedirectStandardOutput = debug
        };
        foreach (var argument in SplitArguments(dynamicOptions + " " + extraArguments))
            info.ArgumentList.Add(argument);
        if (YouTubeVerification.IsYouTubeUrl(url))
        {
            // 会话仅用于 YouTube，路径和值分别传参，不能变成命令行选项。
            if (!string.IsNullOrEmpty(cookieFile))
            {
                info.ArgumentList.Add("--cookies");
                info.ArgumentList.Add(cookieFile);
            }
            if (!string.IsNullOrEmpty(userAgent))
            {
                info.ArgumentList.Add("--user-agent");
                info.ArgumentList.Add(userAgent);
            }
            if (!info.ArgumentList.Any(argument => argument is "--js-runtimes" or "--no-js-runtimes" ||
                                                   argument.StartsWith("--js-runtimes=", StringComparison.Ordinal)))
            {
                // 复用已有 Node，不安装新的 JavaScript 引擎。
                foreach (string path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                {
                    string node = Path.Combine(path.Trim().Trim('"'), "node.exe");
                    if (!File.Exists(node)) continue;
                    info.ArgumentList.Add("--js-runtimes");
                    info.ArgumentList.Add("node:" + node);
                    break;
                }
            }
        }
        foreach (var argument in new[] { "--skip-download", "--youtube-skip-dash-manifest", "--write-info-json",
                     "-P", directory, "-o", "%(title).220B", "--", url })
            info.ArgumentList.Add(argument);
        // 网址始终是单个位置参数；保留用户高级参数原有的 Windows 引号语义。
        return info;
    }

    private static string[] SplitArguments(string arguments)
    {
        var argv = CommandLineToArgvW("yt-dlp.exe " + arguments, out int count);
        if (argv == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception();
        try
        {
            var result = new string[count - 1];
            for (int i = 1; i < count; i++)
                result[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
            return result;
        }
        finally { LocalFree(argv); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
