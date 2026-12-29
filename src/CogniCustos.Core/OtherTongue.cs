using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, the packed 1.1.2: an exam from an English mail stands in the calendar as "ABC101 Midterm Exam". Asked 「ABC101 期中考试是哪天几点，在哪里」, the program did not take the two for the same, and the 1.5B made up a place.
/// A midterm, a final, a quiz, a numbered assignment or test, a lab report or a group meeting said in the other language is read as the name that is there, when one such name fits and no other.
/// </summary>
public static class OtherTongue
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Num = "(?<n>[一二三四五六七八九1-9])";
    private static readonly Regex Code = new(@"(?<![A-Za-z0-9])[A-Za-z]{2,4}\s?\d{3}[A-Za-z]?(?![A-Za-z0-9])", Loose);
    // what may stand in a name beside the code and the kind: "Revise for the midterm" is not the midterm, "ABC101 Midterm Exam: venue and time" (an entry is named after the subject of its mail) is
    private static readonly Regex Filler = new(@"^(?:\W|的|示例|sample|the|of|for|and|on|exam(?:ination)?|考试|re|fwd?|venue|time|date|details?|info(?:rmation)?|schedule[ds]?|reschedul\w*|postponed|moved|changed?|changes|updated?|reminder|notice|announcement|important|通知|安排|时间|地点|改期|提醒|重要)*$", Loose);
    private static readonly Regex Tail = new(@"\s*[:：(（–—].*$|\s+-\s.*$", Loose);
    private static readonly Regex Joins = new(@"^\s*(?:的|['’]s)?\s*$", Loose);

    // 「ABC551 的期末在日历里吗」, "is my ABC551 final in the calendar?": the exam, said in short (12-25). 「期末报告」 and "final report" are something else
    private static readonly Regex ShortFinal = new(@"期末(?=\s*(?:$|[?？,，。!！]|是|在|哪|几|什么时候|何时|改|挪|推|提前|延|调|换|还有))|(?<![A-Za-z])finals?(?=\s*(?:$|[?,.!]|\b(?:is|are|was|were|in|on|at|moved?|moves|to|from|and|be|yet|already|now|gets?|got|start|starts|again)\b))", Loose);

    private static string InFull(string said) => ShortFinal.Replace(said, m => m.Value[0] == '期' ? "期末考试" : "final exam");

    private static readonly (string Kind, Regex Zh, Regex En)[] Kinds =
    [
        ("midterm", new("期中(?:考试|测验|小测|考)?(?!作业|项目|报告)", Loose), new(@"(?<![A-Za-z])mid-?\s?terms?(?:\s+(?:exam(?:ination)?|test|paper))?(?![A-Za-z])", Loose)),
        ("final", new("期末(?:考试|考)", Loose), new(@"(?<![A-Za-z])(?:finals?\s+(?:exam(?:ination)?|paper|test)|finals)(?![A-Za-z])", Loose)),
        ("quiz", new($"第?{Num}次?(?:测验|小测验?)|(?:测验|小测验?)\\s*{Num}?", Loose), new(@"(?<![A-Za-z])quiz\s*(?<n>\d)?(?![A-Za-z0-9])", Loose)),
        ("assignment", new($"第{Num}次作业|作业\\s*{Num}(?![章页题点号个])", Loose), new(@"(?<![A-Za-z])assignment\s*(?<n>\d)(?![A-Za-z0-9])", Loose)),
        ("test", new($"第{Num}次测试|测试\\s*{Num}(?![章页题点号个])", Loose), new(@"(?<![A-Za-z])test\s*(?<n>\d)(?![A-Za-z0-9])", Loose)),
        ("lab report", new($"实验{Num}?报告\\s*{Num}?", Loose), new(@"(?<![A-Za-z])lab(?:oratory)?\s+report\s*(?<n>\d)?(?![A-Za-z0-9])", Loose)),
        ("group meeting", new("小组会议?", Loose), new(@"(?<![A-Za-z])(?:group|team)\s+meeting(?![A-Za-z])", Loose)),
        // 「那个 dentist 可以改到 11am 吗」, "move the dentist" of 「看牙医」 (12-25)
        ("dentist", new("(?:去?看|约)?牙医", Loose), new(@"(?<![A-Za-z])dentist(?:\s+appointment)?(?![A-Za-z])", Loose)), ("doctor", new("(?:去?看|约)?医生", Loose), new(@"(?<![A-Za-z])doctor(?:['’]s)?(?:\s+appointment)?(?![A-Za-z])", Loose)),
        ("gym", new("去?健身房?", Loose), new(@"(?<![A-Za-z])gym(?:\s+session)?(?![A-Za-z])", Loose)), ("badminton", new("(?:去?打)?羽毛球", Loose), new("(?<![A-Za-z])badminton(?![A-Za-z])", Loose)),
        ("basketball", new("(?:去?打)?篮球", Loose), new("(?<![A-Za-z])basketball(?![A-Za-z])", Loose)), ("haircut", new("去?(?:理发|剪头发?|剪发)", Loose), new("(?<![A-Za-z])hair\\s?cut(?![A-Za-z])", Loose)),
        ("swimming", new("去?游泳", Loose), new("(?<![A-Za-z])swimming(?![A-Za-z])", Loose)), ("interview", new("(?:去?参加)?面试", Loose), new("(?<![A-Za-z])interview(?![A-Za-z])", Loose)),
        ("movie", new("去?看电影|电影", Loose), new("(?<![A-Za-z])(?:movies?|film)(?![A-Za-z])", Loose)),
    ];

    /// <summary>"badminton", 「理发」, "the dentist": something people do, named in full.</summary>
    public static bool IsActivity(string thing) => Regex.Replace(thing.Trim(), @"^(?:the|my|our|a|an)\s+|^我的?", string.Empty, Loose) is { Length: > 1 } bare && Kinds.Any(k => k.Kind is "dentist" or "doctor" or "gym" or "badminton" or "basketball" or "haircut" or "swimming" or "interview" or "movie" && (Whole(k.Zh, bare) || Whole(k.En, bare)));

    private static bool Whole(Regex form, string text) => form.Match(text) is { Success: true } m && m.Length == text.Length;

    /// <summary><paramref name="message"/> with the thing named as it stands among <paramref name="names"/>; as it was when nothing fits, or more than one.</summary>
    public static string Of(string message, IReadOnlyList<string> names)
    {
        var full = InFull(message);
        if (Fits(full, names, other: true) is not var (only, from, to)) return message;
        var (before, after) = (full[..from], full[to..]);
        return $"{before}{(before.Length > 0 && !char.IsWhiteSpace(before[^1]) ? " " : string.Empty)}{only}{(after.Length > 0 && char.IsLetterOrDigit(after[0]) ? " " : string.Empty)}{after}";
    }

    // what may stand beside the kind for it to mean every one of them: "my next final", 「我的期末考试」
    private static readonly Regex OnlyKind = new(@"^(?:\W|的|我们?|这次|下一?[场次]|my|our|the|an?|next|upcoming|exam(?:ination)?|考试?)*$", Loose),
        GettingReady = new(@"复习|准备|预习|学习|备考|讨论|模拟|答疑|\b(?:revis\w*|review|stud(?:y|ying)|prep\w*|practi[cs]e|mock|discuss\w*)\b", Loose);

    /// <summary>With no course said, 「期末考试」 and "my final" are every final that stands there, whatever its language: 「数据库原理期末考试」 and "ABC123 final exam" (12-25: only one of the two was told).</summary>
    public static bool Alike(string thing, string title)
    {
        thing = InFull(thing.Trim());
        if (Code.IsMatch(thing) || GettingReady.IsMatch(title) || GettingReady.IsMatch(thing)) return false;
        foreach (var (_, zh, en) in Kinds)
        {
            if ((zh.Match(thing) is { Success: true } z ? z : en.Match(thing)) is not { Success: true } said) continue;
            return OnlyKind.IsMatch(thing.Remove(said.Index, said.Length)) && (zh.Match(title) is { Success: true } a ? a : en.Match(title)) is { Success: true } there
                && Figure(said.Groups["n"].Value) is var n && (n.Length == 0 || Figure(there.Groups["n"].Value) == n);
        }

        return false;
    }

    /// <summary>What is said of a name that came from a mail: "ABC101 Midterm Exam" of 「考试：ABC101 Midterm Exam: venue and time」; any other name as it is.</summary>
    public static string Core(string title) => Read(title) is { } read ? read.Name : title;

    /// <summary>The message speaks of a midterm, a quiz and so on, and one of the names is just that, in either language.</summary>
    public static bool Names(string message, IReadOnlyList<string> names) => Fits(message, names, other: false) is not null;

    private static (string Name, int From, int To)? Fits(string message, IReadOnlyList<string> names, bool other)
    {
        if (message.Length > 120 || message.Contains('\n')) return null;
        var known = names.Select(Read).Where(n => n is not null).Select(n => n!.Value).DistinctBy(n => (n.Name.ToUpperInvariant(), n.Kind)).ToList();
        if (known.Count == 0) return null;
        var code = Code.Match(message);
        foreach (var (kind, zh, en) in Kinds)
            foreach (var chinese in new[] { true, false })
            {
                if ((chinese ? zh : en).Match(message) is not { Success: true } m) continue;
                var number = Figure(m.Groups["n"].Value);
                var fits = known.Where(k => k.Kind == kind && (!code.Success || k.Code == Letters(code.Value)) && (number.Length == 0 || k.Number == number)).ToList();
                if (fits is not [var only] || other && only.Chinese == chinese) continue;
                // 「数据库原理期末考试」 stands there under just that name: it is not the "ABC123 final exam" beside it (12-25)
                if (other && names.Any(n => n.Length > m.Length && message.IndexOf(n, StringComparison.OrdinalIgnoreCase) is >= 0 and var at && at <= m.Index && at + n.Length >= m.Index + m.Length)) continue;
                // and with no course said, another final beside it is as good: neither is put in the place of the word
                if (other && !code.Success && names.Any(n => Read(n) is null && !GettingReady.IsMatch(n) && (zh.Match(n) is { Success: true } a ? a : en.Match(n)) is { Success: true } its && (number.Length == 0 || Figure(its.Groups["n"].Value) == number))) continue;
                var from = code.Success && code.Index + code.Length <= m.Index && Joins.IsMatch(message[(code.Index + code.Length)..m.Index]) ? code.Index : m.Index;
                return (only.Name, from, m.Index + m.Length);
            }

        return null;
    }

    /// <summary>What a name says, and the piece of it that says so: "ABC101 Midterm Exam" of "ABC101 Midterm Exam: venue and time".</summary>
    private static (string Name, string Kind, string Number, string Code, bool Chinese)? Read(string title)
    {
        // 「考试：ABC101 Midterm Exam: venue and time」 is what a mail about an exam puts down
        var name = Regex.Replace(Regex.Replace(title, @"\s+@\s.*$", string.Empty), @"^\s*(?:示例|sample|考试|测验|小测|作业|任务|会议|截止|exam|quiz|test|assignment|task|meeting|deadline|contoh|peperiksaan|kuiz|tugasan)\s*[:：]\s*", string.Empty, Loose);
        foreach (var (kind, zh, en) in Kinds)
            foreach (var chinese in new[] { true, false })
            {
                if ((chinese ? zh : en).Match(name) is not { Success: true } m) continue;
                var code = Code.Match(name);
                var rest = name[..m.Index] + " " + Tail.Replace(name[(m.Index + m.Length)..], string.Empty);
                if (Code.Match(rest) is { Success: true } inRest) rest = rest.Remove(inRest.Index, inRest.Length);
                if (!Filler.IsMatch(rest)) return null;
                var (from, to) = code.Success ? (Math.Min(code.Index, m.Index), Math.Max(code.Index + code.Length, m.Index + m.Length)) : (m.Index, m.Index + m.Length);
                return (name[from..to].Trim(), kind, Figure(m.Groups["n"].Value), Letters(code.Value), chinese);
            }

        return null;
    }

    private static string Figure(string n) => n.Length == 1 && "一二三四五六七八九".IndexOf(n[0]) is >= 0 and var at ? (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : n;
    private static string Letters(string code) => string.Concat(code.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
