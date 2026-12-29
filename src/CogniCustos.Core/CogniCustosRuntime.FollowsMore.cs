using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, long talks with something else in between: "when is the dentist?", "what should I bring?", "move it to the 29th" (nothing was moved); "tell my group about it" (the text was "This is about it.");
/// 「第一个做完了」, "mark it as done", 「那还剩什么」 after the tasks were told; "I can't make it, any other free time that day?" and then "2pm then".
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The Malay sentence as it was typed, when this turn reads it in other words.</summary>
    private string? _typedMalay;

    /// <summary>The one thing told of last, also after other questions.</summary>
    private (string Line, DateTime? Day, int Turn)? _toldOne;

    /// <summary>The turn that told of tasks, or marked one as done.</summary>
    private int _tasksSpoken = -99;

    /// <summary>The entry the student cannot come to, while another time for it is looked for.</summary>
    private (FocusThing Of, int Turn)? _otherTime;

    private static readonly Regex
        FmPoints = new(@"\b(?:it|that|this)\b|它|这个|那个", Loose),
        FmPointsOnly = new(@"(?:改|写|变|缩|压|分|列|整理)(?:成|为|到)\s*[一二两三四五六七八九十\d]+\s*[点条句段][吧啊呀。！!\s]*$", Loose),
        FmLeft = new(@"^(?:那么?|所以|现在|然后|好的?|嗯|ok|[，,\s])*(?:我)?(?:总共|一共)?(?:还)?(?:剩下?|有|差|欠)(?:着)?(?:什么|啥|哪些|几[个件项]|多少)(?:没(?:有)?(?:做|交|写|弄|完成)|要(?:做|交|写))?(?:了|的|呢|啊)?[?？。\s]*$"
            + @"|^(?:(?:so|and|ok(?:ay)?|then|now|great|cool)[,\s]+)*(?:what(?:['’]?s|\s+is|\s+else\s+is|\s+do\s+I\s+have)?\s+(?:still\s+)?left(?:\s+(?:to\s+do|then|now|for\s+me))*|what(?:['’]?s|\s+is)\s+(?:still\s+)?(?:remaining|outstanding|next)|what\s+remains|what\s+else(?:\s+(?:is\s+there|do\s+I\s+have))?|anything\s+else(?:\s+(?:left|due))?|how\s+many\s+(?:are\s+)?left)\s*[?.]*\s*$", Loose),
        FmElseAlone = new(@"^(?:那么?|[，,\s])*(?:还有(?:什么|啥|别的|其他的?|呢)?(?:安排|事(?:情|儿)?)?)(?:吗|呢|么)?\s*[?？。]*$|^(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what|anything|something)\s+else(?:\s+(?:on|then|is\s+there|do\s+I\s+have))?\s*[?.]*$", Loose),
        FmOtherTimeEn = new(@"\b(?:can(?:['’]?t|\s*not)|won['’]?t\s+be\s+able\s+to)\s+(?:make|do|go|attend|come)\b|\b(?:another|other|different|better|new)\s+(?:(?:free|open|possible)\s+)?(?:time|slot|day|date)s?\b|\breschedule\b", Loose),
        FmOtherTimeZh = new(@"去不了|来不了|赶不上|赶不及|没法去|没办法去|不能去|没空去|(?:换|改|另外?找|别的|其他|另一?)个?(?:空的?)?(?:时间|日子|时段|一?天)", Loose),
        FmTakesZh = new(@"^(?:(?:那么?|就|好的?|行|嗯|可以|ok)[，,\s]*)*(?:(?:改|换|挪|定|约|放)(?:到|在|成)?|选|要)?\s*(?<when>[^，,。？?！!\n]{2,16}?)\s*(?:吧|好了|就行|可以|行|这个时间|那个时间|开始)*[。！!\s]*$", Loose),
        FmTakesEn = new(@"^\s*(?:(?:ok(?:ay)?|great|cool|then|so|yes|yeah|alright|let['’]?s\s+(?:do|go\s+(?:with|for)|make\s+it|take|say)|i(?:['’]?ll|\s+will)\s+(?:take|go\s+(?:with|for))|make\s+it|take|do|go\s+(?:with|for)|choose|at|on)[,\s]+)*(?<when>[^,?!\n]{2,30}?)(?:\s+(?:then|please|it\s+is|works(?:\s+for\s+me)?|is\s+(?:fine|good|ok(?:ay)?|better)|sounds\s+good|instead))*\s*[.!]*\s*$", Loose),
        FmNoChoice = new(@"[?？]|\b(?:what|how)\s+about\b|呢|吗|怎么样|如何|行不行|可不可以", Loose);

    private const string FmWhoEn = @"(?:(?:my|our|the)\s+(?!calendar|tasks?\b|list|time|date|file|notes?\b|program|app\b|reminder|task|plan|day|schedule)[a-z]+(?:[\s-](?!about\b|of\b|on\b|know\b|the\b|that\b|this\b|it\b|new\b|please\b|pls\b|too\b|now\b|also\b|then\b|again\b|later\b|for\b)[a-z]+)?|every(?:one|body)(?:\s+(?:else|in\s+(?:my|the)\s+(?:group|team|class)))?|them(?:\s+all)?|him|her|(?:the\s+)?others|the\s+rest(?:\s+of\s+(?:my|the)\s+(?:group|team|class))?"
        + @"|(?:dr|prof|mr|mrs|ms|miss)\.?\s+(?-i:[A-Z][a-z]+)|(?-i:[A-Z][a-z]+)(?:\s+and\s+(?-i:[A-Z][a-z]+))?)";
    private const string FmWhoZh = @"(?:(?:我|我们|咱们?|全)?(?:的)?(?:组员|小组|组里|队友|同学|室友|舍友|朋友|大家|班上|班里|群里|组长|班长|老师|导师|教授|助教|家人|爸妈|妈妈|爸爸|对方)(?:们|的人|那边|们那边)?|大家|各位|他们?|她们?|所有人|全组|全班|小[\u4e00-\u9fff]|[A-Z][a-z]+|[\u4e00-\u9fff]{1,2}(?:老师|教授|同学|博士))";

    private static readonly Regex
        FmTellEn = new(@"^\s*(?:(?:ok(?:ay)?|and|so|then|now|great|cool|thanks?|also|please|pls|yes|alright)[,.!\s]+)*(?:(?:can|could|would|will)\s+you\s+(?:please\s+)?(?:help\s+me\s+(?:to\s+)?)?|help\s+me\s+(?:to\s+)?)?(?:(?:let|tell|inform|notify|update|message|text)\s+(?<who>" + FmWhoEn + @")(?:\s+know)?"
            + @"|(?:write|draft|send|make|prepare)\s+(?:me\s+)?(?:an?\s+|the\s+)?(?:(?:short|quick|brief|little)\s+)*(?:message|msg|text|note|notice|announcement)\s+(?:to|for)\s+(?<who>" + FmWhoEn + @"))(?:\s+(?:about|of|on)\s+(?:it|that|this|(?:the|this|that)\s+(?:change|move|new\s+(?:time|date|day)|update|news))|\s+(?:the\s+)?(?:new\s+(?:time|date|day)|change|news))?(?:\s+(?:please|pls|too|as\s+well|for\s+me|now))*\s*[.!?]*\s*$", Loose),
        FmTellZh = new(@"^(?:(?:好的?|行|那么?|然后|再|顺便|也|对了|嗯|就|所以|可以|麻烦你?|请|帮我|替我|帮忙|给我|你|能不能|能)[，,\s]*)*(?:(?:告诉|通知|转告|知会)(?:一下|一声)?(?<who>" + FmWhoZh + @")(?:一下|一声)?(?:这(?:个|件)?(?:事情?|消息|改动|变动)|新的?时间|改(?:了)?时间的?事?|改期的?事?)?"
            + @"|(?:跟|给|和|向|对)(?<who>" + FmWhoZh + @")(?:说|讲|发|写|通知)(?:一?[个条份]|一下|一声)?(?:消息|信息|通知|微信|短信)?(?:说?(?:一下|一声))?(?:这(?:个|件)?(?:事情?|消息|改动))?|(?:写|发|拟|编)(?:一?[个条份段])?(?:消息|信息|通知|微信|短信|话)?(?:告诉|通知|给|跟)(?<who>" + FmWhoZh + @")(?:说?(?:一下|一声))?)(?:吧|呗|啊|呀|哦|吗)*[。.！!？?\s]*$", Loose);

    /// <summary>An order about "it" that only fits an entry or a task: another day or hour, further on, away, a reminder. A question may be about what was said in between.</summary>
    private bool OrdersIt(string message)
    {
        if (_afterModel && FmPointsOnly.IsMatch(message) || message.Length > 80) return false;   // 「改成三点」 of a text the model wrote: three points
        return ShiftSaid(message) is not null || AsksToDelete(message) || (ChangeAsked.IsMatch(message) || FmPoints.IsMatch(message) && !AsksByForm(message)) && (SaysWhen(message) || BareHourIn(message) is not null);
    }

    // another time for it -------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>"I can't make it, any other free time that day in the afternoon?", then "2pm then", 「那就两点吧」: the time that is taken is for that entry.</summary>
    private string? ThatTimeThen(string message, bool english)
    {
        if (_otherTime is not var (it, asked) || _turnNo - asked is < 1 or > 3 || message.Length > 45 || FmNoChoice.IsMatch(message) || ChangeAsked.IsMatch(message) && !english) return null;
        if ((english ? FmTakesEn : FmTakesZh).Match(message) is not { Success: true } m || m.Groups["when"].Value.Trim() is not { Length: > 1 } when) return null;
        var today = FrameClock().Date;
        var said = english && !SaysDay(when) && !when.StartsWith("at ", StringComparison.OrdinalIgnoreCase) ? "at " + when : when;
        var hour = HourSaid.IsMatch(said) || BareHourIn(said) is not null;
        if (!hour && !SaysDay(when) || !OnlyWhen(HalfWords.Replace(IntentFrame.WithMonth(said, today), " "))) return null;
        _otherTime = null;
        var day = SaysDay(when) ? (DateTime?)null : _dayBefore is ({ Days: [var one] }, var turn) && turn >= asked ? one.Date : it.Day;
        var on = day is { } d ? DayText(d, english) : string.Empty;
        return english ? $"move the {it.Name} to {(on.Length > 0 ? on + " " : string.Empty)}{(on.Length > 0 || !hour ? said : when)}" : $"把{it.Name}改到{on}{when}";
    }

    // the thing that is called something like it --------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>「还书」 of 「还图书馆的书」, "the library book" of "Return library book": the one name that holds what was said, in its order; null when none or several do.</summary>
    private static string? LooselyCalled(string words, IReadOnlyList<string> names)
    {
        var fits = names.Where(n => words.Any(SearchTerms.IsCjk) ? InOrder(words, n) : Words(words) is { Count: > 0 } said && said.All(w => Words(n).Contains(w))).ToList();
        return fits is [var only] ? only : null;

        static bool InOrder(string said, string name)
        {
            var at = 0;
            var letters = said.Where(char.IsLetterOrDigit).ToList();
            foreach (var c in name) if (at < letters.Count && c == letters[at]) at++;
            return letters.Count > 1 && at == letters.Count && name.Contains(letters[0]) && name.Contains(letters[^1]);
        }

        static List<string> Words(string s) => Regex.Matches(s.ToLowerInvariant(), "[a-z0-9]+", RegexOptions.CultureInvariant).Select(m => m.Value).Where(w => w is not ("the" or "my" or "our" or "a" or "an" or "that" or "this" or "of" or "one")).ToList();
    }

    // news for the others -------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>"tell my group about it", "let them know", 「帮我跟组员说一声」 right after something was changed, put down or told of: the request with the news in it.</summary>
    private async Task<string?> NewsForOthersAsync(string message, CancellationToken ct)
    {
        // "add badminton on thursday" was asked its hour, and the talk went on with the group meeting: that question is left behind, and "tell the others" is of the meeting
        var leftBehind = CurrentFrame is { Waiting: not "none" } open1 && _lastAtOnce is { } done0 && _turnNo - done0.Turn <= 2 && _talkSoFar.LastOrDefault(t => t.Turn == done0.Turn) is { Said.Length: > 0 } told0 && open1.LastUsed <= told0.At;
        if (message.Length > 90 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } && !leftBehind) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        // "tell mia the meeting moved to 4", 「跟米娅说小组会改到四点了」: a message to her; the calendar was moved at once instead (12-26)
        if ((english ? FmTellNameEn : FmTellNameZh).Match(message) is { Success: true } toHer && !AsksByForm(toHer.Groups["t"].Value) && toHer.Groups["w"].Value.Trim() is { Length: > 0 } her)
            return english ? $"let {her} know: {toHer.Groups["t"].Value.Trim()}" : $"帮我告诉{her}：{toHer.Groups["t"].Value.Trim()}";
        // "tell my group when the meeting is", 「告诉组员小组会的时间」: that thing's day and hour, in words for them ("Hi! When the meeting is.", 12-26)
        if ((english ? SlTellOfEn : SlTellOfZh).Match(message) is { Success: true } of && !SlPronoun.IsMatch(of.Groups["x"].Value.Trim()) && await SlThingAsync(of.Groups["x"].Value, ct).ConfigureAwait(false) is { } thing
            && await NewsAsync(english, _typedMalay is not null, of.Groups["who"].Value.Trim(), ct, thing).ConfigureAwait(false) is { } its)
            return english ? $"let {of.Groups["who"].Value.Trim()} know: {its}" : $"帮我告诉{of.Groups["who"].Value.Trim()}：{its}";
        if (english && Regex.IsMatch(message, @"^\s*(?:please\s+)?tell\s+(?:them|him|her|everyone)\s+about\s+(?:me|us|myself)\s*[.!?]*\s*$", Loose)) return "let them know";   // about what of them is asked
        if ((english ? FmTellEn : FmTellZh).Match(message) is not { Success: true } m) return null;
        // nothing was changed or told that they could be told of: what it should say is asked, and no text says "This is about it." (12-25)
        if (await NewsAsync(english, _typedMalay is not null, m.Groups["who"].Value.Trim(), ct).ConfigureAwait(false) is not { } news) return _last.Answer is null && _wrote is null ? english ? "let them know" : "帮我跟组员说一声" : null;
        var who = m.Groups["who"].Value.Trim();
        Log?.Invoke("a text for others about what was changed or told last");
        return english ? $"let {who} know: {news}" : $"帮我告诉{who}：{news}";
    }

    private static readonly Regex
        FmTellNameEn = new(@"^\W*(?:(?:and|also|then|ok(?:ay)?|so|please|pls|hey)[,\s]+)*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:(?:tell|text|message|inform|notify)\s+(?<w>NAME)\s+(?:that\s+)?|let\s+(?<w>NAME)\s+know\s+(?:that\s+)?)(?<t>(?:the|our)\s[^?\n]{6,90}?)\W*$".Replace("NAME", @"(?!me\b|us\b|them\b|him\b|her\b|everyone\b|everybody\b|people\b|the\b|my\b|our\b|about\b|what\b|which\b|when\b|how\b|if\b|whether\b|that\b|it\b)[A-Za-z]{2,14}(?:\s+and\s+[A-Za-z]{2,14})?", StringComparison.Ordinal), Loose),
        FmTellNameZh = new(@"^\W*(?:那么?|然后|再|也|顺便|请|麻烦|对了|[，,\s])*(?:你)?(?:帮我|替我)?(?:(?:跟|和|对)(?<w>WHO)(?:说|讲)(?!好|定|过|清楚|明白)(?:一声|一下)?|(?:告诉|转告)(?:一下)?(?<w>WHO))[，,：:\s]*(?<t>(?:小组|会议|组会|讨论|聚餐|课|明天|后天|今天|下周|周[一二三四五六日天]|时间|地点|(?:我|咱们?|我们)把)[^？?\n]{0,60}?(?:改|挪|换|推|取消|提前|延)[^？?\n]{0,40}?)[。！!\s]*$".Replace("WHO", "(?!我|你|大家|他们|她们|各位|所有人|组员|同学)[^，,。：:\\s说讲好定小组会]{1,6}?|小[\\u4e00-\\u9fff]", StringComparison.Ordinal), RegexOptions.CultureInvariant);

    private static readonly string[] MalayMonthNames = ["Januari", "Februari", "Mac", "April", "Mei", "Jun", "Julai", "Ogos", "September", "Oktober", "November", "Disember"];

    private static readonly Regex
        FmPronoun = new("^(?:him|her|them|他|她|他们|她们|人家|对方)$", Loose),
        FmWithEn = new(@"\s+with\s+(?<w>[^,]{2,30})$", Loose),
        FmWithZh = new(@"^(?:和|跟|与|同)(?<w>[^，,。\s]{1,6}?)(?:一起)?(?=[吃打看去开见做逛聊喝玩聚]|讨论|复习)", RegexOptions.CultureInvariant),
        FmDoes = new(@"^(?:和|跟|与|去|来|打|吃|喝|看|见|开|上|做|写|复习|讨论|跑|游|逛|买|取|还|练|聚|参加|准备|交)", RegexOptions.CultureInvariant);

    /// <summary>"lunch with Mia", told to her: "the lunch".</summary>
    private static string ToThemOf(string title, string who) => (title.Any(SearchTerms.IsCjk) ? FmWithZh : FmWithEn).Match(title) is { Success: true } with
        && (FmPronoun.IsMatch(who) || who.Length > 1 && with.Groups["w"].Value.Contains(who, StringComparison.OrdinalIgnoreCase)) && title.Remove(with.Index, with.Length).Trim() is { Length: > 1 } rest ? rest : title;

    private async Task<string?> NewsAsync(bool english, bool malay, string who, CancellationToken ct, FocusThing? named = null)
    {
        // (the turn is not counted yet, so "one turn back" is the turn before this one)
        // "is that ok for the dentist too" between the change and "tell the others": a question moves nothing, and the news is still that change (12-27)
        var back = _lastAtOnce is { } moved0 && _turnNo - moved0.Turn == 2 && _last.Said is { Length: > 0 } between && (AsksByForm(between) || OrdersNothing(between)) ? 2 : 1;
        var it = named ?? await FocusAsync(back, ct).ConfigureAwait(false);
        string Day(DateTime d) => malay ? $"{MalayDates.Weekday(d.DayOfWeek)}, {d.Day} {MalayMonthNames[d.Month - 1]}" : english ? d.ToString("dddd d MMMM", CultureInfo.InvariantCulture) : $"{d.Month}月{d.Day}日（{RelativeDates.ZhWeekdays[(int)d.DayOfWeek]}）";
        string Name(string title) => !english ? ToThemOf(BareName(title), who) : ToThemOf(BareName(title), who) is var t && t.Length > 1 && char.IsUpper(t[0]) && t.Split(' ')[0][1..].All(char.IsLower) ? char.ToLowerInvariant(t[0]) + t[1..] : ToThemOf(BareName(title), who);
        if (named is null && ChangedLast() is { } last && _lastAtOnce is { } done && _turnNo - done.Turn <= back && (it is null || it.Name.Equals(last.Title, StringComparison.OrdinalIgnoreCase) || NamesTitle(last.Title, it.Name)))
        {
            var c = Gate.Get(done.Id)?.Changes is [var first, ..] ? first.Payload : string.Empty;
            var task = Field(c, "due").Length > 0;
            var until = TimeOnly.TryParse(Field(c, "end"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) ? end : (TimeOnly?)null;
            var hours = Hours(last.Start, until);
            if (_renamed is { } other && other.Id == done.Id)
                return malay ? $"{Capital(other.Old)} kini dinamakan {other.New}. Masanya kekal, {Day(last.Day)}{hours}." : english ? $"The {Name(other.Old)} is now called \"{other.New}\". It is still on {Day(last.Day)}{hours}." : $"{other.Old}改名叫「{other.New}」了，时间不变：{Day(last.Day)}{hours}。";
            // only the place is another one: "the meeting is on Zoom now", then "tell the others"
            if (!task && Field(c, "place") is { Length: > 0 } place && WasPlace(c) != place && (last.WasDay is null || last.WasDay == last.Day) && (last.WasStart is null || last.WasStart == last.Start))
                return malay ? $"{Capital(BareName(last.Title))} kini di {place}. Masanya kekal sama, {Day(last.Day)}{hours}."
                    : english ? $"The {Name(last.Title)} is now {FrameMessages.PlaceEn(place)}. The time stays the same, {Day(last.Day)}{hours}." : $"{Name(last.Title)}的地点改成{(place[0] < 128 ? " " + place + " " : place)}了，时间不变：{Day(last.Day)}{hours}。";
            var moved = last.WasDay is { } was && was != last.Day ? Day(was) : string.Empty;
            var before = last.WasStart is { } old && old != last.Start ? Short(old) : string.Empty;
            if (malay) return $"{Capital(BareName(last.Title))} kini pada {Day(last.Day)}{hours}.{(moved.Length > 0 ? $" Asalnya pada {moved}{(before.Length > 0 ? ", " + before : string.Empty)}." : before.Length > 0 ? $" Asalnya pada pukul {before}." : string.Empty)}";
            if (english)
            {
                var then = moved.Length > 0 ? $" It was on {moved}{(before.Length > 0 ? " at " + before : string.Empty)}." : before.Length > 0 ? $" It was at {before}." : string.Empty;
                return $"The {Name(last.Title)} is now {(task ? "due " : string.Empty)}on {Day(last.Day)}{hours}.{then}";
            }

            var from = moved.Length > 0 ? $"，原来是{moved}{before}" : before.Length > 0 ? $"，原来是{before}" : string.Empty;
            return $"{Name(last.Title)}{(task ? "的截止" : string.Empty)}改到{Day(last.Day)}{hours}了{from}。";
        }

        if (it is null) return null;
        if (malay) return $"{Capital(BareName(it.Name))} {(it.Task ? "perlu dihantar pada" : "pada")} {Day(it.Day)}{Hours(it.Start, it.End)}.";
        return english ? $"The {Name(it.Name)} is {(it.Task ? "due " : string.Empty)}on {Day(it.Day)}{Hours(it.Start, it.End)}." : it.Task ? $"{Name(it.Name)}要在{Day(it.Day)}{Hours(it.Start, null)}之前交。" : $"{Name(it.Name)}{(FmDoes.IsMatch(Name(it.Name)) ? "的时间是" : "在")}{Day(it.Day)}{Hours(it.Start, it.End)}。";

        static string? WasPlace(string payload)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("was", out var was) && was.ValueKind == System.Text.Json.JsonValueKind.Object && was.TryGetProperty("place", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String ? p.GetString() : string.Empty;
        }

        string Hours(TimeOnly? from, TimeOnly? to) => from is not { } a ? string.Empty
            : malay ? $", {a:HH:mm}{(to is { } till && till > a ? $" hingga {till:HH:mm}" : string.Empty)}" : english ? $", {Short(a)}{(to is { } b && b > a ? " to " + Short(b) : string.Empty)}" : Short(a) + (to is { } e && e > a ? "到" + Short(e) : string.Empty);
        static string Capital(string t) => t.Length > 0 ? char.ToUpperInvariant(t[0]) + t[1..] : t;
        string Short(TimeOnly at) => malay ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : english ? at.ToString(at.Minute == 0 ? "htt" : "h:mmtt", CultureInfo.InvariantCulture).ToLowerInvariant() : Plainly(at, false);
    }

    // a task that is there --------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The line of an open task of the same name that is due at the same time; null when there is none.</summary>
    private async Task<string?> SameTaskAsync(string title, string? due, CancellationToken ct)
    {
        static string Core(string t) => Regex.Replace(FxTakesVerb.Replace(BareName(t), string.Empty), @"^(?:the|my|our)\s+|[\s\p{P}]+", string.Empty, Loose).ToLowerInvariant();
        var name = Core(title);
        if (due is null || name.Length < 2 || (await Tasks.ListAsync(ct).ConfigureAwait(false)).FirstOrDefault(t => !t.Done && t.Due == due && (Core(t.Title) == name || TpHolds(title, t.Title))) is not { } there) return null;
        return (await AheadAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Task && a.Title == there.Title) is { Line: { Length: > 0 } line } ? line : null;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: the same task is there already, due at the same time.</summary>
    public static string T268(string line) => PromptLanguage.A($"任务里已经有这一条：{line}。没有重复加。", $"That is in your tasks already: {line}. Nothing was added twice.", $"Tugas itu sudah ada: {line}. Tiada apa-apa ditambah dua kali.");
}
