using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>Design 55, R15, R16: where a mail card's date came from when it was not the mail's own words.</summary>
public enum MailDateSource
{
    /// <summary>R15: one event of a calendar invitation in the mail (M14).</summary>
    Invite,

    /// <summary>R15: the invitation cancels; the card takes the entry off the calendar when the calendar has it (design 48, 4-4 R6).</summary>
    InviteCancelled,

    /// <summary>R15: an invitation with several events: none is filled in, the student picks them through R17.</summary>
    InviteMany,

    /// <summary>R16: the mail gives no date and exactly one attachment item does (M15).</summary>
    File,

    /// <summary>R16: the attachments hold several dated items: none is filled in (M16), R17 lists them.</summary>
    FileMany,
}

/// <summary>
/// Design 55, R15, R16: what a mail's files say about its date. <see cref="Date"/> is set only for one item; <see cref="Start"/> is
/// null for a day without a clock time. <see cref="Count"/> is how many items there were (several, or one).
/// </summary>
public sealed record MailFileDate(MailDateSource Source, string File, int Count = 1)
{
    public DateTime? Date { get; init; }

    public string? Start { get; init; }

    public string? End { get; init; }

    /// <summary>The file gave a start and no end: the end is an hour later, as for a mail's own words.</summary>
    public bool EndAssumed { get; init; }

    public string? Place { get; init; }

    /// <summary>R16: the file's own words for the item (the card's 「原话」), and the page they are on; 0 for a file without pages.</summary>
    public string? Line { get; init; }

    public int Page { get; init; }

    /// <summary>R15: "WEEKLY", "DAILY"… when the event repeats; only the first time is put in.</summary>
    public string? Repeats { get; init; }

    /// <summary>The repeat had started before the mail was read: the date is its next time, not its first (review 12-23).</summary>
    public bool Next { get; init; }

    /// <summary>An event over several whole days: its last day (the entry is on the first; the coordinator's list 1113, 3).</summary>
    public DateTime? Until { get; init; }

    /// <summary>R15: the invitation names a time zone this computer does not know: the clock time is as written.</summary>
    public bool ZoneUnknown { get; init; }

    /// <summary>R16, <see cref="MailDateSource.FileMany"/>: how many attachments hold the items.</summary>
    public int Files { get; init; } = 1;

    /// <summary>The one event a cancelling invitation takes back (design 48, 4-4 R6); only while the mail is read, the ledger does not keep it.</summary>
    public IcsEvent? CalledOff { get; init; }

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private sealed record Stored(string From, string File, int Count, int? Page, int? Files, string? Repeats, bool? Zone, bool? Next = null, string? Until = null);

    /// <summary>What the mail's ledger keeps for the card's line (the date itself is in the card).</summary>
    public string ToJson() => JsonSerializer.Serialize(new Stored(Source switch
    {
        MailDateSource.Invite => "invite",
        MailDateSource.InviteCancelled => "invite_cancelled",
        MailDateSource.InviteMany => "invite_many",
        MailDateSource.File => "file",
        _ => "file_many",
    }, File, Count, Source == MailDateSource.File ? Page : null, Source == MailDateSource.FileMany ? Files : null, Repeats,
        ZoneUnknown ? true : null, Next ? true : null, Until?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), Json);

    /// <summary>The ledger's value read back; null for none or one this version does not know.</summary>
    public static MailFileDate? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(json);
            if (stored is null) return null;
            MailDateSource? source = stored.From switch
            {
                "invite" => MailDateSource.Invite,
                "invite_cancelled" => MailDateSource.InviteCancelled,
                "invite_many" => MailDateSource.InviteMany,
                "file" => MailDateSource.File,
                "file_many" => MailDateSource.FileMany,
                _ => null,
            };
            return source is null
                ? null
                : new MailFileDate(source.Value, stored.File ?? string.Empty, Math.Max(1, stored.Count))
                {
                    Page = stored.Page ?? 0, Files = stored.Files ?? 1, Repeats = stored.Repeats, ZoneUnknown = stored.Zone == true,
                    Next = stored.Next == true,
                    Until = DateTime.TryParseExact(stored.Until, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var until) ? until : null,
                };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Design 55, R16: one dated item of an attachment, with the page its words are on (0: a file without pages).</summary>
public sealed record MailFileItem(DateTime Date, string? Start, string? End, bool EndAssumed, string? Place, string Line, int Page);

/// <summary>
/// Design 55, R17: what one mail file holds for the calendar, as the picture rules read a notice: the items with a date and a time
/// from today on (each with its page; 0 for a file without pages), the first passed one, how many days have no clock time (counted
/// only when no item has a time, 22a P6) and whether the file goes on past what was read. A line whose date and weekday disagree is
/// an item like the others (C06 ruling 5, Fable 12-17), as the picture rules have it.
/// </summary>
public sealed record MailFileFind(IReadOnlyList<(ImageEventCandidate Item, int Page)> Future, (ImageEventCandidate Item, int Page)? Past,
    int DatesOnly, bool Cut)
{
    public static MailFileFind Nothing { get; } = new([], null, 0, false);

    /// <summary>An invitation: the titles of the events that repeat (each is listed once, its first time).</summary>
    public IReadOnlyList<string> Repeats { get; init; } = [];

    /// <summary>An invitation: the titles of the repeats that have started; each is listed by its next time (review 12-23).</summary>
    public IReadOnlyList<string> NextTimes { get; init; } = [];

    /// <summary>An invitation names a time zone this computer does not know: the clock times are as written.</summary>
    public bool ZoneUnknown { get; init; }

    /// <summary>An invitation whose every event is cancelled: a cancel notice, nothing to add.</summary>
    public bool CancelNotice { get; init; }
}

/// <summary>Design 55, R15, R16: the date a mail's card takes from its files, by fixed rules only (no model, the same on every computer).</summary>
public static class MailFileDates
{
    /// <summary>R16: an attachment is read this far: its first five pages, at most 20 000 characters.</summary>
    public const int MaxPages = 5;

    public const int MaxChars = 20_000;

    /// <summary>R16: the attachments that are read: PDF, txt and md through their text, docx straight from its package.</summary>
    public static bool Readable(string name) =>
        Path.GetExtension(name).ToLowerInvariant() is ".pdf" or ".txt" or ".md" or ".docx";

    /// <summary>
    /// R15: an invitation's event. One event: its day, times and place (an event over midnight ends the day at 23:59, the
    /// calendar keeps one day per entry). A repeat is put in once (its first time). All cancelled: the cancel notice. Several:
    /// none is filled in. The same UID is one event (a repeat and its changed times). Null when the file has no event.
    /// </summary>
    /// <param name="today">A repeat whose first time has passed gives its next one from this day on (review 12-23: a weekly class that has
    /// started made no card and was counted as passed). Null: always the first time.</param>
    public static MailFileDate? FromInvite(string file, IReadOnlyList<IcsEvent> events, DateTime? today = null)
    {
        if (events.Count == 0) return null;
        var groups = Grouped(events);
        var live = Live(groups);
        if (live.Count == 0)
            return new MailFileDate(MailDateSource.InviteCancelled, file, groups.Count)
            {
                // design 48, 4-4 R6: which entry it was, when the invitation is of one
                CalledOff = groups.Count == 1 ? groups[0][0] : null,
            };
        if (live.Count > 1) return new MailFileDate(MailDateSource.InviteMany, file, live.Count);
        var one = live[0];
        var next = false;
        if (today is { } now) (one, next) = Ahead(one, groups.First(g => g.Contains(one)), now);
        string? start = null, end = null;
        if (!one.AllDay)
        {
            start = one.Start.ToString("HH:mm", CultureInfo.InvariantCulture);
            end = EndOf(one);
        }

        return new MailFileDate(MailDateSource.Invite, file)
        {
            Date = one.Start.Date,
            Start = start,
            End = end,
            EndAssumed = !one.AllDay && one.End is null,
            Place = one.Place.Length > 0 ? one.Place : null,
            Repeats = one.Repeats is { } rule && Regex.Match(rule, @"(?:^|;)FREQ=(?<f>[A-Z]+)", RegexOptions.IgnoreCase) is { Success: true } m
                ? m.Groups["f"].Value.ToUpperInvariant()
                : one.Repeats is null ? null : "OTHER",
            ZoneUnknown = one.ZoneUnknown,
            Next = next,
            Until = one.AllDay && one.End is { } lastDay && lastDay.Date > one.Start.Date ? lastDay.Date : null,
        };
    }

    /// <summary>
    /// A repeat whose first time has passed, moved to its next one; anything else as it is. Not when the file changes one of its times.
    /// </summary>
    private static (IcsEvent Event, bool Next) Ahead(IcsEvent one, List<IcsEvent> same, DateTime today) =>
        one.Start.Date < today.Date && one.Repeats is not null && same.Count == 1 && one.NextFrom(today) is { } at
            ? (one with { Start = at, End = one.End is { } end ? at + (end - one.Start) : null }, true)
            : (one, false);

    /// <summary>R15: an invitation's events by UID (a changed time of the same event is one event); one without a UID is its own.</summary>
    private static List<List<IcsEvent>> Grouped(IReadOnlyList<IcsEvent> events) => events
        .Select((e, i) => (Key: e.Uid.Length > 0 ? "u:" + e.Uid : "i:" + i.ToString(CultureInfo.InvariantCulture), Event: e))
        .GroupBy(x => x.Key, StringComparer.Ordinal)
        .Select(g => g.Select(x => x.Event).ToList())
        .ToList();

    /// <summary>R15: each event's first version that is not cancelled; an event that is only cancelled is left out.</summary>
    private static List<IcsEvent> Live(List<List<IcsEvent>> groups) =>
        groups.Where(g => g.Any(e => !e.Cancelled)).Select(g => g.First(e => !e.Cancelled)).ToList();

    /// <summary>R15: an event's end as the calendar keeps it: one over midnight ends the day at 23:59; one without an end is an hour long.</summary>
    private static string EndOf(IcsEvent one) => one.End is not { } until
        ? one.Start.AddHours(1).Date == one.Start.Date ? one.Start.AddHours(1).ToString("HH:mm", CultureInfo.InvariantCulture) : "23:59"
        : until.Date > one.Start.Date ? "23:59"
        : until.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// R16: the items with a date of <paramref name="today"/> or later in the first five pages of a file (at most 20 000
    /// characters), read as the picture rules read a notice: the items with a time, each with its page; days without a clock time
    /// only when no item has one (22a, P6; 6b, 12-17: before, a day beside a timed item made a second item and the card no date).
    /// </summary>
    /// <param name="sent">When the mail was sent: a day written without a year, or "next Friday", is counted from then, not from the day it
    /// is read ("Quiz: 12 December", sent on the 10th and read on the 23rd, is this year's and has passed; review 12-23).</param>
    public static IReadOnlyList<MailFileItem> ItemsIn(IReadOnlyList<string> pages, DateTime today, DateTime? sent = null)
    {
        var (all, starts, _) = Join(pages);
        if (all.Trim().Length == 0) return [];
        var scan = ImageEvents.Find(all, From(today, sent), "file");
        var timed = scan.All.Where(c => c.Date >= today.Date)
            .Select(c => new MailFileItem(c.Date, c.Start, c.End, c.EndAssumed, c.Place ?? HallIn(c.SourceLine), c.SourceLine, PageOf(all, starts, c.SourceLine)))
            .ToList();
        var items = timed.Count > 0
            ? timed
            : scan.DateOnlyLines.Where(d => d.Date >= today.Date).Select(d => new MailFileItem(d.Date, null, null, false, HallIn(d.Line), d.Line, PageOf(all, starts, d.Line))).ToList();
        return items.DistinctBy(i => (i.Date, i.Start, i.Line)).ToList();
    }

    /// <summary>
    /// R17: the items in a file's first five pages (at most 20 000 characters), read as the picture rules read a pasted notice
    /// (22a, P1): every item with a time from today on with its page (0 when <paramref name="paged"/> is false), the first passed
    /// one and the days without a clock time (counted only when no item has a time, P6); a line whose date and weekday disagree is
    /// an item (C06 ruling 5). A hall's name on an item's line is its place, as in R16.
    /// </summary>
    public static MailFileFind FindIn(IReadOnlyList<string> pages, DateTime today, bool paged, string kind = "text", DateTime? sent = null)
    {
        var (all, starts, cut) = Join(pages);
        if (all.Trim().Length == 0) return MailFileFind.Nothing with { Cut = cut };
        // design 48, 4-9: a picture may show the day of its messages itself; only what shows none counts from the mail
        var scan = kind == "image" ? ImageEvents.Find(all, today, kind, new PictureDays { Got = sent is { } day ? From(today, day) : null }) : ImageEvents.Find(all, From(today, sent), kind);
        var ahead = scan.All.Where(c => c.Date >= today.Date).ToList();
        var passed = scan.All.FirstOrDefault(c => c.Date < today.Date) ?? scan.Past;
        (ImageEventCandidate Item, int Page) Placed(ImageEventCandidate c)
        {
            var hall = string.IsNullOrEmpty(c.Place) ? HallIn(c.SourceLine) : null;
            var item = hall is null ? c : c with { Place = hall };
            return (item with { Title = FileTitle(item, hall) }, paged ? PageOf(all, starts, c.SourceLine) : 0);
        }
        return new MailFileFind(ahead.Select(Placed).ToList(), passed is { } past ? Placed(past) : ((ImageEventCandidate, int)?)null,
            scan.All.Count == 0 ? scan.DateOnlyLines.Where(d => sent is null || d.Date >= today.Date).DistinctBy(d => (d.Date, d.Line)).Count() : 0, cut);
    }

    /// <summary>The day a date without a year is counted from: the mail's, never later than today (a mail with a wrong clock).</summary>
    private static DateTime From(DateTime today, DateTime? sent) => sent is { } day && day.Date < today.Date ? day.Date : today.Date;

    /// <summary>
    /// R17: an invitation's events to pick from, read as R15 reads one: the same UID is one event (a changed time too), a
    /// cancelled one is left out, a repeat is listed once (its first time), one over midnight ends at 23:59 and one without an
    /// end is an hour long (marked as assumed). Events without a clock time are counted, as days are in a file.
    /// </summary>
    public static MailFileFind FindInInvite(IReadOnlyList<IcsEvent> events, DateTime today)
    {
        today = today.Date;
        var groups = Grouped(events);
        var live = Live(groups);
        // a repeat that has started is listed by its next time (review 12-23), as a card is made of it
        var moved = new HashSet<IcsEvent>(ReferenceEqualityComparer.Instance);
        live = live.Select(e =>
        {
            var (now, next) = Ahead(e, groups.First(g => g.Contains(e)), today);
            if (next) moved.Add(now);
            return now;
        }).ToList();
        var future = new List<(ImageEventCandidate Item, int Page)>();
        ImageEventCandidate? past = null;
        var allDay = 0;
        foreach (var e in live)
        {
            if (e.AllDay)
            {
                if (e.Start.Date >= today) allDay++;
                continue;
            }

            var title = e.Title.Length > 0 ? e.Title : PromptLanguage.L("日历邀请", "Calendar invitation");
            var words = e.Start.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var end = EndOf(e);
            var place = e.Place.Length > 0 ? e.Place : null;
            var item = new ImageEventCandidate(e.Start.Date, e.Start.ToString("HH:mm", CultureInfo.InvariantCulture), end, title, place, words,
                "written", today, YearAssumed: false, SlashAmbiguous: false, EndAssumed: e.End is null, AmPmUnclear: false,
                SourceLine: $"{title} {words}-{end}" + (place is null ? string.Empty : " " + place));
            if (item.Date >= today) future.Add((item, 0));
            else past ??= item;
        }

        return new MailFileFind(future.OrderBy(x => x.Item.Date).ThenBy(x => x.Item.Start, StringComparer.Ordinal).ToList(),
            past is null ? ((ImageEventCandidate, int)?)null : (past, 0), future.Count == 0 ? allDay : 0, false)
        {
            NextTimes = live.Where(moved.Contains).Select(e => e.Title.Length > 0 ? e.Title : PromptLanguage.L("日历邀请", "Calendar invitation")).Distinct().ToList(),
            Repeats = live.Where(e => e.Repeats is not null && !e.AllDay && e.Start.Date >= today && !moved.Contains(e))
                .Select(e => e.Title.Length > 0 ? e.Title : PromptLanguage.L("日历邀请", "Calendar invitation")).Distinct().ToList(),
            ZoneUnknown = live.Any(e => e.ZoneUnknown && !e.AllDay),
            CancelNotice = groups.Count > 0 && live.Count == 0,
        };
    }

    /// <summary>
    /// R16, R17: a taken file's first pages: a PDF as it is (nothing is converted), a docx from its package, txt and md as text, a
    /// mail as its text after the subject and sender lines (their date is when it was sent). <c>Cut</c>: the file goes on past what
    /// is read (five pages, 20 000 characters). Null when it is not on this computer or cannot be read.
    /// </summary>
    public static (IReadOnlyList<string> Pages, bool Paged, bool Cut)? PagesOf(MailFileStore files, MailFile file)
    {
        if (files.FullPath(file) is not { } path || !File.Exists(path)) return null;
        switch (Path.GetExtension(file.Name).ToLowerInvariant())
        {
            case ".docx":
                if (DocxText.Read(path) is not { } docx) return null;
                return (docx.Pages, docx.Paged, docx.Pages.Count > MaxPages || docx.Pages.Sum(p => p.Length) >= MaxChars);
            case ".pdf":
                var opened = DocumentOpener.TryOpen(path, Path.GetTempPath(), out _);
                if (opened is null) return null;
                using (var book = opened.Book)
                {
                    var pages = new List<string>();
                    var chars = 0;
                    for (var page = 1; page <= book.PageCount && page <= MaxPages && chars < MaxChars; page++)
                    {
                        var words = book.Text(page);
                        pages.Add(words);
                        chars += words.Length;
                    }

                    return (pages, true, pages.Count < book.PageCount || chars > MaxChars);
                }
            default:
                if (files.TextOf(file.Id, MaxChars) is not { } text) return null;
                var said = text.Text;
                if (file.Kind == MailFileKind.Mail && said.IndexOf("\n\n", StringComparison.Ordinal) is var body and >= 0) said = said[(body + 2)..];
                return (said.Split('\f'), said.Contains('\f'), text.Cut);
        }
    }

    /// <summary>R16, R17: the first five pages joined (at most 20 000 characters), where each page starts, and whether any was left out.</summary>
    private static (string Text, List<(int Page, int At)> Starts, bool Cut) Join(IReadOnlyList<string> pages)
    {
        var starts = new List<(int Page, int At)>();
        var text = new StringBuilder();
        var cut = pages.Count > MaxPages;
        for (var p = 0; p < pages.Count && p < MaxPages; p++)
        {
            if (text.Length >= MaxChars)
            {
                cut = true;
                break;
            }

            if (text.Length > 0) text.Append('\n');
            starts.Add((p + 1, text.Length));
            var page = pages[p] ?? string.Empty;
            var room = MaxChars - text.Length;
            if (page.Length > room)
            {
                page = page[..room];
                cut = true;
            }

            text.Append(page);
        }

        return (text.ToString(), starts, cut);
    }

    /// <summary>The page a line stands on: where its first 40 (or 20, or 10) characters are first found; 1 when not found.</summary>
    private static int PageOf(string all, List<(int Page, int At)> starts, string line)
    {
        foreach (var length in new[] { 40, 20, 10 })
        {
            var piece = line.Trim();
            piece = piece.Length > length ? piece[..length] : piece;
            if (piece.Length == 0) break;
            var at = all.IndexOf(piece, StringComparison.Ordinal);
            if (at < 0) continue;
            var hit = starts.LastOrDefault(s => s.At <= at);
            return hit.Page > 0 ? hit.Page : 1;
        }

        return 1;
    }

    /// <summary>
    /// R16: a lecture hall on the item's own line, as the university writes them ("Final test: 2026-12-22 10:00 DK A",
    /// "Dewan Kuliah B"). The picture rules take a room only after "at" or "in", or a code with digits at the end of a line.
    /// </summary>
    private static readonly Regex Hall = new(@"(?<![A-Za-z])(?<p>(?:DK|Dewan Kuliah)\s?[A-Z]{1,2}\d{0,2})(?![A-Za-z0-9])", RegexOptions.CultureInvariant);

    private static string? HallIn(string line) => Hall.Match(line) is { Success: true } m ? m.Groups["p"].Value : null;

    /// <summary>
    /// R17: a file item's title. The hall taken as its place leaves it ("Quiz 1: DK B" is "Quiz 1"), and the item's own line
    /// keeps its own words when the picture rules took a title from another line of the file: a heading pages away, or the
    /// course code alone ("Assignment 1 submission: 2026-12-22 23:59" is "ABC123 Assignment 1 submission", not "ABC123";
    /// "Site visit: … DK C" is not the first page's "Briefing notes"). A sentence ("The quiz will be …") keeps the rules' title.
    /// </summary>
    internal static string FileTitle(ImageEventCandidate c, string? hall)
    {
        var title = hall is null ? c.Title : Ends(c.Title.Replace(hall, " ", StringComparison.Ordinal));
        if (title.Length < 2) title = c.Title;
        if (OwnWords(c) is not { } own) return title;
        var code = CourseCodes.Pattern.Match(title) is { Success: true, Index: 0 } m ? m.Value : null;
        var rest = code is null ? title : Ends(title[code.Length..]);
        if (Shares(rest, own)) return title;
        var built = code is null || CourseCodes.Pattern.IsMatch(own) ? own : code + " " + own;
        return SensitiveContentChecker.ClipSafely(built, 40);
    }

    /// <summary>The item's own line without its date, times, weekday, place and labels; null when no title is left in it.</summary>
    private static string? OwnWords(ImageEventCandidate c)
    {
        var t = c.SourceLine;
        if (c.Words.Length > 0) t = t.Replace(c.Words, " ", StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(c.Place)) t = t.Replace(c.Place, " ", StringComparison.Ordinal);
        t = OtherDate.Replace(t, " ");
        t = ClockText.Replace(t, " ");
        t = WeekdayText.Replace(t, " ");
        t = LabelText.Replace(t, " ");
        t = Regex.Replace(t, @"[(（]\s*[)）]", " ");
        t = Ends(Regex.Replace(Ends(t), @"(?:\s+(?:at|in|on|from|to|until|by|via|and)|[在于至到])$", " ", RegexOptions.IgnoreCase));
        if (t.Length > 40 || Sentence.IsMatch(t)) return null;
        var bare = LabelWord.Replace(t, " ");
        var cjk = bare.Count(SearchTerms.IsCjk);
        var letters = bare.Count(ch => ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        return cjk >= 2 || letters >= 3 ? t : null;
    }

    /// <summary>Whether the rules' title already holds a word of the line's own (then it came from this line).</summary>
    private static bool Shares(string title, string own)
    {
        if (title.Length == 0) return false;
        if (title.Contains(own, StringComparison.OrdinalIgnoreCase) || own.Contains(title, StringComparison.OrdinalIgnoreCase)) return true;
        var words = Regex.Matches(own.ToLowerInvariant(), @"[a-z]{3,}").Select(w => w.Value).ToHashSet();
        if (Regex.Matches(title.ToLowerInvariant(), @"[a-z]{3,}").Any(w => words.Contains(w.Value))) return true;
        var han = new string(own.Where(SearchTerms.IsCjk).ToArray());
        for (var k = 0; k + 2 <= han.Length; k++)
            if (title.Contains(han.Substring(k, 2), StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Spaces collapsed and punctuation off both ends.</summary>
    private static string Ends(string t) =>
        Regex.Replace(t, @"\s+", " ").Trim(' ', ',', '，', '.', '。', ':', '：', '-', '–', '—', ';', '；', '|', '/', '、');

    private static readonly Regex OtherDate = new(
        @"\d{4}\s*[-/.年]\s*\d{1,2}\s*[-/.月]\s*\d{1,2}\s*[日号]?|(?<![\d/.])\d{1,2}[/.]\d{1,2}(?:[/.]\d{2,4})?(?![\d/])|\d{1,2}\s*月\s*\d{1,2}\s*[日号]?",
        RegexOptions.CultureInvariant);

    private static readonly Regex ClockText = new(
        @"\d{1,2}[:.：]\d{2}(?:\s*[ap]\.?\s?m\.?(?![a-z]))?|\b\d{1,2}\s*[ap]\.?\s?m\.?(?![a-z])|(?:上午|下午|晚上|中午|早上)?\s*\d{1,2}\s*[点时](?:\s*\d{1,2}\s*分|半)?|\b(?:noon|midnight)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WeekdayText = new(
        @"\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\b(?:mon|tue|tues|wed|thu|thur|thurs|fri|sat|sun)\b\.?|星期[一二三四五六日天]|礼拜[一二三四五六日天]|周[一二三四五六日天]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The labels of a line's parts ("Date:", "Time:", "Venue:", "日期：").</summary>
    private static readonly Regex LabelText = new(
        @"\b(?:date|time|day|venue|place|location|room|when|where|deadline|due)\s*[:：]|(?:日期|时间|地点|地址|截止)\s*[:：]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Words that are only labels: a line of them has no title of its own ("Date 22/12 Time 10:00").</summary>
    private static readonly Regex LabelWord = new(
        @"\b(?:date|time|day|venue|place|location|room|when|where|deadline|due)\b|日期|时间|地点|地址|截止",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Words of a sentence or a letter: such a line keeps the rules' title (22a, G5 takes the thing out of it).</summary>
    private static readonly Regex Sentence = new(
        @"^(?:dear|hi|hello|please|kindly|各位|请|大家|亲爱的|同学们)|\b(?:will|would|shall|should|must|is|are|be|been|was|were|you|your|we|our|us|please)\b|将|会在|请",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R16 over a mail's attachments, in their order: exactly one item fills the card (M15); more fill nothing and are counted
    /// (M16); none says nothing (null). <paramref name="paged"/>: the file has pages (a PDF, a docx with Word's page marks).
    /// </summary>
    public static MailFileDate? FromFiles(IReadOnlyList<(string Name, bool Paged, IReadOnlyList<MailFileItem> Items)> files)
    {
        var holding = files.Where(f => f.Items.Count > 0).ToList();
        if (holding.Count == 0) return null;
        var total = holding.Sum(f => f.Items.Count);
        if (total > 1) return new MailFileDate(MailDateSource.FileMany, holding[0].Name, total) { Files = holding.Count };
        var (name, paged, items) = holding[0];
        var one = items[0];
        return new MailFileDate(MailDateSource.File, name)
        {
            Date = one.Date, Start = one.Start, End = one.End, EndAssumed = one.EndAssumed, Place = one.Place, Line = one.Line,
            Page = paged ? one.Page : 0,
        };
    }
}

/// <summary>
/// Design 55, R16: the text of a .docx straight from its package; Word is never started. Pages follow the marks Word leaves where
/// it last broke a page (and page breaks typed in); a file without them is one page (<c>Paged</c> false).
/// </summary>
public static class DocxText
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>The document part is read up to this size; a larger one is not a teacher's notice.</summary>
    private const long MaxPartBytes = 32L * 1024 * 1024;

    public static (IReadOnlyList<string> Pages, bool Paged)? Read(string path, int maxChars = MailFileDates.MaxChars)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry("word/document.xml");
            if (entry is null || entry.Length > MaxPartBytes) return null;
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true,
            });
            var pages = new List<string>();
            var page = new StringBuilder();
            var chars = 0;
            var paged = false;
            reader.MoveToContent();
            while (!reader.EOF && chars < maxChars)
            {
                if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == W)
                {
                    switch (reader.LocalName)
                    {
                        case "t":
                            var words = reader.ReadElementContentAsString();
                            page.Append(words);
                            chars += words.Length;
                            continue;
                        case "tab":
                            page.Append('\t');
                            break;
                        case "cr":
                            page.Append('\n');
                            break;
                        case "br":
                            if (string.Equals(reader.GetAttribute("type", W), "page", StringComparison.Ordinal)) NewPage();
                            else page.Append('\n');
                            break;
                        case "lastRenderedPageBreak":
                            NewPage();
                            break;
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement && reader.NamespaceURI == W && reader.LocalName == "p")
                {
                    page.Append('\n');
                }

                reader.Read();
            }

            if (page.ToString().Trim().Length > 0 || pages.Count == 0) pages.Add(page.ToString());
            return (pages, paged && pages.Count > 1);

            void NewPage()
            {
                // a typed break and Word's own mark at the same place are one break
                if (page.ToString().Trim().Length == 0) return;
                pages.Add(page.ToString());
                page.Clear();
                paged = true;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or XmlException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
