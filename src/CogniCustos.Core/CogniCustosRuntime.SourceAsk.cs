using System.Text;

namespace CogniCustos.Core;

/// <summary>Design 42 D, R13: "提醒在哪里实现" asked in the ordinary conversation is answered by the program from its own source, as /docs looks it up.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The three nearest files, each with the first line of its comment; nothing found is said as it is. Null when the question is about something else.</summary>
    private ChatReply? SourceAsked(string message)
    {
        // a day, an hour or "remind me" is about the student's own plans, whatever else it names; an index not read yet says nothing of the source
        if (!Manual.Indexed || SaysWhen(message) || RemindMe.IsMatch(message) || !Manual.AsksWhereWritten(message)) return null;
        var (words, files) = Manual.SourceFiles(message);
        // "这个程序的源码在哪里" names no part: not a question about one file, it goes on as before
        if (words.Count == 0 && message.Any(SearchTerms.IsCjk) is false) return null;
        var answer = !Manual.HasSource ? SourceMessages.T122() : files.Count == 0 ? SourceMessages.T121() : SourceMessages.T120(files);
        var route = new RouteTrace("how-to", "source-asked", null, files.Count > 0 ? "selfdocs" : "guide-none", files.Count, [], null, true, false, null, null);
        RecordRequest(message, new Trace { Model = "program:guide" }, answer, route);
        return ChatReply.Of(answer) with { ByProgram = true, Route = route };
    }

    private static readonly System.Text.RegularExpressions.Regex RemindMe = new(@"提醒(?:一下)?我|\bremind\s+me\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}

/// <summary>Design 42 D, R13: the program's sentences for it.</summary>
public static class SourceMessages
{
    /// <summary>The files' own comments are in English; they are shown as they stand.</summary>
    public static string T120(IReadOnlyList<SelfDocs.SourceFile> files)
    {
        var text = new StringBuilder(PromptLanguage.A("程序源码里最接近的文件：", "The closest files in the app's source:"));
        foreach (var f in files) text.Append("\n- `").Append(f.Path).Append('`').Append(f.About.Length == 0 ? string.Empty : PromptLanguage.A("：", ": ") + f.About);
        return text.ToString();
    }

    public static string T121() => PromptLanguage.A("程序的源码里没有找到对得上的文件。换个说法再问，或者说功能的英文名。",
        "No file in the app's source matches that. Ask in other words, or name the feature as the screen does.");

    public static string T122() => PromptLanguage.A("这份程序没有带源码，所以说不出在哪个文件。", "This copy of the app carries no source files, so I cannot say which file it is.");
}
