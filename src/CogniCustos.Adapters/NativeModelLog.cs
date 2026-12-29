using System.Text;
using System.Text.RegularExpressions;
using LLama.Native;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 50, C2: llama.cpp writes its log to the error stream, and a load that fails puts the model file's whole path there (a
/// Windows user name is in it). Before the first native call the library is told to log here instead: only errors are kept, their paths
/// cut to the file name, and they go to the program's own log.
/// </summary>
public static class NativeModelLog
{
    // the native side keeps a pointer to it for the whole run, so it must never be collected
    private static readonly NativeLogConfig.LLamaLogCallback Callback = Take;
    private static readonly object Gate = new();
    private static readonly StringBuilder Line = new();
    private static bool _routed;
    private static bool _error;

    /// <summary>Where the lines go (the runtime's log); null drops them.</summary>
    public static Action<string>? Sink { get; set; }

    /// <summary>Called before every load; does its work once.</summary>
    public static void Route()
    {
        lock (Gate)
        {
            if (_routed) return;
            _routed = true;
        }

        if (NativeLibraryConfig.LLama.LibraryHasLoaded) NativeLogConfig.llama_log_set(Callback);
        else NativeLibraryConfig.All.WithLogCallback(Callback);
    }

    /// <summary>The library's words come in pieces: a line ends with its line break, and "continue" goes on in the last piece's level.</summary>
    private static void Take(LLamaLogLevel level, string message)
    {
        try
        {
            var full = new List<string>();
            lock (Gate)
            {
                if (level != LLamaLogLevel.Continue) _error = level == LLamaLogLevel.Error;
                if (!_error) return;
                Line.Append(message);
                var text = Line.ToString();
                var end = text.LastIndexOf('\n');
                if (end < 0 && text.Length < 2000) return;
                Line.Clear();
                if (end >= 0) Line.Append(text[(end + 1)..]);
                full.AddRange((end >= 0 ? text[..end] : text).Split('\n').Select(l => WithoutFolders(l.TrimEnd())).Where(l => l.Length > 0));
            }

            foreach (var line in full) Sink?.Invoke("model library: " + line);
        }
        catch (Exception)
        {
            // called from native code: nothing may be thrown back into it
        }
    }

    /// <summary>"C:\Users\Li Hua\models\a.gguf" → "a.gguf", also with "/" and for a network path; everything else as it is.</summary>
    public static string WithoutFolders(string text) =>
        Regex.Replace(text, @"(?:(?<![A-Za-z0-9])[A-Za-z]:|(?<=^|[\s'""(])[\\/]{2}[^\\/:*?""<>|'\r\n]+)[\\/]+(?:[^\\/:*?""<>|'\r\n]+[\\/]+)*", string.Empty,
            RegexOptions.CultureInvariant);
}
