using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26, after eighty talks written by somebody who did not know the rules: whole sentences whose words the older rules know in another order. Each is put into the order they know; the days and hours are
/// those of the entry that is named (「考完试那天」, "after the final at 2pm"), so nothing is guessed.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string PfDayZh = "(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|大后天|(?:\\d{1,2}月)?\\d{1,2}[号日]|元旦";

    private static readonly Regex
        // 「实验报告延到元旦了，帮我改下」
        PfTailZh = new(@"(?<a>(?:改|推|延|挪|换|调|提前|推迟)[^，,。\n]{0,3}(?:到|成|至|在)[^，,。\n]{1,14}?)了?[，,]\s*(?:你|请|麻烦|就|也|再)*(?:帮我|帮忙|给我)(?:也|再|在?(?:日历|任务|日程)里?)*(?:改|调|挪|换|更新|动)(?:一?下|过来|过去|掉)?(?:吧|呗|哈|啊|了|哦)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PfFeastZh = new(@"(?<a>(?:改|推|延|挪|换|调|提前|推迟)[^，,。\n]{0,3}(?:到|成|至|在)(?:元旦|春节|除夕|圣诞节?|国庆节?|中秋节?|清明节?|端午节?|元宵节?|情人节))了(?=[，,。！!\s]|$)", RegexOptions.CultureInvariant),
        // 「记个任务，周日复习SQL连接」, 「周日复习SQL连接，记个任务」
        PfNoteZh = new(@"^(?:那么?|请|帮我|再|对了|[，,\s])*(?:记|加|新建|建|添加|放|列)(?:一?[个条件项])?新?的?(?:任务|待办)[，,：:\s]+(?<d>" + PfDayZh + @")(?!之?前|以前|截止|[早上中下晚]|就?要?交)(?:要|得)?(?<x>[^，,。？?！!\n]{2,20})[。！!\s]*$", RegexOptions.CultureInvariant),
        PfNoteLastZh = new(@"^(?<d>" + PfDayZh + @")(?!之?前|以前|截止|[早上中下晚])(?:要|得)?(?<x>[^，,。？?！!\n]{2,20})[，,]\s*(?:你|请|帮我|给我)*(?:记|加|新建|建|添加|放|列)(?:一?[个条件项])?新?的?(?:任务|待办)(?:吧|哈|啊)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // 「考完试那天」 is the day of the exam
        PfExamDayZh = new(@"(?:期末|期中)?考完试?(?:了)?(?:的)?(?=[那当]天)", RegexOptions.CultureInvariant),
        // 「周二的会改到上午十点」, 「周一的预约取消吧」
        PfDaysThingZh = new(@"(?<d>" + PfDayZh + @")的(?<k>会|课|考试|预约|活动|安排)(?=改|挪|换|调|推|延|提前|往|能|可以|可不可以|取消|几点|在哪)", RegexOptions.CultureInvariant),
        // 「书我续借了，改到1月2号还」, "renewed the book, make it due 2 Jan"
        PfRenewZh = new(@"^(?:那么?|哦|对了|[，,\s])*(?<x>[^，,。\n]{1,12}?)(?:我|已经|刚刚?|都)*(?:续借|续|延期)(?:成功|好)?(?:了|好了)?[，,]\s*(?:请|帮我|你|就|把它?|截止|日期|时间|[，,\s])*(?:改|推|延|挪|换)(?:到|成|至)(?<w>[^，,。\n]{2,14}?)(?:还|归还|到期|截止)?(?:吧|了|啊)?[。！!\s]*$|^(?:那么?|哦|对了|[，,\s])*(?<x>[^，,。\n]{1,12}?)(?:我|已经|刚刚?|都)*(?:续借|续|延期)到(?:了)?(?<w>[^，,。\n]{2,14}?)(?:了|啦)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PfRenewEn = new(@"^\s*(?:(?:ok(?:ay)?|so|oh|hey|btw)[,\s]+)*(?:i(?:['’]ve)?\s+)?(?:just\s+|already\s+|have\s+)*(?:renewed|extended)\s+(?:the\s+|my\s+|that\s+)?(?<x>[a-z][^,.?!\n]{2,30}?)[,.;]?\s+(?:so\s+|and\s+|please\s+|pls\s+|can\s+you\s+|now\s+)*(?:change|make|move|set|update|push|put)\s+(?:it|that)\s+(?:(?:due|to|for|until|till|on|by)\s+)*(?<w>[^,.?!\n]{2,24}?)\s*(?:please|pls)?\s*[.!]*\s*$", Loose),
        // "on exam day at 6pm", "the day after the exam at 10am brunch"
        // "put room 3-12 as the place"
        PfAsPlace = new(@"^\s*(?:(?:ok(?:ay)?|and|then|please|pls|can\s+you|also)[,\s]+)*(?:put|set|make|use|add|write|note)\s+(?<p>[^,.?!\n]{2,30}?)\s+as\s+(?:the\s+|its\s+|a\s+)?(?:place|location|venue|room)(?:\s+(?:please|pls))?\s*[.!]*\s*$|^(?:那|就|帮我|[，,\s])*把(?<p>[^，,。\n]{2,16}?)(?:写成|写在|写到|写进|设成|设为|当作?|作为|填成|填在|填进|记成|记在)地点(?:里|吧|上)*[。！!\s]*$", Loose),
        // 「周一看完牙想去剪头发，十一点」: the clause in front names the entry; its day is the day, and an hour without its half is the first after its end
        PfDoneFirstZh = new(@"^(?<d>" + PfDayZh + @")?(?:我)?(?<v>看|开|上|考|打|剪|见)完(?<x>[^，,。\s想要去再就跟和]{0,4}?)(?:以后|之后|后|了)?[，,]?(?:我)?(?<w>想要?|要|打算|准备)?(?:再|就|还|得|顺便|马上)*(?<s>直接)?(?=[去跟和约找买取拿吃剪洗打见聚喝回复自睡练])(?<rest>[^\n]{2,40})$", RegexOptions.CultureInvariant),
        // 「那你帮我记上周日上午十点打球」: 记上 + 周日, and no Sunday that is over
        PfYouNoteZh = new(@"^(?:那么?|好的?|行|请|麻烦|再|也|就|[，,\s])*你(?:就|先|再|也)?(?:帮)?(?:记|写|加)(?:一?下|上)[，,：:\s]*(?=(?:" + PfDayZh + "))", RegexOptions.CultureInvariant),
        PfNoteUpZh = new(@"^(?:那么?|你|请|麻烦|再|也|就|[，,\s])*(?:帮我|帮忙|给我|替我)(?:记|加|写|排|添|补)上(?=(?:周|星期|礼拜)[一二三四五六日天])", RegexOptions.CultureInvariant),
        PfOnlyRemind = new(@"\bremind\s+me(?:\s+(?:again|please|too|also))*\s*$", Loose),
        // "new task, return the charger to Ben on monday"
        PfNewTaskEn = new(SlLeadEn + @"(?:a\s+)?new\s+(?:task|to-?do)\s*[,:;–-]\s*(?<x>\S[^\n]{3,80})$", Loose),
        // "note to self call grandma on sunday", "put down gym for friday", "remember that i have badminton on thursday", "squeeze in a nap on sunday"
        PfDownEn = new(SlLeadEn + @"(?:note\s+to\s+self\s*[,:;–-]?\s*(?:to\s+)?|(?:put|note|jot|write|mark|pencil)\s+down\s+(?!(?:for|on|at|that|this|it|the\s+(?:time|date|place|address|name))\b)|(?:remember|don['’]?t\s+forget)\s+(?:that\s+)?(?:i(?:['’]ve|\s+have)(?:\s+got)?\s+)(?!to\b)|(?:squeeze|slot|fit|pencil|sneak)\s+in\s+)(?<x>\S[^\n]{3,80})$", Loose),
        // "put it down for saturday 3pm" with nothing talked of: what it is called is what is missing
        PfItDownEn = new(SlLeadEn + @"(?:put|write|note|mark|pencil|jot)\s+(?:it|that|this)\s+(?:down|in)\s+(?:for\s+|on\s+)?(?<w>[^,.?!\n]{3,40})\W*$", Loose),
        // "dinner the night after the final at 8pm"
        PfDayInEn = new(@"(?<=\S)\s+(?:on\s+)?the\s+(?<p>day|night|evening|morning|afternoon)\s+(?<r>after|before|of)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{3,30}?)(?=\s*(?:$|[,.!]|\s(?:at|from|around|with|for)\s))", Loose),
        // "meet Sam before the group meeting at 2": the hour is that of meeting Sam
        PfBeforeAtEn = new(@"^(?<rest>[^,.?!\n]{3,50}?)\s+before\s+(?<t>(?:the|my|our)\s+(?<x>[^,.?!\n]{3,30}?))\s+at\s+(?<h>\d{1,2})(?<m>[:.]\d{2})?\s*(?<a>[ap]\.?m\.?)?\s*[.!]*\s*$", Loose),
        PfOnDayEn = new(@"\bon\s+(?:the\s+|my\s+)?(?<x>[a-z][a-z0-9 ]{2,24}?)\s+day\b(?!\s+(?:after|before))", Loose),
        PfDayOfEn = new(@"^\s*(?:(?:ok(?:ay)?|and|so|also)[,\s]+)*(?:on\s+)?the\s+day\s+(?<r>after|before|of)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,30}?)(?=\s*,?\s+(?:at|from|around)\s+\d)", Loose),
        PfAfterAtEn = new(@"\s*,?\s*(?<!\b(?:day|days|week|weeks|month|morning|evening|night|hour|hours|minutes?)\s+)\bafter\s+(?:the\s+|my\s+|our\s+)(?<x>[^,.?!\n]{3,30}?)\s*,?\s+at\s+(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?\s*(?<a>[ap]\.?m\.?)?(?=\s*(?:[,.!]|$|with\b|please\b|pls\b|then\b))", Loose);

    /// <summary>The sentence in the order of words the older rules know, or null.</summary>
    private async Task<string?> PfPlainAsync(string text, bool english, CancellationToken ct)
    {
        if (!english)
        {
            var t = PfFeastZh.Replace(text, "${a}");
            t = PfTailZh.Replace(t, "${a}，改一下");
            if (PfNoteZh.Match(t) is { Success: true } note && !HourSaid.IsMatch(note.Groups["x"].Value)) return $"记个任务：{note.Groups["d"].Value}前{note.Groups["x"].Value}";
            if (PfNoteLastZh.Match(t) is { Success: true } last && !HourSaid.IsMatch(last.Groups["x"].Value) && !AsksByForm(last.Groups["x"].Value)) return $"记个任务：{last.Groups["d"].Value}前{last.Groups["x"].Value}";
            if (PfAsPlace.Match(t) is { Success: true } place) return "地点写" + place.Groups["p"].Value;
            t = PfExamDayZh.Replace(t, "考试");
            t = PfNoteUpZh.Replace(t, "加个日程，");
            t = PfYouNoteZh.Replace(t, "帮我记一下，");   // 「那你记一下，1月2号上午九点的火车」 was put down as 「你记」 (3B, 12-26)
            // 「周一看完牙想去剪头发，十一点，帮我记上」: what asks to note it down is no part of what is to be done
            if (PfDoneFirstZh.IsMatch(t)) t = Regex.Replace(t, @"[，,\s]*(?:帮我|给我|麻烦|你|请)*(?:记|加|放|安排)(?:上|一?下|进去|进日历|到日历里?|好)*(?:吧|哈|啊)?[。！!\s]*$", string.Empty, RegexOptions.CultureInvariant);
            if (PfDoneFirstZh.Match(t) is { Success: true } first0 && !AsksByForm(t) && (first0.Groups["d"].Success || first0.Groups["w"].Success || first0.Groups["s"].Success || HourSaid.IsMatch(first0.Groups["rest"].Value)) && !ChangesSomething(first0.Groups["rest"].Value)
                && (first0.Groups["d"].Success ? await TpDayAsync(first0.Groups["d"].Value, ct).ConfigureAwait(false) : null) is var onThat
                && await PfEntryAsync(first0.Groups["v"].Value + first0.Groups["x"].Value, ct, onThat).ConfigureAwait(false) is { } done && (!first0.Groups["d"].Success || onThat == done.Day))
            {
                var rest = first0.Groups["rest"].Value;
                if (HourSaid.Match(rest) is { Success: true } hourSaid) t = $"加个日程，{DayText(done.Day, false)}{PfHalf(hourSaid.Value, done.End)}{Regex.Replace(Regex.Replace(rest.Remove(hourSaid.Index, hourSaid.Length), "[，,\\s]*(?:帮我|你)?(?:记|加|放|安排)(?:上|一?下|进去|好)*(?:吧|哈|啊)?[。！!\\s]*$", string.Empty), "^[，,\\s]+|[，,\\s]+$", string.Empty)}";
                else if (first0.Groups["s"].Success && done.End.Length > 0) t = $"加个日程，{DayText(done.Day, false)}{Plainly(TimeOnly.Parse(done.End, CultureInfo.InvariantCulture), false)}{rest}";
                else t = $"{first0.Groups["v"].Value}完{first0.Groups["x"].Value}{rest}";
            }

            if (PfRenewZh.Match(t) is { Success: true } renew && SaysDay(renew.Groups["w"].Value) && await PfTaskAsync(renew.Groups["x"].Value, ct).ConfigureAwait(false) is { } book) return $"把{book}改到{renew.Groups["w"].Value}";
            if (PfDaysThingZh.Match(t) is { Success: true } of && !Regex.IsMatch(t[..of.Index], "加|新建|新增|安排|约|订", RegexOptions.CultureInvariant)
                && await PfOfDayAsync(of.Groups["d"].Value, of.Groups["k"].Value, ct).ConfigureAwait(false) is { } its) t = t.Remove(of.Index, of.Length).Insert(of.Index, its);
            return t == text ? null : t;
        }

        if (PfRenewEn.Match(text) is { Success: true } again && SaysDay("on " + again.Groups["w"].Value) && await PfTaskAsync(again.Groups["x"].Value, ct).ConfigureAwait(false) is { } named) return $"move the {named} to {again.Groups["w"].Value}";
        if (PfAsPlace.Match(text) is { Success: true } placeEn) return "the place is " + System.Text.RegularExpressions.Regex.Replace(placeEn.Groups["p"].Value.Trim(), @"\s+(?:in|down)$", string.Empty);   // "put her office in as the place"
        if (AsksByForm(text)) return null;
        if (PfNewTaskEn.Match(text) is { Success: true } newTask) return "add a task: " + newTask.Groups["x"].Value;
        if (PfDownEn.Match(text) is { Success: true } down && SaysWhen(down.Groups["x"].Value) && !ChangesSomething(down.Groups["x"].Value)) return await PfPlainAsync("add " + down.Groups["x"].Value, true, ct).ConfigureAwait(false) ?? "add " + down.Groups["x"].Value;
        if (_talkSoFar.Count == 0 && PfItDownEn.Match(text) is { Success: true } itDown && SaysDay("on " + itDown.Groups["w"].Value)) return "add an event on " + itDown.Groups["w"].Value.Trim();
        // "remind me the day before the final" asks for an earlier reminder (LeadAsked.cs), and names nothing to be done on that day
        if (PfDayInEn.Match(text) is { Success: true } dayIn && !(PfOnlyRemind.IsMatch(text[..dayIn.Index]) && text[(dayIn.Index + dayIn.Length)..].Trim(' ', '.', '!').Length == 0) && !SaysDay(text.Remove(dayIn.Index, dayIn.Length)) && await PfEntryAsync(dayIn.Groups["x"].Value, ct).ConfigureAwait(false) is { } near)
        {
            var day = near.Day.AddDays(dayIn.Groups["r"].Value.ToLowerInvariant() switch { "after" => 1, "before" => -1, _ => 0 });
            var part = dayIn.Groups["p"].Value.ToLowerInvariant() is var p && p != "day" && !Regex.IsMatch(text, @"\d\s*[ap]\.?m", Loose) ? p == "night" ? " evening" : " " + p : string.Empty;
            return text[..dayIn.Index] + $" on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}{part}" + text[(dayIn.Index + dayIn.Length)..];
        }

        if (PfBeforeAtEn.Match(text) is { Success: true } beforeAt && !SaysDay(beforeAt.Groups["rest"].Value) && !HourSaid.IsMatch(beforeAt.Groups["rest"].Value) && !ChangesSomething(text)
            && await PfEntryAsync(beforeAt.Groups["x"].Value, ct).ConfigureAwait(false) is { Start: { Length: > 3 } begins } && int.Parse(begins[..2], CultureInfo.InvariantCulture) % 12 != int.Parse(beforeAt.Groups["h"].Value, CultureInfo.InvariantCulture) % 12)
            return $"{beforeAt.Groups["rest"].Value} at {beforeAt.Groups["h"].Value}{beforeAt.Groups["m"].Value}{beforeAt.Groups["a"].Value} before {beforeAt.Groups["t"].Value}";
        if (PfDayOfEn.Match(text) is { Success: true } dayOf && await PfEntryAsync(dayOf.Groups["x"].Value, ct).ConfigureAwait(false) is { } on)
        {
            var day = on.Day.AddDays(dayOf.Groups["r"].Value.ToLowerInvariant() switch { "after" => 1, "before" => -1, _ => 0 });
            return text[(dayOf.Index + dayOf.Length)..].Trim().TrimStart(',').Trim() is var rest && Regex.Match(rest, @"^(?<h>(?:at|from|around)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?(?:\s*(?:-|–|to|until)\s*\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)?)[,\s]+(?<x>.+)$", Loose) is { Success: true } parts
                ? $"{parts.Groups["x"].Value.Trim()} on {day.ToString("d MMMM", CultureInfo.InvariantCulture)} {parts.Groups["h"].Value.Trim()}" : null;
        }

        if (PfOnDayEn.Match(text) is { Success: true } onDay && !SaysDay(text.Remove(onDay.Index, onDay.Length)) && await PfEntryAsync(onDay.Groups["x"].Value, ct).ConfigureAwait(false) is { } itsDay)
        {
            var rest = Regex.Replace(text.Remove(onDay.Index, onDay.Length), @"\s{2,}", " ").Trim();
            var when = "on " + itsDay.Day.ToString("d MMMM", CultureInfo.InvariantCulture);
            return Regex.Match(rest, @"^(?<h>(?:at|from|around)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)[,\s]+(?<x>.+)$", Loose) is { Success: true } first ? $"{first.Groups["x"].Value.Trim()} {when} {first.Groups["h"].Value.Trim()}" : $"{rest} {when}";
        }

        // "shopping with Mia after the final at 2pm": the day of the final, and an hour without its half is the first after its end
        if (PfAfterAtEn.Match(text) is { Success: true } after && !SaysDay(text.Remove(after.Index, after.Length)) && after.Index > 2 && await PfEntryAsync(after.Groups["x"].Value, ct).ConfigureAwait(false) is { } entry)
        {
            var hour = int.Parse(after.Groups["h"].Value, CultureInfo.InvariantCulture);
            var minute = after.Groups["m"].Success ? int.Parse(after.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
            if (hour is < 1 or > 23 || minute > 59) return null;
            if (!after.Groups["a"].Success && hour <= 12 && TimeOnly.TryParse(entry.End, CultureInfo.InvariantCulture, out var end))
            {
                hour %= 12;
                if (new TimeOnly(hour, minute) < end) hour += 12;
            }
            else if (after.Groups["a"].Success) hour = hour % 12 + (after.Groups["a"].Value.StartsWith('p') || after.Groups["a"].Value.StartsWith('P') ? 12 : 0);
            return text.Remove(after.Index, after.Length).Insert(after.Index, $" on {entry.Day.ToString("d MMMM", CultureInfo.InvariantCulture)} at {(hour % 12 == 0 ? 12 : hour % 12)}{(minute == 0 ? string.Empty : $":{minute:00}")}{(hour < 12 ? "am" : "pm")}").Trim();
        }

        return null;
    }

    /// <summary>「十一点」 behind something that ends at 10:30 is 11 in the morning, 「四点」 is 16:00; an hour with its half stays as it was said.</summary>
    private static string PfHalf(string hour, string end) =>
        BareHourIn(hour) is null || !TimeOnly.TryParse(end, CultureInfo.InvariantCulture, out var over) || Regex.Match(hour, @"^\s*(?<h>1[0-2]|[1-9]|十[一二]?|[一二两三四五六七八九])\s*点(?<m>半)?", RegexOptions.CultureInvariant) is not { Success: true } m
            || (int.TryParse(m.Groups["h"].Value, out var digits) ? digits : (int)(SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0)) is not (>= 1 and <= 12 and var h) ? hour
            : (new TimeOnly(h % 12, m.Groups["m"].Success ? 30 : 0) >= over ? "上午" : "下午") + hour.Trim();

    /// <summary>The one entry of that day the words mean (「周二的会」), by its name; null when there are none, two, or two of one name.</summary>
    private async Task<string?> PfOfDayAsync(string day, string kind, CancellationToken ct)
    {
        if (await TpDayAsync(day, ct).ConfigureAwait(false) is not { } on) return null;
        var title = kind switch { "会" => TitleMeet, "课" => TitleClass, "考试" => TitleExam, _ => null };
        var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).ToList();
        return ahead.Where(a => a.Day.Date == on && title?.IsMatch(a.Title) != false).ToList() is [var only] && ahead.Count(a => a.Title.Equals(only.Title, StringComparison.OrdinalIgnoreCase)) == 1 ? PlannerTools.SplitPlace(only.Title).Title.Trim() : null;
    }

    private async Task<string?> PfTaskAsync(string words, CancellationToken ct)
    {
        var x = Regex.Replace(words.Trim(), @"^(?:the|my|our|that|那|那本|我的?|这本?|把)\s*", string.Empty, Loose).Trim();
        if (x.Length == 0) return null;
        var tasks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task).Select(a => a.Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return tasks.Where(t => t.Contains(x, StringComparison.OrdinalIgnoreCase) || TpHolds(x, t) || OtherTongue.Alike(x, t)).ToList() is [var one] ? one : null;
    }

    private async Task<(DateTime Day, string End, string Start)?> PfEntryAsync(string words, CancellationToken ct, DateTime? on = null)
    {
        var x = Regex.Replace(words.Trim(), @"^(?:the|my|our|that)\s+", string.Empty, Loose).Trim();
        if (x.Length < (x.Any(SearchTerms.IsCjk) ? 2 : 3)) return null;
        var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).ToList();
        var its = await SlNamedAsync(x, ct).ConfigureAwait(false) is { } name ? ahead.Where(a => PlannerTools.SplitPlace(a.Title).Title.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)).ToList()
            : (Regex.IsMatch(x, @"^(?:exams?|finals?(?:\s+exam)?|test|考试?)$", Loose) ? TitleExam : Regex.IsMatch(x, @"^(?:开|见)?会$|^(?:the\s+)?meeting$", Loose) ? TitleMeet : Regex.IsMatch(x, @"^(?:上)?课$|^class$", Loose) ? TitleClass : null) is { } kind ? ahead.Where(a => kind.IsMatch(a.Title)).ToList() : [];
        if (on is { } thatDay) its = its.Where(a => a.Day.Date == thatDay).ToList();
        if (its is not [var only]) return null;
        var end = Regex.Match(only.Line, @"(?<s>\d{2}:\d{2})\s*[–-]\s*(?<e>\d{2}:\d{2})", RegexOptions.CultureInvariant);
        return (only.Day.Date, end.Success ? end.Groups["e"].Value : string.Empty, end.Success ? end.Groups["s"].Value : string.Empty);
    }
}
