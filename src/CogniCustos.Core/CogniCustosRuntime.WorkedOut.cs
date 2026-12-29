using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27, the second two packs nobody had seen (205 sentences, 25 of them answered wrongly). In about half of those the reader we trained was right, or as good as right, and what was missing is something the
// program can work out by itself, better than a small model can: the day of what the talk leans on, a room that looks like an hour, which of two of one name is the morning one, a name that begins with a verb.
// So the plain sentences of the trained reader are looked over once, before anything else looks at them. Nothing here writes: a new thing waits as a card, and a change goes the way every change goes.
public sealed partial class CogniCustosRuntime
{
    // a day the program worked out for the reading in hand; the checks take it for a day that was said
    private DateTime? _workedDay;

    private static readonly Regex
        // "they change room, now 3.14", 「教室改到 205」: a number right behind the word for a room
        WoRoom = new(@"\b(?:room|rm|venue|class(?:room)?|lab|hall|building|block|level|floor|office|studio)\b[^.!?\d]{0,24}?(?<r>\d{1,3}[.\-]\d{1,3}[A-Za-z]?|[A-Za-z]?\d{2,4}[A-Za-z]?)(?![\d:]|\s*(?:am|pm|o['’]?clock|mins?\b|minutes?|h\b|hours?|people|pax))"
            + @"|(?:教室|房间|课室|机房|会议室|地点|考场)[^。！？!?\d]{0,10}?(?<r>\d{1,3}[.\-]\d{1,3}|[A-Za-z]?\d{2,4}[A-Za-z]?)(?![\d:点时号人分])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        // 「暑期建模课明天写地点写线上。」
        WoPlaceZh = new(@"^(?:把)?(?<d>[今明后]天|(?:这|下|本)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[日号])?的?(?:写|改|换)?的?地点(?:写|改成|改到|换成|换到|改为|是|改|换)(?<p>[^。，,]{1,30}?)\s*[。！!]*$", RegexOptions.CultureInvariant),
        WoStarts = new(@"^\u0001\s+(?:will\s+)?(?:now\s+)?(?:starts?|begins?)\s+(?:now\s+)?(?:at\s+|from\s+)?(?<h>[^\u0001]{1,40}?)\s*[.!]*$|^\u0001(?:现在)?(?:改|从)?(?<h>[^\u0001，,]{1,16}?)开始\s*[。！!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoIsOn = new(@"^\u0001\s+is\s+now\s+(?:on\s+|at\s+)(?<h>[^\u0001]{1,40}?)\s*[.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoEnds = new(@"^\u0001\s+(?:will\s+)?(?:now\s+)?(?:ends?|finish(?:es)?)\s+(?:now\s+)?(?:at\s+)?(?<h>[^\u0001]{1,40}?)\s*[.!]*$|^\u0001(?<h>[^\u0001，,]{1,16}?)结束\s*[。！!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoOnline = new(@"^(?:move|change|switch|make|set|put)\s+\u0001\s+(?:to\s+|on\s+|be\s+)?(?<p>online|zoom|teams|google\s+meet|webex|in[\s-]person)\s*[.!]*$|^(?:把)?(?:(?<d>[今明后]天|(?:这|下|本)?个?(?:周|星期|礼拜)[一二三四五六日天])的?)?\u0001(?<d>[今明后]天|(?:这|下|本)?个?(?:周|星期|礼拜)[一二三四五六日天])?(?:也)?(?:改|换|转)(?:成|到|为|去)?(?<p>线上|网上|网课|腾讯会议|Zoom|Teams|online|线下)(?:上课?|开|进行)?\s*[。！!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoWakes = new(@"^(?<a>加(?:一?个)?)(?:叫我起床|叫醒我)(?=[，,。]|$)|^(?<a>add\s+(?:a\s+)?)wake\s+me(?:\s+up)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoBeforeIt = new(@"闹钟|起床|出门|出发|叫醒|集合|\b(?:alarm|wake|get\s+up|leave|leaving|set\s+off|head\s+out)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoHour = new(@"\bat\s+(?<t>(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?)(?![\d:]|\.\d)|(?<t>(?:1[0-2]|[1-9]|十[一二]?|[一二两三四五六七八九])点(?:半|一刻|三刻|[0-5]\d分?)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoAnyDay = new(@"\b(?:on\s+)?(?:(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*,?\s+)?\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b|\b(?:on\s+)?(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\b(?:today|tomorrow|tonight)\b|\d{1,2}月\d{1,2}[日号](?:\s*(?:周|星期|礼拜)[一二三四五六日天])?|(?:这|下|本)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoHadHour = new(@"^move\s+(?:the\s+|my\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm|o['’]?clock)?)\s+\u0001\s+to\s+(?<r>[^\u0001]{1,30}?)\s*[.!]*$|^move\s+(?:the\s+|my\s+)?\u0001\s+at\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\s+to\s+(?<r>[^\u0001]{1,30}?)\s*[.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoToday = new(@"\b(?:today|tonight|this\s+(?:morning|afternoon|evening))\b|今天|今晚", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoWeekday = new(@"\b(?:on\s+)?(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoNotBare = new(@"\b(?:this|next|last|following)\s+(?:mon|tue|wed|thu|fri|sat|sun)|(?:这|本|下|上)个?(?:周|星期|礼拜)[一二三四五六日天]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        // "so im free after lunch then", 「那下午我没事了吧」: said, and meant as a question
        WoFreeEn = new(@"^\W*(?:(?:ok(?:ay)?|so|and|then|but|well|right|wait)[,\s]+)+i(?:['’]?m|\s+am)\s+(?:all\s+|completely\s+)?free\s+(?<w>(?:on\s+)?[^?.!]{3,40}?)(?:[,\s]+(?:then|right|yeah|huh|yes)\s*[?.!]*|\?+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoFreeZh = new(@"^\W*(?:那么?|所以|这样)[，,\s]*(?:我)?(?<w>[^，,。？！?!]{0,8}?(?:上午|中午|下午|晚上|早上|傍晚|[点天]))(?:我)?(?:就|都|是|应该|就是)*(?:有空|没事|空着|没安排|没别的事)(?:了|咯|喽|啦|嘛)?(?:吧|对吧|是吧|对不对|是不是|[？?])[？?！!。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>The plain sentences of the trained reader with what the program itself can work out.</summary>
    private Meaning WorkedOut(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        _workedDay = null;
        (_workedHours, _countedDays) = ([], []);
        if (!(ReadsBeside ?? TrainedReader)) return read;
        read = MwByWords(read, said, lines, before);   // MoreByWords.cs
        if (read.Kind == MeaningReader.Order) read = read with { Say = NwByTheirWords(NwStillAsked([.. read.Say], lines), said, lines) };
        // 「提纲列了十二个问题，删到五个」, read as 「把访谈提纲改成五个问题」: nothing in the words gives anything another name (12-27)
        // 「夜市改成看电影」, and then 「看完大概十一点」: while the new name waits, the calendar knows the thing under its old one (12-27)
        if (read.Kind is MeaningReader.Order or MeaningReader.Ask && _nowCalled.Count > 0)
            read = read with { Say = [.. read.Say.Select(s => _nowCalled.Where(n => !lines.Any(l => l.Name.Equals(n.Now, StringComparison.OrdinalIgnoreCase)) && !(MeantRenames.IsMatch(s.Trim()) && s.TrimEnd('.', '。', ' ').EndsWith(n.Now, StringComparison.OrdinalIgnoreCase))).Aggregate(s, (t, n) => t.Replace(n.Now, n.Was, StringComparison.OrdinalIgnoreCase)))] };
        if (read.Kind == MeaningReader.Order && read.Say.Any(s => MeantRenames.IsMatch(s.Trim())) && !MeantNameSaid.IsMatch(said) && !NtOtherName.IsMatch(said) && !NwRenamed.IsMatch(said) && !NwJoins.IsMatch(said) && !read.Say.Any(s => CwRename.Match(s.Trim()) is { Success: true } calls && Regex.IsMatch(said, @"\b(?:make|call|name)\s+(?:it|that|this)\s+(?:an?\s+|the\s+)?" + Regex.Escape(calls.Groups["to"].Value.Trim(' ', '.', '"')), RegexOptions.IgnoreCase)) && !read.Say.Where(s => MeantRenames.IsMatch(s.Trim())).All(s => NtRenameFits(s, said)))
        {
            NoteMeant("no word of another name: left out");
            read = read.Say.Where(s => !MeantRenames.IsMatch(s.Trim())).ToList() is { Count: > 0 } rest0 ? read with { Say = rest0 } : new Meaning(MeaningReader.Chat, read.Lean, []);
        }

        if (read is { Kind: MeaningReader.Ask, Say: [{ } plain9] }) read = read with { Say = [NtAskPlain(plain9, lines)] };
        // "and is that week nine or", read as "When is Oral presentation?"
        if (read is { Kind: MeaningReader.Ask, Say: [{ } when9] } && NtWeekNumber.IsMatch(said) && NtWhenIs.Match(when9.Trim()) is { Success: true } its9) read = read with { Say = [when9.Any(SearchTerms.IsCjk) ? $"{its9.Groups["x"].Value.Trim()}是第几周？" : $"Which week is {its9.Groups["x"].Value.Trim()}?"] };
        var chinese = said.Any(SearchTerms.IsCjk);
        if (read.Kind == MeaningReader.Chat && (chinese ? WoFreeZh : WoFreeEn).Match(said) is { Success: true } free)
        {
            var when = free.Groups["w"].Value.Trim();
            if (AkDaysOf(when).Count == 0 && before.Count > 0 && (AkDaysOf(OneSpelling.Of(before[^1].Said)) is [var d1] ? d1 : (DateTime?)null) is { } ofBefore) (_workedDay, when) = (ofBefore, chinese ? DayText(ofBefore, false) + when : $"on {DayText(ofBefore, true)} {when}");
            read = read with { Kind = MeaningReader.Ask, Say = [chinese ? $"{when}有空吗？" : $"Am I free {when}?"] };
            NoteMeant("meant as a question: " + read.Say[0]);
            return read;
        }

        // 「我手机上能删不」: the program is on this computer only, and that comes first (12-27: it got the page on the calendar file)
        if (read is { Kind: MeaningReader.App, Say.Count: > 0 } && WoOnPhone.Match(said) is { Success: true } phone9 && !Regex.IsMatch(said, @"导出|同步|传|手机日历|\b(?:export|sync|send|calendar\s+file)\b|\bphone(?:['’]?s)?\s+calendar\b|\b(?:get|put|have|add|import|move|take)\b.{0,24}\bcalendar\b", Loose))
            return read with { Lean = string.Empty, Say = [said.Any(SearchTerms.IsCjk) ? "手机上能用这个程序吗？" : "Can I use this app on my phone?"] };
        if (read.Say.Count == 0 || read.Kind is not (MeaningReader.Order or MeaningReader.Ask)) return read;
        read = QdSplit(read, said);
        var names = lines.Select(l => l.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
        var say = (read.Kind == MeaningReader.Order ? NtTidy([.. read.Say], said, lines) : [.. read.Say]).Select(s => s.Trim()).Select(s => read.Kind == MeaningReader.Order ? WoWithDay(WoOrder(s, said, names), read.Lean.Trim(), said, lines, before) : WoAskedDay(s, read.Lean.Trim(), said, lines)).ToList();
        if (read.Kind == MeaningReader.Order) say = [.. NextTo(TbHalfAfter(TbHalfBefore(TbAlsoNew([.. say.Select(s => TbOfCard(s, said, lines))], said, lines), read.Lean.Trim(), said, lines), said, lines), read.Lean.Trim(), said, lines).Select(s => TbAtNoon(s, said, lines))];
        if (say.SequenceEqual(read.Say.Select(s => s.Trim()))) return read;
        NoteMeant("worked out: " + string.Join(" // ", say));
        return read with { Say = say };
    }

    /// <summary>A place that was written like an hour, and a plain sentence that begins with the name.</summary>
    private static string WoOrder(string one, string said, List<string> names)
    {
        if (DxMasked(one, names) is not (var name, var bare)) return one;
        var chinese = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, @"^\s*(?:move|set|make|add|delete|mark|rename)\b", RegexOptions.IgnoreCase);
        // "Remind me two days before Scholarship form is due.": before it
        if (Regex.Match(one, @"^(?<l>remind\s+me\s+.+?\s+before\s+.+?)\s+(?:is\s+due|is|starts?|begins?)\s*\.?$", RegexOptions.IgnoreCase) is { Success: true } lead9 && lead9.Groups["l"].Value.EndsWith(name, StringComparison.OrdinalIgnoreCase)) return lead9.Groups["l"].Value + ".";
        if (chinese && !bare.Contains("\u0001的地点写", StringComparison.Ordinal) && WoPlaceZh.Match(bare.Replace("\u0001", string.Empty)) is { Success: true } placed) return $"{(placed.Groups["d"].Length > 0 ? placed.Groups["d"].Value + "的" : string.Empty)}{name}的地点写{placed.Groups["p"].Value.Trim()}。";
        if (WoRoom.Match(said) is { Success: true } room && FaMoves.Match(bare) is { Success: true } to && to.Groups["h"].Value.Trim().Equals(room.Groups["r"].Value, StringComparison.OrdinalIgnoreCase)) return chinese ? $"{name}的地点写{room.Groups["r"].Value}。" : $"Set the place of {name} to {room.Groups["r"].Value}.";
        // 「暑期建模课明天改线上。」, "Move the tutorial online."
        if (WoOnline.Match(bare) is { Success: true } net) return chinese ? $"{(net.Groups["d"].Length > 0 ? net.Groups["d"].Value + "的" : string.Empty)}{name}的地点写{net.Groups["p"].Value.Trim()}。" : $"Set the place of {name} to {net.Groups["p"].Value.Trim()}.";
        if ((WoStarts.Match(bare) is { Success: true } starts ? starts : WoIsOn.Match(bare)) is { Success: true } begins) return chinese ? $"把{name}改到{begins.Groups["h"].Value.Trim()}。" : $"Move {name} to {begins.Groups["h"].Value.Trim()}.";
        // "Move the 9 am Piano room to 1 pm.": the hour it has, and the hour it gets
        if (WoHadHour.Match(bare) is { Success: true } had) return $"Move {name} from {had.Groups["h"].Value.Trim()} to {had.Groups["r"].Value.Trim()}.";
        if (WoEnds.Match(bare) is { Success: true } ends) return chinese ? $"把{name}的结束时间改到{ends.Groups["h"].Value.Trim()}。" : $"Make {name} end at {ends.Groups["h"].Value.Trim()}.";
        return one;
    }

    /// <summary>The day of a thing as it is to be: a change that waits counts.</summary>
    private static DateTime? WoDayOf(string name, List<MeaningLine> lines)
    {
        var its = lines.Where(l => l.Day is not null && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return its.LastOrDefault(l => l.Card)?.Day?.Date ?? (its.Select(l => l.Day!.Value.Date).Distinct().ToList() is [var one] ? one : null);
    }

    /// <summary>All days things of this name stand on, also the day a change that waits would give one.</summary>
    private HashSet<DateTime> WoDaysOf(string name, List<MeaningLine> lines) =>
        [.. lines.Where(l => l.Day is not null && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date), .. WoMovedTo(name) is { } to ? new[] { to } : []];

    /// <summary>Where a change that waits would put the thing of this name.</summary>
    private DateTime? WoMovedTo(string name) => Gate.Pending().SelectMany(p => p.Changes).Where(c => c.Target == PlannerTools.TargetScheduleUpdate && PlannerTools.SplitPlace(Field(c.Payload, "title") ?? string.Empty).Title.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
        .Select(c => DateTime.TryParse(Field(c.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : (DateTime?)null).LastOrDefault(d => d is not null);

    /// <summary>「八点半啊那闹钟七点半」, right behind the hour of tomorrow's lab: an addition without a day is of the day of what it leans on; "the evening before" is the day before that.</summary>
    private string WoWithDay(string one, string lean, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        var chinese = one.Any(SearchTerms.IsCjk) && !one.StartsWith("Add", StringComparison.OrdinalIgnoreCase);
        one = WoWakes.Replace(one, m => m.Groups["a"].Value + (chinese ? "起床" : "wake up"));   // 「加叫我起床」: who is woken is no part of the name
        if (VerbOf(one.TrimEnd('.', '。', '!', '！'), chinese) != "add" || lean.Length == 0 || AkDaysOf(said).Count > 0 || SaidInFull.DaysOf(said).Count > 0) return one;
        // an entry that is there is no reason for the day of a task: 「两点到五点我写它」 of a paper that is due on Thursday is today
        var dayBefore = MeantDayBefore.IsMatch(said);
        // 「前一天晚上我得对着镜子练一遍」, of the guided tour on Wednesday and on Saturday, read as Friday; and of the defence that was just moved to Monday: the reader has counted (12-27)
        if (dayBefore && AkDaysOf(one) is [var counted5] && WoDaysOf(lean, lines).Contains(counted5.AddDays(1))) { _workedDay = counted5; return one; }
        if ((WoMovedTo(lean) ?? WoDayOf(lean, dayBefore ? lines : lines.Where(l => !l.Due && !l.TaskCard).ToList())) is not { } day || one.IndexOf(lean, StringComparison.OrdinalIgnoreCase) >= 0 && lines.Any(l => l.Card && l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase))) return one;
        var today = FrameClock().Date;
        // 「前一天晚上值完班，我再留一个小时理理思路」, after the talk with the supervisor on Friday: the shift is itself the evening before, and the reader has counted already (12-27)
        if (dayBefore && AkDaysOf(one) is [var counted0] && counted0 == day && lines.Any(l => l.Day?.Date == counted0.AddDays(1) && l.Name.Length > 1 && before.Any(b => SaidIn(b.Said, l.Name) || SaidIn(b.Answer, l.Name)))) { _workedDay = counted0; return one; }
        if (dayBefore) day = day.AddDays(-1);
        if (day < today || !dayBefore && !(HourSaid.IsMatch(said) || BareHourIn(said) is not null)) return one;
        one = WoAlarm(one, lean, lines, chinese);
        var has = AkDaysOf(one);
        // "on Wed 29 Jun", which is a Tuesday: the day before is counted by the program, whatever stands there
        if (dayBefore && has.Count > 0 && WoAnyDay.Matches(one).ToList() is { Count: > 0 } wrote)
        {
            for (var i = wrote.Count - 1; i > 0; i--) one = one.Remove(wrote[i].Index, wrote[i].Length);
            _workedDay = day;
            return Regex.Replace(one.Remove(wrote[0].Index, wrote[0].Length).Insert(wrote[0].Index, chinese ? DayText(day, false) : "on " + DayText(day, true)), " {2,}", " ");
        }

        if (has.Contains(day)) { _workedDay = day; return one; }
        string plain;
        if (has.Count == 0)
        {
            // where the hour begins, or at the end
            var at = chinese ? one.IndexOf('，') + 1 : Regex.Match(one, @"\s+(?:at|from)\s+\d", RegexOptions.IgnoreCase) is { Success: true } hour ? hour.Index : 0;
            if (at > 0) plain = one.Insert(at, chinese ? DayText(day, false) : " on " + DayText(day, true));
            else plain = one.TrimEnd('.', '。') + (chinese ? $"，{DayText(day, false)}。" : $" on {DayText(day, true)}.");
        }
        else if (has is [var other] && (dayBefore || other == today && WoToday.IsMatch(one)))
        {
            // a day nobody said: today, or the wrong one of the two before
            var form = WoToday.IsMatch(one) ? WoToday : WoWeekday;
            if (form.Match(one) is not { Success: true } old) return one;
            var night = Regex.IsMatch(old.Value, "tonight|evening|今晚", RegexOptions.IgnoreCase);
            plain = one.Remove(old.Index, old.Length).Insert(old.Index, chinese ? DayText(day, false) + (night ? "晚上" : string.Empty) : $"on {DayText(day, true)}");
        }
        else return one;

        _workedDay = day;
        return plain;
    }

    // "morning piano", "the evening one", 「早上那节」: a half of the day that says which one, and not when it is to be
    private static readonly Regex WoHalfOne = new(@"\b(?<h>morning|afternoon|evening|night)\s+(?<n>[\w'’-]{3,})|(?<h>早上|上午|下午|晚上|中午|傍晚)的?(?<n>(?:那|这)(?:一)?(?:节|场|个|堂|班|次|趟)|[^\s，,。\d]{2,8})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoDayOne = new(@"\b(?:the\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]?s)?\s+(?<n>[\w&'’-]+(?:\s+[\w&'’-]+){0,3})|(?<d>(?:周|星期|礼拜)[一二三四五六日天])(?:的|那[个场节堂班次条])?(?<n>[^\s，,。\d]{2,10})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WoLongOne = new(@"\b(?<l>long|longer|longest|big|bigger)\s+one\b|\b(?<s>short|shorter|shortest|small|smaller)\s+one\b|(?<l>长)的那|(?<s>短)的那|那个?(?:(?<l>长)|(?<s>短))的", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>These words are a plain sentence of a trained reader, which writes the names as they stand in the calendar.</summary>
    private bool ReadSo(string said) => (ReadsBeside ?? TrainedReader) && _meant is { } read9 && said.Trim().TrimEnd('.', '。') is { Length: > 3 } plain9 && read9.Read.Say.Any(x => x.Trim().TrimEnd('.', '。').Equals(plain9, StringComparison.OrdinalIgnoreCase));

    /// <summary>Which of several of one name the words mean: by the half of the day at its name, by the hour it has now, by its length. Null: they do not say.</summary>
    private static ChangeTarget? WhichOfThem(string typed, List<ChangeTarget> targets, string? newStart)
    {
        if (targets.Any(t => !TimeOnly.TryParse(t.Start, CultureInfo.InvariantCulture, out _))) return null;
        var title = BareTitle(targets[0]);
        if (!targets.All(t => BareTitle(t).Equals(title, StringComparison.OrdinalIgnoreCase))) return null;
        static TimeOnly At(string clock) => TimeOnly.Parse(clock, CultureInfo.InvariantCulture);
        // "sundays first aid is an hour shorter", "Move the Wednesday A&E night 1 hour earlier", 「周六的辩论赛」: the weekday at its name says which one (12-27)
        foreach (Match m in WoDayOne.Matches(typed))
            if (m.Groups["n"].Value.Trim() is { Length: > 1 } near && (title.StartsWith(near, StringComparison.OrdinalIgnoreCase) || near.StartsWith(title, StringComparison.OrdinalIgnoreCase) || WordsOf(title, near.Any(SearchTerms.IsCjk)).Any(w => w.Length > 2 && near.StartsWith(w, StringComparison.OrdinalIgnoreCase)) || Regex.IsMatch(near, @"^(?:one|那[个场节堂班次条])", RegexOptions.IgnoreCase))
                && SaidInFull.DaysOf(m.Groups["d"].Value) is { Count: 1 } onDay && targets.Where(t => onDay.Contains(((int)t.Date.DayOfWeek + 6) % 7)).ToList() is [var ofDay]) return ofDay;
        foreach (Match m in WoHalfOne.Matches(typed))
        {
            var (half, next) = (m.Groups["h"].Value.ToLowerInvariant(), m.Groups["n"].Value);
            if (!(next[0] is '那' or '这' || Regex.IsMatch(next, "^(?:one|slot|session|class|shift|practice)$", RegexOptions.IgnoreCase) || title.Contains(next, StringComparison.OrdinalIgnoreCase) || next.Any(SearchTerms.IsCjk) && next.StartsWith(title, StringComparison.OrdinalIgnoreCase))) continue;
            bool In(ChangeTarget t) => At(t.Start).Hour is var h && half switch { "morning" or "早上" or "上午" => h < 12, "中午" => h is >= 11 and <= 13, "afternoon" or "下午" => h is >= 12 and < 18, _ => h >= 17 };
            if (targets.Where(In).ToList() is [var one]) return one;
        }

        if (WoLongOne.Match(typed) is { Success: true } size && targets.All(t => TimeOnly.TryParse(t.End, CultureInfo.InvariantCulture, out _)))
        {
            var ordered = targets.OrderBy(t => At(t.End) - At(t.Start)).ToList();
            if (At(ordered[0].End) - At(ordered[0].Start) != At(ordered[^1].End) - At(ordered[^1].Start) && (targets.Count == 2 || At(ordered[^2].End) - At(ordered[^2].Start) != At(ordered[^1].End) - At(ordered[^1].Start))) return size.Groups["l"].Success ? ordered[^1] : ordered[0];
        }

        // "the 9 o'clock piano is at one now"
        var hours = IntentFrame.AllTimes(typed).Select(t => t.Start).Where(s => newStart is not { Length: > 0 } || !SameClock(s, newStart)).ToList();
        return hours.Count > 0 && targets.Where(t => hours.Any(h => SameClock(h, t.Start))).ToList() is [var held] ? held : null;
    }

    /// <summary>「八点半啊那闹钟七点半」: an alarm, or when to leave, stands before what it is for; so half past seven is in the morning when that begins at half past eight in the morning.</summary>
    private static string WoAlarm(string one, string lean, List<MeaningLine> lines, bool chinese)
    {
        if (!WoBeforeIt.IsMatch(one) || IntentFrame.SaysHalfOfDay(one) || lines.Where(l => l.Start is not null && l.Name.Equals(lean, StringComparison.OrdinalIgnoreCase)).ToList() is not { Count: > 0 } its) return one;
        if ((its.LastOrDefault(l => l.Card) ?? its[0]).Start is not { } begins || WoHour.Match(one) is not { Success: true } hour) return one;
        var (h, m) = SaidClock(hour.Groups["t"].Value) is var (h0, m0) ? (h0, m0) : (-1, 0);
        if (h is < 1 or > 12) return one;
        var ways = new[] { new TimeOnly(h % 12, m), new TimeOnly(h % 12 + 12, m) }.Where(t => t < begins && begins - t <= TimeSpan.FromHours(6)).ToList();
        if (ways.Count == 0) return one;
        var later = ways[^1].Hour >= 12;
        return chinese ? one.Insert(hour.Groups["t"].Index, later ? "下午" : "上午") : one.Insert(hour.Groups["t"].Index + hour.Groups["t"].Length, later ? " pm" : " am");
    }

    /// <summary>「那周二上午我没别的事对吧」, right after a thing was put on the Tuesday of next week: that Tuesday, though today is one as well.</summary>
    private static readonly Regex WoOnPhone = new(@"手机(?:上|里|端)?[^，,。]{0,6}(?:能|可以|可不可以)|(?:能|可以)[^，,。]{0,4}(?:用|在)?手机|\b(?:on|from|with|in)\s+my\s+(?:phone|mobile|iphone|android)\b", Loose);

    private string WoAskedDay(string one, string lean, string said, List<MeaningLine> lines)
    {
        if (AkDaysOf(said) is not [var asked] || WoNotBare.IsMatch(said) || !WoWeekday.IsMatch(said) || AkDaysOf(one) is not [var read] || read != asked) return one;
        var told = lean.Length > 0 ? WoDayOf(lean, lines) : null;
        if (_lastAtOnce is { } last && _turnNo - last.Turn <= 2 && AkDaysOf(last.Now) is [var moved]) told = moved;
        else if (_cardShown is { } shown && _turnNo - shown.Turn <= 2 && AkDaysOf(shown.Now) is [var goes]) told = goes;
        if (told is not { } day || day == asked || day.DayOfWeek != asked.DayOfWeek || day < FrameClock().Date || WoWeekday.Match(one) is not { Success: true } old) return one;
        _workedDay = day;
        return one.Remove(old.Index, old.Length).Insert(old.Index, one.Any(SearchTerms.IsCjk) ? DayText(day, false) : "on " + DayText(day, true));
    }
}
