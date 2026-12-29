using System.Diagnostics;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The files of one mail that an answer shows under itself (design 61, R3, R5, R6): the mail, its line as the answer lists it, the
/// files the sentence named (all of them when it named none), and how many more files the mail has.
/// </summary>
/// <param name="Rows">The same files as words in the answer's language, 「期末考试座位表.pdf · 83 KB · 还在邮件里」: what --ask prints (5.5).</param>
/// <param name="AddShown">R4: 「收进知识库」 is on the row itself, not under the three dots.</param>
public sealed record MailFileGroup(string MailKey, string Line, IReadOnlyList<long> FileIds, int More, IReadOnlyList<string> Rows, bool AddShown = false);

/// <summary>
/// Design 61: a question about a file that came with mail ("老师发的座位表在哪"). The program finds the file in the mail read and
/// answers with its row; no model writes the answer, and only the sentence and the file's name go to the local model (R2, R7).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>R2: the local model's answer, held to {"wants": file | inside | other}.</summary>
    private static readonly ConstrainedOutput MailFileOutput =
        new("root ::= \"{\\\"wants\\\": \\\"\" (\"file\" | \"inside\" | \"other\") \"\\\"}\"", MailFileQuestion.Schema, 30);

    /// <summary>
    /// R1: where design 41 found no question about mail, a sentence that names a file of a mail read (ads left out), or speaks of an
    /// attachment without its name (R5). R2 says what the student wants: the file itself is answered by the program (R3); what it
    /// says and anything else go on as usual (null). The log has no file names (R7).
    /// </summary>
    /// <param name="wanted">The words already said that the file itself is wanted (<see cref="MailFileWanted"/>): no model is asked.</param>
    private async Task<ChatReply?> MailFileAskAsync(string message, CancellationToken ct, bool wanted = false)
    {
        _mailFileInside = null;
        List<(MailFacts Mail, MailFile File)> read;
        try
        {
            read = MailFilesRead();
        }
        catch (Exception ex)
        {
            Log?.Invoke("mail file: not read (" + ex.GetType().Name + ")");
            return null;
        }

        var named = MailFileQuestion.Named(message, read.Select(r => r.File.Name).ToList(), MfSenders(message)).Select(i => read[i]).ToList();
        if (named.Count == 0) return MailFileQuestion.SaysAttachment(message) ? MailFilesWithAttachments(message) : null;

        // R1: the sender and the days the sentence says narrow them (design 41, R5), unless none would be left
        var today = FrameClock().Date;
        var range = MailQuestion.RangeOf(message, today);
        var senders = MfSenders(message);
        var narrowed = named.Where(n => (senders.Count == 0 || MailQuestion.From(n.Mail, senders))
                                        && (!range.Said || n.Mail.SentAt is { } at && at.LocalDateTime.Date >= range.Since && at.LocalDateTime.Date <= range.Until))
            .ToList();
        if (narrowed.Count > 0) named = narrowed;

        // several files may share a word with the sentence: the one it wants by the words is the one asked about
        var name = named.Select(n => n.File.Name).FirstOrDefault(n => MailFileQuestion.ByWords(message, n) == MailFileWant.File) ?? named[0].File.Name;
        var (want, model, ms) = wanted ? (MailFileWant.File, null, 0L) : await MailFileWantAsync(message, name, ct).ConfigureAwait(false);
        Log?.Invoke($"mail file: {want.ToString().ToLowerInvariant()} ({model ?? "by the words"}, {ms} ms), {named.Count} named");
        if (want == MailFileWant.Inside) MfRememberInside(message, named);
        return want == MailFileWant.File ? MailFilesReply(message, named) : null;
    }

    /// <summary>What a sentence of the guide's own is about ("座位表怎么导入知识库"): a step in this program, not a file to be found.</summary>
    [GeneratedRegex(@"导入|收进|收录|知识库|资料库|设置|(?<![A-Za-z])(?:import|settings?|knowledge\s*base)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppStepWord();

    private static readonly Regex AppStep = AppStepWord();

    /// <summary>
    /// The name of a file of a mail read that the sentence asks for by its own words (review 12-23), or null. Asked before design 41's
    /// questions about mail, so it holds only where the words are plain: a word that wants a file, and this file.
    /// </summary>
    private string? MailFileWanted(string message)
    {
        try
        {
            var read = MailFilesRead();
            if (read.Count == 0) return null;
            return MailFileQuestion.Named(message, read.Select(r => r.File.Name).ToList(), MfSenders(message)).Select(i => read[i].File.Name)
                .FirstOrDefault(n => MailFileQuestion.WantsIt(message, n));
        }
        catch (Exception ex)
        {
            Log?.Invoke("mail file: not read (" + ex.GetType().Name + ")");
            return null;
        }
    }

    /// <summary>
    /// R4: the question about what a file says, the files named that are not in the knowledge base, their groups, what is said of each
    /// (T132, or why it cannot be read here), and how many turns ago it was asked.
    /// </summary>
    private sealed record MailFileInside(string Message, IReadOnlyList<string> Names, IReadOnlyList<MailFileGroup> Groups, DateTime At, IReadOnlyList<string> Said, int Turns = 0);

    private MailFileInside? _mailFileInside;

    /// <summary>
    /// R4: what a file says goes the usual path. Kept for its notes: each named file not in the knowledge base yet (T132), and its
    /// row with 「收进知识库」 on it. Nothing when every named file is in the knowledge base.
    /// </summary>
    private void MfRememberInside(string message, IReadOnlyList<(MailFacts Mail, MailFile File)> named)
    {
        var missing = named.Where(n => !MfInKnowledge(n.File.Name)).ToList();
        if (missing.Count == 0) return;
        var groups = MfGroups(MfByMail(missing).Take(5), FrameClock().Date).Select(g => g with { AddShown = true }).ToList();
        var files = missing.Select(n => n.File).DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _mailFileInside = new MailFileInside(message, files.Select(f => f.Name).ToList(), groups, FrameClock(), files.Select(MailFileMessages.NotUsed).ToList());
    }

    /// <summary>R3: the named files by mail, newest mail first; the same content in several mails once, with its newest mail.</summary>
    private static List<(MailFacts Mail, List<MailFile> Files)> MfByMail(IReadOnlyList<(MailFacts Mail, MailFile File)> named) =>
        named.GroupBy(n => n.File.Sha256 is { Length: > 0 } sha ? sha : "id:" + n.File.Id)
            .Select(g => g.OrderByDescending(n => n.Mail.SentAt).First())
            .GroupBy(n => n.Mail.Key)
            .Select(g => (Mail: g.First().Mail, Files: g.Select(n => n.File).OrderBy(f => f.Ord).ToList()))
            .OrderByDescending(g => g.Mail.SentAt).ToList();

    /// <summary>R3: a group for each mail shown: its line, the files, how many more the mail has, the rows as words (5.5).</summary>
    private List<MailFileGroup> MfGroups(IEnumerable<(MailFacts Mail, List<MailFile> Files)> shown, DateTime today) =>
        shown.Select(g => new MailFileGroup(g.Mail.Key, MfLine(g.Mail, today), g.Files.Select(f => f.Id).ToList(),
            Math.Max(0, MailFiles.OfMail(g.Mail.Key).Count - g.Files.Count), g.Files.Select(MailFileMessages.Row).ToList())).ToList();

    /// <summary>
    /// R2: the model on this computer gets the sentence and the file's name only. Not asked (the words decide): no local model, the
    /// built-in 1.5B, sorting by model switched off. No answer in the intent frame's time, or one it may not give: the words.
    /// </summary>
    private async Task<(MailFileWant Want, string? Model, long Ms)> MailFileWantAsync(string message, string name, CancellationToken ct)
    {
        var model = ClassifyByModel ? OnDevice.Reasoning(Models) : null;
        if (model is null || model.Id.StartsWith("builtin:", StringComparison.Ordinal)) return (MailFileQuestion.ByWords(message, name), null, 0);
        var system = PromptCatalog.Segment(PromptKeys.MailFile, MailFileQuestion.Chinese(message) ? "zh" : "en");
        var user = MailFileQuestion.User(name, message.Trim());
        var clock = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(FrameLimit);
        try
        {
            var reply = model is IConstrainedModelProvider constrained
                ? await constrained.CompleteConstrainedAsync(system, user, MailFileOutput, limit.Token).ConfigureAwait(false)
                : await model.CompleteAsync(system, user, limit.Token).ConfigureAwait(false);
            return (MailFileQuestion.Read(reply, message, name), model.Id, clock.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (MailFileQuestion.ByWords(message, name), model.Id, clock.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("mail file: the model failed (" + ex.GetType().Name + ")");
            return (MailFileQuestion.ByWords(message, name), model.Id, clock.ElapsedMilliseconds);
        }
    }

    /// <summary>R1: every file of a mail read that is not an ad, with its mail (the ledger's recent list has no ads).</summary>
    private List<(MailFacts Mail, MailFile File)> MailFilesRead()
    {
        var files = MailFiles.All();
        if (files.Count == 0) return [];
        var mails = new Dictionary<string, MailFacts>(StringComparer.Ordinal);
        foreach (var mail in Mail.Recent(DateTime.MinValue, FrameClock().Date.AddDays(1), 2000)) mails.TryAdd(mail.Key, mail);
        return files.Where(f => mails.ContainsKey(f.MailKey)).Select(f => (mails[f.MailKey], f)).ToList();
    }

    /// <summary>
    /// R3: the program answers; under it are the files' rows (open, take, save as, and the rest under the three dots). The same content
    /// in several mails is listed once, with its newest mail; at most 5 mails, newest first. T133 when the knowledge base has a
    /// material of the same name; T48 last.
    /// </summary>
    private ChatReply MailFilesReply(string message, IReadOnlyList<(MailFacts Mail, MailFile File)> named)
    {
        var today = FrameClock().Date;
        var mails = MfByMail(named);
        var shown = mails.Take(5).ToList();
        var lines = new List<string>();
        if (shown is [var one]) lines.Add(MailFileMessages.T130(MfWhen(one.Mail, today), MfSender(one.Mail), MfSubject(one.Mail)));
        else
        {
            lines.Add(MailFileMessages.T131(mails.Count, shown.Count));
            lines.AddRange(shown.Select((g, i) => $"{i + 1}. {MfLine(g.Mail, today)}"));
        }

        // T133 with its 打开: the material of the same name opens in Close reading, apart from the answer's sources
        var materials = new List<AnswerSource>();
        foreach (var name in shown.SelectMany(g => g.Files).Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase))
            if (MfKnowledgeDocument(name) is { } document)
            {
                lines.Add(MailFileMessages.T133(name));
                materials.Add(new AnswerSource(document.Id, document.Name, document.Kind, document.SourceRef, null, null, "name"));
            }
        if (Mail.LastGoodAt() is { } good) lines.Add(MailMessages.T48(AnswerDates.Stamp(good.LocalDateTime, today)));
        var groups = MfGroups(shown, today);
        _mailListed = new MailListing(shown.Select(g => g.Mail.Key).ToList(), FrameClock(), FrameAsking()) { Files = true };
        return MailFilesAnswer(message, string.Join("\n", lines), groups) with { MailFileMaterials = materials.Count > 0 ? materials : null };
    }

    /// <summary>
    /// R5: an attachment without its name ("Dr Lim 那封的附件呢"): the mails with files, chosen as design 41's R5 chooses (the
    /// sender and the days said), at most 5, newest first, each with all its files; T135 when none has one.
    /// </summary>
    private ChatReply MailFilesWithAttachments(string message)
    {
        var today = FrameClock().Date;
        if (Mail.LastGoodAt() is not { } good) return MailFilesAnswer(message, MailMessages.T49(), []);
        var range = MailQuestion.RangeOf(message, today);
        var senders = MfSenders(message);
        List<(MailFacts Mail, IReadOnlyList<MailFile> Files)> With(DateTime since) => MailQuestion.Newest(Mail.Recent(since, range.Until, 2000))
            .Where(m => senders.Count == 0 || MailQuestion.From(m, senders))
            .Select(m => (Mail: m, Files: MailFiles.OfMail(m.Key)))
            .Where(m => m.Files.Count > 0)
            .Take(5)
            .ToList();
        var mails = With(range.Since);
        // no days were said and the last 7 have none: older ones before "none of the mail read" is said (design 41 does the same; review 12-23)
        if (mails.Count == 0 && !range.Said) mails = With(DateTime.MinValue);
        var lines = new List<string> { mails.Count > 0 ? MailFileMessages.T134() : MailFileMessages.T135(range, senders.Count > 0 ? senders[0] : null) };
        lines.AddRange(mails.Select((m, i) => $"{i + 1}. {MfLine(m.Mail, today)}"));
        lines.Add(MailMessages.T48(AnswerDates.Stamp(good.LocalDateTime, today)));
        _mailListed = mails.Count > 0 ? new MailListing(mails.Select(m => m.Mail.Key).ToList(), FrameClock(), FrameAsking()) { Files = true } : null;
        return MailFilesAnswer(message, string.Join("\n", lines),
            mails.Select(m => new MailFileGroup(m.Mail.Key, MfLine(m.Mail, today), m.Files.Select(f => f.Id).ToList(), 0, m.Files.Select(MailFileMessages.Row).ToList())).ToList());
    }

    /// <summary>R6: the one mail picked after files were listed, with all its files; null when it has none.</summary>
    private IReadOnlyList<MailFileGroup>? MailFilesOfOne(MailFacts mail, DateTime today) =>
        MailFiles.OfMail(mail.Key) is { Count: > 0 } files ? [new MailFileGroup(mail.Key, MfLine(mail, today), files.Select(f => f.Id).ToList(), 0, files.Select(MailFileMessages.Row).ToList())] : null;

    /// <summary>
    /// R6 (Fable 12-19): "把第二个收进知识库" after mails or files were listed. The program adds nothing by itself (R22 shows a preview and
    /// asks about cloud models first): it gives that mail with its rows, 「收进知识库」 on them, and says what to press. By place, by a file's
    /// name, by the sender or the subject, or "it" when one was just shown. Null when nothing was listed or none is meant: the usual path.
    /// No model is asked.
    /// </summary>
    private ChatReply? MailToKnowledge(string message)
    {
        var today = FrameClock().Date;
        var listing = _mailListed is { } live && FrameClock() - live.LastUsed <= TimeSpan.FromMinutes(10) && live.Idle < 6 ? live : null;
        var rows = (listing?.Keys ?? []).Select(Mail.ByKey).OfType<MailFacts>().ToList();
        if (listing is not null && rows.Count != listing.Keys.Count) rows = [];
        var held = rows.Select((m, i) => (No: i + 1, Mail: m, Files: MailFiles.OfMail(m.Key))).ToList();

        var picked = new List<(int No, MailFacts Mail, IReadOnlyList<MailFile> Files)>();
        if (held.Count > 0)
        {
            var all = held.SelectMany(h => h.Files.Select(f => (h.No, File: f))).ToList();
            if (MailQuestion.KnowledgePlace(message, held.Count) is { } place) picked.Add(held[place - 1]);
            // one mail was listed: "the second one" is a file of it, and all its rows are given
            else if (held is [var single] && MailQuestion.KnowledgePlace(message, single.Files.Count) is not null) picked.Add(single);
            else if (MailFileQuestion.Named(message, all.Select(a => a.File.Name).ToList()) is { Count: > 0 } named)
                picked.AddRange(named.Select(i => all[i]).GroupBy(a => a.No)
                    .Select(g => (g.Key, held[g.Key - 1].Mail, (IReadOnlyList<MailFile>)g.Select(a => a.File).ToList())));
            else if (!MailQuestion.RangeOf(message, today).Said && MailQuestion.Pointed(message, rows) is { Count: > 0 } pointed)
                picked.AddRange(pointed.Select(n => held[n - 1]));
            else if (held is [var only] && listing!.Idle == 0 && MailQuestion.SaysThisOne(message)) picked.Add(only);
        }

        // the rows R4 showed under an answer about what a file says ("座位表里写了什么", then "把它收进知识库"). "It" is the file only in the
        // very next turn: after another question it is something else (review 12-23)
        if (picked.Count == 0 && _mailFileInside is { } inside && FrameClock() - inside.At <= TimeSpan.FromMinutes(10)
            && (MailFileQuestion.Named(message, inside.Names).Count > 0 || inside is { Groups: [_], Turns: 0 } && MailQuestion.SaysThisOne(message)))
            picked.AddRange(inside.Groups.Select(g => (0, Mail.ByKey(g.MailKey), (IReadOnlyList<MailFile>)MailFiles.OfMail(g.MailKey).Where(f => g.FileIds.Contains(f.Id)).ToList()))
                .Where(g => g.Item2 is not null).Select(g => (g.Item1, g.Item2!, g.Item3)));
        if (picked.Count == 0) return null;

        if (listing is not null)
        {
            listing.LastUsed = FrameClock();
            listing.Idle = 0;
        }

        Log?.Invoke($"mail file: to the knowledge base, {picked.Count} mail(s), {picked.Sum(p => p.Files.Count)} file(s)");
        var lines = picked.Select(p => held.Count > 1 && p.No > 0 ? $"{p.No}. {MfLine(p.Mail, today)}" : MfLine(p.Mail, today)).ToList();
        lines.AddRange(picked.Where(p => p.Files.Count == 0).Select(p => MailFileMessages.T137(Math.Max(1, p.No))));
        var materials = new List<AnswerSource>();
        var open = new List<MailFile>();
        foreach (var file in picked.SelectMany(p => p.Files).DistinctBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            if (MfKnowledgeDocument(file.Name) is { } document)
            {
                lines.Add(MailFileMessages.T133(file.Name));
                materials.Add(new AnswerSource(document.Id, document.Name, document.Kind, document.SourceRef, null, null, "name"));
            }
            else open.Add(file);

        // the row has 「收进知识库」 only for a file on this computer of a kind the knowledge base reads; a file still in the mail has 「取出」 first
        var readable = open.Where(f => MailFileRules.KnowledgeReads(f.Name)).ToList();
        if (readable.Any(f => f.State == MailFileState.Taken)) lines.Add(MailFileMessages.T136());
        if (readable.Any(f => f.State == MailFileState.Listed)) lines.Add(MailFileMessages.T138());
        if (open.Count > 0 && !readable.Any(f => f.State is MailFileState.Taken or MailFileState.Listed)) lines.Add(MailFileMessages.T139());

        var groups = picked.Where(p => p.Files.Count > 0).Select(p => new MailFileGroup(p.Mail.Key, MfLine(p.Mail, today), p.Files.Select(f => f.Id).ToList(),
            Math.Max(0, MailFiles.OfMail(p.Mail.Key).Count - p.Files.Count), p.Files.Select(MailFileMessages.Row).ToList(), AddShown: true)).ToList();
        return MailFilesAnswer(message, string.Join("\n", lines), groups) with { MailFileMaterials = materials.Count > 0 ? materials : null };
    }

    /// <summary>
    /// R7, as design 41's answers: the record says how many files were listed and nothing of them, and the turn never joins the model's
    /// conversation. The line under the answer counts the mails listed.
    /// </summary>
    private ChatReply MailFilesAnswer(string message, string answer, IReadOnlyList<MailFileGroup> groups)
    {
        var route = new RouteTrace("mail", "mail-rule", null, groups.Count > 0 ? "mail" : "", groups.Count, [], null, true, false, null, null);
        var trace = new Trace { Model = "program:mail" };
        trace.Retrieved.Add("mail.files");
        RecordRequest(message, trace, MailFileMessages.Recorded(groups.Sum(g => g.FileIds.Count)), route);
        return ChatReply.Of(answer) with { ByProgram = true, Route = route, MailFiles = groups.Count > 0 ? groups : null };
    }

    private List<string> MfSenders(string message) =>
        MailQuestion.NamedSenders(message, LedgerSenders()).Concat(MailQuestion.NamedSenders(message, ImportantSenderList)).ToList();

    private static string MfSender(MailFacts mail) => string.IsNullOrWhiteSpace(mail.SenderName) ? mail.SenderAddress : mail.SenderName.Trim();

    private static string MfWhen(MailFacts mail, DateTime today) =>
        mail.SentAt is { } at ? AnswerDates.Stamp(at.LocalDateTime, today) : PromptLanguage.A("日期不明", "no date");

    private static string MfSubject(MailFacts mail) => Regex.Replace(mail.Subject ?? string.Empty, @"\s+", " ").Trim();

    /// <summary>R3: a mail as design 41's R6 writes its first line: when, who, the subject.</summary>
    private static string MfLine(MailFacts mail, DateTime today) => $"{MfWhen(mail, today)} · {MfSender(mail)} · {MfSubject(mail)}";

    private bool MfInKnowledge(string name) => MfKnowledgeDocument(name) is not null;

    /// <summary>The material in the knowledge base with the file's name (T133, R4); null when there is none.</summary>
    private KnowledgeDocument? MfKnowledgeDocument(string name)
    {
        try
        {
            return KnowledgeStore?.Documents().FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>
/// Design 61: what the program says about files from mail, in the question's language. Design 61 numbers them T71–T76; they are
/// T130–T135 here, line E's range from the coordinator (12-19), so they meet no other line's numbers. T136 and T137 are Fable's of
/// 12-19 for R6; T138 and T139 are line E's, for rows that have no 「收进知识库」 to press.
/// </summary>
public static class MailFileMessages
{
    /// <summary>Design 61, 5.5: one file as words for --ask, in the answer's language: 「期末考试座位表.pdf · 83 KB · 还在邮件里」.</summary>
    public static string Row(MailFile file) =>
        $"{file.Name} · {Size(file.Bytes)} · {file.State switch
        {
            MailFileState.Taken => PromptLanguage.A("已取出", "taken"),
            MailFileState.Listed => PromptLanguage.A("还在邮件里", "still in the mail"),
            MailFileState.Refused => PromptLanguage.A("没有取出", "not taken"),
            _ => PromptLanguage.A("邮件里只剩名字", "only the name is left"),
        }}";

    /// <summary>"820 KB", "1.2 MB": written as the window's MailFileWords.Size writes it (the window has no reference to this project).</summary>
    public static string Size(long bytes) =>
        bytes < 1024 * 1024
            ? Math.Max(1, (bytes + 1023) / 1024).ToString(System.Globalization.CultureInfo.InvariantCulture) + " KB"
            : (bytes / (1024.0 * 1024.0)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";

    /// <summary>T130 (design 61's T71): the file came with one mail.</summary>
    public static string T130(string at, string sender, string subject) =>
        PromptLanguage.A($"在 {at} {sender} 的邮件《{subject}》里：", $"It came with the email \"{subject}\" from {sender}, {at}:", $"Fail ini datang bersama-sama e-mel \"{subject}\" daripada {sender}, {at}:");

    /// <summary>T131 (T72): several mails came with a file of this name; when not all of them are listed, it says so.</summary>
    public static string T131(int count, int shown) => count > shown
        ? PromptLanguage.A($"有 {count} 封邮件带着这个名字的文件，这是最近的 {shown} 封：", $"{count} emails came with a file of this name. The newest {shown}:", $"{count} e-mel mempunyai fail dengan nama ini. {shown} yang terbaharu:")
        : PromptLanguage.A($"有 {count} 封邮件带着这个名字的文件：", $"{count} emails came with a file of this name:", $"{count} e-mel mempunyai fail dengan nama ini:");

    /// <summary>
    /// R4: why the answer did not use what a mailed file says. T132 promises "import it and ask", true only of a kind the knowledge
    /// base reads and a file that can be had; a spreadsheet or a picture never gets there (review 12-23).
    /// </summary>
    public static string NotUsed(MailFile file) =>
        file.State is not (MailFileState.Taken or MailFileState.Listed)
            ? PromptLanguage.A($"《{file.Name}》没有取出来，原因写在下面那一行，所以这次没有看它里面写了什么。",
                $"\"{file.Name}\" was not taken out of the mail (its row below says why), so what it says was not used here.",
                $"\"{file.Name}\" tidak diambil daripada e-mel (sebabnya ada pada barisnya di bawah), jadi isinya tidak digunakan di sini.")
        : MailFileRules.KnowledgeReads(file.Name) ? T132(file.Name)
        : PromptLanguage.A($"这次没有看《{file.Name}》里面写了什么：知识库不收这种文件。可以从下面那一行打开它自己看。",
            $"What \"{file.Name}\" says was not used here: the knowledge base does not take this kind of file. You can open it from its row below.",
            $"Isi \"{file.Name}\" tidak digunakan di sini: pangkalan pengetahuan tidak menerima fail jenis ini. Anda boleh membukanya dari barisnya di bawah.");

    /// <summary>T132 (T73): R4, the file is not in the knowledge base, so the answer did not use it.</summary>
    public static string T132(string name) =>
        PromptLanguage.A($"《{name}》还没有收进知识库，这次没有看它里面写了什么。收进去以后可以直接问。",
            $"\"{name}\" is not in the knowledge base yet, so what it says was not used here. Import it and you can ask about it.",
            $"\"{name}\" belum ada dalam pangkalan pengetahuan, jadi isinya tidak digunakan di sini. Import fail itu dan anda boleh bertanya tentangnya.");

    /// <summary>T133 (T74): the knowledge base has a material of the same name.</summary>
    public static string T133(string name) => PromptLanguage.A($"知识库里也有《{name}》。", $"The knowledge base has \"{name}\" too.", $"Pangkalan pengetahuan juga mempunyai \"{name}\".");

    /// <summary>T134 (T75): R5, the mails with files.</summary>
    public static string T134() => PromptLanguage.A("最近带文件的邮件：", "Recent emails with files:");

    /// <summary>T135 (T76): R5, no mail read came with a file; only of the days and the sender the sentence named, when it named them.</summary>
    public static string T135(MailRange? range = null, string? sender = null)
    {
        var (zh, en) = range is { Said: true } r ? (r.Zh, " " + r.En) : (string.Empty, string.Empty);
        var ms = range is { Said: true } named ? " " + named.Ms : string.Empty;
        return sender is { Length: > 0 }
            ? PromptLanguage.A($"{zh}读到的 {sender} 的邮件里没有带文件的。", $"None of the emails read from {sender}{en} came with a file.", $"Tiada satu pun e-mel yang dibaca daripada {sender}{ms} mempunyai fail.")
            : zh.Length > 0 ? PromptLanguage.A($"{zh}读到的邮件里没有带文件的。", $"None of the emails read{en} came with a file.", $"Tiada satu pun e-mel yang dibaca{ms} mempunyai fail.")
            : PromptLanguage.A("读到的邮件里没有带文件的。", "None of the emails read so far came with a file.");
    }

    /// <summary>T136: R6, what to press, by the name on the row's button (MailFiles.AddToKnowledge).</summary>
    public static string T136() => PromptLanguage.A($"要收进知识库，按这一行上的「{InterfaceNames.AddToKnowledge}」。", $"To add it, press \"{InterfaceNames.AddToKnowledge}\" on its row.", $"Untuk menambahnya, klik \"{InterfaceNames.AddToKnowledge}\" pada barisnya.");

    /// <summary>T137: R6, the mail picked came with no file.</summary>
    public static string T137(int n) => PromptLanguage.A($"第 {n} 封没有附件。", $"Mail {n} has no attachment.", $"E-mel ke-{n} tidak mempunyai lampiran.");

    /// <summary>T138: R6, a file still in the mail has 「取出」 (MailFiles.Take) on its row, and 「收进知识库」 after that.</summary>
    public static string T138() =>
        PromptLanguage.A($"还在邮件里的文件，先按「{InterfaceNames.TakeFile}」，再按「{InterfaceNames.AddToKnowledge}」。",
            $"For a file still in the mail, press \"{InterfaceNames.TakeFile}\" first, then \"{InterfaceNames.AddToKnowledge}\".",
            $"Bagi fail yang masih dalam e-mel, klik \"{InterfaceNames.TakeFile}\" dahulu, kemudian \"{InterfaceNames.AddToKnowledge}\".");

    /// <summary>T139: R6, no file here can go into the knowledge base: another kind, or not taken out (its row says why).</summary>
    public static string T139() =>
        PromptLanguage.A("这里的文件收不进知识库。能收的是存在这台电脑上的 PDF、Word、PowerPoint、txt 和 md 文件。",
            "None of these files can go into the knowledge base. It takes PDF, Word, PowerPoint, txt and md files stored on this computer.");

    /// <summary>R7: the request record says how many files were listed, and nothing of them.</summary>
    public static string Recorded(int files) => PromptLanguage.A($"（邮件里的文件：列了 {files} 个）", $"(files from mail: {files} listed)", $"(fail daripada e-mel: {files} disenaraikan)");
}
