using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, harder conversations: how early a reminder comes ("小组会开始前一个小时提醒我一下"). Every entry uses one setting since 1.1, and the assistant still said that the 15 minutes
/// are fixed. It now says the lead that is set and where it is changed. Also here: a day no calendar has ("2月30号"), and a change under a condition nobody can look up
/// ("要是明天下雨，羽毛球就改到周六").
/// </summary>
public sealed partial class CogniCustosRuntime
{
    public const string ReminderSettingsAction = "set:reminders";

    /// <summary>The minutes before a calendar entry at which its reminder comes: Settings › Reminder settings.</summary>
    private int LeadNow() => (int)ReminderRules.Lead(SettingsStore.Load(SettingsPath).ReminderLeadMinutes).TotalMinutes;

    /// <summary>The minutes the words ask for ("提前半小时", "an hour before"); 0 for days, or when there is no number.</summary>
    internal static int LeadMinutes(string words)
    {
        if (Regex.Match(words, @"(?<n>\d{1,3}|[一两二三四五六七八九十]{1,3}|半)\s*个?\s*(?<half>半)?\s*(?<u>分钟?|小时|钟头)|\b(?<n>half\s+an|an?|\d{1,3}|one|two|three|five|ten|fifteen|twenty|thirty)\s*(?<u>minutes?|mins?|hours?)\b", Loose) is not { Success: true } m) return 0;
        var unit = m.Groups["u"].Value.StartsWith('分') || m.Groups["u"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? 1 : 60;
        var n = m.Groups["n"].Value.ToLowerInvariant();
        if (n is "半" || n.StartsWith("half", StringComparison.Ordinal)) return unit / 2;
        var count = int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits
            : n switch { "a" or "an" or "one" => 1, "two" or "两" => 2, "three" => 3, "five" => 5, "ten" => 10, "fifteen" => 15, "twenty" => 20, "thirty" => 30, _ => SpokenTimes.NumberIn(n) ?? 0 };
        return count * unit + (m.Groups["half"].Success ? unit / 2 : 0);
    }

    /// <summary>"小组会开始前一个小时提醒我一下" about a thing that is there: when it is, how early the reminder comes, and where that is set.</summary>
    private static readonly Regex LeadTold = new("所有日程用同一个设置|is one setting for all entries|satu tetapan untuk semua", Loose);

    // 「改成一个半钟」, "make it two hours", right behind it: still of the reminder, and never the length of the thing (12-27)
    private static readonly Regex LeadLengthZh = new(@"^\W*(?:那么?|就|还是|不如|不对|哦|算了|[，,\s])*(?:改成|改为|换成|设成|调成|要|提[前早])?\s*(?<n>[\d一二两三四五六七八九十半]+\s*个?\s*半?\s*(?:分钟?|小时|钟头))(?:吧|好了|行了|就好|就行|可以吗|行吗|前)?\W*$", Loose),
        LeadLengthEn = new(@"^\W*(?:(?:ok(?:ay)?|then|actually|no|sorry|and|so|hm+|maybe|or|better|rather)[,\s]+)*(?:make\s+(?:it|that)|change\s+(?:it|that)\s+to|let['’]?s\s+(?:do|say)|do)?\s*(?<n>(?:\d{1,3}|an?|half\s+an|one|two|three|ten|fifteen|twenty|thirty)\s*(?:minutes?|mins?|hours?|hrs?))(?:\s+(?:then|instead|before(?:hand)?|earlier|early|please|pls))*\W*$", Loose);

    private string? LeadAgain(string message) => message.Length > 40 || _talkSoFar.Count == 0 || _turnNo - _talkSoFar[^1].Turn > 1 || !LeadTold.IsMatch(_talkSoFar[^1].Answer) ? null
        : LeadLengthZh.Match(message) is { Success: true } zh ? $"提前{zh.Groups["n"].Value}提醒我" : LeadLengthEn.Match(message) is { Success: true } en ? $"remind me {en.Groups["n"].Value} before" : null;

    private async Task<ChatReply?> LeadAskedAsync(string message, CancellationToken ct)
    {
        if (message.Length > 120 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || LeadRequest.Match(message) is not { Success: true } lead) return null;
        var rest = message[..lead.Index] + " " + message[(lead.Index + lead.Length)..];
        var atStart = Regex.IsMatch(lead.Value, @"时候|(?<!小)时\s*(?:记得|再|就|要|帮我|给我)?\s*(?:提醒|通知|叫)|\bwhen\b", Loose);
        if (atStart) rest = Regex.Replace(rest, @"\b(?:it\s+)?(?:starts?|begins?|is\s+about\s+to\s+(?:start|begin))\b", " ", Loose);
        rest = Regex.Replace(rest, @"^\s*(?:(?:and|also|then|oh|ok(?:ay)?|please|btw)\b[,\s]*|再|还有|顺便|另外|也|那|就|然后|[，,\s])+", " ", Loose);   // "and remind me half an hour before"
        if (IntentFrame.AllTimes(rest).Count > 0 || HourSaid.IsMatch(rest)) return null;   // a new entry with its hour: it goes on as one, T32 behind it
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var days = ImageEvents.DatesIn(rest, FrameClock().Date).Select(d => d.Date.Date).ToList();
        var fits = ahead.Where(a => days.Count == 0 || days.Contains(a.Day.Date)).Select(a => (Entry: a, Fit: NamedIn(rest, a.Title, strict: false))).Where(a => a.Fit > 0).ToList();
        var named = fits.Where(a => a.Fit == fits.Max(f => f.Fit)).Select(a => a.Entry).ToList();   // "the group meeting" is not "Meeting with Miro" as well
        // 「提前两个小时提醒我」 right after something was put down or told (12-25: 「这件事叫什么？」)
        if (named.Count == 0 && days.Count == 0 && ContentOf(rest).Length < 2)
            named = _dayListed is [var only] && _turnNo - _listedTurn <= 1 ? ahead.Where(a => a.Line == only || only.Contains(FrameMessages.Shown(a.Title), StringComparison.OrdinalIgnoreCase)).Take(1).ToList()
                : _lastNamed is var (called, at) && _turnNo - at is >= 1 and <= 3 && at > (_lastMade is var (_, made) ? made : -99) ? ahead.Where(a => a.Title.Equals(called, StringComparison.OrdinalIgnoreCase)).Take(1).ToList()
                : LastPut() is { } put ? ahead.Where(a => a.Title.Equals(put.Title, StringComparison.OrdinalIgnoreCase)).Take(1).ToList() : named;
        if (named.Count == 0 || named.Select(a => a.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) return null;
        var (now, asked) = (LeadNow(), LeadMinutes(lead.Value));
        var how = named[0].Task ? FrameMessages.T217() : !Regex.IsMatch(named[0].Line, @"\d{1,2}:\d{2}") ? FrameMessages.T13() : asked == now ? FrameMessages.T32Same(now) : FrameMessages.T32(atStart ? PromptLanguage.A("开始的时候", "when it starts", "apabila entri bermula") : _typedMalay?.Trim(' ', '.', '!', '?') ?? lead.Value.Trim(), now);
        var reply = Listed(message, FrameMessages.T88Line(named[0].Line) + "\n" + how, [named[0].Line]);
        return named[0].Task || asked == now ? reply : WithSettingsButton(reply, ReminderSettingsAction);
    }

    private static readonly Regex MonthDayZh = new(@"(?<![\d一二三四五六七八九十])(?:(?<y>20\d\d)\s*年\s*)?(?<m>1[0-2]|[1-9]|十[一二]?|[一二三四五六七八九])\s*月\s*(?<d>\d{2}|[二三]十[一二三四五六七八九]?)\s*[号日]", RegexOptions.CultureInvariant),
        MonthDayEn = new(@"\b(?:(?<d>\d{2})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b|(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+(?<d>\d{2})(?:st|nd|rd|th)?\b(?!\s*:))(?:,?\s+(?<y>20\d\d)\b)?", Loose);

    /// <summary>"2月30号", "31 June": the day no calendar has, taken out of the sentence; the note says so. No note: there is none.</summary>
    internal static (string Message, string? Note) WithoutNoSuchDay(string message, DateTime today)
    {
        foreach (Match m in MonthDayZh.Matches(message).Concat(MonthDayEn.Matches(message)))
        {
            var month = int.TryParse(m.Groups["m"].Value, out var n) ? n : SpokenTimes.NumberIn(m.Groups["m"].Value) is { } zh and <= 12 ? zh
                : Array.IndexOf(["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"], m.Groups["m"].Value.ToLowerInvariant()) + 1;
            var day = int.TryParse(m.Groups["d"].Value, out var d) ? d : SpokenTimes.NumberIn(m.Groups["d"].Value) ?? 0;
            if (month is < 1 or > 12 || day is < 29 or > 31) continue;
            var year = int.TryParse(m.Groups["y"].Value, out var y) ? y : month < today.Month ? today.Year + 1 : today.Year;
            if (day <= DateTime.DaysInMonth(year, month)) continue;
            var kept = Regex.Replace(message[..m.Index], @"\b(?:on|by|to|until)\s+(?:the\s+)?$", string.Empty, Loose) + message[(m.Index + m.Length)..];
            return (Regex.Replace(kept, @"^[\s，,。.;；]+", string.Empty), FrameMessages.T215(year, month, day));
        }

        return (message, null);
    }

    // a condition the program cannot look up; "如果可以的话", "if possible" are only polite
    private static readonly Regex WhenItIs = new(@"^\s*(?:那|所以)?\s*(?:如果|要是|假如|万一)\s*(?:说)?\s*(?<c>[^，,。；;？?\n]{2,24}?)(?:的话)?\s*[，,]\s*(?:那么?)?\s*(?:就)?\s*(?<then>[^？?\n]{3,60}?)[。.！!\s]*$"
            // 「三点不行的话，小组会改到四点」; 「这样的话」 is no condition, 「老师的话」 are words
            + @"|^\s*(?:那|所以)?\s*(?!这样|那样|这么|那么|既然)(?<c>[^，,。；;？?\n]{2,24}?)(?<![说讲我你他她师长])的话\s*[，,]?\s*(?:那么?)?\s*(?:就)?\s*(?<then>[^？?\n]{3,60}?)[。.！!\s]*$"
            + @"|^\s*(?:(?:so|and|but|ok(?:ay)?)[,\s]+)*(?:if|in\s+case)\s+(?<c>[^,?\n]{4,50}?)\s*,\s*(?:then\s+)?(?<then>[^?\n]{6,90}?)[.!\s]*$"
            + @"|^\s*(?<then>[^?,\n]{6,80}?)\s*,?\s+(?:only\s+)?if\s+(?<c>(?:it|the\s+weather)\s+[^?,\n]{3,40}?)[.!\s]*$", Loose),
        OnlyPolite = new(@"^(?:你|您)?(?:可以|方便|能|行|不麻烦|没问题|有空|有时间)|^(?:it['’]?s\s+|that['’]?s\s+|this\s+is\s+)?(?:possible|ok(?:ay)?|fine|alright|you\s+(?:can|could|have\s+time|don['’]?t\s+mind))\b", Loose);

    /// <summary>"要是明天下雨，羽毛球就改到周六": nothing is changed before it is known; the change is offered as a button and as a sentence to say later.</summary>
    /// <remarks>"如果明天不下雨，下午三点去爬山" is a new entry: it waits under To confirm anyway, so only the condition is left out and its day kept (the sentence comes back).</remarks>
    private async Task<(ChatReply? Held, string Message)> UnderConditionAsync(string message, CancellationToken ct)
    {
        if (message.Length > 140 || AsksByForm(message) || CurrentFrame is { Waiting: not "none" } || WorkNow.WantsText(message) || WhenItIs.Match(message) is not { Success: true } m) return (null, message);
        var (condition, then) = (m.Groups["c"].Value.Trim(), m.Groups["then"].Value.Trim());
        if (OnlyPolite.IsMatch(condition)) return (null, then);
        then = Regex.Replace(MovesTo.Replace(then, "move ${thing} to ${when}"), "(?<=\\p{IsCJKUnifiedIdeographs})就(?=(?:改|挪|移|推迟|推后|延后|提前|取消|换到|换成|不去|不要|算了))", string.Empty);
        var kind = await KindOfAsync(then, ct).ConfigureAwait(false);
        if (kind == Part.Add && !ChangesSomething(then) && HourSaid.IsMatch(then))
            return (null, ImageEvents.DatesIn(then, FrameClock().Date).Count > 0 ? then : ImageEvents.DatesIn(condition, FrameClock().Date) is [var on] ? then.Any(SearchTerms.IsCjk) ? on.Text + then : $"{then} {(Regex.IsMatch(on.Text, "^(?:to|next|this)", Loose) ? string.Empty : "on ")}{on.Text}" : message);
        if (kind is not (Part.Change or Part.Drop)) return (null, message);
        if (CurrentFrame is { } idle) idle.Idle++;
        _heldBack = (then, _turnNo);
        var answer = FrameMessages.T216(condition, then);
        Remember(message, answer, true, unsent: true);
        return (FrameReply(answer) with { Choices = [FrameMessages.DoAnyway()] }, message);
    }

    private static readonly Regex MovesTo = new(@"^(?<thing>(?:the\s+|my\s+|our\s+)?[A-Za-z][^,.;]{2,40}?)\s+(?:moves|goes|shifts|switches|gets\s+(?:moved|pushed)|is\s+moved|will\s+(?:move|be))\s+(?:to|on)\s+(?<when>.+)$", Loose);

    private static readonly Regex InTime = new(@"来得及|赶得上|赶得及|时间够|够时间|够不够时间|\b(?:in\s+time|enough\s+time|time\s+enough|can\s+I\s+(?:still\s+)?make\s+it)\b", Loose);

    /// <summary>"剪完头发再写报告来得及吗，报告几点截止": whether it is enough is the student's to say; when each of them is, the program knows.</summary>
    private async Task<ChatReply?> InTimeAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || !InTime.IsMatch(message) || !AsksByForm(message) || WorkNow.WantsText(message)) return null;
        var lines = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => NamedIn(message, a.Title, strict: false) > 0).GroupBy(a => a.Title, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(a => a.Day).Select(a => a.Line).ToList();
        return lines.Count is 0 or > 4 ? null : Listed(message, FrameMessages.T218() + "\n" + string.Join("\n", lines.Select(l => "- " + l)), lines);
    }
}

public static partial class FrameMessages
{
    private static string Lead(int minutes) => minutes == 60 ? PromptLanguage.A("1 小时", "1 hour", "1 jam") : PromptLanguage.A($"{minutes} 分钟", $"{minutes} minutes", $"{minutes} minit");

    public static string T12(int minutes = 15) => PromptLanguage.A($"确认写进日历后，开始前 {Lead(minutes)}会提醒你，不用再加别的。", $"Once confirmed, you are reminded {Lead(minutes)} before it starts.",
        $"Selepas disahkan, anda akan diingatkan {Lead(minutes)} sebelum entri ini bermula.");

    public static string T12Written(int minutes = 15) => PromptLanguage.A($"这条已经写进日历了，开始前 {Lead(minutes)}会提醒你，不用再加别的。", $"It is in your calendar already. You are reminded {Lead(minutes)} before it starts.",
        $"Entri ini sudah ada dalam kalendar anda. Anda akan diingatkan {Lead(minutes)} sebelum entri ini bermula.");

    /// <summary>12-24 (was "always 15 minutes", which 1.1 no longer has): how early a reminder comes is one setting for all entries.</summary>
    public static string T32(string span, int minutes = 15) => PromptLanguage.A(
        $"提前多久提醒，所有日程用同一个设置，现在是开始前 {Lead(minutes)}，所以没有按「{span}」单独设。要改：设置 › {InterfaceNames.ReminderSettings} ›「{InterfaceNames.ReminderLead}」。",
        $"How early a reminder comes is one setting for all entries, now {Lead(minutes)} before the start, so \"{span}\" was not set for this one. To change it: Settings › {InterfaceNames.ReminderSettings} › \"{InterfaceNames.ReminderLead}\".",
        $"Masa peringatan ialah satu tetapan untuk semua entri, kini {Lead(minutes)} sebelum entri bermula, jadi \"{span}\" tidak ditetapkan untuk entri ini sahaja. Untuk mengubahnya: Tetapan › {InterfaceNames.ReminderSettings} › \"{InterfaceNames.ReminderLead}\".");

    public static string T32Same(int minutes) => PromptLanguage.A($"日程都在开始前 {Lead(minutes)}提醒，正好是你要的，不用另外设。", $"Reminders come {Lead(minutes)} before the start, as you asked; there is nothing else to set.",
        $"Peringatan diberikan {Lead(minutes)} sebelum entri bermula, seperti yang anda minta; tiada apa-apa lagi yang perlu ditetapkan.");

    /// <summary>12-24: a day no calendar has.</summary>
    public static string T215(int year, int month, int day) => PromptLanguage.A($"{(month == 2 && day == 29 ? $"{year}年" : string.Empty)}{month}月没有{day}号。",
        $"{CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month)}{(month == 2 && day == 29 ? $" {year}" : string.Empty)} has no {day}{(day == 31 ? "st" : "th")}.",
        $"Tiada {day} hari bulan dalam bulan {month}{(month == 2 && day == 29 ? $" {year}" : string.Empty)}.");

    /// <summary>12-24: a change under a condition that is not known yet.</summary>
    public static string T216(string condition, string then) => PromptLanguage.A($"「{condition}」现在还说不准，所以先没有改。到时候说一声「{then}」；要现在就改，点「{DoAnyway()}」。",
        $"Nobody knows yet whether {condition}, so nothing was changed. When you know, say \"{then}\"; to do it now, press \"{DoAnyway()}\".",
        $"Belum diketahui sama ada \"{condition}\", jadi tiada apa-apa diubah. Apabila sudah tahu, taip \"{then}\"; untuk melakukannya sekarang, klik \"{DoAnyway()}\".");

    /// <summary>12-24: asked whether there is time enough.</summary>
    public static string T218() => PromptLanguage.A("时间是这样排的，来不来得及由你看：", "This is when they are; whether that is enough time is yours to judge:", "Inilah masanya; sama ada mencukupi atau tidak, anda yang menentukan:");

    /// <summary>12-24: when a task reminds.</summary>
    public static string T217() => PromptLanguage.A("任务在截止的前一天和当天提醒，不能另外定钟点。", "A task reminds you on the day before it is due and on the day itself; no other time can be set.",
        "Peringatan tugas diberikan sehari sebelum tarikh akhir dan pada hari itu sendiri; masa lain tidak boleh ditetapkan.");
}
