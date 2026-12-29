using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// C27 (the real 1.5B, 12-24): 「关系模型是第几周讲的」 was answered 「第3周」 from a page that says 「第 2 周：关系模型。第 3 周：范式。」. The plan's own line has the
/// answer, so the program reads it out, with the line. A pure function over the passages found: anything that is not plain is left to the model.
/// </summary>
public static class WeekAsked
{
    /// <summary>One line of a plan that gives the week of a thing. <paramref name="Until"/> is the last week of "weeks 3 to 5".</summary>
    public sealed record Line(int Week, int? Until, string Text, KnowledgeHit Hit);

    private const int MostLines = 3;
    private const int LongestLine = 120;
    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Which = @"(?:第几个?(?:教学)?(?:周|星期)|哪一?个?(?:教学)?(?:周|星期))";
    private const string Taught = @"(?:才|就|会|要|开始|正式)*(?:讲|上|学|教|说|考|交|截止|做|开始|进行|安排|有)(?:到|完)?";

    private static readonly Regex[] Asked =
    [
        // 「关系模型是第几周讲的」, 「作业一第几周交」, 「Test 1 在第几周」
        new($@"^(?<t>.{{1,40}}?)\s*(?:是|会?在|安排在|放在|排在)?\s*(?:课程(?:安排|计划)?(?:里|上)?)?{Which}(?:里|的时候)?(?:{Taught})?(?:的|了|呢|啊|呀)*\s*$", Plain),
        // 「第几周讲关系模型」, 「哪一周考 Test 1」
        new($@"^{Which}(?:里|的时候)?(?:我们|老师)?{Taught}\s*(?<t>.{{1,40}}?)(?:的|了|呢|啊|呀)*\s*$", Plain),
        // "which week covers normal forms", "what week is Test 1", "which week is the group presentation in"
        new(@"^(?:in |during )?(?:which|what) week (?:covers|has|is|are|was|teaches|for)\s+(?<t>.{2,60}?)(?:\s+(?:in|on|taught|covered|due|held|scheduled)(?:\s+(?:in|on))?)?\s*$", Plain),
        // "in which week do we cover joins", "what week will the lecturer teach use cases"
        new(@"^(?:in |during )?(?:which|what) week (?:do|does|did|will|are|is)\s+(?:we|the course|the class|the lecturer|they|it)\s+(?:be\s+)?(?:cover|do|learn|study|start|teach|have|covering|doing|learning|studying|having)\s+(?<t>.{2,60}?)(?:\s+in)?\s*$", Plain),
        // "normal forms is in which week", "Test 1 is which week"
        new(@"^(?<t>.{2,60}?)\s+(?:is|are|was)\s+(?:covered |taught |due |held )?(?:in |on )?(?:which|what) week\s*$", Plain),
    ];

    private static readonly Regex Lead = new(@"^(?:请问|想问一?下|那|那么|我们|老师|这门课|这学期|课上|课程里|and|so|please|tell me)\s*[，,]?\s*", Plain);
    private static readonly Regex Course = new(@"(?<![A-Za-z])[A-Za-z]{2,4}\s?\d{3,4}[A-Za-z]?(?![A-Za-z0-9])", Plain);
    private static readonly Regex NoThing = new(@"^(?:这|本|上|下|今|现在|今天|今年|这学期|它|他|那个?|这个?|now|today|it|this|that|this week|next week|the (?:lecture|class))\s*(?:周|星期|天)?$", Plain);

    /// <summary>What the student asks the week of; null when the sentence asks no such thing.</summary>
    public static string? Topic(string? message)
    {
        var said = (message ?? string.Empty).Trim().TrimEnd('?', '？', '。', '.', '!', '！', '~', ' ');
        if (said.Length is < 5 or > 90 || said.Contains('\n')) return null;
        said = Lead.Replace(said, string.Empty);
        foreach (var form in Asked)
        {
            if (form.Match(said) is not { Success: true } m) continue;
            var topic = Course.Replace(m.Groups["t"].Value, " ");
            topic = Regex.Replace(topic, @"^\s*(?:的|里的?|'s\b|(?:the|an?)\b)\s*|\s*(?:[这那]?一?[章讲节]|[这那]个?部分|是)\s*$", " ", Plain).Trim(' ', '，', ',', '「', '」', '"', '“', '”');
            return topic.Length >= 2 && !NoThing.IsMatch(topic) ? topic : null;
        }

        return null;
    }

    private const string Number = @"(?:\d{1,2}|[一二三四五六七八九十]{1,3})";
    private static readonly string LabelForm =
        $@"第\s*(?<n>{Number})\s*(?:(?:[-–—~～到至、,，和]|周\s*(?:[-–—~～到至和]))\s*第?\s*(?<u>{Number})\s*)?(?:教学)?周|\b(?:weeks?|wks?\.?|minggu)\s*(?<n>\d{{1,2}})(?:\s*(?:[-–—~,/]|to|and|&|hingga)\s*(?<u>\d{{1,2}})(?!\d|\s*(?:[%％]|marks?\b|points?\b|[ap]\.?m\b|[:./]\d|(?:st|nd|rd|th)\b|(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)[a-z]*\b)))?\b";
    private static readonly Regex Label = new(LabelForm, Plain);

    private static readonly Regex[] ContentAsked =
    [
        // 「数据库原理第二周讲什么」, 「第 5 周的内容是什么」, 「第八周有什么」
        new($@"第\s*(?<n>{Number})\s*个?(?:教学)?(?:周|星期)\s*(?:的|里|那周)*\s*(?:课|上课)?\s*(?:我们|老师|大概|主要|具体|都|会|要|是|该)*(?:讲|上|学|教|说|考|交|做|涉及|包括|有|(?<=[周期]\s*(?:那周)?)是)(?:到|的是|的|些|了)*\s*(?:什么|啥|哪些|哪个)(?:内容|主题|章节|东西|知识点|作业|课)?(?:的|了|呢|啊|呀)*$", Plain),
        new($@"第\s*(?<n>{Number})\s*个?(?:教学)?(?:周|星期)\s*(?:的|讲的|上的|学的)?(?:内容|主题|课|课题)(?:是|有)?(?:什么|啥|哪些)(?:呢|啊|呀)*$", Plain),
        // "what do we cover in week 2 of the database course", "what is week 3 about", "which topics are in week 5", "what's due in week 6 of ABC221"
        new(@"^(?:what|which\s+(?:topics?|chapters?|parts?))\b(?!\s+week)(?!.*\b(?:i|my)\b)(?=.*\b(?:cover\w*|learn\w*|study|studied|do|does|teach\w*|taught|about|topics?|content|chapters?|in|due|happens|on)\b).*\bweek\s*(?<n>\d{1,2})\b(?:\s+(?:about|cover(?:s|ing|ed)?|on|(?:of|in|for)\s+.{2,50}))?$", Plain),
    ];

    /// <summary>
    /// The week whose content is asked for (E58, 12-24): "What do we cover in week 2 of the database course?" of a plan that says 「第 2 周：关系模型」 was answered "the relationship
    /// model" by the 3B, and with four topics of its own by the 1.5B. Null when the sentence asks no such thing.
    /// </summary>
    public static int? WeekOf(string? message)
    {
        var said = Lead.Replace((message ?? string.Empty).Trim().TrimEnd('?', '？', '。', '.', '!', '！', '~', ' '), string.Empty);
        if (said.Length is < 5 or > 90 || said.Contains('\n')) return null;
        return ContentAsked.Select(f => f.Match(said)).FirstOrDefault(m => m.Success) is { } m && Read(m.Groups["n"].Value) is { } n && n is >= 1 and <= 30 ? n : null;
    }

    /// <summary>
    /// "那第三周呢", "第三周讲什么", "and week 3?" after a question about another week: the question before with this week in it, so that the course named there still counts (12-24).
    /// Null when the question before asked no such thing, or when these words name more than a week.
    /// </summary>
    public static string? GoesOn(string? before, string? message)
    {
        if (before is null || WeekOf(before) is null || (message ?? string.Empty).Trim() is not { Length: > 0 and <= 60 } said) return null;
        var labels = Label.Matches(said);
        if (labels.Count != 1 || labels[0].Groups["u"].Success || Read(labels[0].Groups["n"].Value) is not (>= 1 and <= 30 and var week)) return null;
        if (OnlyAsks.Replace(Label.Replace(said, " "), string.Empty).Length > 0) return null;
        return Label.Replace(before, m => m.Value.Any(c => c > 0x2e7f) ? $"第{week}周" : $"week {week}", 1);
    }

    private static readonly Regex OnlyAsks = new(
        @"[\s\p{P}\p{S}]+|(?:那么?|请问|再|然后|接着|又|到|的|是|有|呢|啊|呀|讲|上|学|教|课|内容|主题|什么|啥|哪些|我们|老师|了|怎么样)|\b(?:and|then|so|what|which|about|how|do|does|we|the|cover(?:s|ed)?|learn|study|in|for|on|is|s|topics?|lecture|class)\b", Plain);

    /// <summary>The plan's rows and sentences for that week; empty when there are none, or too many to be an answer.</summary>
    public static IReadOnlyList<Line> In(int week, IReadOnlyList<KnowledgeHit> passages)
    {
        var lines = new List<Line>();
        foreach (var hit in passages)
            foreach (var piece in Pieces(hit.Text ?? hit.Snippet))
            {
                var labels = Label.Matches(Itself(piece));
                if (labels.Count != 1 || Read(labels[0].Groups["n"].Value) is not { } from) continue;
                var until = labels[0].Groups["u"].Success ? Read(labels[0].Groups["u"].Value) : null;
                if (from != week && !(until is { } u && from < week && week <= u) || Label.Replace(piece, string.Empty).Count(char.IsLetter) < 2) continue;
                if (lines.All(l => l.Text != piece)) lines.Add(new Line(from, until, piece, hit));
            }

        // a row with a second week in it was passed over, and then the plan "had nothing" for a week that stands there
        if (lines.Count == 0)
            foreach (var hit in passages)
                foreach (var piece in Pieces(hit.Text ?? hit.Snippet))
                    if (piece.Length <= LongestLine * 2 && Label.Matches(InBrackets.Replace(piece, " ")) is var its9 && (its9.Count > 0 ? its9 : Label.Matches(piece)).Any(m => Read(m.Groups["n"].Value) == week) && OfItself(piece).Count(char.IsLetter) >= 2 && lines.All(l => l.Text != piece)) lines.Add(new Line(week, null, piece, hit));
        return lines.Count <= MostLines && lines.Select(l => l.Hit.DocumentId).Distinct().Count() <= 1 ? lines : [];
    }

    // 「第8周 期中考试（第1至7周）」 is the row of week eight, and says nothing on week one (12-28)
    private static readonly Regex InBrackets = new(@"[（(][^）)]*[）)]", Plain);

    /// <summary>What the plan says about a week, in its own words.</summary>
    public static string Contents(int week, IReadOnlyList<Line> lines) => lines is [var one]
        ? PromptLanguage.A($"第 {week} 周，资料里写的是「{Shown(one.Text)}」。", $"For week {week} the material says: \"{Shown(one.Text)}\".", $"Untuk minggu {week}, bahan menyatakan: \"{Shown(one.Text)}\".")
        : PromptLanguage.A($"第 {week} 周，资料里写到 {lines.Count} 处：", $"For week {week} the material says:", $"Untuk minggu {week}, bahan menyatakan:")
          + string.Concat(lines.Select(l => PromptLanguage.A($"\n- 「{Shown(l.Text)}」", $"\n- \"{Shown(l.Text)}\"")));

    /// <summary>The lines of the passages that name the thing and its week; empty when none is plain, or when there are too many to be an answer.</summary>
    public static IReadOnlyList<Line> Find(string topic, IReadOnlyList<KnowledgeHit> hits)
    {
        if (Lines(topic, hits) is { Count: > 0 } plain) return plain;
        // 「SQL join 第几周讲」 of a plan that says 「第5周 SQL 连接」: the English word both share, when only one Chinese line has it (12-28)
        if (Regex.Matches(topic, "[A-Za-z][A-Za-z+#-]{2,}").Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 1 } words9)
            foreach (var word9 in words9)
                if (Lines(word9, hits).Where(l => l.Text.Any(SearchTerms.IsCjk)).ToList() is [var one9]) return [one9];
        // 12-24: 「数据库原理的小测是哪一周」 of a plan that says 「数据库原理 …… 期中小测在第 8 周」. The 3B said week 2, the 1.5B week 3
        if (topic.LastIndexOf('的') is not (> 1 and var cut) || topic.Length - cut < 3) return [];
        var (course, thing) = (topic[..cut].Trim(), topic[(cut + 1)..].Trim());
        static string Tight(string? s) => Regex.Replace(s ?? string.Empty, @"\s+", string.Empty).ToLowerInvariant();
        var its = hits.Where(h => hits.Any(o => o.DocumentId == h.DocumentId && o.Source == h.Source && Tight(o.Source + o.Text + o.Snippet).Contains(Tight(course), StringComparison.Ordinal))).ToList();
        return its.Count == 0 ? [] : Lines(thing, its);
    }

    private static IReadOnlyList<Line> Lines(string topic, IReadOnlyList<KnowledgeHit> hits)
    {
        var lines = new List<Line>();
        foreach (var hit in hits)
            foreach (var piece in Pieces(hit.Text ?? hit.Snippet))
            {
                var labels = Label.Matches(Itself(piece));
                if (labels.Count != 1 || !Names(OfItself(piece), topic) || Read(labels[0].Groups["n"].Value) is not { } week) continue;
                var until = labels[0].Groups["u"].Success ? Read(labels[0].Groups["u"].Value) : null;
                if (week is < 1 or > 30 || until is { } u && (u <= week || u > 30)) continue;
                if (lines.All(l => l.Week != week || l.Hit.DocumentId != hit.DocumentId || l.Hit.Source != hit.Source)) lines.Add(new Line(week, until, piece, hit));
            }

        return lines.Count <= MostLines ? lines : [];
    }

    /// <summary>
    /// The rows and the sentences of a passage, each with the week it gives. A week at the start of a row or a sentence opens a row that goes to the next
    /// such week or to the end of its sentence; a sentence with one week anywhere in it stands for itself.
    /// </summary>
    public static IReadOnlyList<string> Pieces(string? text)
    {
        // a PDF breaks its lines anywhere, "第 1\n周" too: the break goes where the two halves are one label
        var t = RowsWhole(Regex.Replace(Labelled(text), @"(第\s*\d{0,2}|\bweek)\s*\n\s*(?=\d{0,2}\s*(?:周|\d))", "$1 ", Plain));
        var found = new List<string>();
        foreach (var sentence in Regex.Split(t, @"(?<=[。！？；;])\s*|(?<=[.!?])\s+(?=[A-Z第])|\n\s*\n"))
        {
            if (sentence.Trim().Length == 0) continue;
            var labels = Label.Matches(sentence);
            if (labels.Count == 0) continue;
            var opens = labels.Where(m => sentence[..m.Index].TrimEnd(' ', '\t') is { } before && (before.Length == 0 || before[^1] is '\n' or '|' or '•' or '-') && (!GoesOver.IsMatch(before.TrimEnd()) || Row(before.TrimEnd().Split('\n')[^1].Trim()))).ToList();
            if (opens.Count == 0) { found.AddRange(Rows(sentence)); continue; }   // "Test 1 (15%) is in week 9."
            if (opens[0].Index > 0) found.AddRange(Rows(sentence[..opens[0].Index]));
            var cells = int.MaxValue;   // the fewest lines a row before the last one has
            for (var i = 0; i < opens.Count; i++)
            {
                var part = sentence[opens[i].Index..(i + 1 < opens.Count ? opens[i + 1].Index : sentence.Length)];
                // the table stops at its last row, and what stands under it is not of that week; so does the one row of a short plan with the shares under it ("Week 5 … 小测一", then "成绩构成", "40% 期末考试")
                var end = i == opens.Count - 1 && (i > 0 || part.IndexOf('\n') is > 0 and var under && Regex.IsMatch(part[under..], @"\d\s*[%％]")) ? RowEnd(part, cells) : part.Length;
                cells = Math.Min(cells, part.Split('\n').Count(l => l.Trim().Length > 0));
                found.AddRange(Rows(part[..end]));
                if (end < part.Length) found.AddRange(Rows(part[end..]));
            }
        }

        return found.Select(p => EndsBack(p)).Where(p => p.Length is > 3 and <= LongestLine * 2).ToList();
    }

    private const string Ends = "。！？；;", Hidden = "\ue001\ue002\ue003\ue004\ue005";

    /// <summary>
    /// "Week 5: Relations. Assignment 1 due Friday.": two sentences and one row of the schedule. Cut at the first one, the assignment had no week (12-25). The ends inside such a row are hidden
    /// while the page is cut, unless another week stands behind them.
    /// </summary>
    private static string RowsWhole(string text)
    {
        var lines = text.Split('\n');
        if (lines.Count(l => OpensWithWeek(l.Trim())) < 2) return text;
        for (var i = 0; i < lines.Length; i++)
            if (OpensWithWeek(lines[i].Trim()) && Label.Matches(Itself(lines[i])).Count == 1)
                lines[i] = Regex.Replace(Regex.Replace(lines[i], @"(?<=[.!?])[ \t]+(?=\S)", "\ue000"), "[。！？；;](?=\\s*\\S)", m => Hidden[Ends.IndexOf(m.Value[0])].ToString());
        return string.Join('\n', lines);
    }

    private static string EndsBack(string piece) => piece.IndexOfAny(['\ue000', '\ue001', '\ue002', '\ue003', '\ue004', '\ue005']) < 0 ? piece
        : string.Concat(piece.Select(c => c == '\ue000' ? ' ' : Hidden.IndexOf(c) is >= 0 and var at ? Ends[at] : c));

    // "1 / 2", "Page 1 of 2" at the foot of a page
    private static readonly Regex PageNumber = new(@"^[ \t]*(?:page[ \t]*)?\d{1,3}[ \t]*(?:/|of)[ \t]*\d{1,3}[ \t]*$", Plain | RegexOptions.Multiline);

    // a line that the next one goes on with
    private static readonly Regex GoesOver = new(@"(?:[,，、;；(（]|\b(?:and|or|the|an?|in|on|of|is|are|to|by|for|from|with|until|due|before|after|at)|[和与跟及在于到是或])$", Plain);

    // the weeks a test is about are not the week it is in: "Test 1 in Week 9, covers Weeks 1-7"
    private static readonly Regex About = new(@"(?:\bcover(?:s|ing|ed)?|\bscope|\bincludes?|\bmerangkumi|\bmeliputi|\bskop|范围|覆盖|涵盖|包括|包含|(?<=\s|[，,])考)[ \t]*(?:[:：是为][ \t]*)?(?:the[ \t]+)?(?:" + LabelForm + ")", Plain);

    private static string Labelled(string? text) => WithLabels(PageNumber.Replace((text ?? string.Empty).Replace("\r", string.Empty), string.Empty));

    /// <summary>A row without the weeks that something in it is about.</summary>
    internal static string Itself(string piece) => TestWeeks.Replace(About.Replace(piece, " "), " ");

    // "Test 2 (Weeks 7-11)" is what the test is about, "Test 1 (Week 9)" is when it is
    private static readonly Regex TestWeeks = new(@"(?<=(?:\b(?:tests?|exams?|examination|quiz|mid-?terms?|finals?)|考试|测验|小测|测试|期中|期末)[^()（）\n]{0,14})[(（][ \t]*(?:" + LabelForm.Replace("(?<u>", "(?<v>") + @")(?:\s*(?:only|的?内容))?[ \t]*[)）]", Plain);

    /// <summary>What a row says besides its week.</summary>
    internal static string OfItself(string piece) => Label.Replace(Itself(piece), " ");

    internal static bool OpensWithWeek(string piece) => Label.Match(piece) is { Success: true, Index: 0 };

    /// <summary>"covers Weeks 1-7", 「范围：第1-6周」: the weeks a line says something is about.</summary>
    internal static (int From, int To, string Words)? AboutWeeks(string line)
    {
        if ((About.Match(line) is { Success: true } said ? said : TestWeeks.Match(line)) is not { Success: true } m || !About.IsMatch(line) && !m.Groups["v"].Success || Label.Match(m.Value) is not { Success: true } weeks || Read(weeks.Groups["n"].Value) is not { } from) return null;
        var to = weeks.Groups["u"].Success && Read(weeks.Groups["u"].Value) is { } u && u > from ? u : from;
        return (from, to, weeks.Value.Trim());
    }

    /// <summary>Every row of a plan that has one week of its own.</summary>
    internal static IReadOnlyList<Line> RowsOf(IReadOnlyList<KnowledgeHit> pages)
    {
        var rows = new List<Line>();
        foreach (var hit in pages)
            foreach (var piece in Pieces(hit.Text ?? hit.Snippet))
            {
                if (Label.Matches(Itself(piece)) is not [var label] || Read(label.Groups["n"].Value) is not (>= 1 and <= 30 and var week) || OfItself(piece) is var itself && itself.Count(char.IsLetter) < 2 && !itself.Any(SearchTerms.IsCjk)) continue;   // 「第9周 图」
                var until = label.Groups["u"].Success && Read(label.Groups["u"].Value) is { } u && u > week && u <= 30 ? u : (int?)null;
                if (rows.All(r => r.Text != piece || r.Hit.DocumentId != hit.DocumentId)) rows.Add(new Line(week, until, piece, hit));
            }

        return rows;
    }

    /// <summary>The lines of a page as they are read: a line that goes on in the next one is one line, and a line with several sentences several.</summary>
    internal static IReadOnlyList<string> Lines(KnowledgeHit hit)
    {
        var joined = new List<string>();
        foreach (var line in Labelled(hit.Text ?? hit.Snippet).Split('\n').Select(l => l.Trim()))
            if (joined.Count > 0 && joined[^1].Length > 0 && line.Length > 0 && Continues(joined[^1], line)) joined[^1] += (joined[^1][^1] > 0x2e7f && line[0] > 0x2e7f ? string.Empty : " ") + line;
            else joined.Add(line);
        return joined.SelectMany(l => Regex.Split(l, @"(?<=[。！？；])\s*|(?<=[.!?;])\s+(?=[A-Z第])")).Select(OneLine).Where(l => l.Length is > 3 and <= LongestLine * 2).ToList();
    }

    // "Week 6 … Assignment 1 due" and "Week 7 Midterm test" under it are two rows
    // "Week 10 Star log due", and under it "The final exam covers weeks 1 to 8.": a sentence of its own (12-28)
    private static readonly Regex OpensSentence = new(@"^(?-i:The|All|No|More|Students|Every|Each|Attendance|Late|Pass(?:ing)?|There|You|Final|Mid-?[Tt]erm)\b.{12,}\b(?:covers?|is|are|will|must|counts?|lowers?|accepted|allowed|per)\b", Plain);

    private static bool Continues(string before, string next) => !(Row(before) && (OpensWithWeek(next) || ShareLine.IsMatch(next) || OpensSentence.IsMatch(next))) && !OpensHead.IsMatch(next) && Goes(before, next);

    // "Labs 20%" under "Week 12 Poster due" is the first line of the marks (12-27: the labs were lost)
    private static readonly Regex ShareLine = new(@"^(?-i:[A-Z\d\u4e00-\u9fff]).{1,40}?[\s:：(（]\s*\d{1,3}(?:\.\d+)?\s*(?:%|％|percent)\s*[)）.。]?$", Plain);

    // "Late work: 10% per day" under "Week 13 Revision; Assignment 2 due" is a line of its own
    private static readonly Regex OpensHead = new(@"^(?-i:[A-Z])[A-Za-z /&-]{2,30}:\s*\S|^[\u4e00-\u9fff]{2,10}[:：]\s*\S", Plain);

    /// <summary>A row of the table or its head: "Week  Topic  Tutorial  Due" ends with "Due", and "Week 1" under it is a row of its own.</summary>
    private static bool Row(string line) => OpensWithWeek(line) || WeekColumn.IsMatch(line);

    private static bool Goes(string before, string next) => GoesOver.IsMatch(before) || char.IsLower(next[0]) || "(（)）与和及或、，,".Contains(next[0]);

    /// <summary>
    /// Where the last row of a table ends: at the end of its line, unless the next line goes on with it. With the label alone in its cell, "Week 3-4", "28 Sep" and "Normal forms and joins"
    /// are three lines of one row, and the row has as many of them as the rows before it (<paramref name="cells"/>).
    /// </summary>
    private static int RowEnd(string part, int cells)
    {
        var at = part.IndexOf('\n');
        var alone = at > 0 && Label.Replace(part[..at], string.Empty).Trim(' ', '\t', ':', '：', '|').Length == 0;
        while (at >= 0 && at + 1 < part.Length)
        {
            var next = part[(at + 1)..].Split('\n')[0].Trim();
            var before = part[..at].TrimEnd();
            if (next.Length == 0 || (alone ? before.Split('\n').Count(l => l.Trim().Length > 0) >= cells : Label.Replace(before, string.Empty).Trim(' ', ':', '：', '|', '\n').Length > 0) && !Continues(before.Split('\n')[^1].Trim(), next)) return at;
            at = part.IndexOf('\n', at + 1);
        }

        return part.Length;
    }

    /// <summary>
    /// The rows of a table that name their week further on: "Test 1 in Week 9, covers Weeks 1-7", "Assignment 2 group project due Week 12". Until 12-25 they were one long line with
    /// several weeks, which nobody read, and "When is Test 1?" was answered from the page before. Running text whose lines break anywhere stays whole.
    /// </summary>
    private static IEnumerable<string> Rows(string part)
    {
        var lines = part.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var ofWeek = lines.Where(l => Label.IsMatch(l)).ToList();
        if (ofWeek.Count < 2) return ofWeek.Count == 1 && lines.Count > 2 && lines.All(l => l.Length < 90) && !lines.Zip(lines.Skip(1)).Any(p => (p.First == ofWeek[0] || p.Second == ofWeek[0]) && Continues(p.First, p.Second)) && !Label.IsMatch(lines[0]) ? ofWeek.Select(OneLine) : [OneLine(part)];
        var table = ofWeek.All(l => (char.IsUpper(l[0]) || char.IsDigit(l[0]) || l[0] > 0x2e7f || l[0] is '•' or '-' or '*') && !GoesOver.IsMatch(l))
            && lines.Zip(lines.Skip(1)).All(p => !Label.IsMatch(p.First) || !Continues(p.First, p.Second));
        return table ? ofWeek.Select(OneLine) : [OneLine(part)];
    }

    private static readonly Regex WeekColumn = new(@"^[ \t]*(?:(?<e>(?:teaching[ \t]+|study[ \t]+)?weeks?(?:[ \t]+(?:no\.?|number))?|wk\.?|minggu)|(?<z>周次|教学周|周))(?:[ \t|:：]+(?<rest>[^\d\n]{1,80}))?[ \t]*$", Plain | RegexOptions.Multiline),
        OtherColumn = new(@"内容|主题|题目|章节|日期|活动|教学|作业|考核|课|\b(?:topics?|contents?|titles?|activit(?:y|ies)|lectures?|subjects?|chapters?|materials?|dates?|readings?|tutorials?|labs?|assessments?|tajuk|kandungan|aktiviti|tarikh)\b", Plain);
    private static readonly Regex ShortLabel = new(@"^(?<s>[ \t]*)W(?<n>\d{1,2})(?![\dA-Za-z])", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex NumberFirst = new(@"^(?<s>[ \t]*)(?<n>\d{1,2})(?:[ \t]*[-–—~～][ \t]*(?<u>\d{1,2}))?(?=[ \t|.、:：)）]+[^\s\d]|[ \t]*$)", RegexOptions.CultureInvariant);

    // "5  9-13 Nov  SQL queries", 「1 10 月 12 日 绪论」: the number of the week, and the dates behind it
    private static readonly Regex NumberThenDate = new(@"^(?<s>[ \t]*)(?<n>\d{1,2})(?=[ \t|]+\d{1,2}(?:[ \t]*(?:[-–—~～/.]|to\b|至)[ \t]*\d{1,2})?[ \t]*(?:月|日|号|[/.]|(?:st|nd|rd|th)\b|(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec|Mac|Ogos|Okt|Dis)))", Plain);

    /// <summary>A table headed "Week | Topic" or 「周次 主题」 whose rows begin with the bare number: each such row gets its label. Three rows that go up in order at least.</summary>
    private static string WithLabels(string text)
    {
        // "W1 Introduction", "W2 …": three such lines at least, so that it is no name of something
        if (ShortLabel.Matches(text) is { Count: > 2 } shorts && shorts.Select(m => int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList() is var up && up.Zip(up.Skip(1)).All(p => p.First < p.Second))
            text = ShortLabel.Replace(text, "${s}Week ${n}");
        if (WeekColumn.Match(text) is not { Success: true } head || head.Groups["rest"].Success && !OtherColumn.IsMatch(head.Groups["rest"].Value)) return text;
        var zh = head.Groups["z"].Success;
        var lines = text[(head.Index + head.Length)..].Split('\n');
        var (last, rows) = (0, new List<(int Line, string Text)>());
        for (var i = 0; i < lines.Length; i++)
        {
            if (rows.Count == 0 && Label.IsMatch(lines[i])) return text;   // its rows have their labels
            if ((NumberFirst.Match(lines[i]) is { Success: true } bare ? bare : NumberThenDate.Match(lines[i])) is not { Success: true } m || int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture) is var n && (n <= last || n > last + 4 || n > 30)) continue;
            var until = m.Groups["u"].Success ? "-" + m.Groups["u"].Value : string.Empty;
            rows.Add((i, (zh ? $"第{n}{until}周 " : $"Week{(until.Length > 0 ? "s" : string.Empty)} {n}{until} ") + lines[i][m.Length..].TrimStart(' ', '\t', '|', '.', '、', ':', '：', ')', '）')));
            last = m.Groups["u"].Success ? int.Parse(m.Groups["u"].Value, System.Globalization.CultureInfo.InvariantCulture) : n;
        }

        if (rows.Count < 3) return text;
        foreach (var (line, row) in rows) lines[line] = row;
        return text[..(head.Index + head.Length)] + string.Join('\n', lines);
    }

    private static string OneLine(string s) => Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('。', ';', '；', '|', ' ');

    private static bool Names(string row, string topic)
    {
        static string Close(string s) => Regex.Replace(s, @"\s+", " ").Trim().ToLowerInvariant();
        static string Tight(string s) => Regex.Replace(s, @"\s+", string.Empty).ToLowerInvariant();
        var (inRow, asked) = (Close(row), Close(topic));
        if (Regex.IsMatch(asked, @"[㐀-鿿]")) return Tight(inRow).Contains(Tight(asked), StringComparison.Ordinal);
        // whole words, and one letter more or less at the end ("join" and "joins"); never "Test 1" in "Test 10"
        return Regex.IsMatch(inRow, @"(?<![a-z0-9])" + Regex.Escape(asked.TrimEnd('s')) + @"(?:s|es)?(?![a-z0-9])", Plain);
    }

    private static int? Read(string number)
    {
        if (int.TryParse(number, out var n)) return n;
        const string digits = "一二三四五六七八九";
        var ten = number.IndexOf('十');
        if (ten < 0) return number.Length == 1 && digits.IndexOf(number[0]) is var one && one >= 0 ? one + 1 : null;
        var tens = ten == 0 ? 1 : ten == 1 ? digits.IndexOf(number[0]) + 1 : 0;
        var ones = ten == number.Length - 1 ? 0 : digits.IndexOf(number[^1]) + 1;
        return tens == 0 || ten < number.Length - 2 ? null : tens * 10 + ones;
    }

    private static string Weeks(Line l) => l.Until is { } u
        ? PromptLanguage.A($"第 {l.Week} 到 {u} 周", $"Weeks {l.Week} to {u}", $"Minggu {l.Week} hingga {u}")
        : PromptLanguage.A($"第 {l.Week} 周", $"Week {l.Week}", $"Minggu {l.Week}");

    private static string Shown(string row) => row.Length <= LongestLine ? row : row[..LongestLine].TrimEnd() + "…";

    /// <summary>The answer in the language of the question, with the plan's own line; several lines are listed with their files.</summary>
    public static string Answer(string topic, IReadOnlyList<Line> lines, Func<KnowledgeHit, string> file) => lines is [var one]
        ? PromptLanguage.A($"{Weeks(one)}。资料里写的是「{Shown(one.Text)}」。", $"{Weeks(one)}. The material says: \"{Shown(one.Text)}\".", $"{Weeks(one)}. Bahan menyatakan: \"{Shown(one.Text)}\".")
        : PromptLanguage.A($"资料里有 {lines.Count} 处写到「{topic}」：", $"\"{topic}\" stands in {lines.Count} places of your materials:", $"\"{LocalMalay.Named(topic)}\" disebut di {lines.Count} tempat dalam bahan anda:")
          + string.Concat(lines.Select(l => PromptLanguage.A($"\n- {Weeks(l)}：「{Shown(l.Text)}」（{file(l.Hit)}）", $"\n- {Weeks(l)}: \"{Shown(l.Text)}\" ({file(l.Hit)})", $"\n- {Weeks(l)}: \"{Shown(l.Text)}\" ({file(l.Hit)})")));
}
