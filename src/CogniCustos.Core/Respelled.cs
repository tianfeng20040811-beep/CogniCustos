using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, from harder conversations on real models ("mov the gruop meeting to tmr 4pm", "后天夏午两点"): typing mistakes in the words the calendar listens for, and in
/// the names that are there. Only small slips count: two letters changed places, one left out or typed twice, in a long word two of them; a word that is another real
/// word stays as it is ("sundae", "mourning"). What the student sees of their own words is still what they typed.
/// </summary>
internal static class Respelled
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["actly"] = "actually", ["til"] = "until", ["untill"] = "until", ["untl"] = "until", ["actualy"] = "actually", ["acctually"] = "actually", ["acutally"] = "actually", ["cuz"] = "because", ["coz"] = "because", ["bcos"] = "because", ["prob"] = "probably", ["probs"] = "probably", ["ltr"] = "later", ["ur"] = "your", ["rly"] = "really", ["assgn"] = "assignment", ["asgmt"] = "assignment", ["assgmt"] = "assignment",
        ["tmr"] = "tomorrow", ["tmrw"] = "tomorrow", ["tmrow"] = "tomorrow", ["tmmrw"] = "tomorrow", ["tomoro"] = "tomorrow", ["tdy"] = "today", ["tday"] = "today",
        ["tonite"] = "tonight", ["nite"] = "night", ["2nite"] = "tonight", ["tmro"] = "tomorrow", ["tomo"] = "tomorrow", ["mov"] = "move", ["moev"] = "move", ["mvoe"] = "move", ["chnage"] = "change", ["chagne"] = "change", ["cahnge"] = "change", ["chnge"] = "change",
        ["cancle"] = "cancel", ["canel"] = "cancel", ["cancell"] = "cancel", ["cnacel"] = "cancel", ["delte"] = "delete", ["delet"] = "delete", ["dleete"] = "delete",
        ["remid"] = "remind", ["remnd"] = "remind", ["metting"] = "meeting", ["mtg"] = "meeting", ["appt"] = "appointment", ["calender"] = "calendar",
        ["wat"] = "what", ["wht"] = "what", ["whta"] = "what", ["waht"] = "what", ["hwat"] = "what", ["wehn"] = "when", ["hwen"] = "when", ["whne"] = "when", ["whcih"] = "which", ["wich"] = "which", ["waht's"] = "what's", ["hvae"] = "have", ["dentsit"] = "dentist", ["wats"] = "what's", ["wen"] = "when", ["hav"] = "have", ["haev"] = "have", ["pls"] = "please", ["plz"] = "please", ["plss"] = "please", ["nxt"] = "next", ["abt"] = "about", ["submitt"] = "submit",
        ["wrth"] = "worth", ["woth"] = "worth", ["worht"] = "worth", ["mcuh"] = "much", ["muhc"] = "much", ["asignment"] = "assignment", ["assigment"] = "assignment", ["assignmet"] = "assignment", ["quizz"] = "quiz", ["qiuz"] = "quiz",
        ["wahts"] = "what's", ["whts"] = "what's", ["whtas"] = "what's", ["anytihng"] = "anything", ["anyting"] = "anything", ["anthing"] = "anything", ["beefore"] = "before", ["befor"] = "before", ["bfore"] = "before", ["b4"] = "before",
        ["insead"] = "instead", ["canecl"] = "cancel", ["cancle"] = "cancel", ["cacnel"] = "cancel", ["scracth"] = "scratch", ["scrtach"] = "scratch", ["dlete"] = "delete", ["deleet"] = "delete", ["whts"] = "whats", ["wats"] = "whats", ["thnig"] = "thing", ["rneame"] = "rename", ["ohter"] = "other", ["beteen"] = "between", ["betwen"] = "between", ["statrs"] = "starts", ["tdoay"] = "today", ["toady"] = "today", ["isntead"] = "instead", ["instaed"] = "instead", ["insted"] = "instead", ["aain"] = "again", ["agian"] = "again", ["agin"] = "again", ["sccrap"] = "scrap", ["scrp"] = "scrap", ["postopne"] = "postpone", ["tmorrow"] = "tomorrow", ["tommorow"] = "tomorrow", ["tomorow"] = "tomorrow", ["tommorrow"] = "tomorrow",
        ["thsi"] = "this", ["taht"] = "that", ["teh"] = "the", ["adn"] = "and", ["nad"] = "and", ["frm"] = "from", ["form"] = "form", ["untill"] = "until", ["untli"] = "until", ["evry"] = "every", ["evrey"] = "every", ["halp"] = "help", ["hlep"] = "help", ["cna"] = "can", ["yuo"] = "you", ["becuase"] = "because", ["becasue"] = "because", ["shoudl"] = "should", ["coudl"] = "could", ["woudl"] = "would",
        ["midtrem"] = "midterm", ["mideterm"] = "midterm", ["fianl"] = "final", ["finla"] = "final", ["exma"] = "exam", ["projcet"] = "project", ["percantage"] = "percentage", ["precentage"] = "percentage",
    };

    private static readonly string[] Listened =
    [
        "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "tomorrow", "tonight", "morning", "afternoon", "evening", "meeting", "appointment",
        "assignment", "presentation", "reschedule", "schedule", "postpone", "tutorial", "lecture", "deadline", "calendar", "homework", "interview", "report", "submit", "project",
    ];

    // one slip away from a word above, and a word of its own
    private static readonly HashSet<string> Real = new(StringComparer.OrdinalIgnoreCase)
        { "tutoring", "homeward", "sundae", "frida", "mourning", "preservation", "alignment", "housework", "deadlift", "deadlier", "diner", "later", "latter", "quite", "quiet", "trail", "trial", "angel", "angle", "dairy", "diary", "desert", "dessert" };

    private static readonly Regex Word = new(@"(?<![\w@/.\\'’-])[A-Za-z]{3,}(?![\w@/\\-]|\.\w)", RegexOptions.CultureInvariant);

    private static readonly (Regex Typed, string Meant)[] Chinese =
    [
        (new("夏午|下舞(?![台步会池厅])", RegexOptions.CultureInvariant), "下午"),
        (new(@"(?<![一二两三四五六七八九十几\d])名天(?![才文使主津气])|明田(?=[上下早晚中\d一二三四五六七八九十])", RegexOptions.CultureInvariant), "明天"),
        (new(@"[后候]田(?=[上下早晚中\d一二三四五六七八九十])", RegexOptions.CultureInvariant), "后天"),
        (new(@"晚伤(?=\s*[\d一二三四五六七八九十])", RegexOptions.CultureInvariant), "晚上"),
        (new(@"早[尚伤](?=\s*[\d一二三四五六七八九十])", RegexOptions.CultureInvariant), "早上"),
        (new("平实(?=成绩|作业|分|占)", RegexOptions.CultureInvariant), "平时"), (new("[期其][未沫莫](?=考|占|成绩|论文|作业|报告|多少|几|的|是|在|呢|$)|其末(?=考|占|成绩|论文|作业|报告|多少|几|的|是|在|呢|$)", RegexOptions.CultureInvariant), "期末"), (new("[期其][种忠钟](?=考|占|成绩|多少|几|的|是|在|呢|$)", RegexOptions.CultureInvariant), "期中"), (new("(?<=[占有是要得])多小(?=[分时天]|[？?]|$)", RegexOptions.CultureInvariant), "多少"), (new("截[至只](?=日期|时间)", RegexOptions.CultureInvariant), "截止"), (new("其中考试", RegexOptions.CultureInvariant), "期中考试"),
        (new("小侧(?=[一二三四五六\\d占多几])", RegexOptions.CultureInvariant), "小测"), (new("作页|做业", RegexOptions.CultureInvariant), "作业"), (new("(?<=[占是算])多[少小]芬", RegexOptions.CultureInvariant), "多少分"),
        (new(@"星[其棋](?=[一二三四五六日天])", RegexOptions.CultureInvariant), "星期"),
    ];

    // "hw" is homework in "hw 2" and how in "hw much"
    private static readonly Regex HowSlip = new(@"\bhw(?=\s+(?:much|many|do|does|is|are|long|to)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The sentence with its slips put right; the same string when there are none.</summary>
    /// <param name="names">What stands in the calendar, the tasks and To confirm.</param>
    public static string Of(string message, IReadOnlyList<string> names)
    {
        if (message.Length > 200 || message.Contains('\n')) return message;
        foreach (var (typed, meant) in Chinese) message = typed.Replace(message, meant);
        var parts = names.SelectMany(n => Regex.Matches(n, "[A-Za-z]{5,}").Select(m => m.Value.ToLowerInvariant())).Distinct().ToList();
        message = HowSlip.Replace(message, "how");
        return Word.Replace(message, m =>
        {
            var said = m.Value.ToLowerInvariant();
            if (Real.Contains(said) || CommonWords.All.Contains(said)) return m.Value;
            var meant = Known.GetValueOrDefault(said);
            if (meant is null && !Listened.Contains(said) && !parts.Contains(said))
                meant = Listened.FirstOrDefault(w => Slip(said, w, w.Length >= 8 ? 2 : 1)) ?? parts.FirstOrDefault(w => Slip(said, w, 1));
            return meant is null ? m.Value : char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(meant[0]) + meant[1..] : meant;
        });
    }

    /// <summary>The typed word is the other with <paramref name="most"/> slips at most.</summary>
    internal static bool Slip(string typed, string word, int most)
    {
        // "meetings", "lecturer" and "lecture" are words of their own
        if (typed.Length < 4 || Math.Abs(typed.Length - word.Length) > most || typed.StartsWith(word, StringComparison.Ordinal) || word.StartsWith(typed, StringComparison.Ordinal) && word.Length - typed.Length > 1) return false;
        if (word.StartsWith(typed, StringComparison.Ordinal) && word[^1] is 's' or 'r' or 'd') return false;
        if (typed[0] != word[0] && !(typed[0] == word[1] && typed[1] == word[0])) return false;
        if (Swapped(typed, word) || LeftOut(typed, word) || Doubled(typed, word)) return true;
        return word.Length >= 8 && Distance(typed, word) <= most;
    }

    private static bool Swapped(string typed, string word)
    {
        if (typed.Length != word.Length) return false;
        var at = Enumerable.Range(0, word.Length).FirstOrDefault(i => typed[i] != word[i], -1);
        return at >= 0 && at + 1 < word.Length && typed[at] == word[at + 1] && typed[at + 1] == word[at] && typed[(at + 2)..] == word[(at + 2)..];
    }

    private static bool LeftOut(string typed, string word) => typed.Length == word.Length - 1 && Enumerable.Range(0, word.Length).Any(i => word.Remove(i, 1) == typed);

    private static bool Doubled(string typed, string word) => typed.Length == word.Length + 1 && Enumerable.Range(1, typed.Length - 1).Any(i => typed[i] == typed[i - 1] && typed.Remove(i, 1) == word);

    /// <summary>Letters added, left out, changed, or two neighbours changed places.</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }

        return d[a.Length, b.Length];
    }
}
