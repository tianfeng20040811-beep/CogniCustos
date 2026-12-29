using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 28: sorting mail from important senders. The rule part runs in every read; the model part (R14–R19) afterwards.</summary>
public static partial class MailDigest
{
    public static readonly string[] Topics = ["assignment", "exam", "change", "notice", "reply"];

    // R12 (English as whole words, any case); ruling 5 adds the Malay words
    private static readonly Regex ChangeLatin = new(
        @"\b(?:postponed|rescheduled|cancelled|canceled|moved to|venue change|ditangguhkan|dibatalkan|kelas ganti)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly string[] ChangeChinese = ["调课", "补课", "改到", "改期", "换教室", "停课", "取消"];
    private static readonly Regex ReplyLatin = new(
        @"\b(?:please reply|reply by|reply to this|rsvp|let me know|please confirm)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly string[] ReplyChinese = ["请回复", "回复确认", "尽快回复"];
    private static readonly Regex DeadlineMalay = new(@"\btarikh akhir\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // design 48, 4-4: those of them that move something; "cancelled" gives no other time
    private static readonly Regex Moving = new(@"\b(?:postponed|rescheduled|moved|ditangguhkan|kelas ganti)\b|调课|补课|改到|改期|推迟|延期",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Design 48, 4-4: the notice says something is at another time now.</summary>
    internal static bool SaysChange(string text) => Moving.IsMatch(text ?? string.Empty);

    /// <summary>Where that word stands in a sentence: a day before it is the old one ("The test on Friday is postponed").</summary>
    internal static int? ChangeAt(string sentence) => Moving.Match(sentence ?? string.Empty) is { Success: true } m ? m.Index : null;

    /// <summary>R12: the first of change, exam, assignment, reply, notice that holds.</summary>
    public static string RuleTopic(InfoKeywords keywords, string title, string text)
    {
        var haystack = (title ?? string.Empty) + " " + (text ?? string.Empty);
        if (ChangeLatin.IsMatch(haystack) || ChangeChinese.Any(w => haystack.Contains(w, StringComparison.Ordinal))) return "change";
        var bucket = keywords.Bucket(title ?? string.Empty, text ?? string.Empty);
        if (bucket == "考试") return "exam";
        if (bucket == "作业" || DeadlineMalay.IsMatch(haystack)) return "assignment";
        if (ReplyLatin.IsMatch(haystack) || ReplyChinese.Any(w => haystack.Contains(w, StringComparison.Ordinal))) return "reply";
        return "notice";
    }
}
