using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 55, R17 (「认日程」): a mail file's dated items, as the student would get them by pasting the file's words (or sending its
/// picture) and asking to add them, the path of 22a, P1–P11. The program finds them by its rules; no model reads the file (R16's
/// rule: every computer gives the same list) and its words stay on this computer (R23). One item is put under To confirm (P2),
/// several are listed with a button each (P3), a passed one is asked about first (P8), nothing found is said (P10).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>R17: the most items one press lists; more are counted.</summary>
    public const int MostFileItems = 20;

    /// <summary>Where an item 「认日程」 listed comes from: its origin line (来自附件「x」第 2 页), the file's name, the page (0: none).</summary>
    private sealed record FileSource(string Origin, string Name, int Page);

    /// <summary>The source of each item listed by the last press, for the frame it was listed in.</summary>
    private (int Frame, Dictionary<string, FileSource> Sources)? _fileOrigins;

    /// <summary>
    /// The source <see cref="StageItemAsync"/> writes for an item 「认日程」 listed: the summary's origin, and the file and page in the
    /// payload's unwritten "from", which the card's tag reads (window pass 12-17: it said 粘贴的原文); null for any other item.
    /// </summary>
    private FileSource? FileSourceOf(ImageEventCandidate item) =>
        _fileOrigins is { } listed && _frame?.Id == listed.Frame && listed.Sources.TryGetValue(item.SourceLine, out var source) ? source : null;

    /// <summary>
    /// R17: the dated items of the taken mail files <paramref name="fileIds"/> (an invitation, a PDF, a docx, txt, md, a mail), or of
    /// the one picture whose reading is <paramref name="picture"/> (read on this computer before). <paramref name="said"/> is the
    /// line the window shows as the student's; <paramref name="language"/> ("zh", "en") is the window's: the answer, its buttons
    /// and the listing's later turns follow it.
    /// </summary>
    public Task<ChatReply> FileDatesReplyAsync(string said, string language, IReadOnlyList<long> fileIds, ImageReading? picture = null,
        CancellationToken ct = default) =>
        KeptAsync(said, null, () => FileDatesTurnAsync(said, language, fileIds, picture, ct), ct); // design 32, R2

    private async Task<ChatReply> FileDatesTurnAsync(string said, string language, IReadOnlyList<long> fileIds, ImageReading? picture, CancellationToken ct)
    {
        using var answerIn = PromptLanguage.AnswerIn(language == "en" ? "en" : "zh");
        using var clock = TurnClock.Use(FrameClock());   // design 22a, G9
        _whichChoice = null;   // an older listing is answered by the next message only
        var today = FrameClock().Date;
        var trace = new Trace { Model = "program:file" };
        var notes = new List<string>();
        ChatReply Done(ChatReply reply)
        {
            reply = (notes.Count == 0 ? reply : reply with { Notes = [.. notes, .. reply.Notes] }) with { ByProgram = true };
            RecordRequest(said, trace, reply.Answer, null);
            // R23: background for the next question on this computer only ("第二个在哪个教室？"), as a picture's turn is; never
            // sent to the cloud (an unsent, private turn)
            Remember(said, reply.Answer, withOwnNotes: true, unsent: true);
            return reply;
        }

        // a press is a new thing to talk about: the frame before it is no longer answered by the next message
        var f = NewFrame(picture is null ? "text" : "image", PromptLanguage.A("加进日历", "Add to my calendar"));
        _fileOrigins = null;
        var files = fileIds.Select(id => MailFiles.Get(id)).OfType<MailFile>().ToList();
        trace.Retrieved.AddRange(files.Select(file => file.Name));
        var finds = new List<(MailFile File, MailFileFind Find)>();
        var unreadable = new List<string>();
        var gone = 0;
        // a date without a year is counted from the day the mail was sent (review 12-23)
        DateTime? SentOn(MailFile file) => Mail.ByKey(file.MailKey)?.SentAt?.LocalDateTime.Date;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (file.State != MailFileState.Taken || MailFiles.FullPath(file) is not { } path || !File.Exists(path))
            {
                gone++;
                continue;
            }

            if (file.Kind == MailFileKind.Picture)
            {
                if (picture is null)
                {
                    unreadable.Add(file.Name);
                    continue;
                }

                if (picture.Outcome == ImageReadOutcome.Cancelled) return Done(ChatReply.Of(ImageMessages.Cancelled()));
                if (!picture.Ok)
                {
                    // design 22a, G7.3 and T34: why it was not read, and the two ways on
                    IReadOnlyList<ChatAction> ways = [new(ImageMessages.PasteButton(), "img:paste"), new(ImageMessages.ManualButton(), "img:manual")];
                    return Done(ChatReply.Of(ImageMessages.T34(ImageMessages.Reason(picture))) with { Actions = Offer(ways), Choices = ways.Select(a => a.Label).ToList() });
                }

                notes.Add(ImageMessages.ReadNote(picture.Model, picture.Text.Length, picture.ElapsedMs / 1000.0));
                notes.Add(FrameMessages.PictureText(picture.Text));   // 22a, G2: what was read is shown, whatever happens next
                // read as a file's words are (a hall is the place, the line keeps its own title), with the picture's fallback title
                finds.Add((file, MailFileDates.FindIn([picture.Text], today, false, "image", SentOn(file)) with { Cut = false }));
                continue;
            }

            MailFileFind? find = null;
            try
            {
                if (file.Kind == MailFileKind.Calendar)
                {
                    if (MailFiles.TextOf(file.Id, 512 * 1024) is { } ics) find = MailFileDates.FindInInvite(IcsReader.Read(ics.Text), today);
                }
                else if (MailFileDates.PagesOf(MailFiles, file) is { } read)
                {
                    var one = MailFileDates.FindIn(read.Pages, today, read.Paged, sent: SentOn(file));
                    find = one with { Cut = one.Cut || read.Cut };
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                find = null;   // a file that cannot be read is said, never guessed
            }

            if (find is null) unreadable.Add(file.Name);
            else finds.Add((file, find));
        }

        // every file's items in the files' order, each once (the same item in two files is one); the first passed one is kept
        static FileSource Source(MailFile file, int page) => new(FileDateMessages.Origin(file.Name, page), file.Name, page);
        var future = new List<(ImageEventCandidate Item, FileSource Source, MailFile File)>();
        (ImageEventCandidate Item, FileSource Source, MailFile File)? passed = null;
        var seen = new HashSet<(DateTime, string, string, string)>();
        var datesOnly = 0;
        foreach (var (file, find) in finds)
        {
            foreach (var (item, page) in find.Future)
                if (seen.Add((item.Date, item.Start, item.End, item.Title))) future.Add((item, Source(file, page), file));
            if (passed is null && find.Past is { } past) passed = (past.Item, Source(file, past.Page), file);
            datesOnly += find.DatesOnly;
            if (find.Cut) notes.Add(FileDateMessages.Cut(file.Name));
            notes.AddRange(find.Repeats.Select(FileDateMessages.Repeats));
            notes.AddRange(find.NextTimes.Select(FileDateMessages.NextTime));
            if (find.ZoneUnknown) notes.Add(FileDateMessages.ZoneUnknown());
        }

        if (unreadable.Count > 0 && finds.Count > 0) notes.AddRange(unreadable.Select(FileDateMessages.LeftUnread));

        // R16's card of the same mail already holds the item: not listed a second time (its card is waiting, or was confirmed)
        var held = new List<string>();
        foreach (var key in files.Select(file => file.MailKey).Distinct(StringComparer.Ordinal))
        {
            if (Mail.ByKey(key) is not { ProposalId: { } id, ProposedDate: { } day, ProposedStart: { } start }
                || Gate.Get(id) is not { Status: not ProposalStatus.Rejected } card)
                continue;
            // confirmed, and the entry deleted from the calendar since: it is not in there, so it can be picked again (review 12-23)
            if (card.Status == ProposalStatus.Approved
                && !(await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false)).Any(b => b.Start == start)) continue;
            foreach (var same in future.Where(x => x.File.MailKey == key && x.Item.Date.ToString("yyyy-MM-dd") == day && x.Item.Start == start).ToList())
            {
                future.Remove(same);
                held.Add(FileDateMessages.Held(same.Item, card.Status == ProposalStatus.Pending));
            }
        }

        if (future.Count > MostFileItems) notes.Add(FileDateMessages.LeftOut(MostFileItems, future.Count - MostFileItems));
        var listed = future.Take(MostFileItems).ToList();
        if (passed is { } old) listed.Add(old);
        f.Candidates.AddRange(listed.Select(x => x.Item));
        _fileOrigins = (f.Id, listed.GroupBy(x => x.Item.SourceLine, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Source, StringComparer.Ordinal));
        var lead = held.Count == 0 ? null : string.Join("\n", held);
        var names = files.Select(file => file.Name).ToList();
        if (f.Candidates.Count == 0)
        {
            var cancelled = finds.FirstOrDefault(x => x.Find.CancelNotice).File;
            var say = lead
                      ?? (cancelled is not null && finds.All(x => x.Find.CancelNotice) ? FileDateMessages.CancelNotice(cancelled.Name)
                          : datesOnly > 0 ? FileDateMessages.DatesOnly(names, datesOnly)
                          : finds.Count == 0 && unreadable.Count > 0 ? FileDateMessages.Unreadable(unreadable)
                          : finds.Count == 0 && gone > 0 ? FileDateMessages.Gone(gone > 1)
                          : FileDateMessages.NoneFound(names));
            return Done(ChatReply.Of(say));
        }

        if (f.Candidates.Count == 1)
        {
            // P2, P8: one item: under To confirm (a passed one is asked about first)
            var staged = await StageCandidatesAsync(f, f.Candidates, false, ct).ConfigureAwait(false);
            if (lead is not null) staged = staged with { Answer = lead + "\n" + staged.Answer };
            if (f.StagedIds.Count == 1) staged = staged with { ImageProposalId = f.StagedIds[0] };
            return Done(staged);
        }

        // P3: several: a button each for the first five (and 都加), the rest as lines to name by their day or title
        var listing = Listing(f, lead);
        // more than twenty: the count says how many were found; the note says how many are not listed
        if (future.Count > MostFileItems)
        {
            var (shown, found) = (FrameMessages.T7(f.Candidates.Count), FrameMessages.T7(f.Candidates.Count + future.Count - MostFileItems));
            var at = listing.Answer.IndexOf(shown, StringComparison.Ordinal);
            if (at >= 0) listing = listing with { Answer = listing.Answer[..at] + found + listing.Answer[(at + shown.Length)..] };
        }

        if (f.Candidates.Count > 5)
        {
            var more = f.Candidates.Skip(5).Select((c, i) => $"{i + 6}. {c.Title} {FrameMessages.DayOf(c)} {c.Start}".TrimEnd()
                                                             + (MessageDays.Passed(c, today) ? PromptLanguage.A("（已过去）", " (past)") : string.Empty));
            listing = listing with { Answer = listing.Answer + "\n" + string.Join("\n", more) + "\n" + FileDateMessages.NameTheRest() };
        }

        return Done(listing);
    }
}

/// <summary>Design 55, R17: the program's own sentences for 「认日程」, in the answer's language (design 25, S5).</summary>
public static class FileDateMessages
{
    /// <summary>Where a listed item came from, as its card and To confirm say it (stored in the interface language).</summary>
    public static string Origin(string file, int page) => page > 0
        ? PromptLanguage.L($"来自附件「{file}」第 {page} 页", $"From page {page} of the attachment \"{file}\"", $"Daripada halaman {page} lampiran \"{file}\"")
        : PromptLanguage.L($"来自附件「{file}」", $"From the attachment \"{file}\"", $"Daripada lampiran \"{file}\"");

    public static string NoneFound(IReadOnlyList<string> files) => files.Count == 1
        ? PromptLanguage.A($"「{files[0]}」里没有认出带日期的安排，什么都没有提。", $"No dated items were found in \"{files[0]}\". Nothing was put under To confirm.",
            $"Tiada item bertarikh ditemui dalam \"{files[0]}\". Tiada apa-apa diletakkan di Pengesahan.")
        : PromptLanguage.A("这几个文件里没有认出带日期的安排，什么都没有提。", "No dated items were found in these files. Nothing was put under To confirm.");

    /// <summary>Days without a clock time only (22a, P6, until the picture rules list them): said, with the way on.</summary>
    public static string DatesOnly(IReadOnlyList<string> files, int count) => files.Count == 1
        ? PromptLanguage.A($"「{files[0]}」里认出 {count} 个日期，但都没写几点，什么都没有提。要加的话，告诉我哪天几点。",
            $"Dates in \"{files[0]}\" without a time of day: {count}. Nothing was put under To confirm. To add one, tell me its day and time.",
            $"Tarikh dalam \"{files[0]}\" tanpa waktu: {count}. Tiada apa-apa diletakkan di Pengesahan. Untuk menambah satu daripadanya, beritahu saya hari dan masanya.")
        : PromptLanguage.A($"这几个文件里认出 {count} 个日期，但都没写几点，什么都没有提。要加的话，告诉我哪天几点。",
            $"Dates in these files without a time of day: {count}. Nothing was put under To confirm. To add one, tell me its day and time.",
            $"Tarikh dalam fail ini tanpa waktu: {count}. Tiada apa-apa diletakkan di Pengesahan. Untuk menambah satu daripadanya, beritahu saya hari dan masanya.");

    public static string Unreadable(IReadOnlyList<string> files) => files.Count == 1
        ? PromptLanguage.A($"「{files[0]}」读不出字，什么都没有提。", $"No text could be read from \"{files[0]}\". Nothing was put under To confirm.",
            $"Tiada teks yang dapat dibaca daripada \"{files[0]}\". Tiada apa-apa diletakkan di Pengesahan.")
        : PromptLanguage.A("这几个文件都读不出字，什么都没有提。", "No text could be read from these files. Nothing was put under To confirm.");

    /// <summary>The file is gone from this computer (deleted outside, or the row was cleared): get it from the mail again.</summary>
    public static string Gone(bool several) => several
        ? PromptLanguage.A("这几个文件已经不在这台电脑上了，什么都没有提。可以在邮件里再取一次。", "These files are no longer on this computer. Nothing was put under To confirm. You can get them from the mail again.")
        : PromptLanguage.A("这个文件已经不在这台电脑上了，什么都没有提。可以在邮件里再取一次。", "This file is no longer on this computer. Nothing was put under To confirm. You can get it from the mail again.");

    public static string CancelNotice(string file) => PromptLanguage.A($"「{file}」是取消通知，什么都没有提。", $"\"{file}\" is a cancellation notice. Nothing was put under To confirm.",
        $"\"{file}\" ialah notis pembatalan. Tiada apa-apa diletakkan di Pengesahan.");

    /// <summary>R16's limit, said when a file goes on past it.</summary>
    public static string Cut(string file) => PromptLanguage.A($"「{file}」只看了前 5 页（最多 2 万字）。", $"Only the first 5 pages of \"{file}\" were read (up to 20,000 characters).",
        $"Hanya 5 halaman pertama \"{file}\" dibaca (sehingga 20,000 aksara).");

    public static string LeftUnread(string file) => PromptLanguage.A($"「{file}」读不出字，没有算进去。", $"No text could be read from \"{file}\", so it is not included.", $"Tiada teks yang dapat dibaca daripada \"{file}\", jadi fail ini tidak disertakan.");

    /// <summary>More items than one press lists (the listing's count is the listed ones): how many were left out.</summary>
    public static string LeftOut(int shown, int more) => PromptLanguage.A($"只列了前 {shown} 条，后面还有 {more} 条没有列。", $"Only the first {shown} are listed. Items not listed: {more}.", $"Hanya {shown} yang pertama disenaraikan. Item yang tidak disenaraikan: {more}.");

    public static string NameTheRest() => PromptLanguage.A("按钮只放得下前 5 条；要加后面的，说日期或名字就行。", "The buttons show the first 5 only. To add another, say its date or name.");

    public static string Repeats(string title) => PromptLanguage.A($"「{title}」是重复的安排，只列了第一次。", $"\"{title}\" repeats; only the first time is listed.", $"\"{title}\" berulang; hanya kali pertama disenaraikan.");

    public static string NextTime(string title) => PromptLanguage.A($"「{title}」是重复的安排，前面的已经过了，只列了最近的一次。", $"\"{title}\" repeats and has already started; only the next time is listed.",
        $"\"{title}\" berulang dan sudah bermula; hanya kali yang berikutnya disenaraikan.");

    public static string ZoneUnknown() => PromptLanguage.A("邀请里的时区这台电脑不认识，时间照邀请上写的。", "The invitation's time zone is not known on this computer, so the times are as written.");

    /// <summary>The mail's own card already holds this item: waiting under To confirm, or confirmed into the calendar.</summary>
    public static string Held(ImageEventCandidate item, bool waiting)
    {
        // as a skipped item is named when several are added ("line：why")
        var what = StagedTruth.Line(item);
        return waiting
            ? PromptLanguage.A($"{what}：已经在这封邮件的待确认里了，没有再列。", $"{what}: already waiting under To confirm with this mail, so not listed again.",
                $"{what}: sudah menunggu di Pengesahan daripada e-mel ini, jadi tidak disenaraikan lagi.")
            : PromptLanguage.A($"{what}：已经从这封邮件写进日历了，没有再列。", $"{what}: already in your calendar from this mail, so not listed again.",
                $"{what}: sudah ada dalam kalendar anda daripada e-mel ini, jadi tidak disenaraikan lagi.");
    }
}
