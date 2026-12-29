using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 48, 4-4: moved to another time (R4), called off (R6), put off with the new time still to come (as R6), another link only (R7).</summary>
public enum ChangeNoticeKind { Moved, Cancelled, PutOff, Link }

/// <summary>
/// Design 48, 4-4: what a notice (a mail, a picture's words, a pasted text) says it changes. A move has two times, or one time and a
/// sentence that says it changed (4-4, decision 2: the words are those the notices are read with already, <see cref="ImageEvents.Moves"/>
/// and <see cref="MailDigest.SaysChange"/>); a cancelling has only the old one (R6); another meeting link has neither (R7). Read by the
/// program from the notice's own words; no model takes part.
/// </summary>
/// <param name="Kind">Moved, called off, put off with no new time yet, or only another link.</param>
/// <param name="Name">What it is about, as the notice calls it ("ABC123 Lecture"); empty when it does not say.</param>
/// <param name="Said">The sentence that says so, for the card.</param>
/// <param name="Clue">What <see cref="ChangeMatch"/> looks for: the words, the old day and the old clock time.</param>
/// <param name="Date">The new day, or null when only the hour (or the link) changes.</param>
/// <param name="Start">The new start ("HH:mm"), or null when only the day changes.</param>
/// <param name="End">The new end; a guess when <paramref name="EndAssumed"/>.</param>
/// <param name="Place">The new place when the notice names one with the new time.</param>
/// <param name="Link">The new meeting link (R7), when it is the only thing that changes or comes with the new time.</param>
/// <param name="HourUnsure">The new hour is written with no half of the day ("3:00"): nobody can be asked about a mail, so no change is made of it.</param>
public sealed record ChangeNotice(ChangeNoticeKind Kind, string Name, string Said, ChangeMatch.Clue Clue, DateTime? Date, string? Start, string? End, bool EndAssumed,
    string? Place, string? Link, bool HourUnsure)
{
    /// <summary>Design 63, B10: another room, and nothing said of another day or hour.</summary>
    public bool OnlyPlace => Kind == ChangeNoticeKind.Moved && Date is null && Start is null && Place is not null;

    /// <summary>R6: an invitation that is taken back says it with its own name, day and hour.</summary>
    public static ChangeNotice Of(IcsEvent off) => new(ChangeNoticeKind.Cancelled, off.Title.Trim(), off.Title.Trim(),
        new ChangeMatch.Clue(Words(string.Empty, off.Title), off.Start.Date, off.AllDay ? null : off.Start.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)),
        null, null, null, false, null, null, false);

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>The end of a sentence; "3 p.m. in" and "Dr. Tan" are not one.</summary>
    private static readonly Regex SentenceEnd = new(@"(?<=[。！？!?；;])|(?<!\b[ap]\.m|\b(?:Dr|Mr|Ms|Mrs|Prof|No))\.\s+(?=[A-Z\u4e00-\u9fff])|\n", RegexOptions.CultureInvariant);

    /// <summary>What stands after the new time and is the old one again: "(originally Friday, 10 am)", "from Friday", "原定周五".</summary>
    private static readonly Regex OldAfter = new(@"\b(?:originally|previously|instead\s+of|from|was)\b|原(?:来|定|先|本)|而不是|不再是", Loose);

    /// <summary>A sentence of its own that gives the old time: "It was scheduled for Friday, 25 December, 10 am."</summary>
    private static readonly Regex OldSaid = new(@"\b(?:originally|previously|was\s+(?:scheduled|planned|set)|were\s+(?:scheduled|planned|set)|initially)\b|原(?:来|定|先|本)|之前(?:定|安排)", Loose);

    /// <summary>R6: called off, said as done; "如需取消", "to cancel", "cancellation" are not it.</summary>
    private static readonly Regex Cancelling = new(
        @"(?<![如需要可想若能请])(?:已经?|临时|全部|全体|都|被)?取消(?!费|政策|订阅|关注|报名|预约)|停课|\b(?:is|are|was|were|been|be|class|lecture|tutorial|lab|quiz|test|meeting|session)\s+(?:cancell?ed|called\s+off)\b"
        + @"|^\s*cancell?ed\s*[:：\-–]|\bdibatalkan\b|\bno\s+(?:\w+\s+)?(?:class|lecture|tutorial|lab|meeting)\b", Loose | RegexOptions.Multiline);

    /// <summary>
    /// What a school's mail says for "moved to" beside the words a picture is read with: "originally on … will be held on …", "is now due on …",
    /// "extended to …", "原定…将于…", "顺延至…". What follows is the new time.
    /// </summary>
    private static readonly Regex NowAt = new(
        @"\b(?:originally|previously|initially)\b(?:[^.;\n]|\.(?=\d))*?\bwill\s+(?:now\s+|instead\s+)?(?:be\s+(?:held\s+|conducted\s+)?|take\s+place\s+)(?:on|at)\b"
        + @"|\bnow\s+(?:be\s+)?(?:due|scheduled|held|set)\s+(?:on|by|at|for)\b|\bnow\s+(?:on|at)\b(?=\s+(?:\d|(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun)))"
        + @"|\bextended\b(?:[^.;\n]|\.(?=\d))*?\b(?:to|until|till)\b"
        + @"|原(?:来|定|先|本|计划)[^。；;\n]*?(?:现(?:定|改|安排|调整)?[于在为到至]|将[于在])|(?:延长|顺延|后延|推后|展延)[到至]", Loose);

    /// <summary>Where the words that move it end; null when the sentence moves nothing.</summary>
    private static int? MoveAt(string sentence) => ImageEvents.MoveAt(sentence) ?? ImageEvents.MakeUpAt(sentence) ?? (NowAt.Match(sentence) is { Success: true } m ? m.Index + m.Length : null);

    /// <summary>"whether the talk is cancelled", "Event cancelled?", "没有取消": asked or denied, so nothing is called off.</summary>
    private static readonly Regex NotOff = new(
        @"\b(?:whether|if)\b[^.;\n]*\b(?:cancell?ed|called\s+off)\b|\bnot\s+(?:been\s+)?(?:cancell?ed|called\s+off)\b|[?？]\s*$|是否|会不会|有没有|(?:不|没有?|未)(?:会|被)?取消", Loose);

    private static bool CallsOff(string sentence) => (Cancelling.IsMatch(sentence) || ImageEvents.SaysNotHeld(sentence)) && !NotOff.IsMatch(sentence);

    /// <summary>A class held at another time for the one called off: with a day of its own it is a move.</summary>
    private static readonly Regex Instead = new(@"补课|补上|\b(?:replacement|make-?up|instead)\b|\bkelas\s+ganti\b", Loose);

    /// <summary>R7: the link is another one now.</summary>
    private static readonly Regex OtherLink = new(
        @"(?:换|改|更新|更换|变更|新)[^\n。；;]{0,16}(?:链接|会议号|会议室号|网址)|(?:链接|会议号|网址)[^\n。；;]{0,12}(?:换|改|更新|更换|变更|有变)"
        + @"|\b(?:new|updated|changed|different|revised)\b[^.\n]{0,24}\b(?:link|url)\b|\b(?:link|url)\b[^.\n]{0,24}\b(?:changed|updated|replaced|new)\b", Loose);

    /// <summary>The new time is not known yet.</summary>
    private static readonly Regex StillToCome = new(@"\b(?:to\s+be\s+(?:announced|confirmed|advised|decided)|will\s+be\s+(?:announced|confirmed|informed)|until\s+further\s+notice|TBA|TBC)\b|另行通知|再通知|待定|待通知", Loose);

    /// <summary>A greeting or a sign-off names nothing.</summary>
    private static readonly Regex Greeting = new(@"^\s*(?:dear|hi|hello|hey|salam|thanks?|thank\s+you|regards|best|sincerely)\b|^\s*(?:各位|大家|同学|亲爱的|您好|你好|谢谢|此致)", Loose);

    /// <summary>
    /// What <paramref name="subject"/> and <paramref name="text"/> change, or null when they change nothing the program can tell (then the
    /// notice is read as before: something new). <paramref name="reference"/> is the day the notice is of; a year or a weekday is read by it.
    /// </summary>
    public static ChangeNotice? Read(string? subject, string? text, DateTime reference)
    {
        reference = reference.Date;
        var title = Regex.Replace(subject ?? string.Empty, @"^\s*(?:(?:re|fwd?|回复|转发|答复)\s*[:：]\s*)+", string.Empty, Loose).Trim();
        var body = (text ?? string.Empty).Replace("\r\n", "\n").Trim();
        var all = title.Length == 0 ? body : title + "\n" + body;
        if (all.Trim().Length == 0) return null;

        // "Old time: …" / "New time: …" on lines of their own are the sentence that says so
        var labelled = ImageEvents.AsMove(all, reference);
        var said = labelled is { } move ? [move.Sentence] : Sentences(all);
        var moves = said.Where(s => IsMove(s, reference)).ToList();
        // "The lecture … will not be held. We will meet instead on Monday … Assignment 2 is now due on 13 Jan": the class is what is moved; the other is said by itself
        if (moves.Count > 0 && said.FirstOrDefault(s => CallsOff(s) && ImageEvents.DatesIn(s, reference).Count > 0) is { } gone && moves.All(m => m != gone && !ImageEvents.Moves(m) && !SameThing(m, gone))
            && said.Any(s => s != gone && !moves.Contains(s) && Instead.IsMatch(s) && ImageEvents.DatesIn(s, reference).Count > 0)) moves.Clear();
        // two things moved in one notice are two changes; which old time goes with which is not for the program to guess
        if (!Agree(moves, reference)) return null;
        // the subject says it as well as the mail: the sentence that gives most is read
        if (moves.Count > 0) return OfMove(moves.OrderByDescending(m => Told(m, reference)).First(), title, said, all, reference);

        var dated = said.Where(s => ImageEvents.DatesIn(s, reference).Count > 0).ToList();
        // the subject says it as well: the sentence with the day is the one to read
        var cancelling = dated.FirstOrDefault(CallsOff) ?? said.FirstOrDefault(CallsOff);
        if (cancelling is not null)
        {
            var old = Old(cancelling, said, title, null, reference, out var at);
            // "Friday's class is cancelled. A replacement class will be on Monday, 3 pm."
            if (said.FirstOrDefault(s => Instead.IsMatch(s) && s != cancelling && ImageEvents.DatesIn(s, reference).Count > 0) is { } again)
                return Of(again, again, title, cancelling, old, at, all, reference);
            // "ABC221 tutorial cancelled" over "I am ill and cannot hold the tutorial on Tuesday, 29 December": the day of the same thing
            if (old is null && dated.Where(s => s != cancelling && SameThing(s, cancelling)).ToList() is [var its])
                (old, at) = (ImageEvents.DatesIn(its, reference)[0].Date.Date, ImageEvents.TimeOf(its)?.Start);
            // another day in it, and it does not say of what: not one thing called off
            if (dated.Any(s => s != cancelling && s != title && ImageEvents.DatesIn(s, reference).Any(d => d.Date.Date != old?.Date))) return null;
            return new ChangeNotice(ChangeNoticeKind.Cancelled, NameOf(title, cancelling), cancelling, new ChangeMatch.Clue(Words(title, cancelling), old, at),
                null, null, null, false, null, null, false);
        }

        if (OtherRoom(title, said, dated, reference) is { } room) return room;

        // one time, and the words of the notice say it changed: "Lecture rescheduled" over "It will now be on Monday, 28 December, 3 pm."
        if (MailDigest.SaysChange(all))
        {
            var found = ImageEvents.Find(all, reference, "text").All;
            if (found.Count == 2 && found.FirstOrDefault(c => c.Role == "old") is { } was && found.FirstOrDefault(c => c.Role == "new") is { } now)
                return new ChangeNotice(ChangeNoticeKind.Moved, NameOf(title, was.Title), now.SourceLine.Trim(),
                    new ChangeMatch.Clue(Words(title, was.Title + " " + was.SourceLine), was.Date, was.Start),
                    now.Date, now.Start, now.End, now.EndAssumed, now.Place, now.Link, now.AmPmUnclear);
            // "The test on Friday, 25 December is postponed": the day stands before the word, so it is the old one, and no other is given
            if (said.FirstOrDefault(s => MailDigest.ChangeAt(s) is { } word && ImageEvents.DatesIn(s[..word], reference).Count > 0) is { } off)
            {
                if (dated.Any(s => s != off && ImageEvents.DatesIn(s, reference).Any(d => d.Date.Date != ImageEvents.DatesIn(off, reference)[0].Date.Date)))
                    return Later(off, title, said, dated, all, reference);
                return new ChangeNotice(ChangeNoticeKind.PutOff, NameOf(title, off), off,
                    new ChangeMatch.Clue(Words(title, off), ImageEvents.DatesIn(off, reference)[0].Date.Date, ImageEvents.TimeOf(off)?.Start), null, null, null, false, null, null, false);
            }

            var older = said.FirstOrDefault(s => OldSaid.IsMatch(s) && ImageEvents.DatesIn(s, reference).Count > 0);
            var news = dated.Where(s => s != older).ToList();
            // "… is postponed. The new date will be announced": the day it gives was the old one
            if (news.Count > 0 && Agree(news, reference) && !StillToCome.IsMatch(all))
            {
                // the hour may stand on the line under the day, as a notice puts it
                var line = news.FirstOrDefault(s => ImageEvents.TimeOf(s) is not null) ?? news[0];
                var hour = ImageEvents.TimeOf(line) is null ? said.Where(s => s != older && ImageEvents.TimeOf(s) is not null).ToList() : [];
                if (hour.Count == 1) line += " " + hour[0];
                DateTime? oldDay = older is null ? null : ImageEvents.DatesIn(older, reference)[0].Date;
                return Of(line, line, title, older ?? string.Empty, oldDay, older is null ? null : ImageEvents.TimeOf(older)?.Start, all, reference);
            }
        }

        if (OtherLink.IsMatch(all) && MeetingLinks.Pick(all, null) is { Link: { } link })
        {
            var about = said.FirstOrDefault(s => OtherLink.IsMatch(s)) ?? title;
            // two days in it: which class the link is for is not said
            var days = dated.SelectMany(s => ImageEvents.DatesIn(s, reference)).Select(d => d.Date.Date).Distinct().ToList();
            if (days.Count > 1) return null;
            var at = dated.Select(ImageEvents.TimeOf).FirstOrDefault(t => t is not null)?.Start;
            return new ChangeNotice(ChangeNoticeKind.Link, NameOf(title, about), about, new ChangeMatch.Clue(Words(title, about + " " + string.Join(' ', dated)), days.Count == 1 ? days[0] : null, at),
                null, null, null, false, null, link, false);
        }

        return null;
    }

    private const string NewRoom = @"(?<new>[^.,;:!?\n(（]{2,40}?)", OldRoom = @"(?<old>[^.,;:!?\n(（]{2,40}?)", RoomEnd = @"(?=\s*(?:[.,;:!?\n(（)）]|$|\b(?:instead|rather|from|on|at|starting|effective|due|because|for|as|and|until|this|next|with|the\s+time)\b))";

    /// <summary>
    /// Design 63, B10: "CAT304 lecture this Wednesday will be held at DK B instead of DK A. Time remains the same", "Venue change: … to DK B", 「上课地点改到主楼201」. One of the commonest notices of a
    /// university, and the calendar kept the old room.
    /// </summary>
    private static readonly Regex[] RoomSaid =
    [
        new(@"\b(?:at|in)\s+(?:the\s+)?" + NewRoom + @"\s*[,(]?\s*(?:instead\s+of|rather\s+than|(?:and\s+)?not)\s+(?:at\s+|in\s+)?(?:the\s+)?" + OldRoom + RoomEnd, Loose),
        new(@"\b(?:venue|room|location|place|classroom|hall)\b[^.\n]{0,80}?\b(?:changed?|moved|shifted|relocated|switched|updated)\s+(?:from\s+(?:the\s+)?" + OldRoom + @"\s+)?to\s+(?:the\s+)?" + NewRoom + RoomEnd, Loose),
        new(@"\b(?:new|updated|changed)\s+(?:venue|room|location|classroom)\s*(?:is|will\s+be|:|：|[-–])\s*(?:at\s+|in\s+)?(?:the\s+)?" + NewRoom + RoomEnd, Loose),
        new(@"\b(?:moved|shifted|relocated|changed)\s+(?:from\s+(?:the\s+)?" + OldRoom + @"\s+)?to\s+(?:the\s+)?" + NewRoom + RoomEnd, Loose),
        new(@"\b(?:venue|room|location)\s+change\b|\bchange\s+of\s+(?:venue|room|location)\b", Loose),
        new(@"\b(?:tempat|bilik|lokasi|dewan)\b[^.\n]{0,60}?\b(?:ditukar(?:kan)?|berubah|dipindah(?:kan)?)\s+(?:dari(?:pada)?\s+" + OldRoom + @"\s+)?(?:ke|kepada)\s+" + NewRoom + RoomEnd, Loose),
        new(@"(?:地点|教室|场地|考场|会议室|课室)[^，。；\n]{0,24}?(?:改|换|变更|更改|调整|挪|移|搬)(?:到|为|成|至|在|去)\s*(?<new>[^，。；,;\n（(]{2,24}?)(?=上课|举行|进行|开会|考试|了?[，。；,;\n（(]|了?$)", Loose),
        new(@"(?:改|换|挪|移|搬|调整)(?:到|在|至|去)\s*(?<new>[^，。；,;\n（(]{2,24}?)(?=上课|举行|进行|开会|考试|了?[，。；,;\n（(]|了?$)", Loose),
        new(@"在\s*(?<new>[^，。；,;\n（(]{2,24}?)(?:上课|举行|进行|开会|考试)?[，,]?\s*(?:而不是|不是|不再在|不在)", Loose),
        new(@"新(?:的)?(?:地点|教室|场地|考场|课室)\s*(?:[：:]|是|为|在)\s*(?<new>[^，。；,;\n（(]{2,24}?)(?=[，。；,;\n（(]|$)", Loose),
        new(@"换(?:了)?(?:教室|地点|场地|课室)", Loose),
    ];

    /// <summary>What a room or a place is called; "changed to PDF", "moved to group work" name none.</summary>
    private static readonly Regex RoomLike = new(@"\b(?:library|hall|lab(?:oratory)?|room|cent(?:re|er)|studio|auditorium|theat(?:re|er)|building|block|office|canteen|court|field|stadium|online|webex|zoom|teams|meet|dewan|bilik|makmal|perpustakaan)\b|室|厅|馆|楼|堂|中心|机房|线上|网上|腾讯会议|场$", Loose);

    private static ChangeNotice? OtherRoom(string title, List<string> said, List<string> dated, DateTime reference)
    {
        static string? RoomOf(string words) => ImageEvents.RoomIn(words) ?? (RoomLike.IsMatch(words) ? words.Trim() : null);
        // two days in it: which class the room is for is not said
        var days = dated.SelectMany(s => ImageEvents.DatesIn(s, reference)).Select(d => d.Date.Date).Distinct().ToList();
        if (days.Count > 1) return null;
        foreach (var how in RoomSaid)
            foreach (var s in said)
            {
                if (how.Match(s) is not { Success: true } m || NotOff.IsMatch(s) || Regex.IsMatch(s, @"(?:没有?|未)(?:改|换|变)|不(?:改|换)|\bnot\s+(?:been\s+)?(?:changed|moved)\b|[?？]\s*$", Loose)) continue;
                var place = m.Groups["new"].Success ? RoomOf(m.Groups["new"].Value)
                    // "Venue change" over "The lecture on Wednesday will be at DK B"
                    : said.Where(o => o != s || said.Count == 1).Select(ImageEvents.RoomIn).Where(r => r is not null).Distinct().ToList() is [var one] ? one
                    : said.Select(ImageEvents.PlaceLine).FirstOrDefault(p => p is not null);
                if (place is null) continue;
                var about = ImageEvents.DatesIn(s, reference).Count > 0 || dated.Count == 0 || dated[0] == s ? s : s + " " + dated[0];
                var at = dated.Select(ImageEvents.TimeOf).FirstOrDefault(t => t is not null)?.Start;
                return new ChangeNotice(ChangeNoticeKind.Moved, NameOf(title, about), s, new ChangeMatch.Clue(Words(title, about), days.Count == 1 ? days[0] : null, at), null, null, null, false, place, null, false);
            }

        return null;
    }

    /// <summary>"The lecture on Friday is postponed. It will be held on Monday, 28 December, 3 pm": the other sentence has the new time; more than one new time is not read.</summary>
    private static ChangeNotice? Later(string off, string title, List<string> said, List<string> dated, string all, DateTime reference)
    {
        var old = ImageEvents.DatesIn(off, reference)[0].Date.Date;
        var news = dated.Where(s => s != off && ImageEvents.DatesIn(s, reference).All(d => d.Date.Date != old)).ToList();
        if (!Agree(news, reference)) return null;
        var line = news.FirstOrDefault(s => ImageEvents.TimeOf(s) is not null) ?? news[0];
        return Of(line, line, title, off, old, ImageEvents.TimeOf(off)?.Start, all, reference);
    }

    /// <summary>The notice's sentences; a line that only runs on (a mail wrapped at 72 letters) is put back together first.</summary>
    internal static List<string> Sentences(string text)
    {
        var joined = new System.Text.StringBuilder();
        var previous = string.Empty;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            // a small letter goes on the sentence above, which had not ended ("… has been" / "moved to Monday, 28 December.")
            var runsOn = previous.Length >= 40 && line.Length > 0 && !Regex.IsMatch(previous, @"[.。！？!?；;:：]$") && Regex.IsMatch(line, @"^(?:[a-z(]|\d)") && !Regex.IsMatch(line, @"^\d+[.)、]");
            if (joined.Length > 0) joined.Append(runsOn ? ' ' : '\n');
            joined.Append(line);
            previous = line;
        }

        return SentenceEnd.Split(joined.ToString()).Select(s => s.Trim()).Where(s => s.Length > 1).ToList();
    }

    /// <summary>A sentence that moves something and gives the new day or hour after the word that moves it.</summary>
    private static bool IsMove(string sentence, DateTime reference) =>
        MoveAt(sentence) is { } cut && sentence[cut..] is var after && (ImageEvents.DatesIn(after, reference).Count > 0 || HourAfter(sentence[..cut], after, reference) is not null);

    /// <summary>
    /// The hour after the words that move it. One with no half of the day has the old one's ("下午2点改到4点", also with a day before it: "改到12月29日4点").
    /// </summary>
    private static (string Text, string Start, string End, bool EndAssumed, bool AmPmUnclear)? HourAfter(string head, string tail, DateTime reference)
    {
        var bare = ImageEvents.DatesIn(tail, reference).Aggregate(tail, (rest, d) => rest.Replace(d.Text, " ", StringComparison.Ordinal)).TrimStart();
        foreach (var after in new[] { tail, bare })
            if (ImageEvents.TimeNow(head + after, head.Length, head.Length) is { } now && (ImageEvents.TimeOf(after) is not null || ImageEvents.TimeOf(head) is { } was && was.Start != now.Start))
                return now;
        return null;
    }

    /// <summary>Both name the same kind of event ("tutorial").</summary>
    private static bool SameThing(string one, string other)
    {
        static HashSet<string> Kinds(string s) => ImageEvents.EventWord.Matches(s).Select(m => m.Value.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        return Kinds(one).Overlaps(Kinds(other));
    }

    private static (DateTime?, string?) When(string sentence, DateTime reference)
    {
        var cut = MoveAt(sentence);
        var after = cut is { } at ? sentence[at..] : sentence;
        return (ImageEvents.DatesIn(after, reference) is { Count: > 0 } d ? d[0].Date.Date : null,
            (cut is { } word ? HourAfter(sentence[..word], after, reference) : ImageEvents.TimeOf(after))?.Start);
    }

    /// <summary>They give one new time: the same day and hour, or one leaves out what the other says.</summary>
    private static bool Agree(IReadOnlyList<string> sentences, DateTime reference)
    {
        var when = sentences.Select(s => When(s, reference)).ToList();
        return when.Select(w => w.Item1).Where(d => d is not null).Distinct().Count() <= 1 && when.Select(w => w.Item2).Where(t => t is not null).Distinct().Count() <= 1;
    }

    /// <summary>How much a move says: the new day, the new hour, the old day, the old hour.</summary>
    private static int Told(string sentence, DateTime reference)
    {
        var (day, start) = When(sentence, reference);
        var head = sentence[..(MoveAt(sentence) ?? 0)];
        return (day is null ? 0 : 2) + (start is null ? 0 : 2) + (ImageEvents.DatesIn(head, reference).Count > 0 ? 2 : 0) + (ImageEvents.TimeOf(head) is null ? 0 : 1);
    }

    private static ChangeNotice? OfMove(string sentence, string title, List<string> said, string all, DateTime reference)
    {
        var cut = MoveAt(sentence)!.Value;
        var (head, tail) = (sentence[..cut], sentence[cut..]);
        // "… is moved to Monday, 3 pm from Friday, 10 am": what follows the old-time word is the old time
        if (OldAfter.Match(tail) is { Success: true } back && ImageEvents.DatesIn(tail[..back.Index], reference).Count + (ImageEvents.TimeOf(tail[..back.Index]) is null ? 0 : 1) > 0)
            (head, tail) = (head + " " + tail[back.Index..], tail[..back.Index]);
        var old = Old(head, said.Where(s => s != sentence).ToList(), title, ImageEvents.DatesIn(tail, reference) is { Count: > 0 } d ? d[0].Date.Date : null, reference, out var at);
        return Of(tail, sentence, title, head, old, at, all, reference);
    }

    /// <summary>The change whose new time is in <paramref name="news"/>; null when it gives neither a day nor an hour.</summary>
    private static ChangeNotice? Of(string news, string sentence, string title, string head, DateTime? old, string? oldStart, string all, DateTime reference)
    {
        var days = ImageEvents.DatesIn(news, reference);
        DateTime? day = days.Count > 0 ? days[0].Date.Date : null;
        var time = MoveAt(sentence) is { } cut ? HourAfter(sentence[..cut], news == sentence ? sentence[cut..] : news, reference) : ImageEvents.TimeOf(news);
        if (day is null && time is null) return null;
        // "3:00" of a class that was at 2 pm is 15:00: said in the notice or known from the old time
        var unsure = time?.AmPmUnclear == true;
        if (unsure && oldStart is not null && string.CompareOrdinal(oldStart, "12:00") >= 0 && time is { } t && string.CompareOrdinal(t.Start, "12:00") < 0)
        {
            time = t with { Start = Pm(t.Start), End = string.CompareOrdinal(t.End, "12:00") < 0 ? Pm(t.End) : t.End };
            unsure = false;
        }

        var (link, _) = MeetingLinks.Pick(all, null);
        return new ChangeNotice(ChangeNoticeKind.Moved, NameOf(title, head), sentence.Trim(), new ChangeMatch.Clue(Words(title, head), old, oldStart), day, time?.Start, time?.End, time?.EndAssumed ?? false,
            ImageEvents.PlaceLine(news) ?? ImageEvents.Find(sentence, reference, "text").First?.Place ?? ImageEvents.RoomIn(news) ?? ImageEvents.PlaceLine(all), link, unsure);

        static string Pm(string clock) => $"{int.Parse(clock[..2], System.Globalization.CultureInfo.InvariantCulture) + 12:00}{clock[2..]}";
    }

    /// <summary>The old day, and in <paramref name="start"/> the old hour: from the sentence itself, else from one that says what it was, else from the subject.</summary>
    private static DateTime? Old(string head, IReadOnlyList<string> said, string title, DateTime? news, DateTime reference, out string? start)
    {
        foreach (var s in new[] { head }.Concat(said.Where(s => OldSaid.IsMatch(s))).Append(title))
        {
            if (ImageEvents.DatesIn(s, reference) is not { Count: > 0 } days) continue;
            if (s == title && news is not null && days[0].Date.Date == news) continue;   // the subject gives the new day
            start = ImageEvents.TimeOf(s)?.Start;
            return days[0].Date.Date;
        }

        start = ImageEvents.TimeOf(head)?.Start;
        return null;
    }

    /// <summary>The words <see cref="ChangeMatch"/> compares: the subject's and the sentence's, without days, hours, rooms and addresses.</summary>
    private static string Words(string title, string sentence)
    {
        // 「各位同学，本周三的 ABC123 讲座…」 on one line: what stands behind the greeting names the thing (12-25)
        var said = GreetingLead.Replace(sentence, string.Empty);
        return IntentFrame.WithoutDatesAndTimes(ImageEvents.WithoutRooms(Regex.Replace(title + " " + (Greeting.IsMatch(said) ? string.Empty : said), @"https?://\S+", " ")));
    }

    private static readonly Regex GreetingLead = new(@"^\s*(?:(?:dear|hi|hello|hey|salam)\b[^,，:：\n]{0,30}[,，:：]|(?:各位|大家好?|同学们?|亲爱的|您好|你好)[^，,：:。！!\n]{0,10}[，,：:。！!])\s*(?=\S{2})", Loose);

    /// <summary>What the thing is called: a course code and its kind of event when the notice has them, else the subject's own name.</summary>
    private static string NameOf(string title, string sentence)
    {
        foreach (var s in new[] { sentence, title })
        {
            var plain = ImageEvents.WithoutRooms(s);
            var kind = ImageEvents.EventWord.Match(plain);
            var code = CourseCodes.First(plain) ?? CourseCodes.First(ImageEvents.WithoutRooms(title));
            if (code is not null) return kind.Success ? $"{code} {kind.Value}" : code;
        }

        return ImageEvents.NameAbove(title + "\n" + sentence, TurnClock.Today) ?? title;
    }
}
