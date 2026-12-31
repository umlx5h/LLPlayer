using System.Diagnostics;
using System.Text.Json.Serialization;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace FlyleafLib;

#nullable enable

// Whisper Common Config (whisper.cpp, faster-whisper)
public class WhisperConfig : NotifyPropertyChanged
{
    public static string ModelsDirectory { get; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "whispermodels");
    public static string EnginesDirectory { get; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Whisper");

    // For UI
    public string LanguageName
    {
        get
        {
            string translate = Translate ? ", Trans" : "";

            if (LanguageDetection)
            {
                return "Auto" + translate;
            }

            var lang = FlyleafLib.Language.Get(Language);

            if (lang != null)
            {
                return lang.TopEnglishName + translate;
            }

            return Language + translate;
        }
    }

    public string Language
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Raise(LanguageName);
            }
        }
    } = "en";

    public bool LanguageDetection
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Raise(LanguageName);
            }
        }
    } = true;

    public bool Translate
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Raise(LanguageName);
            }
        }
    }

    public static void EnsureModelsDirectory()
    {
        if (!Directory.Exists(ModelsDirectory))
        {
            Directory.CreateDirectory(ModelsDirectory);
        }
    }

    public static void EnsureEnginesDirectory()
    {
        if (!Directory.Exists(EnginesDirectory))
        {
            Directory.CreateDirectory(EnginesDirectory);
        }
    }
}

/// <summary>
/// Silero voice activity detection settings read when transcription starts.
/// </summary>
public class VadConfig : NotifyPropertyChanged
{
    /// <summary>Speech probability threshold. Lower values can admit quieter speech and more background noise.</summary>
    public float Threshold { get; set => Set(ref field, MathF.Round(Math.Clamp(value, 0.01f, 0.99f), 2)); } = 0.45f;

    /// <summary>Minimum length of a speech interval to keep, in milliseconds.</summary>
    public int MinSpeechDurationMs { get; set => Set(ref field, Math.Clamp(value, 0, 2000)); } = 250;

    /// <summary>Maximum speech length in milliseconds. Null leaves Whisper.net's limit unchanged.</summary>
    public int? MaxSpeechDurationMs { get; set => Set(ref field, value is > 0 ? value : null); }

    internal TimeSpan? MaxSpeechDuration => MaxSpeechDurationMs is int ms ? TimeSpan.FromMilliseconds(ms) : null;

    /// <summary>Silence required to end a speech interval, in milliseconds.</summary>
    public int MinSilenceDurationMs { get; set => Set(ref field, Math.Clamp(value, 0, 10000)); } = 3000;

    /// <summary>Extra audio to retain on each side of detected speech, in milliseconds.</summary>
    public int SpeechPaddingMs { get; set => Set(ref field, Math.Clamp(value, 0, 3000)); } = 900;

    /// <summary>
    /// Maximum gap in milliseconds that LLPlayer keeps between padded intervals in one ASR request.
    /// Zero joins only touching or overlapping intervals.
    /// </summary>
    public int MergeGapMs { get; set => Set(ref field, Math.Clamp(value, 0, 10000)); }

    /// <summary>Optional CPU thread count for speech detection only.</summary>
    public int? Threads { get; set => Set(ref field, value is > 0 ? value : null); }

    /// <summary>Optional zero-based GPU index for speech detection.</summary>
    public int? GpuDevice { get; set => Set(ref field, value is >= 0 ? value : null); }

    /// <summary>Requests GPU inference for VAD independently of the Whisper transcription device.</summary>
    /// <remarks>Keep disabled by default. Whisper.net 1.9.6 with CUDA can abort the process during VAD initialization.</remarks>
    public bool UseGpu { get; set => Set(ref field, value); }
}

// TODO: L: Add other options
public class WhisperCppConfig : NotifyPropertyChanged
{
    /// <summary>Skip non-speech sections before whisper.cpp transcription to reduce hallucinations.</summary>
    public bool UseVad { get; set => Set(ref field, value); } = true;

    /// <summary>Detector and interval settings retained even when <see cref="UseVad"/> is disabled.</summary>
    public VadConfig Vad { get; set => Set(ref field, value); } = new();

    public WhisperCppModel? Model
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Raise(nameof(IsEnglishModel));
            }
        }
    }

    [JsonIgnore]
    public bool IsEnglishModel => Model != null && Model.Model.ToString().EndsWith("En");

    public List<RuntimeLibrary> RuntimeLibraries { get; set => Set(ref field, value); } = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
    public RuntimeLibrary? LoadedLibrary => RuntimeOptions.LoadedLibrary;

    public int? GpuDevice { get; set => Set(ref field, value); }

    public int? Threads { get; set => Set(ref field, value); }
    public int? MaxSegmentLength { get; set => Set(ref field, value); }
    public int? MaxTokensPerSegment { get; set => Set(ref field, value); }
    public bool SplitOnWord { get; set => Set(ref field, value); }
    public float? NoSpeechThreshold { get; set => Set(ref field, value); }
    public bool NoContext { get; set => Set(ref field, value); }
    public int? AudioContextSize { get; set => Set(ref field, value); }
    public string Prompt { get; set => Set(ref field, value); } = string.Empty;

    public WhisperFactoryOptions GetFactoryOptions()
    {
        WhisperFactoryOptions opts = WhisperFactoryOptions.Default;

        if (GpuDevice.HasValue)
            opts.GpuDevice = GpuDevice.Value;

        return opts;
    }

    public WhisperProcessorBuilder ConfigureBuilder(WhisperConfig whisperConfig, WhisperProcessorBuilder builder)
    {
        if (IsEnglishModel)
        {
            // set English forcefully if English-only models
            builder.WithLanguage("en");
        }
        else
        {
            if (!string.IsNullOrEmpty(whisperConfig.Language))
                builder.WithLanguage(whisperConfig.Language);

            // prefer auto
            if (whisperConfig.LanguageDetection)
                builder.WithLanguageDetection();

            if (whisperConfig.Translate)
                builder.WithTranslate();
        }

        if (Threads is > 0)
            builder.WithThreads(Threads.Value);

        if (MaxSegmentLength is > 0)
            builder.WithMaxSegmentLength(MaxSegmentLength.Value);

        if (MaxTokensPerSegment is > 0)
            builder.WithMaxTokensPerSegment(MaxTokensPerSegment.Value);

        if (SplitOnWord)
            builder.SplitOnWord();

        if (NoSpeechThreshold is > 0)
            builder.WithNoSpeechThreshold(NoSpeechThreshold.Value);

        if (NoContext)
            builder.WithNoContext();

        if (AudioContextSize is > 0)
            builder.WithAudioContextSize(AudioContextSize.Value);

        if (!string.IsNullOrWhiteSpace(Prompt))
            builder.WithPrompt(Prompt);

        // auto set
        if (MaxSegmentLength is > 0 || MaxSegmentLength is > 0)
            builder.WithTokenTimestamps();

        return builder;
    }
}

public class FasterWhisperConfig : NotifyPropertyChanged
{
    public static string DefaultEnginePath { get; } = Path.Combine(WhisperConfig.EnginesDirectory, "Faster-Whisper-XXL", "faster-whisper-xxl.exe");

    // can get by faster-whisper-xxl.exe --model foo bar.wav
    public static List<string> ModelOptions { get; } = [
        "tiny",
        "tiny.en",
        "base",
        "base.en",
        "small",
        "small.en",
        "medium",
        "medium.en",
        "large-v1",
        "large-v2",
        "large-v3",
        //"large", // = large-v3
        "large-v3-turbo",
        //"turbo", // = large-v3-turbo
        "distil-large-v2",
        "distil-medium.en",
        "distil-small.en",
        "distil-large-v3",
        "distil-large-v3.5"
    ];

    public bool UseManualEngine { get; set => Set(ref field, value); }
    public string? ManualEnginePath { get; set => Set(ref field, value); }
    public bool UseManualModel { get; set => Set(ref field, value); }
    public string? ManualModelDir { get; set => Set(ref field, value); }
    public string Model
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Raise(nameof(IsEnglishModel));
            }
        }
    } = "tiny";
    [JsonIgnore]
    public bool IsEnglishModel => Model.EndsWith(".en") ||
                                  Model is "distil-large-v2"
                                        or "distil-large-v3"
                                        or "distil-large-v3.5";
    public string ExtraArguments { get; set => Set(ref field, value); } = "--device cpu";

    public ProcessPriorityClass ProcessPriority { get; set => Set(ref field, value); } = ProcessPriorityClass.Normal;
}
