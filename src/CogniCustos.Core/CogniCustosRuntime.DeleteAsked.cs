using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// C13 (design 22, step 11 and 10.3; design 40, section 10): "把明天的小组会删掉". There is no delete tool: the program lists the
/// calendar entries that match (five at most) with a button per day that opens it on the Calendar page, and says deleting is done
/// there. Nothing is deleted or written. The "change" half of step 11 is not here (C1 answers it with T42).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>C13: the id of a button that opens the calendar on a day ("cal:day:2026-12-11"). Core gives only the id; the window opens the page.</summary>
    public const string CalendarDayAction = "cal:day:";

    private const int DeleteListMax = 5;

    /// <summary>
    /// C13: the answer to a cancel the model read, when no question is open and the sentence names a thing (or a day, with a delete
    /// word). Null: the old way goes on (R13 with T16 or T21 for this chat's cards, else the usual route).
    /// </summary>
    private async Task<ChatReply?> DeleteAskedAsync(IntentFrameValue frame, string message, OpenFrame? open, CancellationToken ct)
    {
        if (frame.Act != "cancel" || open is { Waiting: not "none" }) return null;
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        var thing = DeleteThing(frame, said);
        // 22a M5 first: with cards of this chat waiting, a sentence that names one of them, or names nothing, is about them (T21)
        if (open is not null && open.StagedIds.Any(id => Gate.Get(id)?.Status == ProposalStatus.Pending)
            && (thing.Length == 0 || StagedTitles(open).Any(t => t.Length > 0 && NamesTitle(said, t))))
            return null;

        var today = FrameClock().Date;
        var read = IntentFrame.Read(frame, said, today);
        List<DateTime> days = read.Date is { } one ? [one.Date] : read.Dates.Select(d => d.Item2.Date).Distinct().ToList();
        // nothing to look for: no title words, and no day said with a delete word ("明天再说吧" read as cancel)
        if (thing.Length == 0 && (days.Count == 0 || !DeleteWord.IsMatch(said))) return null;
        // only the model's title names a thing, in a sentence with no delete word: the 3B read "今天好累，明天再说吧" as cancel with the
        // title 再说 (12-17). What is found is listed; with nothing found the sentence goes on as before C13 (E07, E08)
        var titleOnly = !DeleteWord.IsMatch(said) && DeleteThing(frame with { TitleText = string.Empty }, said).Length == 0;

        var ranges = days.Count > 0 ? days.Select(d => (From: d, To: d)).ToList() : [(today.AddDays(-7), today.AddDays(120))];
        var found = new List<(string Title, DateTime Date, string Start, string End)>();
        foreach (var (from, to) in ranges)
            foreach (var b in await Schedule.ListRangeAsync(from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                         to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false))
                if ((thing.Length == 0 || NamesTitle(thing, b.Title ?? string.Empty))
                    && DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    found.Add((b.Title ?? string.Empty, d.Date, b.Start ?? string.Empty, b.End ?? string.Empty));
        found = found.Distinct().OrderBy(e => e.Date).ThenBy(e => e.Start, StringComparer.Ordinal).ToList();
        var what = thing.Length > 0 ? thing : string.Join("、", days.Select(FrameMessages.Day));

        if (found.Count == 0)
        {
            if (titleOnly) return null;
            // not in the calendar but a card under To confirm (of an earlier chat, a picture, mail): it is dropped there (M5's words)
            if (thing.Length > 0 && Gate.Pending()
                    .Select(p => p.Changes.FirstOrDefault(c => c.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd))
                    .FirstOrDefault(c => c is not null && NamesTitle(thing, Field(c.Payload, "title"))) is { } card)
                return FrameReply(FrameMessages.DeleteWaiting(Field(card.Payload, "title")));
            return FrameReply(FrameMessages.DeleteNone(what, thing.Length > 0));
        }

        var shown = found.Take(DeleteListMax).ToList();
        var lines = shown.Select(e => "- " + FrameMessages.CardLabel(e.Title,
            FrameMessages.When(e.Date, e.Start.Length == 0 ? null : e.Start, e.End.Length == 0 ? null : e.End, e.Start.Length == 0)));
        // one button a day (two entries on one day open the same page); with one day the label is the design's own words
        var shownDays = shown.Select(e => e.Date).Distinct().ToList();
        var actions = shownDays.Select(d => new ChatAction(shownDays.Count == 1 ? FrameMessages.OpenThisDay() : FrameMessages.OpenDay(d),
            CalendarDayAction + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).ToList();
        return FrameReply(FrameMessages.DeleteFound(found.Count, shown.Count, what, thing.Length > 0) + "\n" + string.Join("\n", lines)
                          + "\n" + FrameMessages.DeleteOnCalendar(), actions);
    }

    /// <summary>C13: a press of a day button. The reply carries the id for the window; the command line only prints the sentence.</summary>
    private static ChatReply? CalendarDayPressed(string actionId) =>
        actionId.StartsWith(CalendarDayAction, StringComparison.Ordinal)
        && DateTime.TryParseExact(actionId[CalendarDayAction.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? ChatReply.Of(FrameMessages.OnCalendar(day)) with { ByProgram = true, Open = actionId }
            : null;

    /// <summary>
    /// C13: the words of the thing to delete: the model's title words (title_text, which the frame check keeps only when the sentence
    /// has them), else the object the program reads ("把明天的小组会删掉", "取消周五的讲座", "小组会不去了", "delete the quiz"), else
    /// a kind of event. "" when none ("删掉它", "不要了").
    /// </summary>
    private static string DeleteThing(IntentFrameValue frame, string said)
    {
        if (frame.TitleText.Length > 0 && DeleteContent(frame.TitleText) is { Length: >= 2 } named) return named;
        var plain = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " ");
        // the 把 form first ("帮我把周五的讲座删了"), then the thing before the word ("小组会不去了"), then after it ("取消周五的讲座")
        foreach (var form in DeleteObjects)
            if (form.Match(plain) is { Success: true } zh && DeleteContent(zh.Groups["o"].Value) is { Length: >= 2 } z) return z;
        if (EnDeleteObject.Match(plain) is { Success: true } en && DeleteContent(en.Groups["o"].Value) is { Length: >= 2 } e) return e;
        return KindWord.Match(plain) is { Success: true } k ? k.Value : string.Empty;
    }

    public static string DeleteThingForTests(string said, string titleText = "") =>
        DeleteThing(new IntentFrameValue("cancel", "event", [], false, "", "", titleText, ""), said);

    private static string DeleteContent(string words)
    {
        var t = DeleteWord.Replace(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(words), " "), " ");
        // "把讲座", "的都": the 把 that led the clause and a closing 都 / 全部 are not the thing ("把明天的都删了" names none)
        if (Regex.IsMatch(t, @"\p{IsCJKUnifiedIdeographs}")) return Regex.Replace(ObjectContent(t), @"^(?:把|将)|(?:都|全部|全都|所有)$", string.Empty);
        t = Regex.Replace(ObjectGlue.Replace(t, " "), @"'s\b|[^\w\s-]", " ");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    /// <summary>C13: the words that ask to delete or cancel; with a day and no thing, they say the day's entries are meant.</summary>
    private static readonly Regex DeleteWord = new(
        @"删除|删掉|删了|删去|删|去掉|取消|撤销|撤掉|不要了|不去了|\b(?:delete|remove|cancel|drop|clear|erase)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex[] DeleteObjects =
    [
        new(@"(?:把|将)\s*(?<o>.+?)\s*(?:删|去掉|取消|撤)", RegexOptions.CultureInvariant),
        new(@"(?<o>.+?)\s*(?:删掉|删了|删除|去掉|取消|不要了|不去了)\s*(?:吧|吗|了|啊|呀)?\s*[。！？!?.，,]*$", RegexOptions.CultureInvariant),
        new(@"(?:删除|删掉|取消|去掉|撤销|撤掉)\s*(?<o>.+)", RegexOptions.CultureInvariant),
    ];

    private static readonly Regex EnDeleteObject = new(
        @"\b(?:delete|remove|cancel|drop|clear|erase)\s+(?<o>.+?)(?:\s+(?:from|on|in|for|at)\b|[.!?]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
