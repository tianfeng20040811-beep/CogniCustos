using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-10 ruling on R21: turbo on the GPU counts as not using the GPU when one sentence's recognition (the first load not
/// counted) takes longer than 6 seconds and 1.5 times the recording, whichever is larger.
/// </summary>
public static class SpeechGpuGuard
{
    public static readonly TimeSpan Floor = TimeSpan.FromSeconds(6);
    public const double PerAudio = 1.5;

    public static bool TooSlow(TimeSpan took, double audioSeconds) =>
        took.TotalSeconds > Math.Max(Floor.TotalSeconds, PerAudio * Math.Max(0, audioSeconds));
}

/// <summary>Design 29, R14–R15: how one dictation is recognised. Language is "auto", "zh" or "en".</summary>
public sealed record SpeechOptions(string Language, string UiCulture, IReadOnlyList<string> Terms)
{
    public static SpeechOptions Default { get; } = new(SpeechLanguages.Auto, "zh-CN", []);
}

public static class SpeechLanguages
{
    public const string Auto = "auto";
    public const string Chinese = "zh";
    public const string English = "en";

    /// <summary>Only when the student chose it: automatic detection still ends in Chinese or English (R14).</summary>
    public const string Malay = "ms";

    /// <summary>A stored value, else auto (null and anything unknown).</summary>
    public static string Of(string? value) => value is Chinese or English or Malay ? value : Auto;
}

/// <summary>Design 29, R19: which engine the student chose. Null is whisper.</summary>
public static class SpeechEngines
{
    public const string Whisper = "whisper";
    public const string Windows = "windows";

    public static string Of(string? value) => value == Windows ? Windows : Whisper;
}

/// <summary>
/// Design 29, R8 and R10: is someone speaking. Frames are 20 ms of 16 kHz mono samples (-1..1); a frame's level is
/// its RMS in dBFS. A frame is voiced when its level is at least max(-50, floor + 8), the floor being the 10th
/// percentile of the last 3 seconds of frames (-60 while there is less than half a second).
/// </summary>
public sealed class SpeechGate
{
    public const int SampleRate = 16000;
    public const int FrameSamples = SampleRate / 50; // 20 ms
    public const double MinLevel = -50;
    public const double AboveFloor = 8;
    private const int HistoryFrames = 150; // 3 s
    private const int MinHistoryFrames = 25; // 0.5 s
    private const double DefaultFloor = -60;

    private readonly Queue<double> _history = new();

    /// <summary>The level of the frame just pushed.</summary>
    public double LastLevel { get; private set; } = double.NegativeInfinity;

    /// <summary>One frame in; true when it is voiced.</summary>
    public bool Push(ReadOnlySpan<float> frame)
    {
        var level = Dbfs(frame);
        LastLevel = level;
        _history.Enqueue(level);
        while (_history.Count > HistoryFrames) _history.Dequeue();
        var floor = _history.Count < MinHistoryFrames ? DefaultFloor : Percentile10(_history);
        return level >= Math.Max(MinLevel, floor + AboveFloor);
    }

    /// <summary>R10: the whole segment checked again: at least 10 voiced frames, 5 or more of them in a row.</summary>
    public static bool HasSpeech(float[] samples)
    {
        var levels = Levels(samples);
        if (levels.Count == 0) return false;
        var threshold = Math.Max(MinLevel, Percentile10(levels) + AboveFloor);
        var voiced = 0;
        var run = 0;
        var longest = 0;
        foreach (var level in levels)
        {
            if (level >= threshold)
            {
                voiced++;
                run++;
                longest = Math.Max(longest, run);
            }
            else run = 0;
        }

        return voiced >= 10 && longest >= 5;
    }

    public static double Dbfs(ReadOnlySpan<float> frame)
    {
        if (frame.Length == 0) return -200;
        double sum = 0;
        foreach (var s in frame) sum += (double)s * s;
        var rms = Math.Sqrt(sum / frame.Length);
        return 20 * Math.Log10(Math.Max(rms, 1e-10));
    }

    public static List<double> Levels(float[] samples)
    {
        var levels = new List<double>(samples.Length / FrameSamples + 1);
        for (var at = 0; at + FrameSamples <= samples.Length; at += FrameSamples)
            levels.Add(Dbfs(samples.AsSpan(at, FrameSamples)));
        return levels;
    }

    private static double Percentile10(IEnumerable<double> levels)
    {
        var sorted = levels.OrderBy(l => l).ToList();
        return sorted[(int)Math.Floor((sorted.Count - 1) * 0.1)];
    }
}

/// <summary>
/// Design 29, R9: cuts the recording into segments. A segment starts 200 ms before its first voiced frame, ends after
/// 700 ms without a voiced frame keeping a 200 ms tail, and is cut at 25 seconds.
/// </summary>
public sealed class SpeechSegmenter
{
    public const int PreFrames = 10;     // 200 ms
    public const int EndFrames = 35;     // 700 ms
    public const int TailFrames = 10;    // 200 ms
    public const int MaxFrames = 1250;   // 25 s

    private readonly Queue<float[]> _pre = new();
    private readonly List<float[]> _segment = [];
    private int _quiet;

    public bool InSegment => _segment.Count > 0;

    /// <summary>One frame and whether it is voiced; a finished segment comes back, else null.</summary>
    public float[]? Push(ReadOnlySpan<float> frame, bool voiced)
    {
        var copy = frame.ToArray();
        if (!InSegment)
        {
            if (!voiced)
            {
                _pre.Enqueue(copy);
                while (_pre.Count > PreFrames) _pre.Dequeue();
                return null;
            }

            _segment.AddRange(_pre);
            _pre.Clear();
            _segment.Add(copy);
            _quiet = 0;
            return _segment.Count >= MaxFrames ? Finish(0) : null;
        }

        _segment.Add(copy);
        _quiet = voiced ? 0 : _quiet + 1;
        if (_quiet >= EndFrames) return Finish(_quiet - TailFrames);
        return _segment.Count >= MaxFrames ? Finish(0) : null;
    }

    /// <summary>The segment in progress, if any (the recording ended).</summary>
    public float[]? Flush() => InSegment ? Finish(Math.Max(0, _quiet - TailFrames)) : null;

    private float[] Finish(int dropFrames)
    {
        var keep = _segment.Count - dropFrames;
        var samples = new float[keep * SpeechGate.FrameSamples];
        for (var i = 0; i < keep; i++) _segment[i].CopyTo(samples, i * SpeechGate.FrameSamples);
        _segment.Clear();
        _quiet = 0;
        return samples;
    }

    /// <summary>A whole recording (a file) cut the same way a live one is.</summary>
    public static List<float[]> Split(float[] samples)
    {
        var gate = new SpeechGate();
        var segmenter = new SpeechSegmenter();
        var segments = new List<float[]>();
        for (var at = 0; at + SpeechGate.FrameSamples <= samples.Length; at += SpeechGate.FrameSamples)
        {
            var frame = samples.AsSpan(at, SpeechGate.FrameSamples);
            if (segmenter.Push(frame, gate.Push(frame)) is { } done) segments.Add(done);
        }

        if (segmenter.Flush() is { } last) segments.Add(last);
        return segments;
    }

    /// <summary>R12: a segment shorter than 1.2 seconds is padded with silence.</summary>
    public static float[] PadShort(float[] samples)
    {
        const int min = SpeechGate.SampleRate * 12 / 10;
        if (samples.Length >= min) return samples;
        var padded = new float[min];
        samples.CopyTo(padded, 0);
        return padded;
    }
}

/// <summary>Design 29, R20: the discrete GPU the built-in model is using (Vulkan device number and its description).</summary>
public sealed record SpeechGpu(int Index, string Name);

/// <summary>Design 29, R16: the only changes made to what the model wrote.</summary>
public static class SpeechText
{
    private static readonly Dictionary<char, char> Pairs = new() { ['('] = ')', ['（'] = '）', ['['] = ']', ['【'] = '】' };

    public static string Clean(string? text)
    {
        var s = (text ?? string.Empty).Replace("�", string.Empty).Trim();
        return WhollyBracketed(s) ? string.Empty : s;
    }

    /// <summary>The first bracket closes at the very end: "(字幕:J Chong)" yes, "(a) 和 (b)" no.</summary>
    private static bool WhollyBracketed(string s)
    {
        if (s.Length < 2 || !Pairs.TryGetValue(s[0], out var close) || s[^1] != close) return false;
        var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == s[0]) depth++;
            else if (s[i] == close && --depth == 0) return i == s.Length - 1;
        }

        return false;
    }

    /// <summary>
    /// 12-10 ruling (Traditional characters): a segment is Chinese when its language is zh, or when Chinese characters
    /// are more than half of its letters. Only such segments are turned into Simplified characters.
    /// </summary>
    public static bool IsChinese(string text, string? language)
    {
        if (language == SpeechLanguages.Chinese) return true;
        int han = 0, letters = 0;
        foreach (var c in text)
        {
            if (!char.IsLetter(c)) continue;
            letters++;
            if (c is >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF') han++;
        }

        return letters > 0 && han * 2 > letters;
    }
}

/// <summary>
/// Design 29, R15: the prompt that tells Whisper which words may come up. Small gets a word list, turbo a sentence.
/// Terms are taken in order, without repeats, at most 12, each at most 24 characters; the whole prompt stays within
/// 160 characters, dropping terms from the back.
/// </summary>
public static partial class SpeechPrompt
{
    public const int MaxTerms = 12;
    public const int MaxTermChars = 24;
    public const int MaxChars = 160;

    /// <summary>
    /// 12-10 ruling: a few Simplified Chinese words put first when the language is Chinese, or automatic with an
    /// English interface, so Chinese speech comes out in Simplified characters.
    /// </summary>
    public static IReadOnlyList<string> ChineseAnchors { get; } = ["简体中文", "提问", "日程"];

    public static bool AddsChineseAnchors(SpeechOptions options) =>
        options.Language == SpeechLanguages.Chinese
        || (options.Language == SpeechLanguages.Auto && options.UiCulture.StartsWith("en", StringComparison.OrdinalIgnoreCase));

    public static string Build(SpeechOptions options, bool turbo)
    {
        var terms = new List<string>();
        foreach (var raw in AddsChineseAnchors(options) ? ChineseAnchors.Concat(options.Terms) : options.Terms)
        {
            var term = raw.Trim();
            if (term.Length == 0 || term.Length > MaxTermChars) continue;
            if (terms.Any(t => string.Equals(t, term, StringComparison.OrdinalIgnoreCase))) continue;
            terms.Add(term);
            if (terms.Count == MaxTerms) break;
        }

        // a list of words is the same in any language; the sentence round them is English for Malay too
        var english = options.Language is SpeechLanguages.English or SpeechLanguages.Malay
                      || (options.Language == SpeechLanguages.Auto && turbo && !options.UiCulture.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
        while (true)
        {
            var text = turbo ? Sentence(terms, english) : WordList(terms, options.Language is SpeechLanguages.English or SpeechLanguages.Malay);
            if (text.Length <= MaxChars || terms.Count == 0) return text;
            terms.RemoveAt(terms.Count - 1);
        }
    }

    private static string WordList(List<string> terms, bool english) =>
        terms.Count == 0 ? string.Empty : english ? string.Join(", ", terms) + "." : string.Join("，", terms) + "。";

    private static string Sentence(List<string> terms, bool english)
    {
        if (english)
            return terms.Count == 0
                ? "This is a voice command for a study assistant."
                : "This is a voice command for a study assistant. It may mention " + string.Join(", ", terms) + ".";
        return terms.Count == 0 ? "这是学习助手的语音指令。" : "这是学习助手的语音指令，可能提到" + string.Join("、", terms) + "。";
    }

    /// <summary>
    /// R15 ①: English terms on the page: phrases of 1–3 words each starting with a capital, and codes of letters and
    /// digits, the 6 seen most often (ties in order of first appearance).
    /// </summary>
    public static IReadOnlyList<string> PageTerms(string? pageText, int count = 6)
    {
        var seen = new Dictionary<string, (int Count, int First)>(StringComparer.Ordinal);
        var order = 0;
        foreach (Match m in TermPattern().Matches(pageText ?? string.Empty))
        {
            // a sentence's first word is capitalised too: "The Use Case" is "Use Case"
            var words = m.Value.Trim().Split(' ').SkipWhile(Common.Contains).ToArray();
            var term = string.Join(' ', words);
            if (term.Length < 2 || Common.Contains(term)) continue;
            seen[term] = seen.TryGetValue(term, out var had) ? (had.Count + 1, had.First) : (1, order++);
        }

        return seen.OrderByDescending(p => p.Value.Count).ThenBy(p => p.Value.First).Take(count).Select(p => p.Key).ToList();
    }

    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "The", "This", "That", "These", "Those", "A", "An", "In", "On", "Of", "For", "To", "And", "Or", "It", "Is", "We", "You", "I",
    };

    // a code (ABC123) or 1–3 capitalised words
    [GeneratedRegex(@"\b[A-Z]{2,}\d{2,}[A-Z]?\b|\b[A-Z][a-z]+(?:[ \-][A-Z][a-z]+){0,2}\b", RegexOptions.CultureInvariant)]
    private static partial Regex TermPattern();
}

/// <summary>Design 29, R2 and R22: the Whisper model files and where the program looks for them.</summary>
public static class SpeechModelCatalog
{
    public const string PathVariable = "COGNI_ASR_MODEL";
    public const string FolderName = "speech";

    public static LocalModelChoice Small { get; } = new("whisper-small", "ggml-small-q5_1.bin",
        "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin",
        0.19, 4, "Whisper small", 190_085_487, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb", "MIT");

    public static LocalModelChoice Turbo { get; } = new("whisper-turbo", "ggml-large-v3-turbo-q5_0.bin",
        "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin",
        0.574, 8, "Whisper large-v3-turbo", 574_041_195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", "MIT");

    /// <summary>
    /// R2: COGNI_ASR_MODEL (a .bin file, for tests), then &lt;modelsRoot&gt;\speech\, then models\speech\ beside the
    /// program. Null when none is there; <paramref name="expected"/> is the place named in T8.
    /// </summary>
    public static string? Locate(LocalModelChoice choice, string? modelsRoot, string? appDir, out string expected, string? variable = null)
    {
        var fromEnv = variable ?? Environment.GetEnvironmentVariable(PathVariable);
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(fromEnv)) candidates.Add(fromEnv);
        if (!string.IsNullOrWhiteSpace(modelsRoot)) candidates.Add(Path.Combine(modelsRoot, FolderName, choice.FileName));
        if (!string.IsNullOrWhiteSpace(appDir)) candidates.Add(Path.Combine(appDir, "models", FolderName, choice.FileName));
        expected = candidates.Count > 0 ? candidates[^1] : choice.FileName;
        return candidates.FirstOrDefault(File.Exists);
    }
}
