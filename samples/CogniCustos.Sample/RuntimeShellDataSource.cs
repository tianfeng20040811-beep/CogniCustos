using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Portal.Windows;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Maps the real runtime onto the shell: tasks become the reminder line, schedule
/// blocks become the plan card, pending proposals become the incoming card and the
/// sandbox notes become the note card. Confirming goes through the approval gate, so
/// the write is the same one the runtime's own rules allow.
/// </summary>
public sealed partial class RuntimeShellDataSource : IShellDataSource
{
    private readonly CogniCustosRuntime _rt;
    private readonly List<string> _notes = [];
    private readonly CogniCustos.Contracts.IVisionModel? _givenVision;
    private RuntimeReaderService? _reader;

    /// <summary>Review 3 #16a: the runtime's vision model, which Settings can replace while the app runs; else the one given.</summary>
    private CogniCustos.Contracts.IVisionModel? _vision => _rt.Vision ?? _givenVision;

    /// <param name="portalProfileDirectory">
    /// The school portal's sign-in window folder; null is %LOCALAPPDATA%\CogniCustos\portal-profile. A check
    /// passes a folder of its own, which must be named portal-profile as well (the only name ever deleted).
    /// </param>
    public RuntimeShellDataSource(CogniCustosRuntime runtime, CogniCustos.Contracts.IVisionModel? vision = null,
        string? portalProfileDirectory = null)
    {
        _rt = runtime;
        _givenVision = vision;
        PortalProfileDirectory = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(portalProfileDirectory ?? WebView2PortalLogin.DefaultProfileDirectory));
        if (!string.Equals(Path.GetFileName(PortalProfileDirectory), WebView2PortalLogin.ProfileFolderName,
                StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("the sign-in window's folder must be named portal-profile", nameof(portalProfileDirectory));

        SeedOnce();
        LoadNotes();
        ClearPendingPortalProfile();
        RestorePortalSession();   // a saved sign-in is reused without asking again

        // deviation list A24: the assistant may start one read when the student asks; the same path as Settings ›
        // 读取一次 (same read record and access log), answered with the sentence the Inbox shows
        _rt.AddTool(PortalTools.Read(
            async ct => CogniCustos.Ui.ViewModels.PortalText.ReadDone(await ReadPortalAsync(null, ct, auto: false).ConfigureAwait(false)),
            _rt.Portal, () => DateTime.Now));
    }

    public string DataRoot => _rt.Root;

    /// <summary>The point-read window's backing store: real pages, real words, real models.</summary>
    public IReaderService CreateReader() => _reader ??= new RuntimeReaderService(_rt, new CurrentVision(_rt, _givenVision));

    public IReadOnlyList<OutboundLogRow> OutboundRecords(int count) =>
        _rt.Audit.Recent(Math.Max(1, count))
            .Select(r => new OutboundLogRow(r.At.LocalDateTime, r.Decision, r.Provider, r.Length, r.Reasons, r.Check, r.CheckMs))
            .ToList();

    // ---------- the calendar and the reminders from one list (design 12): translation only, the rules are in Core ----------

    public int CalendarUnreadable() => CogniCustos.Core.CalendarItems.Unreadable(_rt.Tasks.ListAsync().GetAwaiter().GetResult());

    public IReadOnlyList<CalendarItemView> CalendarItems(DateTime from, DateTime to)
    {
        var blocks = _rt.Schedule.ListRangeAsync(from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
        var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
        var trusted = TrustedHosts();
        var built = CogniCustos.Core.CalendarItems.Build(tasks, blocks, DateOnly.FromDateTime(from), DateOnly.FromDateTime(to));
        // design 12, F13: what waits in To confirm shows too, always labelled, after the day's own items
        var waiting = CalendarWaiting.Items(_rt.Gate.Pending(), DateOnly.FromDateTime(from), DateOnly.FromDateTime(to));
        var marks = DayClashes(built, waiting); // design 31, R13: what each of them overlaps on its own day
        var items = built
            .Select(i => new CalendarItemView(i.Ref, i.Kind, i.Day.ToDateTime(TimeOnly.MinValue), i.Start?.ToTimeSpan(), i.End?.ToTimeSpan(), i.Title,
                AllDay: i.Clock == CalendarItem.AllDay && i.Kind == CalendarItem.Entry, RawTime: i.RawTime,
                PairedRef: i.PairedTaskId is { } paired ? $"{CalendarItem.Deadline}:{paired}" : null, Link: LinkOf(i.Link, trusted))
                { Clashes = marks.GetValueOrDefault(i.Ref) ?? [] })
            .ToList();
        items.AddRange(waiting
            .Select(w => new CalendarItemView($"{CalendarWaiting.Kind}:{w.ProposalId}", w.Kind == "task" ? CalendarItemView.Deadline : CalendarItemView.Entry,
                w.Day.ToDateTime(TimeOnly.MinValue), w.Start?.ToTimeSpan(), w.End?.ToTimeSpan(), w.Title, Waiting: true, ProposalId: w.ProposalId)
                { Clashes = marks.GetValueOrDefault($"{CalendarWaiting.Kind}:{w.ProposalId}") ?? [] }));
        return items;
    }

    /// <summary>The Today list (R10): today's and tomorrow's blocks and all tasks, through ReminderRules.Attention.</summary>
    public IReadOnlyList<ReminderNotice> Attention(DateTime now)
    {
        var blocks = _rt.Schedule.ListRangeAsync(now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            now.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
        var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
        IReadOnlySet<string> dismissed;
        try
        {
            dismissed = _rt.Reminders.Dismissed();
        }
        catch
        {
            dismissed = new HashSet<string>();
        }

        // design 12, O7: a waiting item's "not confirmed yet" comes after the list's own rows
        var trusted = TrustedHosts();
        return ReminderRules.Attention(tasks, blocks, now, dismissed)
            .Concat(CalendarWaiting.Attention(_rt.Gate.Pending(), now, dismissed))
            .Select(a => new ReminderNotice(a.Key, a.Kind, a.Title, a.At, a.End, a.Phase, a.ItemRef, a.Reminding, a.Timed,
                a.Priority, a.OverdueDays, a.Kind == CalendarWaiting.Kind ? a.ItemRef[(CalendarWaiting.Kind.Length + 1)..] : null,
                a.Kind == ReminderCard.BlockKind ? LinkOf(a.Link, trusted) : null))
            .ToList();
    }

    // ---------- design 26: class links ----------

    /// <summary>R18: the hosts the student trusted; a settings file that cannot be read trusts none.</summary>
    private IReadOnlyList<string> TrustedHosts()
    {
        try
        {
            return SettingsStore.Load(_rt.SettingsPath).TrustedLinkHosts ?? [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>A stored link as the window shows it: checked again by R1, its host (R20) and whether a press asks (R18).</summary>
    private static LinkView? LinkOf(string? url, IReadOnlyList<string> trusted) =>
        MeetingLinks.Valid(url) is { } u ? new LinkView(u.AbsoluteUri, u.IdnHost, MeetingLinks.Ask(u, trusted)) : null;

    /// <summary>R17, R19: only after a press; the address as parsed, in the default browser.</summary>
    public string? OpenLink(string url)
    {
        if (MeetingLinks.Valid(url) is not { } u) return CogniCustos.Ui.Localization.Localizer.Get("Link.Invalid");
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = u.AbsoluteUri,
                UseShellExecute = true,
            });
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>R18: "don't ask again for this site": the whole host, lower case, once.</summary>
    public void TrustLinkHost(string host)
    {
        var h = (host ?? string.Empty).Trim().ToLowerInvariant();
        if (h.Length == 0) return;
        SettingsStore.Update(_rt.SettingsPath, s =>
            (s.TrustedLinkHosts ?? []).Contains(h, StringComparer.Ordinal) ? null : s with { TrustedLinkHosts = [.. s.TrustedLinkHosts ?? [], h] });
    }

    public string? DismissReminder(string key, DateTime now)
    {
        try
        {
            _rt.Reminders.Dismiss(key, now);
            return null;
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    // ---------- the AI notes page: the sandbox made visible (plan C1) ----------

    private SandboxStore? Store => _rt.Sandbox as SandboxStore;

    public IReadOnlyList<SandboxSection> SandboxSections()
    {
        if (Store is not { } store) return [];
        return SandboxViewModel.SectionKeys
            .Select(key => store.Latest(key) is { } entry
                ? new SandboxSection(key, entry.Text, entry.CreatedAt.LocalDateTime, entry.Kind == "user-edit",
                    entry.Status == "unverified" || (entry.Kind != "user-edit" && entry.Status != "verified"), entry.Id)
                : new SandboxSection(key, string.Empty, null, false))
            .ToList();
    }

    public IReadOnlyList<SandboxRequest> SandboxRequests(int limit) =>
        Store is { } store
            ? store.Requests(limit).Select(RequestRow).ToList()
            : [];

    public string? SandboxMarkChecked(int entryId)
    {
        if (Store is not { } store) return CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");
        store.MarkVerified(entryId); // already marked is fine
        return null;
    }

    public string? SandboxMarkWrong(int entryId, bool wrong)
    {
        if (Store is not { } store) return CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");
        store.MarkWrong(entryId, wrong); // already in that state is fine
        return null;
    }

    public string SandboxGuidance() => Store?.Latest(SandboxStore.GuidanceSection)?.Text ?? string.Empty;

    public string? SandboxSetGuidance(string text)
    {
        if (Store is not { } store) return CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");
        store.SetGuidanceAsync(text ?? string.Empty).GetAwaiter().GetResult();
        return null;
    }

    public string? SandboxEdit(string section, string text)
    {
        if (Store is not { } store) return CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");
        try
        {
            store.EditSectionAsync(section, text ?? string.Empty).GetAwaiter().GetResult();
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }

        if (section == "notes") LoadNotes();
        return null;
    }

    // ---------- before flagged text goes to the cloud (plan C2/C3/C10) ----------

    public void SetOutboundConsent(Func<OutboundPrompt, Task<OutboundAnswer>> ask) =>
        _rt.Outbound.Consent = new DialogConsent(ask);

    /// <summary>The core's question, asked through the shell's dialog; only the user's answer comes back.</summary>
    private sealed class DialogConsent(Func<OutboundPrompt, Task<OutboundAnswer>> ask) : IOutboundConsent
    {
        public async Task<OutboundChoice> AskAsync(OutboundQuestion question, CancellationToken ct = default)
        {
            var prompt = new OutboundPrompt(question.Endpoint,
                question.Findings.Select(f => new OutboundSpot(f.Kind, f.Before, f.After)).ToList(),
                question.Original, question.Redacted,
                question.Kind switch { OutboundQuestionKind.ModelFlagged => "model", OutboundQuestionKind.Unscreened => "unscreened", _ => "rules" },
                question.Category, question.ModelId, question.Why, question.Focus, question.Seconds, question.FocusLength, question.CheckedChars);

            var answer = await ask(prompt).WaitAsync(ct).ConfigureAwait(false);
            return answer switch
            {
                OutboundAnswer.SendRedacted => OutboundChoice.SendRedacted,
                OutboundAnswer.SendOriginal => OutboundChoice.SendOriginal,
                _ => OutboundChoice.Cancel,
            };
        }
    }

    // ---------- study page and review sheet (SqliteStudyLog, schema v9) ----------

    public IReadOnlyList<StudyDocument> StudyDocuments() =>
        _rt.Study.Documents()
            .Select(d => new StudyDocument(d.Path, d.Title, d.Pages, d.LastPage, d.OpenedAt.LocalDateTime, d.QuestionCount))
            .ToList();

    public IReadOnlyList<StudyQuestion> StudyQuestions(string path) =>
        _rt.Study.Questions(path)
            .Select(q => new StudyQuestion(q.Page, q.Question, q.AskedAt.LocalDateTime))
            .ToList();

    public void StudyOpened(string path, string title, int pageCount) => _rt.Study.Opened(path, title, pageCount);

    public void StudyPageSeen(string path, int page) => _rt.Study.PageSeen(path, page);

    public void StudyAsked(string path, int page, string question) => _rt.Study.Asked(path, page, question);

    public string? StudyForget(string path)
    {
        if (!_rt.Study.Forget(path)) return CogniCustos.Ui.Localization.Localizer.Get("Study.Error.Missing");
        // design 27, 10.8: forgetting a file also forgets what was read from its pictures (there is no "clear all" yet)
        try
        {
            if (File.Exists(path)) ReaderOcrStore.Delete(_rt.Root, ReaderOcrStore.KeyOf(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    public IReadOnlyList<ReviewItem> ReviewItems() => _rt.Study.ReviewItems().Select(ToReviewItem).ToList();

    public (ReviewItem? Item, string? Failure) ReviewAdd(ReviewDraft draft)
    {
        try
        {
            var stored = _rt.Study.ReviewAdd(draft.Path, draft.DocumentTitle, draft.Page, draft.Question,
                draft.KeyPoint, draft.KeyPointKind, draft.Excerpt, draft.Answer);
            return (ToReviewItem(stored), null);
        }
        catch (ArgumentException ex)
        {
            // refused, not defaulted (docs §6.3): say why instead of writing something else
            return (null, ex.Message);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            // the sheet and the knowledge base change together; this time neither changed (design 06, R10)
            return (null, CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Knowledge"));
        }
    }

    public string? ReviewUpdateKeyPoint(string id, string keyPoint)
    {
        if (!long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key))
            return CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Missing");
        if (string.IsNullOrWhiteSpace(keyPoint))
            return CogniCustos.Ui.Localization.Localizer.Get("Review.Error.EmptyPoint");

        try
        {
            return _rt.Study.ReviewUpdateKeyPoint(key, keyPoint)
                ? null
                : CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Missing");
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Knowledge");
        }
    }

    public string? ReviewRemove(string id)
    {
        if (!long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key))
            return CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Missing");

        try
        {
            return _rt.Study.ReviewRemove(key) ? null : CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Missing");
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Knowledge");
        }
    }

    private static ReviewItem ToReviewItem(ReviewItemRecord r) => new(
        r.Id.ToString(CultureInfo.InvariantCulture), r.Path, r.DocumentTitle, r.Page, r.Question, r.KeyPoint,
        r.KeyPointKind, r.Excerpt, r.Answer, r.CreatedAt.LocalDateTime);

    // ---------- plan card ----------

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) CalendarCard()
    {
        var from = DateTime.Today;
        var to = from.AddDays(14);
        var blocks = _rt.Schedule
            .ListRangeAsync(from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd"))
            .GetAwaiter().GetResult();

        var items = blocks
            .OrderBy(b => b.Date, StringComparer.Ordinal)
            .ThenBy(b => b.Start, StringComparer.Ordinal)
            .Select(b => new CardItem(b.Title, FormatWhen(b.Date, b.Start, b.End)) { Ref = b.Id.ToString() })
            .ToList();

        return (WhenText.Date(from), PromptLanguage.L("接下来两周没有安排。", "Nothing planned in the next two weeks."), items);
    }

    // ---------- calendar window: the user's own entries (written directly, no proposal) ----------

    public IReadOnlyList<CalendarEntry> CalendarEntries(DateTime from, DateTime to)
    {
        var blocks = _rt.Schedule.ListRangeAsync(from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd")).GetAwaiter().GetResult();
        var trusted = blocks.Any(b => b.Link is not null) ? TrustedHosts() : [];
        return blocks
            // a row whose date cannot be read is skipped, not thrown on (design 12, R16)
            .Select(b => DateTime.TryParseExact(b.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? new CalendarEntry(b.Id.ToString(), day, b.Start, b.End, b.Title, LinkOf(b.Link, trusted))
                : null)
            .OfType<CalendarEntry>()
            .ToList();
    }

    public string? AddCalendarEntry(DateTime date, string start, string end, string title, string? link = null)
    {
        // design 26, R15: any host may be saved; one that is not http(s) is not
        var clean = link?.Trim() ?? string.Empty;
        var valid = MeetingLinks.Valid(clean);
        if (clean.Length > 0 && valid is null) return CogniCustos.Ui.Localization.Localizer.Get("Link.Invalid");
        try
        {
            _rt.Schedule.AddAsync(date.ToString("yyyy-MM-dd"), start, end, title, null, link: valid?.AbsoluteUri).GetAwaiter().GetResult();
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    public string? UpdateCalendarEntry(string id, DateTime date, string start, string end, string title, string? link = null)
    {
        if (!int.TryParse(id, out var key)) return CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Missing");
        var clean = link?.Trim();
        var valid = MeetingLinks.Valid(clean);
        if (clean is { Length: > 0 } && valid is null) return CogniCustos.Ui.Localization.Localizer.Get("Link.Invalid");
        try
        {
            if (!_rt.Schedule.UpdateAsync(key, date.ToString("yyyy-MM-dd"), start, end, title).GetAwaiter().GetResult())
                return CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Missing");
            // R14, R15: UpdateAsync leaves the link; the form's box sets it (empty removes it); null leaves it as it is
            if (clean is not null) _rt.Schedule.SetLinkAsync(key, valid?.AbsoluteUri).GetAwaiter().GetResult();
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    public string? DeleteCalendarEntry(string id)
    {
        if (!int.TryParse(id, out var key)) return CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Missing");
        try
        {
            return _rt.Schedule.DeleteAsync(key).GetAwaiter().GetResult()
                ? null
                : CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Missing");
        }
        catch (Exception ex) { return ex.Message; }
    }

    // ---------- incoming card ----------

    /// <summary>
    /// One proposal is one card entry with one row per landing point: the line is what
    /// would really be written, and the dry run says whether it would go through.
    /// </summary>
    public (string Title, string Empty, IReadOnlyList<CardItem> Items) PendingCard()
    {
        var items = new List<CardItem>();

        // the study plan first: one row for the whole week, not one per block (UC09)
        var planRow = PlanRow();
        if (planRow is not null) items.Add(planRow);

        // the school portal's cards: their facts read once, each read's cards kept together (the batch header)
        var pending = _rt.Gate.Pending().Where(p => p.Id != planRow?.Ref).ToList();
        var portal = PortalCardInfos(pending);
        var mail = MailFactsOf(pending);

        foreach (var proposal in InboxOrder(pending, portal, mail))
        {
            var preview = _rt.Gate.Preview(proposal.Id);
            if (portal.TryGetValue(proposal.Id, out var portalCard))
            {
                var rows = PortalRows(proposal, preview, portalCard).ToList();
                // design 31, R8b: a card that moves one calendar entry says on its first row what the new time overlaps
                if (rows.Count > 0 && MovedClashes(proposal, pending) is { Count: > 0 } moved) rows[0].Clashes = moved;
                items.AddRange(rows);
                continue;
            }

            // a mail card: its facts from the mail ledger (design 11, F5)
            if (mail.TryGetValue(proposal.Id, out var mailFacts))
            {
                items.AddRange(MailRows(proposal, preview, mailFacts));
                continue;
            }

            var count = preview.Changes.Count;
            for (var i = 0; i < count; i++)
            {
                var change = preview.Changes[i];
                var status = i switch
                {
                    0 when preview.Problem is not null && !preview.Ok => "✗ " + preview.Problem,
                    0 => preview.Problem ?? PromptLanguage.L("✓ 可确认", "✓ ready to confirm"),
                    _ => null,
                };

                var head = i == 0
                    ? (count > 1 ? PromptLanguage.L($"{proposal.Title} · 共 {count} 处写入", $"{proposal.Title} · {count} changes") : proposal.Title)
                    : string.Empty;

                items.Add(new CardItem(change.Line, head, change.Label, status,
                    tag: proposal.Tag));
                items[^1].Ref = proposal.Id;
                if (i == 0) items[^1].RawId = _rt.Raw.ForProposal(proposal.Id)?.Id; // design 06, F10

                if (i == 0)
                {
                    // the inbox shows one entry per proposal: its name, then when and where
                    var facts = ScheduleFacts(proposal);
                    items[^1].Heading = facts.Title ?? TaskName(proposal) ?? proposal.Title;
                    items[^1].EventTime = facts.Time;
                    items[^1].Place = facts.Place;
                    (items[^1].LinkHost, items[^1].LinkNote) = LinkFacts(proposal); // design 26, section 4
                    items[^1].Said = SaidOf(proposal); // [C12] design 22, 4.1: a typed entry's basis for its card in the conversation
                    // design 07, F12: an entry from a picture carries where its date came from, and the 图片 tag
                    // C17 (design 40, section 10): a task typed in the chat carries the 对话 tag
                    if (ImageOrigin(proposal) is { } origin)
                    {
                        items[^1].Origin = origin;
                        items[^1].Tag ??= origin.Kind switch
                        {
                            "text" => PromptLanguage.L("粘贴的原文", "Pasted text"), // review T5
                            "typed" => PromptLanguage.L("对话", "Chat"),
                            _ => PromptLanguage.L("图片", "Picture"),
                        };
                    }
                }
            }
        }

        FillClashes(items, pending); // design 31, R8–R9: what each waiting calendar entry overlaps, worked out now
        return (PromptLanguage.L("待确认", "To confirm"), PromptLanguage.L("没有等你决定的事。", "Nothing waiting for a decision."), items);
    }

    /// <summary>
    /// Design 26, section 4: what a To confirm card says about the class link of its one calendar entry: the host of the link
    /// it carries; else that the notice has several meeting links (R16), or that the link is in the original notice (R11).
    /// The button name comes from the window's own 修改 at the time, so a renamed button is followed.
    /// </summary>
    internal static (string? Host, string? Note) LinkFacts(Proposal proposal)
    {
        if (proposal.Changes.Where(IsScheduleChange).ToList() is not [var block]) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(block.Payload);
            var root = doc.RootElement;
            var host = MeetingLinks.HostOf(root.TryGetProperty("link", out var link) && link.ValueKind == JsonValueKind.String ? link.GetString() : null);
            // design 26, R8: a link read from a picture is shown with a note to check it before opening
            if (host.Length > 0)
                return (host, root.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                              && from.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() == "image"
                    ? CogniCustos.Ui.Localization.Localizer.Get("Link.Card.FromPicture") : null);
            var revise = CogniCustos.Ui.Localization.Localizer.Get("Dialog.Revise");
            var choices = root.TryGetProperty("linkChoices", out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
            if (choices > 1) return (null, string.Format(CogniCustos.Ui.Localization.Localizer.Get("Link.Card.Several"), choices, revise));
            if (root.TryGetProperty("online", out var online) && online.ValueKind == JsonValueKind.String)
                return (null, string.Format(CogniCustos.Ui.Localization.Localizer.Get("Link.Card.InNotice"), revise));
            return (null, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    /// <summary>Design 07, F12: the basis kept in a schedule.add payload's "from" (written by the program for a picture), or null.</summary>
    private static CardOrigin? ImageOrigin(Proposal proposal)
    {
        if (proposal.Changes is not [{ Target: PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd } change]) return null;
        try
        {
            using var doc = JsonDocument.Parse(change.Payload);
            var root = doc.RootElement;
            if (!root.TryGetProperty("from", out var from) || from.ValueKind != JsonValueKind.Object) return null;
            string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            bool B(string name) => from.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            DateTime Day(string text) => DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.Today;
            // C17 (design 40, section 10): of the tasks, only one typed in the chat shows where it came from; no end or am/pm notes
            if (change.Target == BuiltinTools.TargetTasksAdd)
                return S(from, "kind") == "typed"
                    ? new CardOrigin(S(from, "words"), "said", DateTime.Today, Day(S(root, "due")), "", false, false, false, false, false) { Kind = "typed" }
                    : null;
            if (S(from, "kind") is not ("image" or "text")) return null;
            return new CardOrigin(S(from, "words"), S(from, "basis"), Day(S(from, "anchor")), Day(S(root, "date")), S(root, "start"),
                B("yearAssumed"), B("slash"), B("endAssumed"), B("amPmUnclear"), B("edited"))
            {
                Kind = S(from, "kind"), YearInImage = B("yearInImage"),
                EndNextDay = S(from, "endNextDay") is { Length: > 0 } nextDay ? nextDay : null,   // design 40, R11 (C03)
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// When and where, read from the calendar block a proposal would write (if it writes one).
    /// Only what the payload states: no place in the payload means no place on the card.
    /// </summary>
    private static (string? Title, string? Time, string? Place) ScheduleFacts(Proposal proposal)
    {
        var block = proposal.Changes.FirstOrDefault(c =>
            string.Equals(c.Target, PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase));
        if (block is null) return (null, null, null);

        try
        {
            using var doc = JsonDocument.Parse(block.Payload);
            string? Text(string name) =>
                doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;

            var date = Text("date");
            // design 12, F16: the one date format; an all-day entry says so instead of a bare dash
            var day = DateTime.TryParse(date, out var parsed) ? WhenText.Date(parsed) : date;
            var start = Text("start");
            var end = Text("end");
            var time = day is null ? null
                : string.IsNullOrWhiteSpace(start) && string.IsNullOrWhiteSpace(end) ? $"{day} {CogniCustos.Ui.Localization.Localizer.Get("Calendar.AllDay")}"
                : $"{day} {start}–{end}";
            var place = Text("place");
            return (Text("title"), time, string.IsNullOrWhiteSpace(place) ? null : place);
        }
        catch (JsonException)
        {
            return (null, null, null);
        }
    }

    // ---------- note card ----------

    public (string Title, string Empty, IReadOnlyList<CardItem> Items) NoteCard()
    {
        LoadNotes();
        var items = _notes
            .Select((text, index) => new CardItem(text) { Ref = index.ToString(CultureInfo.InvariantCulture) })
            .ToList();

        // the hint is the empty state, not a note: nothing is stored that the student did not write
        return (PromptLanguage.L("笔记", "Notes"), PromptLanguage.L("笔记还是空的。在下面输入就能和助手对话。",
            "No notes yet. Type below to talk to the assistant."), items);
    }

    // ---------- actions ----------

    public string? IncomingConfirmed(CardItem item)
    {
        if (string.IsNullOrEmpty(item.Ref)) return "this row has no proposal behind it";
        // the study plan writes what the page would: the live blocks (chosen, not over)
        if (IsStudyPlan(item))
            return StudyPlanDraft() is { } plan ? ConfirmStudyPlan(plan.LiveBlocks.Select(b => b.Key).ToList()) : CogniCustos.Ui.Localization.Localizer.Get("Plan.Gone");

        // after a restart the kept sign-in must be back before a material card downloads (TW, ad7a9ef)
        RestorePortalSession();
        var portal = IsPortalItem(item);
        if (portal)
        {
            // a portal card's decision is remembered on its event (design 03): through the portal service
            var decided = _rt.Portal.Confirm(item.Ref);
            if (decided.Ok) return null;
            Note("confirm", decided.Problem + " " + decided.Detail);
            return CogniCustos.Ui.Localization.Localizer.Get("Portal.Confirm.Failed");
        }

        var result = _rt.Gate.Approve(item.Ref);
        if (result.Ok) return null;
        if (!portal) return result.Content;

        // a portal card says it in one sentence; the gate's own words go to the developer trace
        Note("confirm", result.Content);
        return CogniCustos.Ui.Localization.Localizer.Get("Portal.Confirm.Failed");
    }


    public string? IncomingIgnored(CardItem item)
    {
        if (string.IsNullOrEmpty(item.Ref)) return "this row has no proposal behind it";
        if (IsStudyPlan(item)) return DiscardStudyPlan();

        var portal = IsPortalItem(item);
        if (portal)
        {
            var decided = _rt.Portal.Decline(item.Ref);
            if (decided.Ok) return null;
            Note("ignore", decided.Problem + " " + decided.Detail);
            return CogniCustos.Ui.Localization.Localizer.Get("Portal.Confirm.Failed");
        }

        var result = _rt.Gate.Reject(item.Ref);
        if (result.Ok) return null;
        if (!portal) return result.Content;

        Note("ignore", result.Content);
        return CogniCustos.Ui.Localization.Localizer.Get("Portal.Confirm.Failed");
    }

    // ---------- correcting a pending item (proposal UC10) ----------

    private static bool IsScheduleChange(Change change) =>
        change.Target.Equals(PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase);

    private static bool IsTaskChange(Change change) =>
        change.Target.Equals(BuiltinTools.TargetTasksAdd, StringComparison.OrdinalIgnoreCase)
        || change.Target.Equals(PlannerTools.TargetPlanAdd, StringComparison.OrdinalIgnoreCase);

    /// <summary>A proposal that only writes a task is headed with the task's name, not its internal title.</summary>
    private static string? TaskName(Proposal proposal)
    {
        var tasks = proposal.Changes.Where(IsTaskChange).ToList();
        if (tasks.Count != 1 || proposal.Changes.Count != 1) return null;
        try
        {
            return JsonNode.Parse(tasks[0].Payload)?["title"] is JsonValue value && value.TryGetValue<string>(out var title)
                   && !string.IsNullOrWhiteSpace(title)
                ? title
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Proposal? StillPending(CardItem item) =>
        !string.IsNullOrEmpty(item.Ref) && _rt.Gate.Get(item.Ref) is { Status: ProposalStatus.Pending } proposal ? proposal : null;

    /// <summary>
    /// The form for 修改. None for a school portal card: the next read would stage the portal's version again,
    /// so an edited card would only come back (plan section 十.3, UI-18).
    /// </summary>
    public PendingDraft? PendingDraftOf(CardItem item) =>
        StillPending(item) is { } proposal && !IsPortalProposal(proposal) ? DraftOf(proposal) : null;

    /// <summary>One calendar entry and/or one task can be edited; anything else has no form.</summary>
    private static PendingDraft? DraftOf(Proposal proposal)
    {
        var events = proposal.Changes.Where(IsScheduleChange).ToList();
        var tasks = proposal.Changes.Where(IsTaskChange).ToList();
        if (events.Count > 1 || tasks.Count > 1 || events.Count + tasks.Count == 0) return null;

        try
        {
            var block = events.Count == 1 ? JsonNode.Parse(events[0].Payload) as JsonObject : null;
            var task = tasks.Count == 1 ? JsonNode.Parse(tasks[0].Payload) as JsonObject : null;
            static string Text(JsonObject? node, string name) =>
                node?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;

            var title = block is not null ? Text(block, "title") : Text(task, "title");
            // design 26, R15, R16: the link as it would be written, and the notice's meeting links to pick from
            var choices = block?["linkChoices"] is JsonArray list
                ? list.Select(n => n is JsonValue v && v.TryGetValue<string>(out var url) ? url : null).OfType<string>().ToList()
                : [];
            return new PendingDraft(title, ParseDue(Text(block, "date")), Text(block, "start"), Text(block, "end"),
                Text(block, "place"), ParseDue(Text(task, "due")), block is not null, task is not null, Text(block, "link"), choices);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Write the corrections into the proposal (it stays pending; confirming writes it). Fields the
    /// form does not show (level, parent, note, task id) are kept as they were.
    /// </summary>
    public string? RevisePending(CardItem item, PendingDraft draft)
    {
        if (StillPending(item) is not { } proposal) return PromptLanguage.L("这一条已经处理过了。", "This item has already been decided.");
        if (IsPortalProposal(proposal) || DraftOf(proposal) is not { } before)
            return PromptLanguage.L("这一条没有可以修改的内容。", "There is nothing to edit in this item.");

        var title = draft.Title.Trim();
        if (title.Length == 0) return PromptLanguage.L("请写标题。", "Write a title.");
        if (title.Length > MaxTaskTitle) return PromptLanguage.L($"标题最多 {MaxTaskTitle} 个字。", $"A title is at most {MaxTaskTitle} characters.");

        var start = string.Empty;
        var end = string.Empty;
        // both times empty is an all-day entry (design 12, F11); one of them empty is not saved
        var allDay = string.IsNullOrWhiteSpace(draft.Start) && string.IsNullOrWhiteSpace(draft.End);
        if (before.HasEvent && !allDay && (string.IsNullOrWhiteSpace(draft.Start) || string.IsNullOrWhiteSpace(draft.End)))
            return PromptLanguage.L("开始和结束要么都写，要么都留空。", "Fill in both times, or leave both empty.");
        if (before.HasEvent && allDay && draft.Date is null) return PromptLanguage.L("请选日期。", "Pick a date.");
        if (before.HasEvent && !allDay)
        {
            if (draft.Date is null) return PromptLanguage.L("请选日期。", "Pick a date.");
            if (ClockTime(draft.Start) is not { } from || ClockTime(draft.End) is not { } to)
                return PromptLanguage.L("时间写成 14:00 这样。", "Write the times like 14:00.");
            if (to <= from) return PromptLanguage.L("结束时间要晚于开始时间。", "The end must be later than the start.");
            (start, end) = (from.ToString(@"hh\:mm", CultureInfo.InvariantCulture), to.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
        }

        var place = draft.Place.Trim();
        // design 26, R15: a link that is not http(s) is not saved; empty removes it; any host may be saved
        var link = draft.Link.Trim();
        var validLink = MeetingLinks.Valid(link);
        // (one the student did not touch and that does not pass is dropped, as confirming would drop it: R13)
        if (before.HasEvent && link.Length > 0 && validLink is null && link != before.Link.Trim())
            return CogniCustos.Ui.Localization.Localizer.Get("Link.Invalid");
        var renamed = title != before.Title;
        var changes = proposal.Changes.Select(change =>
        {
            if (!IsScheduleChange(change) && !IsTaskChange(change)) return change;
            var node = (JsonObject)JsonNode.Parse(change.Payload)!;
            if (renamed) node["title"] = title;
            if (IsScheduleChange(change))
            {
                // design 07, R21: a picture's entry whose date or time changed says so instead of its old basis
                if (node["from"] is JsonObject from
                    && (node["date"]?.GetValue<string>() != DueText(draft.Date) || node["start"]?.GetValue<string>() != start || node["end"]?.GetValue<string>() != end))
                    from["edited"] = true;
                // design 40, R11 (C03): the end said on the next day holds only while the card still runs to 23:59 for it
                if (node["from"] is JsonObject said && end != "23:59") said.Remove("endNextDay");
                node["date"] = DueText(draft.Date);
                node["start"] = start;
                node["end"] = end;
                node["place"] = place.Length == 0 ? null : place;
                // R16: the chosen link is written; the choices stay
                if (validLink is not null) node["link"] = validLink.AbsoluteUri;
                else node.Remove("link");
            }
            else
            {
                node["due"] = DueText(draft.Due);
            }

            return change with { Payload = node.ToJsonString() };
        }).ToList();

        // what it said before goes into the proposal's record and the AI notes' activity list
        var was = string.Join(" / ", _rt.Gate.Preview(proposal.Id).Changes.Select(c => c.Line));
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);   // design 25, R11 (C11)
        var note = PromptLanguage.L($"你改过（{stamp}）。原来是：{was}", $"Edited by you ({stamp}). Was: {was}");
        var result = _rt.Gate.Revise(proposal.Id, changes, title, note);
        if (!result.Ok) return PromptLanguage.L("没能保存：", "Not saved: ") + result.Content;

        _rt.Sandbox.AppendThoughtAsync($"you edited proposal {proposal.Id}; it was: {was}").GetAwaiter().GetResult();
        return null;
    }

    /// <summary>"14:00", "9:00" or the full-width "14：00" a Chinese input method types.</summary>
    private static TimeSpan? ClockTime(string text) =>
        TimeSpan.TryParseExact(text.Trim().Replace('\uFF1A', ':'), [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out var time)
        && time < TimeSpan.FromDays(1)
            ? time
            : null;

    public void NoteEdited(CardItem item, string text)
    {
        if (!int.TryParse(item.Ref, out var index) || index < 0 || index >= _notes.Count) return;

        _notes[index] = text;
        // the user's own words: recorded as their edit, so the AI notes page says whose text it is
        if (Store is { } store) store.EditSectionAsync("notes", string.Join("\n\n", _notes)).GetAwaiter().GetResult();
        else _rt.Sandbox.WriteSectionAsync("notes", string.Join("\n\n", _notes)).GetAwaiter().GetResult();
    }

    public void NewConversation() => _rt.ResetConversation();

    public string LocalModelStatus() => _rt.LocalModels.StatusText();

    /// <summary>
    /// The demo borrows an installed Ollama model when nothing is set up, and the settings status
    /// only knows the configured one: the badge names the model that would really answer.
    /// </summary>
    /// <summary>No probe here (design 04, T3): the last roles table, else what is registered.</summary>
    public string AnsweringModelName()
    {
        if (_rt.ModelRoles.Last?.FirstOrDefault(r => r.Role == ModelRole.Reasoning) is { } row)
        {
            if (row.AnsweringInstead is { } instead) return StampText(StampOf(instead));
            return row.Engine switch
            {
                ModelEngine.BuiltIn => PromptLanguage.L("内置 · ", "Built-in · ") + row.Name,
                ModelEngine.Ollama or ModelEngine.OllamaElsewhere => "Ollama · " + row.Name,
                _ => row.Name,
            };
        }
        var local = _rt.Models.All.FirstOrDefault(p => p.Role == ModelRole.Reasoning && p is not ICloudModelProvider);
        return local is null ? LocalModelStatus() : StampText(StampOf(local.Id));
    }

    public string? EnableOllama(string model)
    {
        var (ok, message) = _rt.LocalModels.UseOllama(model);
        return ok ? null : message;
    }

    public string? InstallBuiltIn(IProgress<double> progress)
    {
        var (ok, message) = _rt.LocalModels.InstallBuiltInAsync(progress).GetAwaiter().GetResult();
        return ok ? null : message;
    }

    /// <summary>The picture-text reader (PP-OCRv3) is not bundled: it is installed in Settings when wanted.</summary>
    public bool OcrInstalled() => FindOcr() is not null;

    public bool OcrInstallAvailable() => true;

    public async Task<string?> InstallOcrModelAsync(IProgress<double> progress, CancellationToken ct = default)
    {
        var installer = new OcrModelInstaller(OcrModelsRoot());
        var (ok, message) = await installer.InstallAsync(progress, ct).ConfigureAwait(false);
        if (!ok) return message;
        _rt.Ocr = FindOcr();
        return null;
    }

    private string OcrModelsRoot() =>
        Path.GetDirectoryName(_rt.LocalModels.Installer.Folder) ?? Path.Combine(_rt.Root, "models");

    private CogniCustos.Adapters.OnnxOcrReader? FindOcr() =>
        CogniCustos.Adapters.OnnxOcrReader.Find(
            OcrModelFolders());

    private string[] OcrModelFolders() =>
    [
        .. new[] { _rt.Root, _rt.ConfigRoot }.Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => Path.Combine(r!, "models", OcrModelCatalog.FolderName)),
        Path.Combine(AppContext.BaseDirectory, "models", OcrModelCatalog.FolderName),
    ];

    /// <summary>The sizes the picker offers, with the one this machine's memory suggests.</summary>
    public IReadOnlyList<LocalModelOption> LocalModelOptions()
    {
        var recommended = LocalModelCatalog.Recommend(LocalModelCatalog.AvailableRamBytes());
        var activeFile = SettingsStore.Load(_rt.SettingsPath).LocalModelFile;
        var onDisk = _rt.LocalModels.InstalledBuiltIns().Select(found => found.Choice.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return LocalModelCatalog.All
            .Select(choice => new LocalModelOption(
                choice.Id,
                choice.Name,
                PromptLanguage.L(
                    $"{choice.SizeGb:0.0} GB · 需要约 {choice.MinRamGb} GB 内存",
                    $"{choice.SizeGb:0.0} GB · needs about {choice.MinRamGb} GB RAM"),
                string.Equals(choice.Id, recommended.Id, StringComparison.OrdinalIgnoreCase),
                string.Equals(choice.FileName, activeFile, StringComparison.OrdinalIgnoreCase),
                LicenceNote(choice),
                onDisk.Contains(choice.Id),
                choice.SizeGb))
            .ToList();
    }

    /// <summary>Design 39, Z7 R6: a model whose licence is not the built-in model's says so under its row.</summary>
    internal static string LicenceNote(LocalModelChoice choice)
    {
        var builtIn = LocalModelCatalog.Default.License;
        return choice.License.Length == 0 || string.Equals(choice.License, builtIn, StringComparison.OrdinalIgnoreCase)
            ? ""
            : PromptLanguage.L(
                $"许可：{choice.License}。和内置模型的许可不同，下载前请看模型页。",
                $"Licence: {choice.License}. It differs from the built-in model's licence; read the model page before downloading.");
    }

    public string? RecommendedLocalModelId() =>
        LocalModelCatalog.Recommend(LocalModelCatalog.AvailableRamBytes()).Id;

    public string? InstallLocalModel(string id, IProgress<double> progress)
    {
        var choice = LocalModelCatalog.ById(id) ?? LocalModelCatalog.Default;
        var (ok, message) = _rt.LocalModels.InstallModelAsync(choice, progress).GetAwaiter().GetResult();
        return ok ? null : message;
    }

    public string DataRootPath() => _rt.Root;

    public string AppVersion() => UpdateService.CurrentVersion();

    /// <summary>What happened at start-up, said once in the window (AppRuntime.StartupNotices).</summary>
    public string? StartupNotice { get; init; }

    /// <summary>Moves the big files to another folder; the setting takes effect on the next start.</summary>
    public string? ChangeDataRoot(string path) => ChangeDataRootAsync(path).GetAwaiter().GetResult();

    /// <summary>
    /// The copy runs on the thread pool with its progress; the new folder is saved only after it succeeded,
    /// and the app should be restarted at once (what is written after the copy stays in the old folder).
    /// </summary>
    public async Task<string?> ChangeDataRootAsync(string path, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path)) return PromptLanguage.L("请填写一个目录。", "Enter a folder.");
        if (!Path.IsPathRooted(path))
            return PromptLanguage.L("请填写完整的路径（例如 D:\\CogniCustos-data）。",
                "Enter a full path (for example D:\\CogniCustos-data).");

        path = Path.GetFullPath(path);
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex)
        {
            Note("data-folder", ex.GetType().Name);
            return PromptLanguage.L("这个文件夹建不了，换一个位置试试。", "That folder cannot be created; try another place.");
        }

        if (!string.Equals(Path.GetFullPath(_rt.Root), path, StringComparison.OrdinalIgnoreCase))
        {
            var from = _rt.Root;
            var moved = await Task.Run(() => DataHome.MoveData(from, path, progress: progress, ct: ct), CancellationToken.None)
                .ConfigureAwait(false);
            if (moved.Warning is not null) return moved.Warning;
        }

        var settings = SettingsStore.Load(_rt.SettingsPath);
        SettingsStore.Save(_rt.SettingsPath, settings with { DataRoot = path });
        return null;
    }

    /// <summary>Asks GitHub for the latest release and unpacks it under the data folder.</summary>
    public async Task<UpdateOutcome> CheckForUpdatesAsync()
    {
        var result = await UpdateService
            .CheckAndDownloadAsync(Path.Combine(_rt.ConfigRoot, "updates"))
            .ConfigureAwait(false);
        return new UpdateOutcome(result.HasUpdate, result.Current, result.Latest, result.Folder, result.Message);
    }

    public string? DeleteBuiltIn(out string message)
    {
        var ok = _rt.LocalModels.DeleteBuiltIn(out message);
        return ok ? null : message;
    }

    public (string Model, string Url, bool Configured) CloudSettings()
    {
        var cloud = _rt.CloudModels;
        return (cloud.Model, cloud.BaseUrl, cloud.IsConfigured);
    }

    /// <summary>12-14 review, after the push: as the cloud key's line, the mail page says "stored encrypted" only when it can be.</summary>
    public string EmailSecretNote()
    {
        // 12-14 review: a saved password this computer cannot read (sealed elsewhere, or the file is broken) is said first
        var mail = _rt.EmailAccounts;
        if (mail.Accounts.Any(a => mail.SecretUnreadable(a.Address)))
            return CogniCustos.Ui.Localization.Localizer.Get("Settings.Email.Secret.Unreadable");
        return CogniCustos.Ui.Localization.Localizer.Get(SecretBox.Seal("probe") is null ? "Settings.Email.Secret.NotKept" : "Settings.Email.Secret.Note");
    }

    /// <summary>Design 39, Z2: the line under the API key.</summary>
    public string CloudKeyNote()
    {
        var cloud = _rt.CloudModels;
        if (cloud.KeyUnreadable) return CogniCustos.Ui.Localization.Localizer.Get("Settings.Model.Api.Unreadable");
        if (string.IsNullOrWhiteSpace(cloud.Settings.CloudApiKey)) return string.Empty;
        // R6: no way to seal here (no protector, or it fails): the key lives only until the app closes
        return CogniCustos.Ui.Localization.Localizer.Get(SecretBox.Seal("probe") is null ? "Settings.Model.Api.NotKept" : "Settings.Model.Api.Note");
    }

    public string? SaveCloud(string model, string url, string apiKey)
    {
        // 12-11 review: a key this computer cannot open, and only the dots sent back: nothing is registered, the key is asked for
        if (_rt.CloudModels.NeedsKeyAgain(url, apiKey)) return CogniCustos.Ui.Localization.Localizer.Get("Settings.Model.Api.EnterAgain");
        var (ok, message) = _rt.CloudModels.UseCloud(model, url, apiKey);
        return ok ? null : message;
    }

    // ---------- tasks (proposal UC06): the student writes them directly ----------

    private const int MaxTaskTitle = 200;

    public IReadOnlyList<TaskEntry> Tasks() =>
        _rt.Tasks.ListAsync().GetAwaiter().GetResult()
            .Select(t => new TaskEntry(t.Id.ToString(CultureInfo.InvariantCulture), t.Title, ParseDue(t.Due), t.Done, t.Level))
            .ToList();

    public string? AddTask(string title, DateTime? due) => TaskTitleProblem(title) ?? Try(() =>
    {
        _rt.Tasks.AddPlannedAsync(title.Trim(), DueText(due), "short", null).GetAwaiter().GetResult();
        return true;
    });

    /// <summary>The tasks page has a date picker only: a new date keeps the deadline's clock time (design 03, TM-7).</summary>
    public string? UpdateTask(string id, string title, DateTime? due, string level) =>
        TaskTitleProblem(title) ?? Try(() =>
        {
            var old = _rt.Tasks.ListAsync().GetAwaiter().GetResult().FirstOrDefault(t => t.Id == TaskId(id))?.Due;
            var text = TaskDue.WithDate(old, due is { } d ? DateOnly.FromDateTime(d) : null);
            return _rt.Tasks.UpdateAsync(TaskId(id), title.Trim(), text, level).GetAwaiter().GetResult();
        });

    public string? SetTaskDone(string id, bool done) =>
        Try(() => _rt.Tasks.SetDoneAsync(TaskId(id), done).GetAwaiter().GetResult());

    public string? DeleteTask(string id) => Try(() => _rt.Tasks.DeleteAsync(TaskId(id)).GetAwaiter().GetResult());

    private static int TaskId(string id) => int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : -1;

    private static string? DueText(DateTime? due) => due?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A due text as a date, with its clock time when it has one (the tasks page groups by the date part).</summary>
    private static DateTime? ParseDue(string? due) =>
        TaskDue.TryParse(due, out var day, out var time) ? day.ToDateTime(time ?? TimeOnly.MinValue) : null;

    private static string? TaskTitleProblem(string title) =>
        string.IsNullOrWhiteSpace(title) ? PromptLanguage.L("请写任务内容。", "Write what the task is.")
        : title.Trim().Length > MaxTaskTitle ? PromptLanguage.L($"任务内容最多 {MaxTaskTitle} 个字。", $"A task is at most {MaxTaskTitle} characters.")
        : null;

    private static string? Try(Func<bool> write)
    {
        try
        {
            return write() ? null : PromptLanguage.L("这条任务已经不存在了。", "This task no longer exists.");
        }
        catch (Exception ex)
        {
            return PromptLanguage.L("没能保存：", "Not saved: ") + ex.Message;
        }
    }

    public string? RemoveCloud()
    {
        var (ok, message) = _rt.CloudModels.ClearCloud();
        return ok ? null : message;
    }

    public (string Status, bool Available, bool Enabled) ThunderbirdMail()
    {
        var folders = _rt.MailFolders;
        var enabled = SettingsStore.Load(_rt.SettingsPath).UseThunderbird;
        if (folders.Count == 0) return (PromptLanguage.L("没有找到 Thunderbird 的邮件", "No Thunderbird mail found"), false, enabled);

        var biggest = Math.Round(folders[0].Bytes / 1024d / 1024d, 1);
        return (PromptLanguage.L($"{folders.Count} 个文件夹 · 最大 {biggest} MB", $"{folders.Count} folders · largest {biggest} MB"), true, enabled);
    }

    public bool SetUseThunderbird(bool enabled)
    {
        var settings = SettingsStore.Load(_rt.SettingsPath);
        SettingsStore.Save(_rt.SettingsPath, settings with { UseThunderbird = enabled });
        // switched on: its mailboxes are listed now; switched off: none of its files is looked at (design 11, R2)
        _rt.RescanMail();
        // design 11, R40: switched on for the first time, only the inboxes start ticked
        _thunderbirdFirstOn = enabled && !settings.UseThunderbird && _rt.MuteAllButInboxes();
        return true;
    }

    private bool _thunderbirdFirstOn;

    public bool TakeThunderbirdFirstOn()
    {
        var first = _thunderbirdFirstOn;
        _thunderbirdFirstOn = false;
        return first;
    }

    public void RescanMail() => _rt.RescanMail();

    public IReadOnlyList<MailFolderInfo> MailFolders() =>
        _rt.MailFolderViews()
            .Select(f => new MailFolderInfo(f.Account, f.Folder, f.Mailbox, f.Server, f.Megabytes, f.Enabled, f.Newest))
            .ToList();

    public bool SetMailFolderEnabled(string account, string folder, bool enabled) =>
        _rt.SetMailFolderEnabled(account, folder, enabled);

    public bool SetOnlyMailbox(string mailbox) => _rt.SetOnlyMailbox(mailbox);

    public string FetchNow()
    {
        var result = _rt.Poller.RunAsync(DateTime.Today).GetAwaiter().GetResult();
        return result.Summary;
    }

    /// <summary>The drawer's web tile: read the pages now, proposals land in 待确认.</summary>
    public string FetchWebNow()
    {
        var result = _rt.RunWebFetchAsync().GetAwaiter().GetResult();
        return result is null
            ? PromptLanguage.L("没有可读的网页：先在设置里添加网址并允许那个域名。", "No page to read: add an address in Settings and allow its domain first.")
            : result.Summary;
    }

    public IReadOnlyList<EmailAccountInfo> EmailAccounts() =>
        _rt.EmailAccounts.Accounts
            .Select(a => new EmailAccountInfo(a.Address, a.ImapHost, a.ImapPort, a.LookbackDays, a.UnreadOnly,
                _rt.EmailAccounts.SecretUnreadable(a.Address)))
            .ToList();

    public string? AddEmailAccount(string address, string host, int port, string secret, int lookbackDays,
        bool unreadOnly)
    {
        var (ok, message) = _rt.EmailAccounts.Add(address, host, port, secret, lookbackDays, unreadOnly);
        return ok ? null : message;
    }

    /// <summary>12-14 review of the post-push fixes: the note about the password reaches the settings page.</summary>
    public (string? Failure, string? Note) AddEmailAccountWithNote(string address, string host, int port, string secret,
        int lookbackDays, bool unreadOnly)
    {
        var (ok, message, note) = _rt.EmailAccounts.AddAccount(address, host, port, secret, lookbackDays, unreadOnly);
        return ok ? (null, note) : (message, null);
    }

    public bool RemoveEmailAccount(string address) => _rt.EmailAccounts.Remove(address);

    public (bool Ok, string Message) TestEmailAccount(string address)
    {
        var account = _rt.EmailAccounts.Accounts.FirstOrDefault(a => a.Address == address);
        return account is null
            ? (false, PromptLanguage.L("没有这个账号", "No such account"))
            : _rt.EmailAccounts.TestAsync(account).GetAwaiter().GetResult();
    }

    public string ImportEmailAccounts() => _rt.EmailAccounts.ImportFromThunderbird().Message;

    public string? AddWebSource(string url)
    {
        var (ok, message) = _rt.WebSources.Add(url);
        return ok ? null : message;
    }

    public bool RemoveWebSource(string url) => _rt.WebSources.Remove(url);

    public bool GpuEnabled() => _rt.LocalModels.UseGpu;

    public string GpuDevice() => CogniCustos.Adapters.LlamaModelProvider.LastDevice ?? string.Empty;

    public bool GpuPreparing() => CogniCustos.Adapters.LlamaModelProvider.GpuPreparing;

    public string? SetGpu(bool enabled)
    {
        _rt.LocalModels.UseGpu = enabled;
        return null;
    }

    public string? SwitchToBuiltIn()
    {
        var (ok, message) = _rt.SwitchToBuiltIn();
        return ok ? null : message;
    }

    public async Task<string?> AskAsync(string instruction)
    {
        var answer = await _rt.ChatAsync(instruction);
        return string.IsNullOrWhiteSpace(answer) ? null : answer.Trim();
    }

    /// <summary>
    /// The whole answer, its notes apart. Until 11-29 this source returned only the first line of
    /// the answer, cut at 120 characters (from the first sample, where the answer went to one status
    /// line), so a note placed in front of an answer hid the answer itself.
    /// </summary>
    /// <summary>Design 23, R19: the translate button under an answer; the note above it becomes T5.</summary>
    public async Task<AnswerTranslation?> TranslateAnswerAsync(string answer, string to, string? model) =>
        await _rt.TranslateAnswerAsync(answer, to, model).ConfigureAwait(false) is { } text
            ? new AnswerTranslation(text, CogniCustosRuntime.TranslatedNote())
            : null;

    /// <summary>[C09] Design 22, R20: the runtime's chip for the panel.</summary>
    private static ReplyChip? ChipOf(ChatReply reply) => reply.Chip is { } c ? new ReplyChip(c.Label, c.Id) : null;

    /// <summary>Design 41, R7: the names of things on the screen in the program's sentences are the interface's own words.</summary>
    static RuntimeShellDataSource() => InterfaceNames.Lookup ??= CogniCustos.Ui.Localization.Localizer.Get;

    /// <summary>Design 40, 10.2-4: the cursor entered an ask box; the runtime warms the built-in model's frame prefix in the background.</summary>
    public void WarmUpAsk() => _ = Task.Run(() => _rt.WarmUpFrameAsync());

    /// <summary>[C09] Design 22, R20: the chip pressed goes to the runtime's button path (ChatChoiceAsync, no model).</summary>
    public async Task<AssistantReply?> PressChipAsync(string actionId, string label)
    {
        var reply = await _rt.ChatChoiceAsync(actionId, label);
        if (string.IsNullOrWhiteSpace(reply.Answer) && reply.Notes.Count == 0) return null;
        return new AssistantReply(reply.Answer.Trim(), reply.Notes) { ClashLine = reply.ClashLine, Cards = reply.Cards, ChoiceIds = ChoiceIdsOf(reply), Route = RouteOf(reply.Route), Choices = reply.Choices, Chip = ChipOf(reply) };
    }

    public async Task<AssistantReply?> AskReplyAsync(string instruction)
    {
        var reply = await _rt.ChatReplyAsync(instruction);
        // a study plan: the program's own sentence and note (the same words as the AI notes' record), the picture
        // when there is one, and the offer to plan when a view or cancel found no draft
        if (reply.StudyPlan is { } answer)
        {
            var plan = answer.Outcome == PlanOutcome.Status && answer.ProposalId is null ? null : SnapshotOf(answer);
            return new AssistantReply(reply.Answer.Trim(), reply.Notes, plan, answer.OfferPlan) { ClashLine = reply.ClashLine, Cards = reply.Cards, ChoiceIds = ChoiceIdsOf(reply), Route = RouteOf(reply.Route), Sources = SourcesOf(reply), Unconfirmed = UnconfirmedOf(reply), Choices = reply.Choices, TranslateTo = reply.TranslateTo, AnsweredBy = reply.ServedBy, Chip = ChipOf(reply) };
        }

        if (string.IsNullOrWhiteSpace(reply.Answer) && reply.Notes.Count == 0 && reply.Chip is null) return null;
        return new AssistantReply(reply.Answer.Trim(), reply.Notes) { ClashLine = reply.ClashLine, Cards = reply.Cards, ChoiceIds = ChoiceIdsOf(reply), Route = RouteOf(reply.Route), Sources = SourcesOf(reply), Unconfirmed = UnconfirmedOf(reply), Choices = reply.Choices, Open = reply.Open, TranslateTo = reply.TranslateTo, AnsweredBy = reply.ServedBy, Chip = ChipOf(reply) };
    }

    // ---------- helpers ----------

    // design 25, S9 (C11): R10, 24-hour clock and "–" (was "12/18 7pm – 8pm")
    private static string FormatWhen(string date, string start, string end) =>
        DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? WhenText.Block(parsed, start, end)
            : $"{date} {start}–{end}";

    /// <summary>"From x · File y" → ("From x", "File y").</summary>
    private static (string? Source, string? File) SplitSummary(string summary)
    {
        var parts = summary.Split('·', 2, StringSplitOptions.TrimEntries);
        var source = parts.Length > 0 && parts[0].Length > 0 ? parts[0] : null;
        var file = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null;
        return (source, file);
    }

    private void LoadNotes()
    {
        _notes.Clear();
        // the stored text itself: a "## " line in a note would cut the exported SANDBOX.md apart
        var text = Store is { } store
            ? store.Latest("notes")?.Text ?? string.Empty
            : _rt.Sandbox.ReadAsync("notes").GetAwaiter().GetResult();
        foreach (var paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (paragraph.Length > 0) _notes.Add(paragraph);
        }

    }

    /// <summary>
    /// First run of a new data folder: give the window something to look at and to decide on, marked
    /// as examples. Once only: what the student deletes or decides does not come back next start,
    /// and a folder that is already in use gets nothing.
    /// </summary>
    private void SeedOnce()
    {
        var marker = Path.Combine(_rt.Root, "state", "sample-seeded");
        if (File.Exists(marker)) return;

        var inUse = _rt.Tasks.ListAsync().GetAwaiter().GetResult().Count > 0
                    || _rt.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().Count > 0
                    || _rt.Gate.All().Count > 0;
        if (!inUse) SeedSamples();

        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, DateTime.Now.ToString("O", CultureInfo.InvariantCulture));
    }

    private void SeedSamples()
    {
        // design 39, Z4: the seven sentences from the language files (the window) or the same pairs in SampleTexts (no window);
        // made once in the language of the first start, and never changed when the language is switched later (R2)
        var zh = PromptLanguage.Code != "en";
        string T(string key) => SampleTexts.Get(key, zh);
        string Title(string key) => SampleTexts.Title(key, zh);
        _rt.Tasks.AddPlannedAsync(Title("Sample.Task.Review"),
            DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), "short", null).GetAwaiter().GetResult();
        _rt.Tasks.AddPlannedAsync(Title("Sample.Task.Outline"),
            DateTime.Today.AddDays(3).ToString("yyyy-MM-dd"), "mid", null).GetAwaiter().GetResult();

        _rt.Schedule.AddAsync(DateTime.Today.AddDays(5).ToString("yyyy-MM-dd"), "15:00", "17:00",
            Title("Sample.Event.Test"), null).GetAwaiter().GetResult();

        // The card is a different event from the test above. With the test's own title a day later it looked like
        // the same test on two days, and confirming it put a second copy on the calendar (real-window walk-through
        // of 12-07). The meeting follows the outline task, so the samples still tell one story.
        var meeting = Title("Sample.Card.Meeting");
        var payload = JsonSerializer.Serialize(new
        {
            date = DateTime.Today.AddDays(6).ToString("yyyy-MM-dd"),
            start = "14:00",
            end = "16:00",
            title = meeting,
            place = T("Sample.Card.Place"),
        });
        // the "Sample:" in the title stays on the calendar entry if the student confirms it
        _rt.Gate.ProposeSet(meeting,
            T("Sample.Card.Note"),
            [new Change(PlannerTools.TargetScheduleAdd, payload)]);
    }

    // ---------- advanced settings: what the app really sends ----------

    /// <summary>
    /// The advanced panel's data: every prompt from the catalogue (the same objects the call
    /// sites render, so the panel cannot drift from what runs), then the parameters that are
    /// actually in play in this session. P0 reports them; it does not edit them.
    /// </summary>
    public AdvancedSnapshot AdvancedSnapshot()
    {
        var items = new List<AdvancedItemData>();

        foreach (var spec in PromptCatalog.All)
        {
            var rows = spec.Segments
                .Select(segment => new AdvancedRowData(
                    segment.LabelKey,
                    string.Empty,
                    PromptCatalog.SegmentText(spec.Key, segment.Id),   // what is in force now
                    segment.Kind == PromptSegmentKind.Locked,
                    spec.Key,
                    segment.Id,
                    PromptCatalog.IsOverridden(spec.Key, segment.Id)))
                .ToList();

            // the response-language rule is appended at render time; showing it here means nobody
            // has to guess why the model answers in one language rather than the other
            if (spec.WantsLanguage)
            {
                rows.Add(new AdvancedRowData("Prompt.Language.Label", string.Empty,
                    PromptLanguage.Directive(), true));
            }

            items.Add(new AdvancedItemData(
                spec.GroupKey, spec.TitleKey, spec.PurposeKey, spec.CallSite, rows,
                CanTry: spec.Key != PromptKeys.ProviderChatTemplate));
        }

        var llama = _rt.Models.All.OfType<CogniCustos.Adapters.LlamaModelProvider>().FirstOrDefault();
        var ollama = _rt.Models.All.OfType<CogniCustos.Adapters.OllamaModelProvider>().FirstOrDefault();
        var cloud = _rt.Models.All.OfType<CogniCustos.Adapters.OpenAiCompatibleProvider>().FirstOrDefault();
        var vision = _vision as CogniCustos.Adapters.OllamaVisionModel;

        items.Add(new AdvancedItemData("parameter", "Advanced.Llama.Title", "Advanced.Llama.Purpose",
            "CogniCustos.Adapters.LlamaModelProvider",
            [
                Row("contextSize", llama?.ContextSize.ToString() ?? "2048",
                    llama is null ? PromptLanguage.L("工厂默认，本会话未加载", "factory default, not loaded in this run") : PromptLanguage.L("当前实例", "this instance")),
                Row("maxTokens", CogniCustos.Adapters.LlamaModelProvider.MaxTokens.ToString(), PromptLanguage.L("常量", "constant")),
                Row("backend", llama?.Backend ?? "cpu", llama is null ? PromptLanguage.L("未加载", "not loaded") : PromptLanguage.L("当前实例", "this instance")),
            ]));

        items.Add(new AdvancedItemData("parameter", "Advanced.Ollama.Title", "Advanced.Ollama.Purpose",
            "CogniCustos.Adapters.OllamaModelProvider",
            [
                Row("model", ollama is null ? _rt.LocalModels.OllamaModel : ollama.Id.Replace("ollama:", ""),
                    ollama is null ? PromptLanguage.L("设置页默认", "Settings default") : PromptLanguage.L("当前实例", "this instance")),
                Row("temperature", (ollama?.Temperature ?? 0.2).ToString("0.0#"), PromptLanguage.L("当前实例", "this instance")),
                Row("num_predict", (ollama?.NumPredict ?? 700).ToString(), PromptLanguage.L("当前实例", "this instance")),
            ]));

        items.Add(new AdvancedItemData("parameter", "Advanced.Vision.Title", "Advanced.Vision.Purpose",
            "CogniCustos.Adapters.OllamaVisionModel",
            [
                Row("model", vision?.Model ?? AppRuntime.VisionModel, vision is null ? PromptLanguage.L("默认", "default") : PromptLanguage.L("当前实例", "this instance")),
                Row("temperature", (vision?.Temperature ?? 0.1).ToString("0.0#"), PromptLanguage.L("当前实例", "this instance")),
                Row("num_predict", (vision?.NumPredict ?? 500).ToString(), PromptLanguage.L("当前实例", "this instance")),
            ]));

        items.Add(new AdvancedItemData("parameter", "Advanced.Cloud.Title", "Advanced.Cloud.Purpose",
            "CogniCustos.Adapters.OpenAiCompatibleProvider",
            [
                Row("model", cloud is null ? PromptLanguage.L("未配置", "not set up") : cloud.Id.Replace("cloud:", ""),
                    cloud is null ? PromptLanguage.L("设置页未填", "not filled in Settings") : PromptLanguage.L("当前实例", "this instance")),
                Row("temperature", (cloud?.Temperature ?? 0.2).ToString("0.0#"), PromptLanguage.L("当前实例", "this instance")),
                Row("max_tokens", PromptLanguage.L("未发送", "not sent"), PromptLanguage.L("由服务端决定", "decided by the server")),
            ]));

        items.Add(new AdvancedItemData("constant", "Advanced.Constants.Title", "Advanced.Constants.Purpose",
            "Judge / DocLecture / RawStore / SensitiveContentChecker / CogniCustosRuntime",
            [
                Row("Judge.MaxCandidates", ModelJudge.MaxCandidates.ToString(), PromptLanguage.L("常量", "constant")),
                Row("Judge.MaxSummaryChars", ModelJudge.MaxSummaryChars.ToString(), PromptLanguage.L("常量", "constant")),
                Row("DocLecture.OutlineCharsPerPage", DocLecture.OutlineCharsPerPage.ToString(), PromptLanguage.L("常量", "constant")),
                Row("DocLecture.OutlineTotalBudget", DocLecture.OutlineTotalBudget.ToString(), PromptLanguage.L("常量", "constant")),
                Row("DocLecture.AskCharsPerPage", DocLecture.AskCharsPerPage.ToString(), PromptLanguage.L("常量", "constant")),
                Row("RawStore.SummaryChars", SqliteRawStore.SummaryChars.ToString(), PromptLanguage.L("常量", "constant")),
                Row("SensitiveContentChecker.MaxCheckedChars", SensitiveContentChecker.MaxCheckedChars.ToString(), PromptLanguage.L("常量", "constant")),
                Row("CogniCustosRuntime.MaxToolSteps", CogniCustosRuntime.MaxToolSteps.ToString(), PromptLanguage.L("常量", "constant")),
            ]));

        return new AdvancedSnapshot(items);
    }

    private static AdvancedRowData Row(string name, string value, string source) =>
        new(null, name, value + "（" + source + "）", false);

    // ---------- advanced settings: editing (P1) ----------

    public PromptEditResult SavePromptOverride(string promptKey, string segmentId, string text)
    {
        var failure = PromptCatalog.SaveOverride(promptKey, segmentId, text);
        return new PromptEditResult(failure,
            PromptCatalog.SegmentText(promptKey, segmentId),
            PromptCatalog.IsOverridden(promptKey, segmentId));
    }

    public PromptEditResult ResetPromptOverride(string promptKey, string segmentId)
    {
        var failure = PromptCatalog.ResetOverride(promptKey, segmentId);
        return new PromptEditResult(failure,
            PromptCatalog.SegmentText(promptKey, segmentId),
            PromptCatalog.IsOverridden(promptKey, segmentId));
    }

    /// <summary>
    /// Send one real request with the prompt as it stands. This is the only way to answer "did my
    /// edit help?" without guessing: it shows the exact text sent and the exact reply, timed.
    /// </summary>
    /// <summary>
    /// Test the endpoint described by the form. The key may be blank when one is already stored,
    /// so a saved key does not have to be retyped to test a changed URL or model.
    /// </summary>
    /// <summary>The UI language decides the language the model answers in.</summary>
    public void LanguageChanged(string culture)
    {
        PromptCatalog.ConfigureLanguage(culture);

        // remembering it is what makes the choice survive a restart
        var settings = SettingsStore.Load(_rt.SettingsPath);
        if (!string.Equals(settings.UiLanguage, culture, StringComparison.OrdinalIgnoreCase))
            SettingsStore.Save(_rt.SettingsPath, settings with { UiLanguage = culture });
    }

    // ---------- web reading ----------

    public IReadOnlyList<string> WebSources() => _rt.WebSources.Urls;

    public IReadOnlyList<string> WebAllowedDomains() => _rt.WebSources.AllowedDomains;

    public string? AllowWebDomain(string domain)
    {
        var (ok, message) = _rt.WebSources.Allow(domain);
        return ok ? null : message;
    }

    public string? RevokeWebDomain(string domain)
    {
        var (ok, message) = _rt.WebSources.Revoke(domain);
        return ok ? null : message;
    }

    /// <summary>Store a session cookie for one approved domain (memory only, never written).</summary>
    public string? SetWebCookie(string host, string cookieHeader)
    {
        if (!_rt.WebSources.IsAllowed("https://" + host + "/"))
            return PromptLanguage.L("请先允许这个域名，再设置它的 Cookie。", "Allow this domain first, then set its cookie.");

        var (ok, message) = _rt.WebCookies.Set(host, cookieHeader);
        return ok ? null : message;
    }

    public string? ClearWebCookie(string host)
    {
        _rt.WebCookies.Clear(host);
        return null;
    }

    public bool WebCookieSet(string host) => _rt.WebCookies.Has(host);

    // the school portal (address, sign-in kept between runs, read, download, record) is in
    // RuntimeShellDataSource.Portal.cs

    /// <summary>Read one page now and report the verdict in one line.</summary>
    public async Task<string> ReadWebOnceAsync(string url)
    {
        var reader = new WebReader(
            new HttpWebFetcher(),
            () => _rt.WebSources.AllowedDomains,
            host => _rt.WebCookies.TryGet(host, out var header) ? header : null,
            () => _rt.Portal?.Log); // design 39, Z1
        var page = await reader.ReadAsync(url).ConfigureAwait(false);

        return page.Verdict switch
        {
            WebVerdict.Read => PromptLanguage.L($"读到 {page.Text.Length} 字 · {page.Title}", $"{page.Text.Length} characters read · {page.Title}"),
            WebVerdict.NotAllowed => page.Detail,
            WebVerdict.NeedsLogin => PromptLanguage.L("需要登录：", "Needs a login: ") + page.Detail,
            WebVerdict.NotHtml => page.Detail,
            WebVerdict.NoText => page.Detail,
            _ => page.Detail,
        };
    }

    // ---------- microphone ----------

    /// <summary>
    /// The system recogniser is the default; the local ASR model is the switch that becomes
    /// available once a model is actually installed.
    /// </summary>
    // design 29, R19: the runtime's one VoiceInput (the settings row uses the same)
    private VoiceInput Voice => SpeechSetup.For(_rt);

    public VoiceInfo SpeechStatus()
    {
        var status = SpeechSetup.Status(Voice);
        return new VoiceInfo(status.Available, status.Engine, status.Detail);
    }

    public async Task<VoiceResult> ListenAsync(CancellationToken ct = default)
    {
        var culture = CogniCustos.Ui.Localization.Localizer.Current;
        var result = await Voice.ListenAsync(culture, TimeSpan.FromSeconds(CogniCustos.Ui.ViewModels.ShellViewModel.ListenSeconds), ct).ConfigureAwait(false);
        return new VoiceResult(result.Ok, result.Text, result.Error, result.ElapsedMs, result.Engine);
    }

    public async Task<VoiceDictation> DictateAsync(Action<string> phrase, CancellationToken ct = default)
    {
        var culture = CogniCustos.Ui.Localization.Localizer.Current;
        // the phrases come from the recogniser's thread: hand them to the UI thread
        var result = await Voice.DictateAsync(culture, DictationLimits.Default,
            text => Avalonia.Threading.Dispatcher.UIThread.Post(() => phrase(text)), ct).ConfigureAwait(false);
        return new VoiceDictation((VoiceEnd)(int)result.End, result.Error);
    }

    public string? UseModelSpeech(bool useModel) => Voice.UseModel(useModel);

    public string SpeechLanguage() => SpeechLanguages.Of(SettingsStore.Load(_rt.SettingsPath).SpeechLanguage);

    public void SetSpeechLanguage(string language) => SpeechSetup.SetLanguage(_rt, language);

    /// <summary>
    /// Design 29, R15: the prompt's words in order: ① the reader's title and the page's terms, ② course codes (at most
    /// 4), ③ the newest 3 knowledge base documents, ④ words of the interface.
    /// </summary>
    public void SetVoiceTerms(string? documentTitle, string? pageText)
    {
        var terms = new List<string>();
        if (!string.IsNullOrWhiteSpace(documentTitle)) terms.Add(Path.GetFileNameWithoutExtension(documentTitle));
        if (!string.IsNullOrWhiteSpace(pageText)) terms.AddRange(SpeechPrompt.PageTerms(pageText));
        var settings = SettingsStore.Load(_rt.SettingsPath);
        if (settings.PortalCourseNames is { } courses) terms.AddRange(courses.Keys.Take(4));
        try
        {
            terms.AddRange(KnowledgeDocuments().Take(3).Select(d => Path.GetFileNameWithoutExtension(d.Name)));
        }
        catch (Exception)
        {
            // no knowledge base yet
        }

        terms.AddRange(new[] { "Reader.Title", "Voice.Term.Select", "Reader.Ask", "Nav.Knowledge", "Search.Kind.Calendar", "Nav.Inbox" }
            .Select(CogniCustos.Ui.Localization.Localizer.Get).Where(t => t.Length > 0 && !t.StartsWith('[')));
        Voice.Configure(SpeechSetup.Options(_rt, terms));
    }

    public async Task<CogniCustos.Ui.ViewModels.CloudTestResult> TestCloudAsync(string model, string url, string apiKey)
    {
        model = (model ?? string.Empty).Trim();
        url = (url ?? string.Empty).Trim();
        apiKey = (apiKey ?? string.Empty).Trim();

        if (model.Length == 0) return new CogniCustos.Ui.ViewModels.CloudTestResult(false, PromptLanguage.L("请先填写模型名称。", "Fill in the model name first."), 0);
        if (url.Length == 0) return new CogniCustos.Ui.ViewModels.CloudTestResult(false, PromptLanguage.L("请先填写接口地址。", "Fill in the endpoint address first."), 0);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return new CogniCustos.Ui.ViewModels.CloudTestResult(false, PromptLanguage.L("接口地址必须是 http(s) 的绝对地址。", "The endpoint address must be an absolute http(s) address."), 0);

        var (keyOk, key, keyProblem) = _rt.CloudModels.ResolveKey(url, apiKey);
        if (!keyOk) return new CogniCustos.Ui.ViewModels.CloudTestResult(false, keyProblem, 0);
        apiKey = key;

        var provider = new CogniCustos.Adapters.OpenAiCompatibleProvider(url, model, apiKey);
        var result = await provider.TestAsync().ConfigureAwait(false);
        return new CogniCustos.Ui.ViewModels.CloudTestResult(result.Ok, result.Message, result.ElapsedMs);
    }
    public async Task<PromptTryResult> TryPromptAsync(string promptKey)
    {
        var variables = new Dictionary<string, string>
        {
            ["tools"] = _rt.Tools.DescribeForPrompt(),
            ["today"] = CogniCustosRuntime.TodayForPrompt(),
            ["system"] = "(system)",
            ["user"] = "(user)",
        };

        string prompt;
        try
        {
            prompt = PromptCatalog.Render(promptKey, variables);
        }
        catch (Exception ex)
        {
            return new PromptTryResult(false, string.Empty, string.Empty, 0, ex.Message);
        }

        var provider = _rt.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        if (provider is StandbyModelProvider)
            return new PromptTryResult(false, prompt, string.Empty, 0,
                PromptLanguage.L("当前没有可用的推理模型；先在设置页配置一个模型再试跑。", "No reasoning model is available; set one up in Settings, then try again."));

        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var reply = await provider
                .CompleteAsync(prompt, PromptLanguage.L("试跑：请只回复一句话，说明你已经理解这条提示词。", "Trial run: reply with one sentence saying that you understood this prompt."))
                .ConfigureAwait(false);
            return new PromptTryResult(true, prompt, reply.Trim(), clock.ElapsedMilliseconds, string.Empty);
        }
        catch (Exception ex)
        {
            return new PromptTryResult(false, prompt, string.Empty, clock.ElapsedMilliseconds, ex.Message);
        }
    }
}
