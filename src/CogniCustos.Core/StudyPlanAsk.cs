using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>What a message asks of the study plan (design 02, R1): draft one, show or drop the waiting one, or nothing (the model's).</summary>
public enum PlanAskKind { None, Draft, View, Cancel }

/// <summary>
/// The kind, and for a draft what in the message the plan may not follow (R4): another period than the
/// next 7 days ("下周"; planned when 14 days hold it, design 47, 3-4 R6), and time wishes ("周末不要排"), both in the student's words.
/// <see cref="Scope"/> is P3 (named subjects) and stays null in P1.
/// </summary>
public sealed record PlanAsk(PlanAskKind Kind, string? OtherPeriod = null,
    IReadOnlyList<string>? TimeAsks = null, IReadOnlyList<string>? Scope = null, IReadOnlyCollection<int>? Exams = null)
{
    public IReadOnlyList<string> TimeAskList => TimeAsks ?? [];
}

public static partial class StudyPlanner
{
    private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static Regex R(string pattern) => new(pattern, Opt);

    // ---------- the word lists (design 02, 3.1) ----------

    private static readonly Regex PlanNoun = R(
        @"学习计划|复习计划|学习安排|复习安排"
        + @"|\b(?:study|revision)\s+(?:plan|schedule|timetable)s?\b"
        + @"|\bplan\s+for\s+(?:(?:my|the)\s+)?(?:revision|study|studies|studying|exams?)\b"
        + @"|\bjadual\s+(?:ulang\s*kaji|belajar)\b");

    private static readonly Regex StudyWord = R(@"复习|学习|备考|温习");

    private static readonly Regex ArrangeVerb = R(@"安排|规划|排一下|排个|排排|排一排|排出|计划一下|重新排|重排|再排");

    private static readonly Regex RequestWord = R(
        @"帮我|给我|替我|帮忙|请|麻烦|能不能|能否|可不可以|可以帮|我要|我想|想让你|想请你|做一份|排一份|做个|排个|来一份|要一份|出一份"
        + @"|\b(?:please|can you|could you|would you|help me|i need|i want|i'd like|make|create|draft|give me|build)\b"
        + @"|\b(?:tolong|buatkan|sila)\b");

    /// <summary>A verb right before the plan noun: "排学习计划", "制定一个复习计划".</summary>
    private static readonly Regex NounVerb = R(@"(?:制定|制订|生成|定|做|列|出|写|排|弄|搞)(?:一下|一个|一份|个|份)?(?:新的)?$");

    private static readonly Regex LatinVerbForm = R(
        @"\bplan\s+(?:out\s+)?(?:my|the|a|this|next)\s+(?:\w+\s+)?(?:study|studies|studying|revision|revising|week|exam prep)\b"
        + @"|\bschedule\s+(?:my|the|some)\s+(?:study|studies|revision)\b"
        + @"|\brancang(?:kan)?\s+(?:ulang\s*kaji|pembelajaran)\b|\bjadualkan\s+(?:ulang\s*kaji|belajar)\b");

    private static readonly Regex Refusal = R(@"不要|别|不用|不必|不想|不需要|勿|\bdon'?t\b|\bdo not\b|\bno need\b|\bnever\b|\bjangan\b|\btak perlu\b");

    /// <summary>Asked both ways or idioms with 不 in them: taken out before looking for a refusal or a negation.</summary>
    private static readonly Regex NotRefusals = R(@"能不能|可不可以|要不要|是不是|好不好|行不行|会不会|不过|差不多|不错|不然|不如|要不|对不起|不好意思");

    private static readonly Regex CancelWord = R(
        @"取消|放弃|删掉|删除|撤销|撤掉|作废|不要了|不想要了|不用了|\b(?:cancel|discard|delete|remove|drop|scrap)\b|\bbatal(?:kan)?\b|\bpadam\b");

    private static readonly Regex ViewWord = R(@"看看|看一下|看下|查看|打开|在哪|哪里|哪儿|呢\s*$|\b(?:show|view|open|see|where)\b|\btunjuk(?:kan)?\b|\blihat\b");

    private static readonly Regex QuestionWord = R(
        @"怎么|如何|怎样|为什么|为啥|是什么|什么是|什么意思|有什么用|\b(?:how|why|what is|what's|what are)\b|\bapa itu\b|\bbagaimana\b");

    private static readonly Regex OtherPeople = R(@"老师|学校|教授|讲师|导师|助教|同学|学长|学姐|\b(?:lecturer|teacher|professor|tutor|pensyarah)\b");

    private static readonly Regex FirstPerson = R(@"帮我|给我|替我|我要|我想|\b(?:me|my|i need|i want)\b");

    private static readonly Regex Negative = R(@"不|别|勿|空出来|留空|空着|\b(?:no|not|don'?t|never|jangan|tiada)\b|\b(?:keep|leave|leaves|keeps|keeping|leaving)\b[^.;,!?\n]{1,30}?\b(?:free|empty|open|out|off)\b");

    private const string CnNum = "零一二两三四五六七八九十";

    private static readonly Regex ClockWord = R(
        @"\b\d{1,2}:\d{2}\b"
        + @"|(?:\d{1,2}|[" + CnNum + @"]{1,3})\s*点(?:半|一刻|三刻|\s*\d{1,2}\s*分|" + SpokenTimes.MinuteWords + @")?"
        + @"|\b\d{1,2}(?::\d{2})?\s*(?:am|pm|a\.m\.?|p\.m\.?)(?![a-z])");

    private static readonly Regex Boundary = R(@"以后|之后|以前|之前|开始|起|为止|超过|晚于|早于|\b(?:after|before|by|until|from|onwards|starts?\s+(?:on|from|at)|starting|begins?\s+(?:on|from|at)|beginning)\b|\b(?:selepas|sebelum)\b");

    private static readonly Regex Repeat = R(@"每天|每晚|每日|每周|每个|每逢|天天|\b(?:every|daily|each)\b|\bsetiap\b");

    private const string Weekdays = "一二三四五六日天";

    private static readonly Regex DayWord = R(
        @"大后天|今天|今日|明天|明日|后天|今晚|明晚|今早|明早"
        + @"|(?<![每\d])(?:这|本|下下|下)?(?:周|星期|礼拜)[" + Weekdays + @"](?![次遍趟])"
        + @"|\d{4}\s*-\s*\d{1,2}\s*-\s*\d{1,2}|\d{1,2}\s*月\s*\d{1,2}\s*[日号]|\b\d{1,2}/\d{1,2}\b"
        + @"|\b(?:today|tomorrow|tonight)\b|\b(?:(?:this|next)\s+)?(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b"
        + @"|\b(?:esok|lusa|hari ini|malam ini|isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)\b");

    private static readonly Regex DayWithPart = R(@"今晚|明晚|今早|明早|\btonight\b|\bmalam ini\b");

    private static readonly Regex PartOfDay = R(
        @"上午|下午|晚上|早上|早晨|中午|凌晨|傍晚|\b(?:mornings?|afternoons?|evenings?|nights?)\b|\b(?:pagi|petang|malam|tengah hari)\b");

    private static readonly Regex WholePart = R(@"周末|工作日|平时|\b(?:weekends?|weekdays?)\b|\bhujung minggu\b");

    private static readonly Regex Duration = R(
        @"(?:\d+(?:\.\d+)?|[" + CnNum + @"半]+)\s*(?:个)?\s*(?:半)?\s*(?:小时|钟头|分钟)"
        + @"|\b\d+(?:\.\d+)?\s*(?:h|hrs?|hours?|mins?|minutes?|jam|minit)\b");

    private static readonly Regex CapWord = R(
        @"最多|不超过|别超过|不要超过|至多|每次|一次|每段|一天|\b(?:at most|up to|max(?:imum)?|no more than|per|a day|a week)\b|\bsehari\b");

    private static readonly Regex PeriodWord = R(
        LongPeriod + @"|(?<!一)下下(?:个)?(?:周|星期|礼拜)(?![" + Weekdays + @"])|下(?:个)?(?:周|星期|礼拜)(?![" + Weekdays + @"])|周末|这个?月|本月|下个?月|\d{1,2}\s*月(?!\s*\d)|月底|月初|假期|考试周"
        + @"|\bnext week\b|\b(?:(?:the|this|next)\s+)?weekends?\b|\b(?:this|next) month\b|\bminggu depan\b|\bhujung minggu\b");

    /// <summary>Clause ends; the dot inside "8 p.m" does not end one.</summary>
    private static readonly Regex AskClauseEnds = R(@"[。！？!?；;，,、\n]|\.(?=\s|$)");

    private static readonly Regex Particles = R(@"[\p{P}\p{S}]|吧|呀|啊|呢|吗|嘛|哦|啦|喔");

    /// <summary>12-25: "study plan for the final", "revision plan from 30 December to 7 January", 「下周的复习计划」, 「期末复习计划」: the noun with what it is for, and no verb (an entry for each of the nine days was offered).</summary>
    private static readonly Regex NounForThat = R(@"^\s*(?:(?:a|an|my|new|another)\s+)*(?:study|revision)\s+(?:plan|schedule|timetable)\s+(?:for|from|until|till|up\s+to|before|this|next|starting)\b[^?\n]{2,60}$"
        + @"|^\s*(?!我的|看|查|这|那|上|今[天日晚]|明[天日晚]|昨[天日晚]|后天|有|已)[^，,。？?！!\n我你他她不别没勿]{1,20}?的?(?:学习|复习)(?:计划|安排)[。！!\s]*$");

    // ---------- the classifier ----------

    /// <summary>
    /// R1: what the message asks of the study plan. The order decides: empty or a command → None; a plan
    /// noun with a cancel or view word in one clause → Cancel or View; no draft trigger (R2) → None; a
    /// question, or someone else's words → None; one concrete time (R3) → None (the model adds one entry);
    /// else Draft, with what the plan will not follow (R4).
    /// </summary>
    public static PlanAsk Classify(string? message)
    {
        var text = Regex.Replace((message ?? string.Empty).Trim(), @"(?<=[\u4e00-\u9fff])不\s*[？?。.!！]*$", string.Empty);   // 「能帮我排下周的复习计划不」 asks, and refuses nothing
        if (text.Length == 0 || text.StartsWith('/')) return new PlanAsk(PlanAskKind.None);

        var clauses = AskClauseEnds.Split(text).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();

        if (clauses.Any(c => PlanNoun.IsMatch(c) && CancelWord.IsMatch(c))) return new PlanAsk(PlanAskKind.Cancel);
        if (clauses.Any(c => PlanNoun.IsMatch(c) && ViewWord.IsMatch(c))) return new PlanAsk(PlanAskKind.View);
        var bare = Regex.Replace(Particles.Replace(text, " "), @"\s+", " ").Trim();
        bool IsNoun(string s) => PlanNoun.Match(s) is { Success: true } m && m.Index == 0 && m.Length == s.Length;
        if (bare.StartsWith("我的", StringComparison.Ordinal) && IsNoun(bare[2..].Trim())) return new PlanAsk(PlanAskKind.View);

        // (a) the whole message is the plan noun ("学习计划", "复习计划！")
        var triggered = IsNoun(bare) || NounForThat.IsMatch(text) || clauses.Any(Triggers);
        if (!triggered) return new PlanAsk(PlanAskKind.None);

        if (QuestionWord.IsMatch(text)) return new PlanAsk(PlanAskKind.None);
        if (OtherPeople.IsMatch(text) && !FirstPerson.IsMatch(text)) return new PlanAsk(PlanAskKind.None);
        if (clauses.Any(IsConcreteTime)) return new PlanAsk(PlanAskKind.None);

        var scope = ScopeOf(text);
        return new PlanAsk(PlanAskKind.Draft, OtherPeriodOf(clauses), TimeAsksOf(clauses), scope.Count > 0 ? scope : null);
    }

    private static readonly Regex ScopeNoise = R(@"的|和|与|跟|及|把|这|那|我|你|一下|一个|一份|个|份|给|帮|排|做|安排|计划|课程|科目|门");

    /// <summary>
    /// Design 02, R36 (F3-5): what is left of the message once the request words, verbs, study and plan words, times and
    /// small words are taken out: runs of two or more Chinese characters, and Latin words with a digit or all in capitals
    /// (CAT304, SDLC). Ordinary English words are not names.
    /// </summary>
    public static IReadOnlyList<string> ScopeOf(string text)
    {
        var rest = text;
        foreach (var r in new[] { PeriodWord, RequestWord, ArrangeVerb, StudyWord, PlanNoun, NounVerb, ClockWord, DayWord, PartOfDay, WholePart, Repeat, Particles, ScopeNoise })
            rest = r.Replace(rest, " ");
        var parts = new List<string>();
        foreach (Match m in Regex.Matches(rest, @"[\u4e00-\u9fff]{2,}")) parts.Add(m.Value);
        foreach (Match m in Regex.Matches(rest, @"(?<![A-Za-z0-9])[A-Za-z][A-Za-z0-9]*[0-9][A-Za-z0-9]*|(?<![A-Za-z0-9])[A-Z]{2,}[0-9]*(?![A-Za-z])"))
            if (!parts.Contains(m.Value)) parts.Add(m.Value);
        return parts;
    }

    /// <summary>
    /// A request the program handles itself: a draft, or a question about the waiting draft (view, cancel).
    /// Design 05's routing table uses this.
    /// </summary>
    public static bool IsPlanRequest(string message) => Classify(message).Kind != PlanAskKind.None;

    /// <summary>R2 (b)–(f): one clause asks for a plan, and is neither a statement nor refused before the trigger.</summary>
    private static bool Triggers(string clause)
    {
        var plain = Blank(clause, NotRefusals);
        bool Refused(int at) => Refusal.Matches(plain).Any(m => m.Index < at);
        bool Statement(Match verb)
        {
            var after = clause[(verb.Index + verb.Length)..];
            if (Regex.IsMatch(after, @"^\s*(?:了|过|完|好了)")) return true;
            var before = clause[..verb.Index];
            return Regex.IsMatch(before, @"(?:已经|已)\s*$");
        }

        // (b) a plan noun asked for, or with a making verb right before it
        foreach (Match noun in PlanNoun.Matches(clause))
        {
            var lead = clause[..noun.Index];
            var verb = NounVerb.Match(lead);
            var asked = RequestWord.IsMatch(clause);
            if (!asked && !verb.Success) continue;
            if (verb.Success && Regex.IsMatch(clause[(noun.Index + noun.Length)..], @"^\s*(?:了|过|完|好了)")) continue;
            if (verb.Success && Regex.IsMatch(lead[..verb.Index], @"(?:已经|已)\s*$")) continue;
            if (!Refused(noun.Index - (verb.Success ? verb.Length : 0))) return true;
        }

        // (c) an arranging verb, then a study word later in the clause
        foreach (Match verb in ArrangeVerb.Matches(clause))
        {
            if (Statement(verb) || Refused(verb.Index)) continue;
            if (StudyWord.IsMatch(clause[(verb.Index + verb.Length)..])) return true;
        }

        // (d) a study word, then within 12 characters "安排一下", "排一排", "规划一下"…
        foreach (Match study in StudyWord.Matches(clause))
        {
            var rest = clause[(study.Index + study.Length)..];
            var near = rest.Length > 12 ? rest[..12] : rest;
            var m = Regex.Match(near, @"(?:安排|规划|排)(?:一下|一排|排)");
            if (m.Success && !Refused(study.Index + study.Length + m.Index)
                && !Regex.IsMatch(near[(m.Index + m.Length)..], @"^\s*(?:了|过|完|好了)")) return true;
        }

        // (e) "排" on its own: asked for, or at the start of the clause, with a study word after it
        for (var i = clause.IndexOf('排'); i >= 0; i = clause.IndexOf('排', i + 1))
        {
            var next = i + 1 < clause.Length ? clause[i + 1] : '\0';
            if ("球名队除练版行列查放斥水气骨便长序".Contains(next)) continue;
            var asked = RequestWord.Matches(clause).Any(m => m.Index < i) || clause[..i].Trim().Length == 0;
            if (!asked || Refused(i)) continue;
            if (Regex.IsMatch(clause[(i + 1)..], @"^\s*(?:了|过|完|好了)") || Regex.IsMatch(clause[..i], @"(?:已经|已)\s*$")) continue;
            if (StudyWord.IsMatch(clause[(i + 1)..])) return true;
        }

        // (f) the English and Malay verb forms
        return LatinVerbForm.Matches(clause).Any(m => !Refused(m.Index));
    }

    /// <summary>
    /// R3: one concrete time (an entry for the model, not a weekly plan): no negation, no repeat, no limit
    /// word, and a clock time; a day that carries its part of the day; a day and a part of the day; or a day
    /// and a duration not capped.
    /// </summary>
    private static bool IsConcreteTime(string clause)
    {
        var plain = Blank(clause, NotRefusals);
        if (Negative.IsMatch(plain) || Repeat.IsMatch(clause) || Boundary.IsMatch(clause)) return false;
        if (Clocks(clause).Any()) return true;
        if (DayWithPart.IsMatch(clause)) return true;
        if (!DayWord.IsMatch(clause)) return false;
        if (PartOfDay.IsMatch(clause)) return true;
        foreach (Match d in Duration.Matches(clause))
        {
            var before = clause[..d.Index];
            var near = before.Length > 4 ? before[^4..] : before;
            if (!CapWord.IsMatch(near)) return true;
        }

        return false;
    }

    /// <summary>Clock times; "一点" counts only after a part of the day or before 半/钟/整/到/至/a digit ("安排一点时间" is not one o'clock).</summary>
    private static IEnumerable<Match> Clocks(string clause) =>
        ClockWord.Matches(clause).Where(m =>
        {
            if (!Regex.IsMatch(m.Value, @"^\s*一\s*点")) return true;
            var after = clause[(m.Index + m.Length)..];
            var before = clause[..m.Index];
            if (Regex.IsMatch(m.Value, @"点(?:半|一刻|三刻|\s*\d|[二三四五]?十|[零〇])")) return true;
            return Regex.IsMatch(after, @"^\s*[钟整到至\d]") || PartOfDay.IsMatch(before.Length > 3 ? before[^3..] : before)
                   && Regex.IsMatch(before, @"(?:上午|下午|晚上|早上|早晨|中午|凌晨|傍晚)\s*$");
        });

    private const string MonthEn = "(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*", DateEn = @"(?:\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + MonthEn + @"|" + MonthEn + @"\.?\s+\d{1,2}(?:st|nd|rd|th)?)\b";

    /// <summary>"from 30 December to 7 January", "until 7 January", 「12月30日到1月7日」: said to be more than the next seven days, or planned for when fourteen hold it.</summary>
    private static readonly Regex RangeSaid = R(@"\b(?:\d{1,2}(?:st|nd|rd|th)?|" + DateEn + @")\s*(?:to|until|till|-|–|~)\s*" + DateEn + @"|\b(?:until|till|up\s+to|before|by)\s+(?:the\s+)?(?<end>" + DateEn + @")|\d{1,2}\s*月\s*\d{1,2}\s*[日号]?\s*(?:到|至|-|–|~)\s*(?:\d{1,2}\s*月\s*)?\d{1,2}\s*[日号]");

    /// <summary>R4: the first other period ("下周", "next week"), else the first day, in a plain clause; null when none.</summary>
    private static string? OtherPeriodOf(IReadOnlyList<string> clauses)
    {
        foreach (var clause in clauses)
        {
            var plain = Blank(clause, NotRefusals);
            if (!Negative.IsMatch(plain) && !Repeat.IsMatch(clause) && RangeSaid.Match(clause) is { Success: true } range) return (range.Groups["end"].Success ? range.Groups["end"] : range).Value.Trim();
            if (Negative.IsMatch(plain) || Repeat.IsMatch(clause) || Boundary.IsMatch(clause) || IsConcreteTime(clause)) continue;
            if (PeriodWord.Match(clause) is { Success: true } period) return period.Value.Trim();
            if (DayWord.Match(clause) is { Success: true } day) return day.Value.Trim();
        }

        return null;
    }

    /// <summary>
    /// R4: the time wishes the plan will not follow. A clause with a time word and a negation, a repeat, a
    /// limit, a cap or a duration, or a part of the day without a day. Quoted as the time words alone when the
    /// clause is the request itself, else whole.
    /// </summary>
    private static IReadOnlyList<string> TimeAsksOf(IReadOnlyList<string> clauses)
    {
        var asks = new List<string>();
        foreach (var clause in clauses)
        {
            if (IsConcreteTime(clause)) continue;
            var plain = Blank(clause, NotRefusals);
            var timeWords = Clocks(clause).Concat(Duration.Matches(clause)).Concat(PartOfDay.Matches(clause))
                .Concat(WholePart.Matches(clause)).Concat(DayWord.Matches(clause)).ToList();
            if (timeWords.Count == 0) continue;

            var qualifies = Negative.IsMatch(plain) || Repeat.IsMatch(clause) || Boundary.IsMatch(clause)
                            || CapWord.IsMatch(clause) || Duration.IsMatch(clause)
                            || (PartOfDay.IsMatch(clause) && !DayWord.IsMatch(clause));
            if (!qualifies) continue;

            var isRequest = RequestWord.IsMatch(clause) || Triggers(clause);
            if (!isRequest)
            {
                asks.Add(clause);
                continue;
            }

            var start = timeWords.Min(m => m.Index);
            var end = timeWords.Max(m => m.Index + m.Length);
            // a cap word just before, a limit word just after, go with it
            var lead = clause[..start];
            if (CapWord.Matches(lead).LastOrDefault() is { } cap && start - (cap.Index + cap.Length) <= 2) start = cap.Index;
            var tail = clause[end..];
            if (Boundary.Match(tail) is { Success: true } limit && limit.Index <= 1) end += limit.Index + limit.Length;
            asks.Add(clause[start..end].Trim());
        }

        return asks;
    }

    /// <summary>The text with every match blanked out, same length (indices still line up).</summary>
    private static string Blank(string text, Regex words)
    {
        var sb = new StringBuilder(text);
        foreach (Match m in words.Matches(text))
            for (var i = m.Index; i < m.Index + m.Length; i++) sb[i] = ' ';
        return sb.ToString();
    }
}
