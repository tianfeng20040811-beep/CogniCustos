using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// C58 (the real 1.5B, 12-24): 「系统分析在哪儿上课」 was answered 「安排在第1周」 from a course plan that says "Venue: Hall B2.". Where a course is held, who teaches it and
/// what share of the mark something is worth stand in a plan in a form of their own, so the program reads them out with the plan's own words, as it does with a week
/// (<see cref="WeekAsked"/>). Pure functions over the passages of the plan: anything that is not plain is left to the model.
/// </summary>
public static class PlanFact
{
    /// <summary>What is asked of a plan.</summary>
    public enum Kind { Place, Teacher, Share }

    /// <summary>The question: its kind, the course it names (null when it names none: only a share can be asked so), and the piece of work a share is asked of.</summary>
    public sealed record Question(Kind Kind, string? Course, string Thing);

    /// <summary>What the plan says, and the words it says it in.</summary>
    public sealed record Fact(string Value, string Line, KnowledgeHit Hit);

    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string CourseZh = @"(?:这门课|这门|课程|的课|课)";
    private const string WhereZh = @"(?:哪儿|哪里|什么地方|哪个?(?:教室|地方|楼|礼堂|讲堂|报告厅)|哪)";
    private const string ClassEn = @"(?:class(?:es)?|lectures?|course|module)";

    private static readonly (Kind Kind, Regex Form)[] Asked =
    [
        // 「系统分析在哪儿上课」, 「数据库原理这门课在哪个教室」, 「ABC221 的上课地点是哪里」
        (Kind.Place, new($@"^(?<t>.{{2,30}}?){CourseZh}?\s*(?:一般|平时|都|是|要|得)*(?:在|去|到){WhereZh}里?(?:上课|上|开课|授课|讲课)(?:的|啊|呀|呢)?$", Plain)),
        (Kind.Place, new($@"^(?<t>.{{2,30}}?){CourseZh}\s*(?:一般|平时|都|是|要|得)*在{WhereZh}里?(?:啊|呀|呢)?$", Plain)),
        (Kind.Place, new($@"^(?<t>.{{2,30}}?){CourseZh}?的?(?:上课)?(?:地点|教室)(?:是|在)?(?:什么|{WhereZh})(?:里|个)?$", Plain)),
        // "where is the systems analysis class held", "which room is the database lecture in", "what's the venue for ABC221"
        (Kind.Place, new($@"^(?:where|(?:in )?(?:which|what) (?:room|hall|venue|place|building|classroom))\s*(?:is|are|'s|’s|do\s+(?:we|i)\s+(?:have|go\s+(?:for|to)))\s+(?:the\s+|our\s+|my\s+)?(?<t>.{{2,50}}?)\s+{ClassEn}(?:\s+(?:held|taught|taking place|being held|in|at))*$", Plain)),
        (Kind.Place, new(@"^where\s*(?:is|'s|’s)\s+(?<t>[a-z]{2,4}\s?\d{3,4}[a-z]?)(?:\s+(?:held|taught|taking place))?$", Plain)),
        (Kind.Place, new($@"^what(?:'s|’s|\s+is)\s+the\s+(?:venue|room|location|classroom)\s+(?:of|for)\s+(?:the\s+|our\s+|my\s+)?(?<t>.{{2,50}}?)(?:\s+{ClassEn})?$", Plain)),

        // 「系统分析是谁教的」, 「谁教数据库原理」, 「数据库原理的讲师是谁」
        (Kind.Teacher, new($@"^(?<t>.{{2,30}}?){CourseZh}?\s*(?:是|归|由)?(?:谁|哪(?:位|个)老师)(?:来|在)?(?:教|上|讲|带)课?(?:的|啊|呀|呢)?$", Plain)),
        (Kind.Teacher, new($@"^(?:谁|哪(?:位|个)老师)(?:来|在)?(?:教|上|讲|带)(?:我们?的?)?(?<t>.{{2,30}}?){CourseZh}?(?:的|啊|呀|呢)?$", Plain)),
        (Kind.Teacher, new($@"^(?<t>.{{2,30}}?){CourseZh}?的?(?:任课|授课|主讲)?(?:老师|讲师|教师|教授)(?:是谁|是哪(?:位|个)|叫什么(?:名字)?)$", Plain)),
        // "who teaches the systems analysis course", "who is the lecturer for ABC221", "who's our database lecturer"
        (Kind.Teacher, new($@"^who\s+(?:teaches|is\s+teaching|runs|gives|takes)\s+(?:us\s+)?(?:the\s+|our\s+|my\s+)?(?<t>.{{2,50}}?)(?:\s+{ClassEn})?$", Plain)),
        (Kind.Teacher, new($@"^who(?:'s|’s|\s+is)\s+the\s+(?:lecturer|teacher|instructor|professor|prof)\s+(?:of|for|in)\s+(?:the\s+|our\s+|my\s+)?(?<t>.{{2,50}}?)(?:\s+{ClassEn})?$", Plain)),
        (Kind.Teacher, new(@"^who(?:'s|’s|\s+is)\s+(?:the|our|my)\s+(?<t>.{2,40}?)\s+(?:lecturer|teacher|instructor|professor|prof)$", Plain)),

        // 「数据库原理的小组汇报占多少分」, 「期末考试占百分之几」
        (Kind.Share, new(@"^(?<t>.{2,40}?)\s*(?:一共|总共|要|会|能|是)*(?:占|算)(?:了|总评|总分|总成绩|最后成绩|成绩)*的?(?:多少|几|多大)(?:分|%|％|个?百分点|比例|百分比|比重)?(?:的|啊|呀|呢)?$", Plain)),
        (Kind.Share, new(@"^(?<t>.{2,40}?)\s*(?:占|算)(?:了|总评|总分|总成绩|最后成绩|成绩)*的?百分之(?:几|多少)(?:的|啊|呀|呢)?$", Plain)),
        (Kind.Share, new(@"^(?<t>.{2,40}?)的?(?:占比|比重|权重)(?:是|有)?(?:多少|几|多大)$", Plain)),
        // "how much is the group presentation worth", "what percentage is Test 1", "what percentage does the final exam count for"
        (Kind.Share, new(@"^how\s+much\s+(?:is|are|does|do|will)\s+(?:the\s+|my\s+|our\s+)?(?<t>.{2,50}?)\s+(?:be\s+)?(?:worth|counts?(?:\s+for)?|weigh(?:ted)?)(?:\s+(?:in\s+total|overall|(?:of|in|for|towards?)\s+(?:the|my|our)\s+(?:final\s+|overall\s+|total\s+)?(?:grades?|marks?)))?$", Plain)),
        (Kind.Share, new(@"^(?:what|how\s+many)\s+(?:percent(?:age)?|share|weight(?:age|ing)?)\s+(?:of\s+(?:the|my|our)\s+(?:final\s+|overall\s+|total\s+)?(?:grades?|marks?)\s+)?(?:is|are|does|do)\s+(?:the\s+)?(?<t>.{2,50}?)(?:\s+(?:worth|counts?(?:\s+for)?|carry|have))?$", Plain)),
    ];

    private static readonly Regex Lead = new(@"^(?:请问|想问一?下|那|那么|对了|and|so|hey|please|tell me)\s*[，,]?\s*", Plain);

    /// <summary>An exam, a test, a lab or a tutorial has a place of its own, which is not the one the lecture is held in.</summary>
    private static readonly Regex OtherThing = new(@"考试|考场|测验|小测|实验|辅导|答疑|讨论|作业|报告|老师|图书馆|\b(?:exams?|tests?|quiz(?:zes)?|midterms?|finals?|labs?|tutorials?|assignments?|homework|office|next|today'?s|tomorrow'?s)\b", Plain);

    private static readonly Regex NoCourse = new(@"^(?:这|那|它|他|她|我|今天|明天|下午|上午|晚上|下节|这节|下一节|it|this|that|my|next)", Plain);

    /// <summary>What the student asks of the plan; null when the sentence asks no such thing.</summary>
    public static Question? Of(string? message)
    {
        var said = (message ?? string.Empty).Trim().TrimEnd('?', '？', '。', '.', '!', '！', '~', ' ');
        if (said.Length is < 5 or > 90 || said.Contains('\n')) return null;
        said = Lead.Replace(said, string.Empty);
        foreach (var (kind, form) in Asked)
        {
            if (form.Match(said) is not { Success: true } m) continue;
            var about = m.Groups["t"].Value.Trim(' ', '，', ',', '「', '」', '"', '“', '”');
            if (about.Length < 2 || NoCourse.IsMatch(about) || kind != Kind.Share && OtherThing.IsMatch(about)) return null;
            if (kind != Kind.Share) return new Question(kind, about, string.Empty);
            // 「数据库原理的小组汇报」, "the group presentation in the database course", "Test 1 of ABC221"
            if (OfCourse.Match(about) is { Success: true } of) return new Question(kind, of.Groups["c"].Value.Trim(), of.Groups["w"].Value.Trim());
            return new Question(kind, null, about);
        }

        return null;
    }

    private static readonly Regex OfCourse = new(
        @"^(?<c>.{2,20})的(?<w>.{2,20})$|^(?<c>[a-z]{2,4}\s?\d{3,4}[a-z]?)\s*(?:的|'s|’s)?\s*(?<w>.{2,40})$|^(?<w>.{2,40}?)\s+(?:of|in|for)\s+(?:the\s+|our\s+|my\s+)?(?<c>.{2,40}?)(?:\s+(?:class|course|module))?$|^(?<c>.{2,40}?)\s+(?:class|course|module)(?:'s|’s)\s+(?<w>.{2,40})$", Plain);

    private const string Value = @"\s*[:：]\s*(?<v>[^。；;\n|]{1,60}?)(?=\s*(?:[。；;\n|]|(?<!\b(?:Dr|Mr|Ms|Mrs|Prof|Assoc|Ir|Ts))\.(?:\s|$)|$|\s{3}))";

    private static readonly Regex PlaceLabel = new(
        @"(?<!\w)(?:(?:lecture|class|course)\s+)?(?:venue|location|classroom|room|lecture\s+hall|place)" + Value + @"|(?:上课|授课|讲课)?(?:地点|教室)" + Value, Plain);

    private static readonly Regex TeacherLabel = new(
        @"(?<!\w)(?:(?:course\s+)?(?:lecturer|instructor|teacher|professor)(?:\s+name)?|taught\s+by|course\s+(?:coordinator|leader))" + Value + @"|(?:讲师|(?:任课|授课|主讲)(?:老师|教师|人)?|老师|教师)" + Value, Plain);

    private static readonly Regex TimeLabel = new(
        @"(?<!\w)(?:(?:lecture|class|course)\s+)?(?:time|hours|schedule)s?" + Value + "|(?:上课|授课|讲课)?时间" + Value, Plain);

    /// <summary>The plan's own words for the place, the lecturer or the hour of the class; null when it says none, or more than one.</summary>
    public static Fact? Said(PlanClause.Want want, IReadOnlyList<KnowledgeHit> passages)
    {
        var label = want is PlanClause.Want.Place ? PlaceLabel : want is PlanClause.Want.ClassTime ? TimeLabel : TeacherLabel;
        var found = passages.SelectMany(h => label.Matches((h.Text ?? h.Snippet).Replace("\r", string.Empty)).Select(m => new Fact(OneLine(m.Groups["v"].Value), OneLine(m.Value), h)))
            .Where(f => f.Value.Length > 1).DistinctBy(f => Tight(f.Value)).ToList();
        return found.Count == 1 ? found[0] : null;
    }

    private static readonly Regex Percent = new(@"\d{1,3}(?:\.\d+)?\s*[%％]|百分之[一二三四五六七八九十\d]{1,3}", Plain);

    /// <summary>
    /// What the plan says, when it says one thing. <paramref name="passages"/> are those of the plans of the course that was asked about, and of no other.
    /// </summary>
    public static Fact? Find(Question asked, IReadOnlyList<KnowledgeHit> passages)
    {
        var found = new List<Fact>();
        foreach (var hit in passages)
        {
            var text = (hit.Text ?? hit.Snippet).Replace("\r", string.Empty);
            if (asked.Kind == Kind.Share) found.AddRange(Shares(asked.Thing, text).Select(f => new Fact(f.Value, f.Line, hit)));
            else
                foreach (Match m in (asked.Kind == Kind.Place ? PlaceLabel : TeacherLabel).Matches(text))
                    if (OneLine(m.Groups["v"].Value) is { Length: > 1 } value && value.Any(char.IsLetterOrDigit)) found.Add(new Fact(value, OneLine(m.Value), hit));
        }

        // two rooms, or two lecturers, are more than this can say; the model sees both
        return found.Select(f => Tight(f.Value)).Distinct(StringComparer.Ordinal).Count() == 1 ? found[0] : null;
    }

    private static IEnumerable<(string Value, string Line)> Shares(string thing, string text)
    {
        var name = Tight(thing) is { Length: > 0 } t ? string.Join(@"\s*", t.Select(c => Regex.Escape(c.ToString()))) : null;
        if (name is null) yield break;
        var ends = thing.Any(SearchTerms.IsCjk) ? string.Empty : @"(?:s|es)?(?![a-z0-9])";
        var edge = thing.Any(SearchTerms.IsCjk) ? string.Empty : @"(?<![a-z0-9])";
        // a table's rows are its lines; running text breaks its lines anywhere, and its sentences are whole
        foreach (var sentence in Regex.Split(text, @"(?<=[。！？；;])\s*|(?<=[.!?])\s+(?=[A-Z第])|\n\s*\n"))
            foreach (var piece in Percent.Matches(sentence).Count > 1 && sentence.Contains('\n') ? sentence.Split('\n') : [sentence])
            {
                if (Regex.Match(piece, edge + name + ends, Plain) is not { Success: true } said) continue;
                var shares = Percent.Matches(piece);
                // "作业 30%（作业一 10%，作业二 20%）": the share right behind the name is the one of it
                if (Regex.Match(piece[said.Index..], "^" + name + ends + @"[^\d%％。；;,，\n]{0,8}(?<v>" + Percent + ")", Plain) is { Success: true } near) yield return (OneLine(near.Groups["v"].Value), OneLine(piece));
                else if (shares.Count == 1) yield return (OneLine(shares[0].Value), OneLine(piece));
            }
    }

    private static readonly Regex Largest = new(
        @"哪(?:一)?(?:项|个|部分|种|块|样)?(?:考核|作业|考试|评分|成绩|内容|东西)?的?(?:占(?:的)?(?:分数?|比例?|比重|分量)?|分数?|分值|比重|权重)(?:得|的|是)?(?:最|更)(?:多|大|高|重)"
        + @"|(?:什么|啥)(?:考核)?占(?:的)?(?:分数?|比例?|比重)?得?最(?:多|大|高|重)|占(?:的)?(?:分数?|比例?|比重)?得?最(?:多|大|高|重)的(?:一项|部分)?(?:是|有)?(?:哪|什么|啥)"
        + @"|\b(?:what|which)\b[^.?!]{0,40}?\b(?:counts?|worth|weighs?|weighted|carr(?:y|ies))\b[^.?!]{0,16}?\bmost\b"
        + @"|\b(?:biggest|largest|highest|heaviest)\s+(?:(?:part|share|weight(?:age|ing)?|component|percentage|chunk)\b)", Plain);

    /// <summary>12-25: 「数据库那门课哪一项占分最多」, "which part counts the most?".</summary>
    public static bool AsksLargest(string question) => Largest.IsMatch(question);

    private static readonly Regex NoShare = new(@"扣|迟|晚交|出勤|到课|至少|最低|不少于|\b(?:late|penalt\w*|per\s+day|a\s+day|attend\w*|at\s+least|minimum|lose[sd]?|deduct\w*|pass(?:ing)?)\b", Plain);

    private static readonly Regex Row = new(@"(?<w>\p{L}[\p{L}\d'’&/ -]{1,40}?)\s*(?:(?:在|于|is\s+(?:in|due\s+in))?\s*(?:第\s*\d+\s*周|week\s+\d+)[，,\s]*)?(?:占|is\s+worth|counts?(?:\s+for)?|is)?\s*[:：|(（–-]?\s*(?<v>" + Percent + ")", Plain);

    /// <summary>Every piece of work with its share, as one plan gives them; none when they do not add up to a course.</summary>
    public static IReadOnlyList<(string Name, double Share, string Said, KnowledgeHit Hit)> AllShares(IReadOnlyList<KnowledgeHit> pages)
    {
        var rows = new List<(string Name, double Share, string Said, KnowledgeHit Hit)>();
        foreach (var hit in pages)
            foreach (var piece in Regex.Split((hit.Text ?? hit.Snippet).Replace("\r", string.Empty), @"[。！？；;\n、]|(?<=[.!?])\s+(?=[A-Z])|[，,](?!\s*(?:占|第|共|计|is\b|worth\b|counts?\b))(?=[^，,]*?" + Percent + ")"))
            {
                if (NoShare.IsMatch(piece) || Percent.Matches(piece).Count != 1 || Row.Match(piece) is not { Success: true } m) continue;
                var name = Regex.Replace(m.Groups["w"].Value.Trim(' ', '-', '–', '/'), @"\s*(?:在|is|占)$", string.Empty, Plain);
                var digits = Regex.Match(m.Groups["v"].Value, @"\d+(?:\.\d+)?").Value;
                if (name.Length < 2 || !double.TryParse(digits, System.Globalization.CultureInfo.InvariantCulture, out var share) || share is <= 0 or > 100) continue;
                if (rows.All(r => Tight(r.Name) != Tight(name))) rows.Add((name, share, OneLine(m.Groups["v"].Value), hit));
            }

        return rows.Count > 1 && rows.Sum(r => r.Share) is >= 60 and <= 100.5 ? rows : [];
    }

    private static string Tight(string s) => Regex.Replace(s, @"\s+", string.Empty).ToLowerInvariant();

    private static string OneLine(string s) => Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('。', ';', '；', '|', '.', ' ');

    /// <summary>The answer in the language of the question, with the plan's own words.</summary>
    public static string Answer(Fact fact) =>
        PromptLanguage.A($"{fact.Value}。资料里写的是「{fact.Line}」。", $"{fact.Value}. The material says: \"{fact.Line}\".", $"{fact.Value}. Bahan menyatakan: \"{fact.Line}\".");
}
