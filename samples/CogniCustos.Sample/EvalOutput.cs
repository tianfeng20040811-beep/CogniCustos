using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Sample;

/// <summary>
/// Design 34, 5.5 and 10.1 (line B): the output of <c>--reader-evidence</c> and <c>--voice-file</c> starts with the same three
/// lines as the other evaluation commands (<c>build :</c>, <c>model :</c>, <c>time  :</c>) and shows no path and no user name:
/// a file is named by its file name only. Lines printed before the header (while the runtime starts) are held and printed
/// after it, so the header is always first.
/// </summary>
internal static class EvalOutput
{
    /// <summary>Wrap the console for one command; dispose to put it back (held lines are printed then, header or not).</summary>
    public static IDisposable Begin()
    {
        var writer = new PathlessWriter(Console.Out);
        // Console.SetOut wraps the writer in a synchronised one, so the writer is kept here to find it again
        _current = writer;
        Console.SetOut(writer);
        return writer;
    }

    private static PathlessWriter? _current;

    /// <summary>12-14 review: whether this command's header is out already, so an error exit prints it once.</summary>
    public static bool HeaderDone => _current?.HeaderDone ?? false;

    /// <summary>The header lines (design 34, 5.5; FB-21 adds the Ollama version); the model is named by its Id or file name.</summary>
    public static void Header(string model)
    {
        if (_current is { } writer) writer.Header(model);
        else WriteHeader(Console.Out, model);
    }

    private static void WriteHeader(TextWriter to, string model)
    {
        to.WriteLine($"build : {Measure.BuildId()}");
        to.WriteLine($"model : {Pathless(model)}");
        to.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        to.WriteLine(Measure.OllamaLine());   // FB-21
    }

    // a drive path (C:\…, D:/…, also with the long-path prefix \\?\ or \\.\), the user folder already made "<home>", or a
    // network path (\\server\…); folders may have spaces, the last part may not; a doubled separator (JSON) counts as one.
    // The look-behind keeps "http://" and "127.0.0.1:11434" as they are.
    private static readonly Regex Absolute = new(
        @"(?<![A-Za-z0-9])(?:(?:[\\/]{2}[?.][\\/])?[A-Za-z]:[\\/]+|<home>[\\/]+|\\\\[^\\/\s]+[\\/]+)(?:[^\\/\r\n""'<>|*?:]+[\\/]+)*(?<last>[^\\/\r\n""'<>|*?:\s,;()\[\]]*)",
        RegexOptions.Compiled);

    // a relative path with at least one backslash (eval\evidence\x.pdf); forward slashes are left alone (URLs, dates)
    private static readonly Regex Relative = new(@"(?<![\w.\-\\])(?:[\w.\-]+\\)+(?<last>[\w.\-]+)", RegexOptions.Compiled);

    /// <summary>A path becomes its file name (or "…" for a folder); the Windows user name becomes "&lt;user&gt;".</summary>
    public static string Pathless(string text) => Pathless(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>
    /// As above with the user folder given (the checks pass a made-up one). First the whole user folder becomes "&lt;home&gt;":
    /// either slash, any case, with or without \\?\ or \\.\ in front, and also when it ends the text or is followed by a
    /// space. The rules after it cannot know where a user name with a space ends (12-14 review: "\\?\C:\Users\Ann Lee\x.pdf"
    /// kept half the name, "C:\Users\Ann Lee" all of it).
    /// </summary>
    internal static string Pathless(string text, string? home)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = text;
        if (HomePattern(home) is { } homeRegex) result = homeRegex.Replace(result, "<home>");
        result = Absolute.Replace(result, m => m.Groups["last"].Value is { Length: > 0 } last ? last : "…");
        result = Relative.Replace(result, m => m.Groups["last"].Value);
        var user = Environment.UserName;
        if (user.Length >= 3) result = result.Replace(user, "<user>", StringComparison.OrdinalIgnoreCase);
        return result;
    }

    private static string? _homeFor;
    private static Regex? _home;

    /// <summary>The user folder as a pattern: its parts joined by one or more slashes of either kind, not followed by more of a name.</summary>
    private static Regex? HomePattern(string? home)
    {
        if (string.IsNullOrWhiteSpace(home)) return null;
        if (_homeFor == home) return _home;
        var parts = home.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;
        var body = string.Join(@"[\\/]+", parts.Select(Regex.Escape));
        var made = new Regex(@"(?:[\\/]{2}[?.][\\/])?" + body + @"(?![\w.\-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        _homeFor = home;
        _home = made;
        return made;
    }

    private sealed class PathlessWriter(TextWriter inner) : TextWriter
    {
        private readonly StringBuilder _line = new();
        private readonly List<string> _held = [];
        private bool _headerDone;

        public override Encoding Encoding => inner.Encoding;

        public bool HeaderDone => _headerDone;

        public void Header(string model)
        {
            if (_line.Length > 0) Flush();
            WriteHeader(inner, model);
            _headerDone = true;
            foreach (var held in _held) inner.WriteLine(held);
            _held.Clear();
            inner.Flush();
        }

        public override void Write(char value)
        {
            if (value == '\n')
            {
                EndLine();
                return;
            }

            if (value != '\r') _line.Append(value);
        }

        public override void Write(string? value)
        {
            if (value is null) return;
            foreach (var c in value) Write(c);
        }

        public override void WriteLine(string? value)
        {
            Write(value);
            EndLine();
        }

        public override void WriteLine() => EndLine();

        public override void Flush()
        {
            if (_line.Length > 0) EndLine();
            inner.Flush();
        }

        private void EndLine()
        {
            var text = Pathless(_line.ToString());
            _line.Clear();
            if (_headerDone) inner.WriteLine(text);
            else _held.Add(text);
        }

        protected override void Dispose(bool disposing)
        {
            if (_line.Length > 0) EndLine();
            foreach (var held in _held) inner.WriteLine(held);
            _held.Clear();
            inner.Flush();
            if (ReferenceEquals(_current, this))
            {
                _current = null;
                Console.SetOut(inner);
            }
        }
    }
}
