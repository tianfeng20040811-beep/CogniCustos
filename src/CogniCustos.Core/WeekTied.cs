using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: advice of a model that ties a topic to a week the plan does not have it in (「第 14 周的事务和 SQL 连接」, with the joins in week 5). The advice stands; the week goes.
/// </summary>
public static class WeekTied
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex
        RowsEn = new(@"\b(?:week|wk)\s*(?<n>\d{1,2})\b(?<t>.*?)(?=\b(?:week|wk)\s*\d|\n|$)", Loose),
        RowsZh = new(@"第\s*(?<n>\d{1,2})\s*周(?<t>.*?)(?=第\s*\d{1,2}\s*周|\n|$)", RegexOptions.CultureInvariant),
        SaidEn = new(@"(?<!\b(?:before|by|until|till|after|since)\s+)(?<lead>\s*\(\s*|\s+(?:from|in|of|during|for|covered\s+in|taught\s+in)\s+)?\bWeek\s*(?<n>\d{1,2})\b(?:['’]s)?(?<end>\s*\))?", Loose),
        SaidZh = new(@"(?:在|是)?第\s*(?<n>\d{1,2})\s*周(?!之?前|以前|之?后|以后|考|小测|测|开始)(?:里|中)?(?:讲|学|上)?(?:的|要)?", RegexOptions.CultureInvariant),
        Words = new(@"[A-Za-z]{3,}|[\u4e00-\u9fff]{2,}", RegexOptions.CultureInvariant),
        Dull = new(@"^(?:weeks?|quiz(?:zes)?|tests?|exams?|finals?|mid|term|midterm|assignments?|due|lectures?|tutorials?|labs?|the|and|for|with|part|introduction|intro|revision|review|chapters?|topics?|小测.?|测验.?|期中.*|期末.*|考试|作业.*|截止|提交|复习|简介|导论|介绍|第.*|实验.?)$", Loose),
        Pieces = new(@"(?<=[。！？!?；;])|(?<=[.])(?=\s|$)|(?<=\n)", RegexOptions.CultureInvariant);

    private const string PartEn = @"(?:(?<final>finals?(?!\s+(?:project|report|presentation|year|grade|mark|week|lecture|submission|part))(?:\s+exam(?:ination)?)?)|(?<mid>mid[-\s]?terms?(?:\s+(?:test|exam(?:ination)?))?)|(?<quiz>quiz)\s*(?<no>\d)|(?<test>(?<!term\s)test)\s*(?<no>\d)|(?<work>assignment)(?:\s*(?<no>\d))?)";
    private const string PartZh = @"(?:(?<final>期末(?!报告|项目|作业|论文|展示)(?:考试?)?)|(?<mid>期中(?!报告|项目|作业)(?:考试?|测验)?)|(?<quiz>小测|测验)\s*(?<no>[一二三四五六\d])|(?<work>作业)(?<no>[一二三四五六\d])?)";

    private static readonly Regex
        PartsEn = new(@"\b" + PartEn + @"\b", Loose),
        PartsZh = new(PartZh, RegexOptions.CultureInvariant),
        SaysEn = new(@"(?<lead>\b(?:the|your|its)\s+)?\b(?<part>" + PartEn + @")\b(?<gap>\s*(?<open>\(\s*)?(?:\d{1,3}\s*%\s*[,;]?\s*)?\)?\s*[:–-]?\s*(?:,?\s*(?:which\s+)?(?:is|are|will\s+be|takes?\s+place|comes?|happens?|falls?|held|scheduled|due)\b(?:\s+(?:held|scheduled|due|set|planned|only|also|at\s+the\s+end\s+of))*)?\s*(?:,?\s*(?:and\s+)?(?:in|on|during|at|for|by)\s+)?)\bWeek\s*(?<n>\d{1,2})\b(?!\s*[-–]\s*\d)(?<close>\s*\))?", Loose),
        IsEn = new(@"\bWeek\s*(?<n>\d{1,2})\b\s*(?:\(|:|[–-]|\bis\b|\bhas\b|\bholds\b|\bbrings\b)\s*(?:the\s+)?(?<part>" + PartEn + @")\b", Loose),
        SaysZh = new(@"(?<part>" + PartZh + @")(?:[（(]\s*\d{1,3}\s*%\s*[)）])?(?:也|都)?(?:是|在|会|安排|定|举行|进行|，|,)*(?:在|于)?\s*第\s*(?<n>\d{1,2})\s*周(?!之?前|以前|之?后|以后)", RegexOptions.CultureInvariant),
        IsZh = new(@"第\s*(?<n>\d{1,2})\s*周(?:也|就)?(?:是|有|要?考|举行|进行|：|:)\s*(?<part>" + PartZh + @")", RegexOptions.CultureInvariant);

    private static string PartOf(Match m) => m.Groups["final"].Success ? "final" : m.Groups["mid"].Success ? "mid"
        : (m.Groups["quiz"].Success ? "quiz" : m.Groups["test"].Success ? "test" : "work") + (m.Groups["no"].Success ? "一二三四五六".IndexOf(m.Groups["no"].Value, StringComparison.Ordinal) is >= 0 and var at ? (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : m.Groups["no"].Value : string.Empty);

    /// <summary>
    /// 12-26: a part of the course told in a week the plan does not have it in ("the Final exam is held in Week 14", where only Quiz 2 stands). The week of the plan is put in its
    /// place; when no row of the plan names the part, that is said. A model never settles when an exam is.
    /// </summary>
    public static string PartsRight(string text, string facts)
    {
        var rowsZh = facts.Any(SearchTerms.IsCjk);
        var rows = (rowsZh ? RowsZh : RowsEn).Matches(facts).Select(m => (Week: int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture), Parts: (rowsZh ? PartsZh : PartsEn).Matches(m.Groups["t"].Value).Select(PartOf).ToList())).ToList();
        if (rows.Select(x => x.Week).Distinct().Count() < 2 || !rows.Any(x => x.Parts.Count > 0)) return text;
        var zh = text.Any(SearchTerms.IsCjk);
        foreach (var form in zh ? new[] { SaysZh, IsZh } : new[] { SaysEn, IsEn })
            text = form.Replace(text, m =>
            {
                var (part, week) = (PartOf(m), int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture));
                var its = rows.Where(x => x.Parts.Contains(part)).Select(x => x.Week).Distinct().ToList();
                // "assignment" alone where the plan numbers them: any of them
                if (part == "work" && its.Count == 0) its = rows.Where(x => x.Parts.Any(p => p.StartsWith("work", StringComparison.Ordinal))).Select(x => x.Week).Distinct().ToList();
                if (its.Contains(week) || its.Count > 1) return m.Value;
                if (its.Count == 1) return m.Value.Remove(m.Groups["n"].Index - m.Index, m.Groups["n"].Length).Insert(m.Groups["n"].Index - m.Index, its[0].ToString(System.Globalization.CultureInfo.InvariantCulture));
                var name = m.Groups["part"].Value;
                if (zh) return $"计划里没写{name}在哪一周";
                return m.Groups["open"].Success ? $"{m.Groups["lead"].Value}{name} (no week given)" : $"{(m.Groups["lead"] is { Length: > 0 } lead && char.IsUpper(lead.Value[0]) ? "The" : "the")} plan gives no week for the {name}";
            });
        return text;
    }

    /// <param name="facts">What the model was given: the rows of the course plans stand in it.</param>
    public static string Without(string text, string facts)
    {
        text = PartsRight(text, facts);
        var chinese = facts.Any(SearchTerms.IsCjk) && text.Any(SearchTerms.IsCjk);
        var rows = (chinese ? RowsZh : RowsEn).Matches(facts).Select(m => (Week: int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture), Text: m.Groups["t"].Value)).ToList();
        if (rows.Select(r => r.Week).Distinct().Count() < 2) return text;
        var said = chinese ? SaidZh : SaidEn;
        var kept = new List<string>();
        foreach (var piece in Pieces.Split(text))
        {
            var weeks = said.Matches(piece);
            if (weeks.Count != 1 || int.Parse(weeks[0].Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture) is var week && !rows.Any(r => r.Week == week)) { kept.Add(piece); continue; }
            var its = string.Concat(rows.Where(r => r.Week == week).Select(r => r.Text + " "));
            var wrong = rows.Where(r => r.Week != week).SelectMany(r => Words.Matches(r.Text).Select(m => m.Value)).Where(w => !Dull.IsMatch(w) && !its.Contains(w, StringComparison.OrdinalIgnoreCase))
                .Any(w => w.Any(SearchTerms.IsCjk) ? piece.Contains(w, StringComparison.Ordinal) : Regex.IsMatch(piece, $@"(?<![A-Za-z]){Regex.Escape(w)}(?![A-Za-z])", Loose));
            if (!wrong) { kept.Add(piece); continue; }
            var at = weeks[0];
            // "Week 14 covers the joins.": without its week the sentence says nothing
            if (!chinese && piece[..at.Index].Trim().Length == 0) continue;
            kept.Add(Regex.Replace(piece.Remove(at.Index, at.Length).Insert(at.Index, chinese || at.Index + at.Length >= piece.Length || char.IsPunctuation(piece[at.Index + at.Length]) ? string.Empty : " "), "[ ]{2,}", " "));
        }

        var whole = string.Concat(kept).Trim();
        return whole.Length == 0 ? text : whole;
    }
}
