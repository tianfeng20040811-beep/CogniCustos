using System.Text.RegularExpressions;

namespace CogniCustos.Core;

public static partial class FrameMessages
{
    /// <summary>12-25: asked whether something is in the calendar, and nothing of that name is there, in the tasks or on a card.</summary>
    public static string T265(string name) => PromptLanguage.A(
        $"没有。日历、任务和待确认里都没有叫「{name}」的。要加的话，把哪天几点告诉我就行。",
        $"No. Nothing called \"{name}\" is in your calendar, your tasks or To confirm. To add it, tell me the day and the hour.",
        $"Tidak ada. Tiada apa-apa bernama \"{name}\" dalam kalendar, tugas atau di Pengesahan. Untuk menambahnya, beritahu saya hari dan masanya.");

    /// <summary>The same with one that is there: its line says whether it is an entry, a task or still a card.</summary>
    public static string T265Yes() => PromptLanguage.A("有，是这一条：", "Yes, this one: ", "Ada, yang ini: ");
}

public sealed partial class CogniCustosRuntime
{
    private const string IcHeadEn = @"^(?:(?:so|and|hey|hi|ok(?:ay)?|wait|sorry|btw|umm?)[,\s]+)*", IcIn = @"\s+(?:in|on)\s+(?:my|the|our)\s+calendar(?:\s+(?:yet|already|now|or\s+not|too|as\s+well|at\s+all|right))*\s*[?.!]*$";

    private static readonly Regex IcZh = new(
            @"^(?:请问|那么?|对了|我想问一?下?|帮我看看|看看|你看看)?[，,\s]*(?:我的?|咱们的?|我们的?)?(?<t>[^，,。；;？?！!：:\n]{1,18}?)(?:现在|已经|都|到底|是不是|有没有|是否)*\s*在(?:我的?)?日历(?:上|里面?|中)?了?(?:呢)?(?:吗|嘛|么|没有?|没)?\s*(?<q>[？?])?\s*[。]*$", Loose),
        IcHasZh = new(
            @"^(?:请问|那么?|对了|帮我看看|看看)?[，,\s]*(?:我的?)?日历(?:上|里面?|中)?(?:现在|已经|都|到底)*(?:有没有|是不是有|有)(?:我的?)?(?<t>[^，,。；;？?！!：:\n]{1,18}?)(?:了|呢)?(?<q>吗|嘛|么|没有?|没)?\s*[？?。]*$", Loose),
        IcEn = new(IcHeadEn + @"(?:is|are|was|were|isn['’]?t|aren['’]?t)\s+(?<t>[^,;:.?!\n]{2,48}?)(?:\s+(?:already|now|still|actually|really|all|even))*" + IcIn, Loose),
        IcHaveEn = new(IcHeadEn + @"(?:do|have|did)\s+(?:i|we|you)\s+(?:already\s+)?(?:have|got|get|put|added?)\s+(?<t>[^,;:.?!\n]{2,48}?)(?:\s+(?:already|now|still|all))*" + IcIn, Loose),
        IcThereEn = new(IcHeadEn + @"(?:is|are)\s+there\s+(?<t>[^,;:.?!\n]{2,48}?)(?:\s+(?:already|now))*" + IcIn, Loose),
        IcMs = new(@"^(?:adakah\s+)?(?<t>[A-Za-z][^,;:.?!\n]{2,48}?)(?:\s+(?:sudah|dah|telah|ada|sudah\s+ada))?\s+(?:dalam|di(?:\s+dalam)?)\s+kalendar(?:\s+(?:saya|ini))?(?:\s+(?:ke|tak|belum|atau\s+(?:tidak|belum)))?\s*\?*$", Loose),
        IcIt = new(@"^(?:那么?|所以)?(?:它|这个|那个|这条|那条|刚才那[个条])?(?:现在|已经)?在(?:我的?)?日历(?:上|里面?|中)?了?(?:吗|嘛|么|没有?|没)\s*[？?。]*$|" + IcHeadEn + @"is\s+(?:it|that|this|that\s+one)(?:\s+(?:already|now))?" + IcIn, Loose),
        IcMine = new(@"^(?:(?:my|the|our|a|an|any|all(?:\s+of)?|both)\s+)+", Loose),
        // no name of one thing, or something to do with the calendar itself
        IcNoName = new(@"什么|哪|几|多少|^(?:安排|日程|事情?|东西|空|别的|其他|其它|课程计划|教学计划)|冲突|重复|撞|空档|怎么|如何|为什么|能不能|可以|会不会|^把|[放加写记存标]$|地方|功能|按钮|颜色|提醒$"
            + @"|^(?:it|that|this|they|these|those|everything|anything|something|nothing|here|there|free|busy|what|how|why|which|where|when|who)\b"
            + @"|^(?:ways?|buttons?|spaces?|rooms?|entry|entries|events?|things?|items?|reminders?|days?|weeks?|months?|views?|pages?|options?|settings?|languages?|times?|dates?|bugs?|errors?|problems?)\b"
            + @"|\b(?:colou?rs?|conflicts?|clash(?:es)?|overlaps?|gaps?|slots?)\b", Loose);

    private static readonly Regex
        IcTail = new(@"\s+(?:in(?:to|side)?|on(?:to)?|to)\s+(?:(?:my|the|our)\s+calendar|(?:my|our)\s+(?:schedule|diary|planner|timetable|agenda))\b", Loose),
        IcPuts = new(@"^(?:(?:please|pls|also|and|then|just|can\s+you|could\s+you|i\s+(?:want|need)\s+(?:you\s+)?to|help\s+me)\s+)*(?:note|jot|pencil|write|log|pop|stick|enter|put|mark|slot|add|schedule|save|include|block(?:\s+(?:out|off))?)\b\s*(?:down\s+|in\s+)?(?:(?:some\s+)?time\s+)?(?:for\s+)?(?:(?:an?|the|my|another)\s+)?(?=\S{2})", Loose),
        IcMarks = new(@"^(?:please\s+)?mark\s+(?:my|the)\s+calendar\s+(?:for|with)\s+(?:(?:an?|the|my)\s+)?(?=\S{3})", Loose),
        IcLeadZh = new(@"^(?:请|帮我|麻烦你?|麻烦)?(?:在|往|给|到)(?:我的?)?日历(?:上|里面?|中)?(?:再|多)?(?:加|添加|新增|记|写|放|安排|排|标)(?:上|下|进|一下)?(?:一?[个场节次条])?\s*的?\s*(?=\S{2})", Loose);

    /// <summary>"add the dentist to my calendar", 「在我的日历里加一个牙医预约」 with no model that names it (12-25): the calendar is where it goes and no part of its name.</summary>
    internal static string ApartFromCalendar(string name, string said)
    {
        if (IcMarks.Match(name) is { Success: true } marks) return name[marks.Length..];
        if (IcLeadZh.Match(name) is { Success: true } lead) return name[lead.Length..];
        // the model copied the verb as well: "note the lab demo" of "note the lab demo in my calendar, Wednesday 10am" (3B)
        if (IcTail.Match(name) is not { Success: true } tail)
            return IcTail.IsMatch(said) && IcPuts.Match(name) is { Success: true } verb && said.TrimStart().StartsWith(name, StringComparison.OrdinalIgnoreCase) && ContentOf(name[verb.Length..]).Length > 1 ? name[verb.Length..] : name;
        if (!IcPuts.IsMatch(said) && !IcPuts.IsMatch(name)) return name;
        var rest = IcPuts.Replace((name[..tail.Index] + name[(tail.Index + tail.Length)..]).Trim(), string.Empty).Trim();
        rest = Regex.Replace(rest, @"^for\s+(?:(?:an?|the|my)\s+)?|\s+(?:please|pls|for|at|on)$", string.Empty, Loose);
        return ContentOf(rest).Length < 2 ? name : rest;
    }

    /// <summary>The thing of 「小组会在日历里吗」, "is the dentist in my calendar yet?"; null when it is no such question.</summary>
    internal static string? InCalendarAsked(string message)
    {
        if (message.Length > 80 || message.Contains('\n')) return null;
        if (message.Any(SearchTerms.IsCjk))
        {
            if (IcHasZh.Match(message) is { Success: true } has && (has.Groups["q"].Success || message.Contains("有没有", StringComparison.Ordinal) || message.Contains("是不是", StringComparison.Ordinal) || message.TrimEnd()[^1] is '？' or '?')) return Name(has);
            return IcZh.Match(message) is { Success: true } zh && Regex.IsMatch(message, @"(?:吗|嘛|么|没有?|没)\s*[？?。]*$|[？?]\s*$|是不是|有没有|是否") ? Name(zh) : null;
        }

        return Name(IcThereEn.Match(message)) ?? Name(IcEn.Match(message)) ?? Name(IcHaveEn.Match(message)) ?? (message.Contains("kalendar", StringComparison.OrdinalIgnoreCase) ? Name(IcMs.Match(message)) : null);

        static string? Name(Match m)
        {
            if (!m.Success) return null;
            var t = IcMine.Replace(m.Groups["t"].Value.Trim(), string.Empty).Trim();
            t = Regex.Replace(t, @"^(?:所有的?|全部的?|那个|这个|那场|这场|那节|这节)(?=\S{2})|的$", string.Empty);
            return t.Length < 2 || t.StartsWith("there ", StringComparison.OrdinalIgnoreCase) || IcNoName.IsMatch(t) ? null : t;
        }
    }

    /// <summary>
    /// 「我的考试都在日历里了吗」, "is the dentist in my calendar yet?" (12-25): what the calendar holds is told by the program. It is the question when that thing is; with none, that is said, and
    /// how to add it. Before, a guide page on adding entries came up, or a model said yes to what was never there.
    /// </summary>
    private async Task<(ChatReply? Told, string Message)> StandsThereAsync(string message, CancellationToken ct)
    {
        if (message.Length <= 60 && IcIt.IsMatch(message)) return (null, message.Any(SearchTerms.IsCjk) ? "它是什么时候" : "when is it?");
        if (InCalendarAsked(message) is not { } thing) return (null, message);
        var when = message.Any(SearchTerms.IsCjk) ? thing + "是什么时候" : message.Contains("kalendar", StringComparison.OrdinalIgnoreCase) ? "bila " + thing + "?" : "when is my " + thing + "?";   // never shown; without "my" a name that begins with a capital was not read ("is my ABC551 final exam in the calendar?" got no, 12-25)
        // a day in it, or a question that is still open: the ways after this one read it as the question when it is
        if (CurrentFrame is { Waiting: not "none" } || JustPasted() || ImageEvents.DatesIn(when, FrameClock().Date).Count > 0) return (null, when);
        var known = await NamesThereAsync(ct).ConfigureAwait(false);
        var asked = OtherTongue.Of(LocalMalay.Plainly(when, known), known);
        if (await WhenIsAsync(asked, missing: true, ct).ConfigureAwait(false) is { } told && !told.Answer.StartsWith(DayMessages.T176("\u0001", false).Split('\u0001')[0], StringComparison.Ordinal))
        {
            var lead = FrameMessages.T88Line("\u0001").Split('\u0001')[0];
            return (told.Answer.StartsWith(lead, StringComparison.Ordinal) ? told with { Answer = FrameMessages.T265Yes() + told.Answer[lead.Length..] } : told, message);
        }

        var none = FrameMessages.T265(thing);
        Remember(message, none, true, unsent: true);
        return (FrameReply(none), message);
    }
}
