using System.Diagnostics;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 41: a question about the mail the student received ("最近的邮件说了什么"). The program recognises it (R2–R4) and answers
/// from the mail ledger; no model writes the answer and nothing of the mail goes to a model (R10).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>
    /// R1: after the intent frame and the sorting, before anything is looked up. Not when the frame read an add, a change, a cancel,
    /// a pick or a supplied slot, nor for the user guide, a study plan or a command; a picture or a pasted notice took its own path
    /// before this. Null: not a question about the student's mail, and the turn goes on as usual.
    /// </summary>
    private async Task<ChatReply?> MailAskAsync(string message, RouteDecision? framed, RouteDecision decision, CancellationToken ct)
    {
        if (framed is { FrameAct: not (null or "ask" or "chat") }) return null;
        if (decision.Route is RequestRoute.StudyPlan or RequestRoute.Command) return null;
        // R1, "no pasted text" (review 12-23): a notice pasted with a question may say 附件 or 邮箱 itself; the question is about the notice
        if (BroughtBy(message) is not null || SplitAttached(message) is not null || PmoWorkOnText.IsMatch(message)) return null;
        // design 61 (review 12-23): asked where a file from mail is, in words that also speak of mail, name its sender or score in the
        // guide ("邮件里的座位表在哪", "Dr Lim 发来的座位表在哪"): the file, not a list of mails or a page of the guide
        var file = MailFileWanted(message);
        // R1, read 12-17: the guide route a how question takes (howto-app, howto-guide) stays with the guide. The one the intent
        // frame's "ask" takes only because the words score in the guide ("最近的邮件说了什么" against 重要发件人, warm 1.5B) does
        // not: there only R3's direct reading lists mail, and R4 is not asked, so "邮箱怎么设置" still gets the guide and no model call
        var guideByWords = decision is { Route: RequestRoute.HowTo, Basis: "frame-ask" };
        // Fable 12-17 on 41-1 ③: the rules sorted it to the guide, but the sentence asks to be told or shown (告诉我, show me): only
        // R3's direct reading lists mail ("能不能告诉我最近的邮件说了什么"); "告诉我邮件怎么设置" asks how and keeps the guide
        var guideButShown = decision.Route == RequestRoute.HowTo && !guideByWords && MailQuestion.AsksToShow(message);
        if (decision.Route == RequestRoute.HowTo && !guideByWords && !guideButShown)
            return file is not null && !AppStep.IsMatch(message) ? await MailFileAskAsync(message, ct, wanted: true).ConfigureAwait(false) : null;
        // R1, read 12-17: a change request by the program's own rules is never a mail question, whatever the frame read
        // ("明天提醒我查邮件" is a reminder; the 1.5B model's frame read it as ask, and without a model there is no frame at all)
        // A verb inside the file's own name is none ("open the seating plan": "plan"; review 12-23)
        if (IsChangeRequest(message) && (file is null || IsChangeRequest(MailFileQuestion.WithoutName(message, file)))) return null;
        if (ApWaitsMail.IsMatch(message) && !AsksByForm(message)) return null;   // "the dorm inspection might be monday, waiting for the email" (12-29)
        var judged = MailQuestion.Judge(message, LedgerSenders(), ImportantSenderList, FrameClock().Date);
        // design 61, R1: not a question about mail; a sentence that names a file of a mail read may still be one about that file
        if (judged == MailJudgement.None) return await MailFileAskAsync(message, ct).ConfigureAwait(false);
        if (file is not null) return await MailFileAskAsync(message, ct, wanted: true).ConfigureAwait(false);
        if ((guideByWords || guideButShown) && judged != MailJudgement.Read) return null;
        // design 61, R5: a question about mail that speaks of an attachment lists the mails with files
        if (MailFileQuestion.SaysAttachment(message)) return MailFilesWithAttachments(message);

        string basis;
        string? classifier = null;
        if (judged == MailJudgement.Read)
        {
            basis = "mail-rule";
            Log?.Invoke("mail ask: read, by the program (R3)");
        }
        else
        {
            var (kind, model, ms, failed) = await MailKindAsync(message, ct).ConfigureAwait(false);
            Log?.Invoke($"mail ask: {kind}, by the model (R4) in {ms} ms ({model ?? "no local model"}){(failed ? ", no answer" : "")}");
            if (kind == "read") (basis, classifier) = ("model", model);
            // Fable 12-17 on 41-1 ②: the model could not answer, and the sentence is about the student's own mail: the ledger, not the
            // chat, where a model may make up what the mail says ("没有 Dr Lim 的邮件")
            else if (failed && MailQuestion.AboutOwnMail(message, LedgerSenders(), ImportantSenderList, FrameClock().Date))
            {
                basis = "mail-rule";
                Log?.Invoke("mail ask: the model could not answer; listed by the program (41-1 ②)");
            }
            else return null;
        }

        var (answer, listed) = MailAnswer(message);
        var reply = MailReply(message, answer, listed.Count, basis, classifier);
        return Mail.LastFinished() is null ? WithSettingsButton(reply, MailSettingsAction) : reply;   // design 50, A7
    }

    /// <summary>
    /// R10: the program answered; the record says how many were listed and nothing of the mail, and the turn never joins the
    /// model's conversation, so a cloud model asked later cannot carry it out. The line under the answer counts what was listed.
    /// </summary>
    private ChatReply MailReply(string message, string answer, int listed, string basis, string? classifier)
    {
        var route = new RouteTrace("mail", basis, classifier, listed > 0 ? "mail" : "", listed, [], null, true, false, null, null);
        var trace = new Trace { Model = "program:mail" };
        trace.Retrieved.Add("mail.ledger");
        RecordRequest(message, trace, MailMessages.Recorded(listed), route);
        return ChatReply.Of(answer) with { ByProgram = true, Route = route };
    }

    /// <summary>
    /// R8: the mails just listed, by key in their order, kept for 6 turns or 10 minutes; a new conversation drops them.
    /// <see cref="FrameAsking"/>: the question the intent frame was waiting on when they were listed, if any.
    /// </summary>
    private sealed class MailListing(IReadOnlyList<string> keys, DateTime at, string? frameAsking)
    {
        public IReadOnlyList<string> Keys { get; } = keys;
        public DateTime LastUsed { get; set; } = at;
        public int Idle { get; set; }
        public string? FrameAsking { get; } = frameAsking;

        /// <summary>Design 61, R6: the mails were listed for their files; the one picked next shows all its files.</summary>
        public bool Files { get; init; }
    }

    /// <summary>The question the open intent frame is waiting on, as frame, slot and when it was asked; null when none.</summary>
    private string? FrameAsking() => CurrentFrame is { Waiting: not "none" } f ? $"{f.Id}:{f.Waiting}:{f.LastUsed.Ticks}" : null;

    private MailListing? _mailListed;

    /// <summary>
    /// R8, R9: before the intent frame, a sentence about the mails just listed: one of them (by its place, its sender or a word of
    /// its subject) gets its full entry; several are listed again; "把第二封加进日历" says where its card is, or asks for the
    /// day, time and matter (no card from here, no frame, so no "这件事叫什么？"). Anything else goes on as usual.
    /// </summary>
    private ChatReply? MailFollowUp(string message)
    {
        if (MailQuestion.AddsToKnowledge(message) && MailToKnowledge(message) is { } added) return added; // design 61, R6
        if (_mailFileInside is not null) _mailFileInside = _mailFileInside with { Turns = _mailFileInside.Turns + 1 };
        if (_mailListed is not { } listing) return null;
        if (FrameClock() - listing.LastUsed > TimeSpan.FromMinutes(10) || listing.Idle >= 6)
        {
            _mailListed = null;
            return null;
        }

        // read 12-17: the intent frame asked something after the mail was listed ("哪一个？", "哪天？"): "第二个" answers it, and
        // only a sentence that says it is about a mail ("第二封") is taken here. A question it was already waiting on before the
        // listing (one left from an earlier conversation, since a new conversation does not end it) does not count.
        if (FrameAsking() is { } asking && asking != listing.FrameAsking && !MailQuestion.NamesMail(message)) return null;
        var mails = listing.Keys.Select(Mail.ByKey).ToList();
        if (mails.Any(m => m is null)) return null;
        var rows = mails.Select(m => m!).ToList();
        var today = FrameClock().Date;
        var ordinal = MailQuestion.Ordinal(message, rows.Count);
        // review 12-23: files were listed and the sentence names one of them ("座位表里写了什么"): about the file, though the mail's subject
        // has the same words. It is read anew: where it is, or what it says
        if (listing.Files && ordinal is null
            && MailFileQuestion.Named(message, rows.SelectMany(m => MailFiles.OfMail(m.Key)).Select(f => f.Name).ToList(), MfSenders(message)).Count > 0) return null;
        // read 12-17: a sentence with its own days ("上周 Dr Lim 发来的信讲什么") is a new question, listed again by R5
        List<int> picked = ordinal is { } n ? [n]
            : MailQuestion.RangeOf(message, today).Said ? [] : MailQuestion.Pointed(message, rows).ToList();
        if (picked.Count == 0)
        {
            listing.Idle++;
            return null;
        }

        listing.LastUsed = FrameClock();
        listing.Idle = 0;
        Log?.Invoke($"mail ask: a follow-up on {picked.Count} of the {rows.Count} listed");
        string answer;
        if (picked is [var one] && MailQuestion.AddsToCalendar(message))
        {
            var mail = rows[one - 1];
            answer = CardOf(mail) switch
            {
                ProposalStatus.Pending => MailMessages.AlreadyWaiting(),
                ProposalStatus.Approved => FrameMessages.T15(),
                // design 48, 4-3: a time was found then, so "no time in it" would be false
                ProposalStatus.Rejected => MailMessages.T100(Undone(mail)),
                _ => MailMessages.NoTime(),
            };
            return MailReply(message, answer, 0, "mail-rule", null);
        }

        var lines = picked is [var only]
            ? [MailQuestion.Detail(only, rows[only - 1], CardWords(rows[only - 1]), today)]
            : picked.Select(i => MailQuestion.Entry(i, rows[i - 1], CardWords(rows[i - 1]), today)).ToList();
        if (Mail.LastGoodAt() is { } good) lines.Add(MailMessages.T48(AnswerDates.Stamp(good.LocalDateTime, today)));
        var reply = MailReply(message, string.Join("\n", lines), picked.Count, "mail-rule", null);
        // design 61, R6: after files were listed, the one mail picked shows all its files under its entry
        return listing.Files && picked is [var withFiles] ? reply with { MailFiles = MailFilesOfOne(rows[withFiles - 1], today) } : reply;
    }

    /// <summary>R6, R9: the card the mail made (as the mail report reads it), or null when it made none.</summary>
    private ProposalStatus? CardOf(MailFacts mail) =>
        mail.ProposalId is { Length: > 0 } id && mail.SkipReason is null or "duplicate" or "changed" ? Gate.Get(id)?.Status : null;

    /// <summary>Design 48, 4-3: the mail's card was confirmed and then taken back.</summary>
    private bool Undone(MailFacts mail) => mail.ProposalId is { Length: > 0 } id && Gate.Get(id) is { Status: ProposalStatus.Rejected, UndoneAt: not null };

    private string? CardWords(MailFacts mail) => MailQuestion.CardState(CardOf(mail), Undone(mail));

    /// <summary>R2, R3, R5: the senders in the ledger, by name and by address (those whose every mail looked like an ad are left out).</summary>
    private IReadOnlyList<string> LedgerSenders()
    {
        try
        {
            return Mail.RecentSenders(200).SelectMany(s => new[] { s.Name, s.Address }).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        }
        catch (Exception ex)
        {
            Log?.Invoke("mail ask: senders not read (" + ex.GetType().Name + ")");
            return [];
        }
    }

    /// <summary>
    /// R4: the program could not tell; the model on this computer (never a cloud one) gets this one sentence and nothing of the
    /// mail, and may answer read, write or other. No local model, sorting by model switched off (<see cref="ClassifyByModel"/>),
    /// a timeout (the intent frame's 20 seconds), a failure or no word it may answer: other, and <c>Failed</c> (41-1 ②).
    /// </summary>
    private async Task<(string Kind, string? Model, long Ms, bool Failed)> MailKindAsync(string message, CancellationToken ct)
    {
        var model = ClassifyByModel ? OnDevice.Reasoning(Models) : null;
        if (model is null) return ("other", null, 0, true);
        var system = PromptCatalog.Segment(PromptKeys.MailAsk, "prefix");
        var user = "学生：" + message.Trim();
        var clock = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(FrameLimit);
        try
        {
            if (model is IConstrainedModelProvider constrained)
            {
                var held = MailQuestion.ParseKind(await constrained.CompleteConstrainedAsync(system, user, MailQuestion.KindOutput, limit.Token)
                    .ConfigureAwait(false));
                return (held ?? "other", model.Id, clock.ElapsedMilliseconds, held is null);
            }

            var first = MailQuestion.ParseKind(await model.CompleteAsync(system, user, limit.Token).ConfigureAwait(false));
            first ??= MailQuestion.ParseKind(await model.CompleteAsync(system, user + "\n只输出 read、write、other 中的一个。", limit.Token)
                .ConfigureAwait(false));
            return (first ?? "other", model.Id, clock.ElapsedMilliseconds, first is null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ("other", model.Id, clock.ElapsedMilliseconds, true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("mail ask: the model failed (" + ex.GetType().Name + ")");
            return ("other", model.Id, clock.ElapsedMilliseconds, true);
        }
    }

    /// <summary>
    /// R5–R7: the answer. Never read: T49. The last read failed: T50, and the mail of the read before it if there was one. Then
    /// the mails asked about (R5), each written as R6 says, the count of those not listed and of ads (T47), and when the mail
    /// was read (T48, always last). The keys listed are kept for the next sentence (R8).
    /// </summary>
    private (string Answer, IReadOnlyList<MailFacts> Listed) MailAnswer(string message)
    {
        var today = FrameClock().Date;
        var last = Mail.LastFinished();
        if (last is null) return (MailMessages.T49(), []);
        var lines = new List<string>();
        if (last.Trouble != MailTrouble.None) lines.Add(MailMessages.T50(AnswerDates.Stamp(last.At.LocalDateTime, today), last.Trouble));
        if (Mail.LastGoodAt() is not { } good) return (lines.Count > 0 ? string.Join("\n", lines) : MailMessages.T49(), []);

        var range = MailQuestion.RangeOf(message, today);
        var senders = LedgerSenders();
        var named = MailQuestion.NamedSenders(message, senders).Concat(MailQuestion.NamedSenders(message, ImportantSenderList)).ToList();
        var who = named.Count == 0 ? null : string.Join(PromptLanguage.A("、", ", "), Mail.RecentSenders(200)
            .Where(s => named.Any(n => string.Equals(n, s.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(n, s.Address, StringComparison.OrdinalIgnoreCase)))
            .Select(s => string.IsNullOrWhiteSpace(s.Name) ? s.Address : s.Name).Distinct().DefaultIfEmpty(named[0]));
        IEnumerable<MailFacts> Filter(IEnumerable<MailFacts> rows) => named.Count == 0 ? rows : rows.Where(r => MailQuestion.From(r, named));

        var inRange = MailQuestion.Newest(Filter(Mail.Recent(range.Since, range.Until, 500)));
        if (MailQuestion.CategoryOf(message) is { } category)
        {
            var ofKind = inRange.Where(r => r.Topic == category).ToList();
            if (ofKind.Count > 0) inRange = ofKind;
            else if (inRange.Count > 0) lines.Add(MailMessages.NoneOfKind(MailQuestion.CategoryName(category)));
        }

        var listed = inRange.Take(5).ToList();
        if (listed.Count > 0) lines.Add(MailMessages.T45(range.Name, inRange.Count, who));
        else if (!range.Said && MailQuestion.Newest(Filter(Mail.Recent(DateTime.MinValue, today, 200))).Take(3).ToList() is { Count: > 0 } older)
        {
            lines.Add(MailMessages.Older(who));
            listed = older;
        }
        else lines.Add(MailMessages.T46(range.Name, who));

        lines.AddRange(listed.Select((m, i) => MailQuestion.Entry(i + 1, m, CardWords(m), today)));
        var more = Math.Max(0, inRange.Count - listed.Count);
        var ads = named.Count == 0 ? Mail.PromoCount(range.Since, range.Until) : 0;
        if (more > 0 || ads > 0) lines.Add(MailMessages.T47(more, ads, InterfaceNames.MailReport));
        lines.Add(MailMessages.T48(AnswerDates.Stamp(good.LocalDateTime, today)));
        _mailListed = listed.Count > 0 ? new MailListing(listed.Select(m => m.Key).ToList(), FrameClock(), FrameAsking()) : null;
        return (string.Join("\n", lines), listed);
    }
}

/// <summary>Design 41, R7: what the program says about the student's mail, in the question's language.</summary>
public static class MailMessages
{
    public static string T48(string at) =>
        PromptLanguage.A($"以上是 {at} 读到的，这台电脑没有现在去查邮箱。", $"This is what was read at {at}; the mailbox was not checked just now.",
            $"Ini ialah e-mel yang dibaca pada {at}; peti mel tidak disemak sekarang.");

    public static string T49() =>
        PromptLanguage.A("还没有读过邮件。先到设置里打开邮件读取。", "No email has been read yet. Turn on mail reading in Settings first.");

    public static string T50(string at, MailTrouble trouble) =>
        PromptLanguage.A($"上次读邮件（{at}）没有成功：{Reason(trouble)}。", $"The last mail read ({at}) failed: {Reason(trouble)}.", $"Bacaan e-mel terakhir ({at}) gagal: {Reason(trouble)}.");

    /// <summary>T45: the head of the list; the sender's name when the sentence named one.</summary>
    public static string T45(string range, int count, string? sender) => sender is null
        ? PromptLanguage.A($"{range}读到 {count} 封邮件：", $"{count} email{(count == 1 ? " was" : "s were")} read {range}:", $"{count} e-mel dibaca {range}:")
        : PromptLanguage.A($"{range}读到 {sender} 的 {count} 封邮件：", $"{count} email{(count == 1 ? "" : "s")} from {sender} {(count == 1 ? "was" : "were")} read {range}:",
            $"{count} e-mel daripada {sender} dibaca {range}:");

    /// <summary>T46: none in those days (from that sender).</summary>
    public static string T46(string range, string? sender) => sender is null
        ? PromptLanguage.A($"{range}没有读到邮件。", $"No email was read {range}.", $"Tiada e-mel dibaca {range}.")
        : PromptLanguage.A($"{range}没有读到 {sender} 的邮件。", $"No email from {sender} was read {range}.", $"Tiada e-mel daripada {sender} dibaca {range}.");

    /// <summary>T47: what is not listed; a half whose number is 0 is left out.</summary>
    public static string T47(int more, int ads, string report)
    {
        var zh = new List<string>();
        var en = new List<string>();
        var ms = new List<string>();
        if (more > 0) (zh, en) = ([$"还有 {more} 封没有列出"], [$"{more} more {(more == 1 ? "is" : "are")} not listed"]);
        if (more > 0) ms.Add($"{more} e-mel lagi tidak disenaraikan");
        if (ads > 0)
        {
            zh.Add($"像广告的 {ads} 封也没有列");
            ms.Add($"{ads} e-mel yang kelihatan seperti iklan tidak disertakan");
            en.Add($"{ads} that look{(ads == 1 ? "s" : "")} like {(ads == 1 ? "an ad is" : "ads are")} left out");
        }

        return PromptLanguage.A(string.Join("；", zh) + $"。全部在「{report}」里看。", string.Join(", and ", en) + $". See them all under \"{report}\".", string.Join(", dan ", ms) + $". Lihat semuanya di \"{report}\".");
    }

    /// <summary>R5: nothing in the last 7 days; the newest are older.</summary>
    public static string Older(string? sender) => sender is null
        ? PromptLanguage.A("最近 7 天没有读到邮件，这是更早的：", "No email was read in the last 7 days. These are older:")
        : PromptLanguage.A($"最近 7 天没有读到 {sender} 的邮件，这是更早的：", $"No email from {sender} was read in the last 7 days. These are older:",
            $"Tiada e-mel daripada {sender} dibaca dalam 7 hari kebelakangan ini. Yang berikut lebih lama:");

    /// <summary>R5: the kind asked for was not found in those days, so all of them are listed.</summary>
    public static string NoneOfKind(string kind) =>
        PromptLanguage.A($"没有认出讲{kind}的邮件，这是全部。", $"No email about {kind} was recognised, so here are all of them.", $"Tiada e-mel tentang {kind} yang dapat dikenal pasti, jadi semuanya disenaraikan di sini.");

    /// <summary>R9: the mail's card is waiting.</summary>
    public static string AlreadyWaiting() => PromptLanguage.A("这一条已经在待确认里。", "This one is already under To confirm.");

    /// <summary>T100 (post-course 4-3): asked to add a mail whose card the student ignored, or confirmed and then took back.</summary>
    public static string T100(bool undone) => undone
        ? PromptLanguage.A("这封邮件里的安排加过，后来撤销了。要再加，就告诉我哪天、几点、什么事，我放到待确认。",
            "What this mail says was added once and then undone. To add it again, tell me the day, the time and what it is, and I will put it under To confirm.")
        : PromptLanguage.A("这封邮件里的安排你忽略过。要加，就告诉我哪天、几点、什么事，我放到待确认。",
            "You ignored what this mail says before. To add it, tell me the day, the time and what it is, and I will put it under To confirm.");

    /// <summary>R9: the mail made no card.</summary>
    public static string NoTime() => PromptLanguage.A("这封邮件里没有读出可以直接放进日历的时间。请告诉我哪天、几点、什么事。",
        "No time that can go straight into the calendar was read in this email. Tell me the day, the time and what it is.");

    /// <summary>R10, 2: the request record says how many were listed, nothing of the mail.</summary>
    public static string Recorded(int listed) => PromptLanguage.A($"（邮件：列了 {listed} 封）", $"(mail: {listed} listed)", $"(e-mel: {listed} disenaraikan)");

    private static string Reason(MailTrouble trouble) => trouble switch
    {
        MailTrouble.NotSetUp => PromptLanguage.A("还没有设置从哪里读邮件", "no mail source is set up"),
        MailTrouble.FolderMissing or MailTrouble.BadFolder => PromptLanguage.A("找不到邮件所在的文件夹", "the mail folder was not found"),
        MailTrouble.FolderEmpty => PromptLanguage.A("邮件文件夹里没有邮件", "the mail folder has no mail"),
        MailTrouble.NoMailboxSelected => PromptLanguage.A("还没有选要读的邮箱", "no mailbox is chosen"),
        MailTrouble.ThunderbirdMissing => PromptLanguage.A("没有找到 Thunderbird", "Thunderbird was not found"),
        MailTrouble.Busy => PromptLanguage.A("上一次读取还没结束", "the read before it had not finished"),
        MailTrouble.OwnFolder => PromptLanguage.A("选的是程序自己的文件夹", "the folder chosen is the program's own"),
        // design 44, 4.3; which account it was is on the mail page
        MailTrouble.SignInFailed => PromptLanguage.A("邮箱登录不上", "signing in to the mailbox failed"),
        MailTrouble.ServerUnreachable => PromptLanguage.A("连不上收信服务器", "the mail server could not be reached"),
        MailTrouble.CertificateBad => PromptLanguage.A("收信服务器的安全证书没有通过检查", "the mail server's security certificate did not pass the check"),
        MailTrouble.PasswordMissing => PromptLanguage.A("没有可以用的应用专用密码", "there is no app password this computer can use"),
        _ => PromptLanguage.A("读取时出错", "something went wrong while reading"),
    };
}
