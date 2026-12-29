namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Where the shell gets its content and where its actions go. The default
/// implementation is the demo data used by the tests and the screenshots; the
/// runnable sample passes one backed by CogniCustosRuntime.
/// </summary>
/// <summary>One email account as the settings page sees it (address, server, scope).</summary>
/// <summary>Design 39, Z3: the read texts still stored: mail and web pages.</summary>
/// <param name="Files">Design 55, R29: the files from mail that go with the text, each content once, and their size.</param>
/// <param name="FilesKept">R29: the files from mail that stay because they are in the knowledge base (M19).</param>
/// <param name="Copies">12-19 (pending line 1565): copies of the data from before an upgrade; they hold what was read by then and go with it.</param>
public sealed record ReadTextInfo(int Mails, int Pages, int Files = 0, long FileBytes = 0, int FilesKept = 0, int Copies = 0)
{
    public int Total => Mails + Pages + Files;

    /// <summary>Something would be deleted: a text, a file, or a copy that still holds texts cleared or deleted since.</summary>
    public bool Any => Total > 0 || Copies > 0;
}

/// <summary>Design 39, Z3: what a clear did (Busy: a read was running and nothing was done).</summary>
/// <param name="Copies">The copies from before an upgrade that went too; <paramref name="CopiesLeft"/>: those that could not (a file in use).</param>
public sealed record ReadTextClearResult(bool Ok, bool Busy, int Mails, int Pages, int Files = 0, long FileBytes = 0, int FilesKept = 0,
    int Left = 0, int Copies = 0, int CopiesLeft = 0);

/// <param name="SecretUnreadable">Design 39, Z2 (R5): a password is saved for this account but cannot be opened on this computer.</param>
public sealed record EmailAccountInfo(string Address, string Host, int Port, int LookbackDays, bool UnreadOnly,
    bool SecretUnreadable = false)
{
    /// <summary>Design 44, R10: a Microsoft account from before; it takes no app password and is not tried.</summary>
    public bool Microsoft { get; init; }

    /// <summary>Design 44, R3: the server refused the password today; the daily read does not try it again before tomorrow.</summary>
    public bool SignInFailed { get; init; }
}

/// <summary>Design 44, R10: a mail provider to pick instead of typing its server.</summary>
/// <param name="Domain">Addresses ending in this are its own.</param>
public sealed record MailProviderInfo(string Name, string Host, int Port, string Domain);

/// <summary>Design 44, R12: what signing in to an account came to: None with the mails in the inbox, or why not (4.3).</summary>
public sealed record MailAccountTest(MailProblem Problem, int Count = 0);

/// <summary>One mailbox folder as the settings page shows it.</summary>
public sealed record MailFolderInfo(string Account, string Folder, string Mailbox, string Server,
    double Megabytes, bool Enabled, string Newest = "");

/// <summary>One entry of the local model picker.</summary>
/// <param name="Installed">The model in use (the row with the tick).</param>
/// <param name="LicenceNote">Design 39, Z7 R6: set only when the model's licence differs from the built-in model's.</param>
/// <param name="OnDisk">Design 39, Z13c R2: the file is already on this computer, so choosing it only switches.</param>
/// <param name="SizeGb">The download size the confirmation names (Z13c R1).</param>
public sealed record LocalModelOption(string Id, string Title, string Detail, bool Recommended, bool Installed, string LicenceNote = "",
    bool OnDisk = false, double SizeGb = 0)
{
    public bool HasLicenceNote => LicenceNote.Length > 0;
}

/// <summary>How an update check or download ended (the same names as CogniCustos.Core.UpdateState; a check compares the two).</summary>
public enum UpdateStep
{
    UpToDate, Newer, Ready, NoPackage, Offline, TooMany, NoAnswer, NoSpace, Damaged, CannotWrite, Cancelled,
}

/// <summary>What an update check or download produced. The page words it, so the line follows the interface language.</summary>
/// <param name="Latest">The newer version, empty when there is none or it is not known.</param>
/// <param name="Mb">The package's size.</param>
/// <param name="Program">The new version's program file, once it is there.</param>
public sealed record UpdateOutcome(UpdateStep Step, string Latest = "", long Mb = 0, string? Program = null, long NeedMb = 0, long FreeMb = 0);

/// <summary>
/// An assistant answer and the notes that go with it but are not part of it. A request for a
/// study plan is answered with the drafted <paramref name="Plan"/>: the panel then writes the
/// answer itself and shows the small week with "view plan".
/// </summary>
/// <summary>
/// An answer for the assistant panel and the notes shown above it. <paramref name="Plan"/>: the program answered a
/// study-plan request with this picture; <paramref name="OfferPlan"/>: a view or cancel found no draft, so the
/// answer offers 「排学习计划」.
/// </summary>
public sealed record AssistantReply(string Answer, IReadOnlyList<string> Notes, StudyPlanSnapshot? Plan = null, bool OfferPlan = false)
{
    /// <summary>Who really answered (design 04, T5); null: no stamp (a failed call).</summary>
    public AnswerStamp? Stamp { get; init; }

    /// <summary>How the request was sorted and what was done (design 05, L1); null: the stamp alone.</summary>
    public AnswerRoute? Route { get; init; }

    /// <summary>Design 61: the files from mail shown under the answer, by mail; null for none.</summary>
    public IReadOnlyList<MailFileGroupInfo>? MailFiles { get; init; }

    /// <summary>Design 61, R3 (T133): materials of the same name in the knowledge base, each with its own 打开 into Close reading.</summary>
    public IReadOnlyList<AnswerSourceInfo>? MailFileMaterials { get; init; }

    /// <summary>The card a picture turn staged (design 07); the answer then offers 「去待确认」.</summary>
    public string? PendingReference { get; init; }

    /// <summary>The one of <see cref="Notes"/> that says the cards are not written yet; it goes once every card is decided. Null for none.</summary>
    public string? WaitingNote { get; init; }

    /// <summary>User test 12-06 (#19): buttons under the answer; pressing one sends its label as the student's next message.</summary>
    public IReadOnlyList<string>? Choices { get; init; }

    /// <summary>C13: a page this answer opens ("cal:day:2026-12-11": the calendar on that day); null for none.</summary>
    public string? Open { get; init; }

    /// <summary>The materials and pages this answer used (design 06, F3), shown as tags under it.</summary>
    public IReadOnlyList<AnswerSourceInfo> Sources { get; init; } = [];

    /// <summary>Design 06, F6: unconfirmed material the answer mentioned, each with a "查看" chip.</summary>
    public IReadOnlyList<UnconfirmedMaterialInfo> Unconfirmed { get; init; } = [];

    /// <summary>Design 23, R19: the answer stayed in the wrong language: "zh" or "en" puts a translate button under it.</summary>
    public string? TranslateTo { get; init; }

    /// <summary>The model that wrote the answer (its id), so a translation is asked of the same one; null: the reasoning model.</summary>
    public string? AnsweredBy { get; init; }

    /// <summary>Design 31, R12 (ruling 2): what the cards of this turn overlap, one line under the answer, not part of it; null: nothing.</summary>
    public string? ClashLine { get; init; }

    /// <summary>[C09] Design 22, R20: the small chip under the answer (the date and the start); pressing it calls PressChipAsync.</summary>
    public ReplyChip? Chip { get; init; }

    /// <summary>
    /// [C12] Design 22, 4.1: the proposals this answer put under To confirm that each write one calendar entry, in the order they were
    /// put there; the panel draws a card for each (at most five) and asks each card's state by its id. Null: none.
    /// </summary>
    public IReadOnlyList<string>? Cards { get; init; }

    /// <summary>
    /// [C12] Design 40, 3-2: the action id of each of <see cref="Choices"/> (same order), null for a button that has none. With one card
    /// the panel leaves out the buttons whose id ends ":ok" or ":drop" (the card has them). Null: no ids known.
    /// </summary>
    public IReadOnlyList<string?>? ChoiceIds { get; init; }

    /// <summary>Design 32, R4: the saved answer and the saved question; null when the turn was not saved.</summary>
    public long? ConversationId { get; init; }
    public long? MessageId { get; init; }
    public long? QuestionId { get; init; }

    /// <summary>Design 32, R5: conversations are saved, but this turn could not be, and why; null otherwise.</summary>
    public string? NotSaved { get; init; }
}

/// <summary>[C09] Design 22, R20: a chip's label and its action id (chip:N).</summary>
public sealed record ReplyChip(string Label, string ActionId);

/// <summary>Design 23, R19: an answer translated, and the note that replaces the old ones above it (T5).</summary>
public sealed record AnswerTranslation(string Text, string Note);

public partial interface IShellDataSource
{
    (string Title, string Empty, IReadOnlyList<CardItem> Items) CalendarCard();

    // ---------- calendar: the user's own entries ----------
    // The user writes the main database directly (docs/PARTITION-MODEL.md, partition table);
    // only AI changes go through the approval gate. Defaults keep older sources compiling.

    /// <summary>Every entry whose date lies in [from, to], both inclusive.</summary>
    IReadOnlyList<CalendarEntry> CalendarEntries(DateTime from, DateTime to) => [];

    /// <summary>Add an entry. Null on success, else the reason it was refused. <paramref name="link"/>: design 26, R15; null or
    /// empty, no link.</summary>
    string? AddCalendarEntry(DateTime date, string start, string end, string title, string? link = null, string? place = null, string? category = null) =>
        CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Unsupported");

    /// <summary>Change an entry. Null on success, else the reason it was refused. <paramref name="link"/> (design 26, R15): null
    /// leaves the entry's link as it is, empty removes it.</summary>
    /// <remarks>The place and the type (design 48, 4-10 and 4-4 R9) go the same way.</remarks>
    string? UpdateCalendarEntry(string id, DateTime date, string start, string end, string title, string? link = null, string? place = null, string? category = null) =>
        CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Unsupported");

    /// <summary>Design 26, R19: open a class link in the default browser, after the window asked when it had to (R18). Null on
    /// success, else the reason (the window shows Link.OpenFailed). Tests and the sample start no program.</summary>
    string? OpenLink(string url) => CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Unsupported");

    /// <summary>Design 26, R18: "don't ask again for this site" was ticked; the whole host name, lower case, is kept.</summary>
    void TrustLinkHost(string host) { }

    /// <summary>Delete an entry. Null on success, else the reason it was refused.</summary>
    string? DeleteCalendarEntry(string id) =>
        CogniCustos.Ui.Localization.Localizer.Get("Calendar.Error.Unsupported");

    // ---------- tasks (proposal UC06): the student's own list, written directly ----------

    /// <summary>Every task, finished ones included.</summary>
    IReadOnlyList<TaskEntry> Tasks() => [];

    /// <summary>Add a task. Null on success, else the reason it was refused.</summary>
    string? AddTask(string title, DateTime? due) => CogniCustos.Ui.Localization.Localizer.Get("Tasks.Error.Unsupported");

    string? UpdateTask(string id, string title, DateTime? due, string level) =>
        CogniCustos.Ui.Localization.Localizer.Get("Tasks.Error.Unsupported");

    string? SetTaskDone(string id, bool done) => CogniCustos.Ui.Localization.Localizer.Get("Tasks.Error.Unsupported");

    string? DeleteTask(string id) => CogniCustos.Ui.Localization.Localizer.Get("Tasks.Error.Unsupported");

    (string Title, string Empty, IReadOnlyList<CardItem> Items) PendingCard();

    (string Title, string Empty, IReadOnlyList<CardItem> Items) NoteCard();

    /// <summary>
    /// The user confirmed an incoming item: it may now be applied for real.
    /// Returns null on success, or a message to show when the write was refused.
    /// </summary>
    string? IncomingConfirmed(CardItem item);

    /// <summary>Returns null on success, or a message to show when the decision was refused.</summary>
    string? IncomingIgnored(CardItem item);

    /// <summary>The student started a new conversation: earlier turns are not context any more.</summary>
    void NewConversation() { }

    /// <summary>The fields of a pending item the student may correct before confirming, or null when there are none.</summary>
    PendingDraft? PendingDraftOf(CardItem item) => null;

    /// <summary>Design 48, 4-4 R5: the entry a mail's notice is about, picked on its card by the choice's key. The card stays and holds that change. Null on success.</summary>
    string? PickMailChange(CardItem item, string key) => CogniCustos.Ui.Localization.Localizer.Get("Revise.Unsupported");

    /// <summary>Write the student's corrections into the proposal; it stays pending. Null on success.</summary>
    string? RevisePending(CardItem item, PendingDraft draft) => CogniCustos.Ui.Localization.Localizer.Get("Revise.Unsupported");

    /// <summary>
    /// [C12] Design 40, 3-3: where the proposal behind a card in the conversation stands now, asked by its id each time the card is
    /// drawn and each time To confirm is read again. This default can only tell whether To confirm still lists it.
    /// </summary>
    ChatCardState ChatCardStateOf(string reference) =>
        PendingCard().Items.Any(i => i.Ref == reference) ? ChatCardState.Waiting : ChatCardState.Gone;

    /// <summary>The user's rule of 12-24: a change the student asked for is written at once, so its card never stood under To confirm; it is drawn from this. Null for any other.</summary>
    ChatCardFacts? WrittenCardOf(string reference) => null;

    /// <summary>
    /// Keep a note of the today page: <paramref name="item"/> with its new text (its title is still the old one), or a new note
    /// when it is null. Null when it is stored; else the sentence that says why not, and nothing was changed.
    /// </summary>
    string? NoteEdited(CardItem? item, string text);

    /// <summary>Free-text question from the input box; the whole answer, notes first, as one text.</summary>
    Task<string?> AskAsync(string instruction);

    /// <summary>
    /// The same answer with its notes kept apart: which model answered when the first choice could
    /// not, unconfirmed material that looks relevant. The assistant panel shows the whole answer and
    /// the notes as a label beside it. A source that only answers <see cref="AskAsync"/> has no notes.
    /// </summary>
    /// <summary>Design 23, R19: the answer alone translated into "zh" or "en"; null when it failed (the original stays).</summary>
    Task<AnswerTranslation?> TranslateAnswerAsync(string answer, string to, string? model) => Task.FromResult<AnswerTranslation?>(null);

    /// <summary>Design 29: the saved speech language ("auto", "zh", "en", "ms").</summary>
    string SpeechLanguage() => "auto";

    /// <summary>Design 29: the speech language chosen in Settings; used from the next dictation.</summary>
    void SetSpeechLanguage(string language) { }

    /// <summary>Design 60, R5: Whisper small is downloaded. While it is not, Windows listens and a miss says where to get it.</summary>
    bool SpeechModelHere() => true;

    /// <summary>Design 29, R15 ①: the words for the next dictation's prompt: the reader's title and page (null elsewhere).</summary>
    void SetVoiceTerms(string? documentTitle, string? pageText) { }

    /// <summary>Design 47, 3-6: what dictation heard, with the known words that sound the same put right (狂选 → 框选).</summary>
    VoiceFix FixHeard(string heard) => new(heard, []);

    async Task<AssistantReply?> AskReplyAsync(string instruction)
    {
        var text = await AskAsync(instruction).ConfigureAwait(false);
        return text is null ? null : new AssistantReply(text, []);
    }

    /// <summary>The same question with its cloud wait reported and the switch to the local model wired (design 04, W4).</summary>
    Task<AssistantReply?> AskReplyAsync(string instruction, AskProgress progress) => AskReplyAsync(instruction);

    /// <summary>[C09] Design 22, R20: the chip under an answer pressed; the program answers (no model). Null: this source has none.</summary>
    Task<AssistantReply?> PressChipAsync(string actionId, string label) => Task.FromResult<AssistantReply?>(null);

    /// <summary>
    /// Design 40, 10.2-4: the cursor entered an ask box for the first time in this run; the source may get the local model ready for the
    /// first sentence in the background. Must return at once. Nothing by default.
    /// </summary>
    void WarmUpAsk() { }

    // ---------- which model each role uses (design 04, G8) ----------

    Task<IReadOnlyList<ModelRoleRow>> ModelRolesAsync(bool probe = true) => Task.FromResult<IReadOnlyList<ModelRoleRow>>([]);

    Task<string?> SetModelChoiceAsync(string role, string key) =>
        Task.FromResult<string?>(CogniCustos.Ui.Localization.Localizer.Get("Settings.Roles.Unsupported"));

    string? SetCloudEnabled(bool enabled) => CogniCustos.Ui.Localization.Localizer.Get("Settings.Roles.Unsupported");

    Task<ModelTestResult> TestModelRoleAsync(string role, bool cloudLine, CancellationToken ct = default) =>
        Task.FromResult(new ModelTestResult(false, 0, CogniCustos.Ui.Localization.Localizer.Get("Settings.Roles.Unsupported")));

    Task<string?> InstallRoleModelAsync(string role, string key, IProgress<double> progress, CancellationToken ct = default) =>
        Task.FromResult<string?>(CogniCustos.Ui.Localization.Localizer.Get("Settings.Roles.Unsupported"));

    /// <summary>The Ollama address Core really uses (the window used to say "fixed").</summary>
    string OllamaAddress() => "http://127.0.0.1:11434";

    /// <summary>What the settings page shows on the "Small local model" row.</summary>
    string LocalModelStatus();

    /// <summary>The local model that would answer now, for the badge in the assistant panel.</summary>
    string AnsweringModelName() => LocalModelStatus();

    /// <summary>
    /// Switch to the user's Ollama model. Returns null on success, or the reason it was
    /// refused. Choosing this path is expected to free the bundled model.
    /// </summary>
    string? EnableOllama(string model);

    /// <summary>Download the bundled model if missing. Null on success, else the reason.</summary>
    string? InstallBuiltIn(IProgress<double> progress);

    /// <summary>The models the local-model picker offers (empty when the host cannot download any).</summary>
    IReadOnlyList<LocalModelOption> LocalModelOptions() => [];

    /// <summary>The model id the picker should mark as "recommended for this machine".</summary>
    string? RecommendedLocalModelId() => null;

    /// <summary>Download one chosen model. Null on success, else the reason.</summary>
    /// <param name="ct">Design 50, C6: the student pressed 「取消下载」; nothing is left behind.</param>
    string? InstallLocalModel(string id, IProgress<double> progress, CancellationToken ct = default) => InstallBuiltIn(progress);

    /// <summary>
    /// Whether the built-in picture-text reader (PP-OCRv3) is installed. It is not bundled with
    /// the program: the student downloads it in Settings when wanted.
    /// </summary>
    bool OcrInstalled() => false;

    /// <summary>Whether this host offers the reader download (the Settings block shows only then).</summary>
    bool OcrInstallAvailable() => false;

    /// <summary>Download the picture-text reader into this computer's data folder. Null on success, else the reason.</summary>
    Task<string?> InstallOcrModelAsync(IProgress<double> progress, CancellationToken ct = default)
        => Task.FromResult<string?>("This host cannot install the picture-text reader.");

    /// <summary>The data folder in use now (database, models, downloaded files).</summary>
    string DataRootPath() => string.Empty;

    /// <summary>Saves a new data folder and copies the existing data there. Null on success.</summary>
    string? ChangeDataRoot(string path) => null;

    /// <summary>
    /// The same off the UI thread, with the copy's progress (0..1): the new folder is saved only once the copy
    /// has succeeded. Null on success, else one sentence.
    /// </summary>
    Task<string?> ChangeDataRootAsync(string path, IProgress<double>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(ChangeDataRoot(path));

    /// <summary>One sentence about something that happened at start-up (a data folder that could not be found); null when nothing did.</summary>
    string? StartupNotice => null;

    /// <summary>The running build's version, as "major.minor.build".</summary>
    string AppVersion() => string.Empty;

    /// <summary>Asks the project's releases page for a newer version; downloads nothing.</summary>
    Task<UpdateOutcome> CheckForUpdatesAsync(CancellationToken ct = default) =>
        Task.FromResult(new UpdateOutcome(UpdateStep.UpToDate));

    /// <summary>Downloads and unpacks the version the last check found (0..1; 1 while it is being checked and unpacked).</summary>
    Task<UpdateOutcome> DownloadUpdateAsync(IProgress<double>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(new UpdateOutcome(UpdateStep.UpToDate));

    /// <summary>Delete the bundled model's files. Null on success, else the reason.</summary>
    string? DeleteBuiltIn(out string message);

    /// <summary>Switch to the bundled model. Null on success, else the reason.</summary>
    string? SwitchToBuiltIn();

    /// <summary>What the primary-model fields should show: model, base URL, key present.</summary>
    (string Model, string Url, bool Configured) CloudSettings();

    /// <summary>
    /// Design 39, Z2: the line under the API key: stored encrypted on this computer, cannot be read here (enter it again), or
    /// this version cannot store it encrypted. Empty for a source with no key at all.
    /// </summary>
    string CloudKeyNote() => string.Empty;

    /// <summary>12-14 review, after the push: the line under the app password box; says so when this computer cannot seal it.</summary>
    string EmailSecretNote() => CogniCustos.Ui.Localization.Localizer.Get("Settings.Email.Secret.Note");

    /// <summary>Save and apply the primary model. Null on success, else the reason.</summary>
    string? SaveCloud(string model, string url, string apiKey);

    /// <summary>Forget the primary model and its key. Null on success, else the reason.</summary>
    string? RemoveCloud() => CogniCustos.Ui.Localization.Localizer.Get("Settings.Model.RemoveUnsupported");

    // ---------- retrieval: email accounts and web pages ----------

    /// <summary>What the email section shows about Thunderbird's local mail store.</summary>
    (string Status, bool Available, bool Enabled) ThunderbirdMail();

    bool SetUseThunderbird(bool enabled);

    /// <summary>Design 11, F10: the mails newly read in one read (its <c>ReadId</c>), at most <paramref name="limit"/>.</summary>
    IReadOnlyList<MailReadItem> MailReadItems(string readId, int limit) => [];

    /// <summary>Design 11, R40: true once after Thunderbird was switched on for the first time and only inboxes were ticked.</summary>
    bool TakeThunderbirdFirstOn() => false;

    /// <summary>Mailbox folders found in Thunderbird, with the on/off state.</summary>
    IReadOnlyList<MailFolderInfo> MailFolders();

    /// <summary>Read this folder from now on (or stop reading it).</summary>
    bool SetMailFolderEnabled(string account, string folder, bool enabled);

    /// <summary>Keep this mailbox and stop reading every other one.</summary>
    bool SetOnlyMailbox(string mailbox);

    /// <summary>
    /// Read the permitted mailboxes right now (the drawer's mail button) and report what
    /// happened. This is the manual version of the daily run: the user asks, the app reads.
    /// </summary>
    string FetchNow();

    void RescanMail();

    IReadOnlyList<EmailAccountInfo> EmailAccounts();

    /// <summary>Add an account. Null on success, else the reason.</summary>
    string? AddEmailAccount(string address, string host, int port, string secret, int lookbackDays,
        bool unreadOnly);

    /// <summary>
    /// 12-14 review of the post-push fixes: as <see cref="AddEmailAccount"/>, plus what happened to the password when the account
    /// was added (not saved, file busy, old file moved aside); null when there is nothing to say.
    /// </summary>
    (string? Failure, string? Note) AddEmailAccountWithNote(string address, string host, int port, string secret, int lookbackDays,
        bool unreadOnly) => (AddEmailAccount(address, host, port, secret, lookbackDays, unreadOnly), null);

    bool RemoveEmailAccount(string address);

    /// <summary>Import accounts Thunderbird already knows. Returns a status line.</summary>
    string ImportEmailAccounts();

    /// <summary>Design 44, R12: signs in with the saved password and out again; reads no mail.</summary>
    Task<MailAccountTest> TestEmailAccountAsync(string address) => Task.FromResult(new MailAccountTest(MailProblem.NotAvailable));

    /// <summary>Design 44, R10: the providers to pick from; one can always type a server.</summary>
    IReadOnlyList<MailProviderInfo> MailProviders() => [];

    /// <summary>Design 44, R5: accounts saved before the app read mail with them are read now, with "unread only" turned off; said until 知道了.</summary>
    bool MailAccountsNote() => false;

    void DismissMailAccountsNote()
    {
    }

    IReadOnlyList<string> WebSources();

    /// <summary>
    /// Read the configured pages now (the drawer tile): keywords become pending proposals, and
    /// the returned line says what happened.
    /// </summary>
    string FetchWebNow();

    string? AddWebSource(string url);

    /// <summary>After an address was added: one sentence about it (its domain is not allowed yet); null for the plain "added".</summary>
    string? WebSourceNote => null;

    bool RemoveWebSource(string url);

    /// <summary>Is the bundled model running on the GPU?</summary>
    bool GpuEnabled();

    /// <summary>User test 12-06 (#22): the graphics card the built-in model ran on; empty until it ran on one.</summary>
    string GpuDevice() => string.Empty;

    /// <summary>12-06: the built-in model is getting the graphics card ready for its first answer (may take about a minute once per computer).</summary>
    bool GpuPreparing() => false;

    /// <summary>Turn hardware acceleration on/off. Null on success, else the reason.</summary>
    string? SetGpu(bool enabled);

    /// <summary>
    /// The document the point-read window opens. The demo returns drawn pages; the sample
    /// returns PDFium plus the models. The UI itself never sees either.
    /// </summary>
    IReaderService CreateReader();

    // ---------- study page: what was read and asked (plan, "学习页方案") ----------
    // The user's own reading record. The program writes it directly, like a calendar entry
    // the user adds by hand: it is not AI output, so it does not go through the approval
    // gate. The defaults keep sources without a store working: the page shows its empty state.

    /// <summary>Documents opened in the reader, any order (the page sorts by last opened).</summary>
    IReadOnlyList<StudyDocument> StudyDocuments() => [];

    /// <summary>The questions asked in one document, any order.</summary>
    IReadOnlyList<StudyQuestion> StudyQuestions(string path) => [];

    /// <summary>The reader opened this file. A file seen before keeps its last page.</summary>
    void StudyOpened(string path, string title, int pageCount)
    {
    }

    /// <summary>The user is now on this page of the file.</summary>
    void StudyPageSeen(string path, int page)
    {
    }

    /// <summary>A question was asked about this page and answered. The answer is not passed.</summary>
    void StudyAsked(string path, int page, string question)
    {
    }

    /// <summary>Remove the file from the list, together with its questions. Null on success.</summary>
    string? StudyForget(string path) => CogniCustos.Ui.Localization.Localizer.Get("Study.Error.Unsupported");

    /// <summary>
    /// True for the built-in demo data. Developer-only screens (the interface gallery, which
    /// puts made-up states on screen) are shown only then.
    /// </summary>
    bool IsSample => false;

    /// <summary>The most recent outbound records (every request meant for a cloud model), any order.</summary>
    IReadOnlyList<OutboundLogRow> OutboundRecords(int count) => [];

    // ---------- the AI notes page: the sandbox made visible (plan C1) ----------

    /// <summary>The current text of each sandbox section (brief, notes, output, proposals).</summary>
    IReadOnlyList<SandboxSection> SandboxSections() => [];

    /// <summary>The latest request records, newest first, at most <paramref name="limit"/>.</summary>
    IReadOnlyList<SandboxRequest> SandboxRequests(int limit) => [];

    // ---------- a picture in the chat (proposal UC03; design 07) ----------

    /// <summary>Asked before a picture is attached or sent: fresh, not a remembered answer.</summary>
    Task<ImageInputInfo> ImageInputStatusAsync() => Task.FromResult(ImageInputInfo.Unsupported);

    /// <summary>One message with a picture (PNG bytes, already scaled): read on this computer first, then answered.</summary>
    /// <param name="pictureName">Design 32, R6: the picture's file name, saved with the message.</param>
    /// <param name="pasted">Design 48, 4-9, R3: it came from the clipboard, a screenshot just taken, so 明天 in it counts from today when it shows no time.</param>
    Task<AssistantReply?> AskWithImageAsync(string instruction, byte[] png,
        IProgress<ImageAskProgress>? progress = null, CancellationToken ct = default, string? pictureName = null, bool pasted = false) =>
        Task.FromResult<AssistantReply?>(new AssistantReply(CogniCustos.Ui.Localization.Localizer.Get("Composer.Image.Unsupported"), []));

    // ---------- where portal course files are saved (real portal check, 12-06) ----------

    PortalFilesInfo PortalFiles() => PortalFilesInfo.NotAvailable;

    /// <summary>Null puts it back to the default; null on success, else why not.</summary>
    string? SetPortalFilesRoot(string? folder) => CogniCustos.Ui.Localization.Localizer.Get("Portal.Files.Unsupported");

    string? SetPortalCourseFolder(string code, string? folder) => CogniCustos.Ui.Localization.Localizer.Get("Portal.Files.Unsupported");

    /// <summary>Which courses the portal has now (right after a sign-in, 12-29); null when that could not be seen.</summary>
    Task<IReadOnlyList<string>?> PortalFindCoursesAsync() => Task.FromResult<IReadOnlyList<string>?>(null);

    /// <summary>The courses to read, codes with commas between them (12-29); empty is every course. Null on success, else why not.</summary>
    string? SetPortalCoursesRead(string typed) => CogniCustos.Ui.Localization.Localizer.Get("Portal.Files.Unsupported");

    /// <summary>Opens a folder in the file manager, with one file selected when given.</summary>
    void OpenFolder(string folder, string? selectFile) { }

    // ---------- knowledge base (proposal UC04, UC05; design 06 F1-F3) ----------

    /// <summary>Every material, newest first.</summary>
    IReadOnlyList<KnowledgeDocumentInfo> KnowledgeDocuments() => [];

    /// <summary>One material as it is now; null when it is no longer stored (a source tag clicked later).</summary>
    KnowledgeDocumentInfo? KnowledgeDocument(string documentId) => null;

    /// <summary>Reads files off the UI thread and writes nothing; the source keeps what it read until confirm or discard.</summary>
    Task<KnowledgeImportPreview> KnowledgeReadAsync(IReadOnlyList<string> paths,
        IProgress<KnowledgeReadProgress>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(KnowledgeImportPreview.NotAvailable);

    /// <summary>The student pressed confirm: everything this preview read successfully goes into the knowledge base.</summary>
    Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, CancellationToken ct = default) =>
        Task.FromResult(new KnowledgeImportResult([], [], CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Unsupported")));

    /// <summary>
    /// Design 55, R22: as <see cref="KnowledgeImportAsync(string, CancellationToken)"/>, with the student's answer to 「云端模型也可以看」
    /// for the files that came with a mail; the others keep the default.
    /// </summary>
    Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool cloudForMail, CancellationToken ct = default) =>
        KnowledgeImportAsync(previewId, ct);

    /// <summary>
    /// Design 46, 2-4 R1: with the ticks 「这是教材」. <paramref name="textbooks"/>: the paths of the files that are textbooks; the other files of
    /// this preview are not. <paramref name="cloudForMail"/>: null when no file came with a mail.
    /// </summary>
    Task<KnowledgeImportResult> KnowledgeImportAsync(string previewId, bool? cloudForMail, IReadOnlySet<string> textbooks, CancellationToken ct = default) =>
        cloudForMail is { } cloud ? KnowledgeImportAsync(previewId, cloud, ct) : KnowledgeImportAsync(previewId, ct);

    void KnowledgeDiscard(string previewId) { }

    /// <summary>Null on success, else why not.</summary>
    string? KnowledgeDelete(string documentId) => CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Unsupported");

    /// <summary>The local-model check before the cloud (design 05, K9); not on the UI thread.</summary>
    OutboundCheckInfo OutboundModelCheck() => OutboundCheckInfo.Unsupported;

    /// <summary>Switch it on or off; null on success, else why not.</summary>
    string? SetOutboundModelCheck(bool on) => CogniCustos.Ui.Localization.Localizer.Get("Privacy.ModelCheck.Unsupported");

    /// <summary>Global search (三层规划 十.2): the student's own things matching the words; not on the UI thread.</summary>
    IReadOnlyList<SearchResult> Search(string query) => [];

    /// <summary>Recent searches, newest first (at most 8 kept).</summary>
    IReadOnlyList<string> RecentSearches() => [];

    /// <summary>Keep a term after a result was opened (a flagged term is not kept).</summary>
    void RememberSearch(string term) { }

    /// <summary>Remove one recent search, or all of them when null.</summary>
    void ForgetSearch(string? term) { }

    /// <summary>Design F1: the MCP tool services and the switch; not on the UI thread (reading can start them).</summary>
    McpInfo McpState() => McpInfo.Unsupported;

    /// <summary>Tools through MCP (on) or called directly (off); null on success, else why not.</summary>
    string? SetMcp(bool on) => null;

    /// <summary>How many request records there are (design 05, L9).</summary>
    int SandboxRequestCount() => 0;

    /// <summary>Deletes every request record and the work log (L8): how many were removed, or why not.</summary>
    (int Removed, string? Failure) SandboxClearRequests() => (0, CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Clear.Unsupported"));

    /// <summary>The guide's topics in the interface language, in order (design 05, U8); empty: no guide.</summary>
    IReadOnlyList<GuideTopicInfo> GuideTopics() => [];

    /// <summary>One guide topic in the interface language; null when it cannot be read.</summary>
    GuideTopicText? GuideTopic(string id) => null;

    /// <summary>The user marks something the AI wrote as checked. Null on success, else the reason.</summary>
    string? SandboxMarkChecked(int entryId) =>
        CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");

    /// <summary>Design 21, X12: a record marked "not right", or the mark undone. Null on success, else the reason.</summary>
    string? SandboxMarkWrong(int entryId, bool wrong) =>
        CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");

    /// <summary>The user's standing guidance to the assistant.</summary>
    string SandboxGuidance() => string.Empty;

    /// <summary>The user rewrote the guidance. Null on success, else the reason.</summary>
    string? SandboxSetGuidance(string text) =>
        CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");

    /// <summary>The user rewrote a section. Null on success, else the reason.</summary>
    string? SandboxEdit(string section, string text) =>
        CogniCustos.Ui.Localization.Localizer.Get("Sandbox.Error.Unsupported");

    // ---------- study plan (proposal UC09): a week of study time, staged until confirmed ----------
    // The draft is one pending proposal (one schedule.add per block): nothing reaches the calendar
    // before ConfirmStudyPlan. The defaults keep sources without a planner compiling; the entry
    // buttons then say the plan is not available. What the snapshot must hold is written on
    // StudyPlanSnapshot. One draft at a time: a source that can be asked from two threads (the
    // assistant answers off the UI thread) must not stage two drafts at once.

    /// <summary>The waiting draft, checked against the calendar as it is now; null when there is none.</summary>
    StudyPlanSnapshot? StudyPlanDraft() => null;

    /// <summary>
    /// Draft a plan and stage it, or hand back the draft already waiting (one at a time). With no
    /// task to plan, or not one block that fits, the snapshot says so and nothing is staged.
    /// </summary>
    (StudyPlanSnapshot? Plan, string? Failure) PlanStudy() =>
        (null, CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported"));

    /// <summary>
    /// Draft again and replace the waiting draft. With <paramref name="keep"/>, those blocks stay
    /// where they are and the others move to other free time (their old time is not reused).
    /// </summary>
    (StudyPlanSnapshot? Plan, string? Failure) ReplanStudy(IReadOnlyCollection<string>? keep) =>
        (null, CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported"));

    /// <summary>
    /// The student left a block out (or took it back). The choice is kept with the draft, so the
    /// inbox card, a restart and a confirmation from the inbox all respect it. Null on success.
    /// </summary>
    string? SetStudyPlanChoice(string reference, string blockKey, bool chosen) =>
        CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported");

    /// <summary>
    /// Write the chosen blocks into the calendar and close the draft. Null on success. A source
    /// writes only blocks that are in <paramref name="chosen"/>, still chosen and not over yet.
    /// </summary>
    string? ConfirmStudyPlan(IReadOnlyCollection<string> chosen) =>
        CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported");

    /// <summary>
    /// The same, saying which of the blocks were really written (the done toast counts them, R7). The default
    /// trusts <see cref="ConfirmStudyPlan"/>: every chosen key on success, none on failure.
    /// </summary>
    (IReadOnlyList<string> Written, string? Failure) ConfirmStudyPlanBlocks(IReadOnlyCollection<string> chosen)
    {
        var failure = ConfirmStudyPlan(chosen);
        return (failure is null ? chosen.ToList() : [], failure);
    }

    /// <summary>A one-time notice (a draft withdrawn because every block in it was over): taking it clears it.</summary>
    string? TakeStudyPlanNotice() => null;

    /// <summary>Drop the waiting draft (the proposal is rejected). Null on success.</summary>
    string? DiscardStudyPlan() => CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported");

    /// <summary>How calendar entries are drawn on the plan: "grey" or "navy" (the student's pick).</summary>
    string StudyPlanBusyLook() => "grey";

    /// <summary>Keep the student's pick of how calendar entries are drawn on the plan. Null on success.</summary>
    string? SetStudyPlanBusyLook(string look) =>
        CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported");

    /// <summary>The student's subject colours (kept on this computer, not in the database).</summary>
    IReadOnlyList<SubjectColor> SubjectColors() => [];

    /// <summary>
    /// Give a subject a colour (1 to <see cref="PlanColors.Count"/>), or null to go back to an
    /// automatic one. <paramref name="previous"/> is the subject the panel was opened with, when the
    /// student renamed it: that choice is replaced, not kept beside the new one. Null on success.
    /// </summary>
    string? SetSubjectColor(string subject, int? hue, string? previous = null) =>
        CogniCustos.Ui.Localization.Localizer.Get("Plan.Error.Unsupported");

    // ---------- before flagged text goes to the cloud ----------

    /// <summary>
    /// The shell hands over how to ask the user before flagged text leaves the device. A source
    /// with a cloud model must route every flagged request through it; without it nothing
    /// flagged is sent. Sources without a cloud ignore it.
    /// </summary>
    void SetOutboundConsent(Func<OutboundPrompt, Task<OutboundAnswer>> ask)
    {
    }

    // ---------- review sheet: explanations the user chose to keep ----------
    // An item holds AI output, so it is written only when the user presses "add to review
    // sheet" in the reader: that press is the confirmation (docs/PARTITION-MODEL.md §1.3).

    /// <summary>Every review item, any order (the sheet groups and sorts them).</summary>
    IReadOnlyList<ReviewItem> ReviewItems() => [];

    /// <summary>Keep an explanation. The same explanation twice is one item. Failure is the reason.</summary>
    (ReviewItem? Item, string? Failure) ReviewAdd(ReviewDraft draft) =>
        (null, CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Unsupported"));

    /// <summary>The user rewrote a key point. Null on success.</summary>
    string? ReviewUpdateKeyPoint(string id, string keyPoint) =>
        CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Unsupported");

    /// <summary>Remove an item from the review sheet. Null on success.</summary>
    string? ReviewRemove(string id) => CogniCustos.Ui.Localization.Localizer.Get("Review.Error.Unsupported");

    /// <summary>
    /// What the advanced panel shows: every prompt the app sends plus the inference parameters.
    /// P0 renders it read-only; the values must be the ones the call sites really use.
    /// </summary>
    AdvancedSnapshot AdvancedSnapshot();

    /// <summary>
    /// Store an edited prompt segment (P1). Returns the text now in force, or the reason the
    /// edit was refused (locked segment, changed placeholders, disk error).
    /// </summary>
    PromptEditResult SavePromptOverride(string promptKey, string segmentId, string text);

    /// <summary>Drop an override and go back to the shipped default.</summary>
    PromptEditResult ResetPromptOverride(string promptKey, string segmentId);

    /// <summary>Send one real request with the prompt as it stands, so an edit can be judged.</summary>
    Task<PromptTryResult> TryPromptAsync(string promptKey);

    /// <summary>The UI language changed ("zh-CN" / "en-US"): prompts must answer in it.</summary>
    void LanguageChanged(string culture);

    /// <summary>
    /// One real round trip to the endpoint described by these three values (what is typed in the
    /// form, not what was last saved). The settings page shows the result verbatim so a wrong URL
    /// or key is visible as the endpoint's own words instead of a silent fallback.
    /// </summary>
    Task<CloudTestResult> TestCloudAsync(string model, string url, string apiKey);

    /// <summary>The domains already approved for reading.</summary>
    IReadOnlyList<string> WebAllowedDomains();

    /// <summary>Approve one domain for web reading (a new site is never read before this).</summary>
    string? AllowWebDomain(string domain);

    /// <summary>Withdraw an approval; from then on nothing is fetched from that domain.</summary>
    string? RevokeWebDomain(string domain);

    /// <summary>Fetch exactly the configured pages that an approved domain covers.</summary>
    Task<string> ReadWebOnceAsync(string url);

    /// <summary>Store a session cookie for one approved domain (memory only, never written).</summary>
    string? SetWebCookie(string host, string cookieHeader);

    /// <summary>Forget the session cookie for a domain.</summary>
    string? ClearWebCookie(string host);

    /// <summary>Whether a session cookie is currently held for that domain.</summary>
    bool WebCookieSet(string host);

    // ---------- the school portal (plan section 十.3) ----------
    // Every portal problem comes back as a value (PortalProblem); the UI words it from Lang keys.

    /// <summary>The saved portal address, or the suggested default when none is saved (pre-fills the box).</summary>
    string PortalSeedUrl() => string.Empty;

    /// <summary>Remember a new portal address. Null on success, else one sentence.</summary>
    string? SetPortalSeedUrl(string url) => CogniCustos.Ui.Localization.Localizer.Get("Portal.Error.NotAvailable");

    /// <summary>What the settings card shows.</summary>
    PortalStatusInfo PortalStatus() => PortalStatusInfo.NotWired;

    /// <summary>Design 21, Y3: brings the open sign-in window to the front; nothing when none is open.</summary>
    void BringPortalLoginToFront() { }

    /// <summary>Open the sign-in window; the session stays in memory. Cancelling the token closes the window.</summary>
    Task<PortalSignInResult> PortalSignInAsync(CancellationToken ct) =>
        Task.FromResult(new PortalSignInResult(PortalSignInOutcome.Unsupported));

    /// <summary>
    /// Forget the session and delete the sign-in window's browser folder (only a folder named
    /// portal-profile). Refused while the sign-in window is open; a folder in use is deleted at the next start.
    /// </summary>
    Task<PortalSignOutResult> PortalSignOutAsync() =>
        Task.FromResult(new PortalSignOutResult(PortalSignOutOutcome.NotAvailable));

    /// <summary>
    /// Read the portal once and stage the cards, off the UI thread: only the portal's own site, at most
    /// 96 pages and 240 requests. A portal problem is in the result, never thrown; a cancelled read
    /// stages nothing.
    /// </summary>
    Task<PortalReadResult> PortalReadAsync(IProgress<PortalReadProgress>? progress = null,
        CancellationToken ct = default) => Task.FromResult(PortalReadResult.NotWired);

    /// <summary>"下载并收录" on a file card: download, read and import off the UI thread, then approve the card.</summary>
    Task<PortalDownloadResult> PortalDownloadAsync(CardItem item, IProgress<PortalDownloadProgress>? progress = null,
        CancellationToken ct = default) =>
        Task.FromResult(new PortalDownloadResult(false, null, 0, PortalProblem.NotAvailable));

    /// <summary>The newest portal access-log rows, at most <paramref name="count"/>, any order (the privacy section sorts them).</summary>
    IReadOnlyList<PortalAccessRow> PortalAccessLog(int count) => [];

    /// <summary>清空记录 (asked twice in the shell): deletes every portal request row. False when it could not.</summary>
    bool ClearPortalAccessLog() => false;

    /// <summary>Design 39, Z3 (R1): how many read mail (N) and web pages (M) still have their text stored.</summary>
    ReadTextInfo ReadTextStored() => new(0, 0);

    /// <summary>A copy of the data from before an upgrade is kept; clearing read text or portal content removes it too, and says so first.</summary>
    bool HasUpgradeBackup => false;

    /// <summary>
    /// Design 39, Z3 (R2, R5): delete that text for good; the cards keep their head and end with <paramref name="marker"/>.
    /// Busy while mail or web pages are read.
    /// </summary>
    ReadTextClearResult ClearReadText(string marker) => new(false, false, 0, 0);

    // ---------- design 03, F13 and F14: not taken, the recycle bin, deletion with consent ----------

    /// <summary>Portal cards the student did not take, still out of the recycle bin.</summary>
    IReadOnlyList<PortalSetAsideRow> PortalSetAside() => [];

    /// <summary>放回待确认 (from "Not taken" or the bin), by the card's proposal id.</summary>
    PortalActionResult PortalPutBack(string reference) => new(false, PortalProblem.NotAvailable);

    /// <summary>The recycle bin: cards and the page text of each read.</summary>
    IReadOnlyList<PortalBinRow> PortalBin() => [];

    /// <summary>Deletes exactly these bin entries for good (立即删除, 清理, 全部清理).</summary>
    PortalActionResult PortalBinDelete(IReadOnlyCollection<string> ids) => new(false, PortalProblem.NotAvailable);

    /// <summary>清除读到的门户内容: every portal card not confirmed and every page read; Busy while a read runs.</summary>
    PortalActionResult PortalClearContent() => new(false, PortalProblem.NotAvailable);

    /// <summary>The numbers in "what is kept on this computer".</summary>
    PortalStoredInfo PortalStored() => PortalStoredInfo.Empty;

    /// <summary>Runs the portal's check when it is due (first call, then hourly or when the day changes) and says what came of it.</summary>
    PortalTickInfo PortalTick(DateTime now) => PortalTickInfo.Nothing;

    /// <summary>Design 06, F7: a material's passages, a page at a time, optionally one page only, with one passage marked.</summary>
    KnowledgePassagePage KnowledgePassages(string documentId, int? page = null, int skip = 0, int take = 40, string? highlight = null)
        => KnowledgePassagePage.Empty;

    /// <summary>Design 06, F7: a keyword search over every material (by meaning when there are vectors, F9).</summary>
    Task<IReadOnlyList<KnowledgeSearchRow>> KnowledgeSearchAsync(string query, bool byMeaning = false, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<KnowledgeSearchRow>>([]);

    /// <summary>Design 06, F6: an unconfirmed piece's original, read by the application; null when it is gone.</summary>
    RawMaterialInfo? RawMaterial(string id) => null;

    /// <summary>Design 06, F6: 收进知识库. Null on success, else why not.</summary>
    Task<string?> RawAccept(string id) => Task.FromResult<string?>(CogniCustos.Ui.Localization.Localizer.Get("Raw.Gone"));

    /// <summary>Design 06, F6: 不收，以后别提. False when the piece is gone.</summary>
    bool RawDismiss(string id) => false;

    /// <summary>The 30-day question was answered (any answer); it is asked again 30 days later.</summary>
    void PortalBinAnswered(DateTime now) { }

    // ---------- design 03, F15: the daily read ----------

    /// <summary>Turns the daily read on or off. Null on success, else why not.</summary>
    string? SetPortalDailyRead(bool on) => CogniCustos.Ui.Localization.Localizer.Get("Portal.Error.NotAvailable");

    /// <summary>Whether the daily read is on, whether it can be turned on, and what it is doing today.</summary>
    PortalDailyInfo PortalDaily() => PortalDailyInfo.NotAvailable;

    /// <summary>The sign-in card was shown (once a day, three times at most until a sign-in works).</summary>
    void PortalSignInReminded(DateTime now) { }

    /// <summary>The daily read: the same read as 读取一次, marked automatic in the record.</summary>
    Task<PortalReadResult> PortalAutoReadAsync(IProgress<PortalReadProgress>? progress = null, CancellationToken ct = default)
        => PortalReadAsync(progress, ct);

    /// <summary>Which speech recogniser the microphone button would use, and why not when not.</summary>
    VoiceInfo SpeechStatus();

    /// <summary>
    /// Capture one utterance and return the text. Blocks until the person speaks or the timeout
    /// expires; the caller keeps the UI responsive.
    /// </summary>
    Task<VoiceResult> ListenAsync(CancellationToken ct = default);

    /// <summary>
    /// User test 12-06 (#17): listen on for up to a minute, each phrase handed to <paramref name="phrase"/> as it comes.
    /// Default: one utterance, the way <see cref="ListenAsync"/> hears it.
    /// </summary>
    async Task<VoiceDictation> DictateAsync(Action<string> phrase, CancellationToken ct = default)
    {
        var once = await ListenAsync(ct).ConfigureAwait(true);
        if (once.Ok) { phrase(once.Text); return new VoiceDictation(VoiceEnd.Silence); }
        return ct.IsCancellationRequested ? new VoiceDictation(VoiceEnd.UserStopped) : new VoiceDictation(VoiceEnd.Failed, once.Error);
    }

    /// <summary>
    /// Switch between the system recogniser and a local ASR model. Null on success, else the
    /// reason the switch was refused (for example "no model installed").
    /// </summary>
    string? UseModelSpeech(bool useModel);

    // ---------- mail reading (design 11): mail files on this computer, one read at a time ----------

    /// <summary>How mail reading is set up and how the last read went.</summary>
    MailStatusInfo MailStatus() => MailStatusInfo.NotWired;

    /// <summary>Reads the mail sources once (not the web, not the daily marker).</summary>
    /// <summary>User test 12-06 (#25): read again, judging the last 14 days' mails that never made a card. Default: an ordinary read.</summary>
    Task<MailReadResult> MailRecheckAsync(CancellationToken ct = default) => MailReadAsync(ct);

    Task<MailReadResult> MailReadAsync(CancellationToken ct = default) => Task.FromResult(MailReadResult.NotWired);

    /// <summary>Design 48, 4-6 e: the same two reads, saying which mail is being read and how many there are.</summary>
    Task<MailReadResult> MailReadAsync(bool recheck, IProgress<(int Done, int Total)> progress, CancellationToken ct = default) =>
        recheck ? MailRecheckAsync(ct) : MailReadAsync(ct);

    /// <summary>Saves (or clears, with null) the mail folder; None: saved. Does not read.</summary>
    MailProblem SetMailFolder(string? path) => MailProblem.NotAvailable;

    /// <summary>The kept text of one mail, shown to the student as it is (no model).</summary>
    MailOriginal? MailOriginalOf(string key) => null;

    // ---------- design 28: important senders (the list lives only in the settings file) ----------

    IReadOnlyList<string> ImportantSenders() => [];
    DateTime? ImportantSince() => null;
    ImportantAddResult AddImportantSender(string raw) => ImportantAddResult.NotAvailable;
    bool RemoveImportantSender(string entry) => false;

    // design 48, 4-6 a: mail files on this computer are read when mail arrives
    bool MailWatch() => false;
    void SetMailWatch(bool on) { }

    /// <summary>Called from a timer; looks once a minute. True: new mail was written and its file has been still for a minute.</summary>
    Task<bool> MailArrivedAsync(DateTime now, CancellationToken ct = default) => Task.FromResult(false);

    /// <summary>Reads the mail files on this computer, no account.</summary>
    Task<MailReadResult> MailReadArrivedAsync(IProgress<(int Done, int Total)> progress, CancellationToken ct = default) => MailReadAsync(false, progress, ct);

    // design 48, 4-6 b: senders whose mails are not read (addresses and @domains; the list is only in the settings file)
    IReadOnlyList<string> NotReadSenders() => [];
    NotReadAddResult AddNotReadSender(string raw) => NotReadAddResult.NotAvailable;
    bool RemoveNotReadSender(string entry) => false;

    // design 48, 4-6 c: the student's own words for advertising (subject and sender's name only)
    IReadOnlyList<string> AdWords() => [];
    AdWordAddResult AddAdWord(string raw) => AdWordAddResult.NotAvailable;
    bool RemoveAdWord(string word) => false;

    // design 48, 4-6 d: tags on mail from unknown senders, by a rule and the model on this computer
    /// <summary>After a read, in the background: how many mails got a tag.</summary>
    Task<int> MailGuessAsync(CancellationToken ct = default) => Task.FromResult(0);
    IReadOnlyList<string> TrustedMailSenders() => [];
    bool TrustMailSender(string address) => false;
    bool ForgetTrustedMailSender(string address) => false;

    /// <summary>For each sender, whether a mail card may offer 「以后不读这个发件人」: an address, on neither list.</summary>
    IReadOnlyList<bool> CanStopReading(IReadOnlyList<(string Name, string Address)> senders) => senders.Select(_ => false).ToList();

    /// <summary>R6: 180 days ago to today; false when refused.</summary>
    bool SetImportantSince(DateTime date) => false;

    /// <summary>Senders of recent mail (not all ads, not on the list), newest first.</summary>
    IReadOnlyList<MailRecentSender> RecentMailSenders(int limit) => [];

    /// <summary>R14–R19: one sorting round on the model on this computer; null when one is already running or nothing is wired.</summary>
    Task<MailDigestInfo?> MailDigestAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default) =>
        Task.FromResult<MailDigestInfo?>(null);

    /// <summary>
    /// Design 49, 5-2 R9: writes one kept summary again in the interface language; the mail as it is now, or null when nothing was
    /// written (the old summary stays).
    /// </summary>
    Task<MailListedInfo?> RewriteMailSummaryAsync(string mailKey, CancellationToken ct = default) => Task.FromResult<MailListedInfo?>(null);

    /// <summary>R26: the list's entries with their mails since the start date.</summary>
    IReadOnlyList<MailSenderGroup> MailBySender() => [];

    /// <summary>Design 28, ruling 3: 「记成任务」 on a mail that needs a reply proposes one task, with no due date, through the
    /// usual confirmation. Null on success, else the reason it was refused.</summary>
    string? ProposeReplyTask(string mailKey, string title) => CogniCustos.Ui.Localization.Localizer.Get("Tasks.Error.Unsupported");

    // ---------- the calendar and the reminders from one list (design 12, R1) ----------

    /// <summary>Everything the calendar shows from <paramref name="from"/> to <paramref name="to"/> (both inclusive), in display order.</summary>
    /// <summary>Design 12, F17: open tasks left off the calendar because their deadline cannot be read.</summary>
    int CalendarUnreadable() => 0;

    IReadOnlyList<CalendarItemView> CalendarItems(DateTime from, DateTime to) =>
        CalendarItemView.Ordered(CalendarEntries(from, to).Select(CalendarItemView.FromEntry));

    /// <summary>
    /// Design 31, R23: the material suggestions for that day's study-plan blocks in the calendar, keyed <c>entry:{id}</c>
    /// (other entries are not in it). Asked once per day shown, not per row; a day with no plan block reads no materials.
    /// </summary>
    IReadOnlyDictionary<string, IReadOnlyList<PlanMaterial>> StudyMaterialsFor(DateTime day) =>
        new Dictionary<string, IReadOnlyList<PlanMaterial>>();

    /// <summary>
    /// Design 31, R11 (R1–R7): what <paramref name="start"/>–<paramref name="end"/> on that day overlaps among the day's timed
    /// entries and the calendar entries waiting in To confirm, the study plan's draft left out. <paramref name="exceptRef"/> is the
    /// one being changed (<c>entry:{id}</c> or <c>waiting:{proposal}</c>). Worked out when asked and never kept; a failure reads as none.
    /// </summary>
    IReadOnlyList<ClashInfo> Clashes(DateTime day, TimeSpan start, TimeSpan end, string? exceptRef = null) => [];

    /// <summary>The Today list at <paramref name="now"/>, in order; rows with Reminding are the reminder cards.</summary>
    IReadOnlyList<ReminderNotice> Attention(DateTime now) => [];

    /// <summary>The student pressed 知道了 or 去日历 on this reminder. Null on success.</summary>
    string? DismissReminder(string key, DateTime now) => null;

    // ---------- the profile picture (design 08, 6.1) ----------

    /// <summary>The stored profile picture as PNG bytes, or null when there is none.</summary>
    byte[]? AvatarPng() => null;

    /// <summary>Store a new picture (a 256x256 PNG the UI already cropped). Null on success, else the reason.</summary>
    string? SaveAvatar(byte[] png) => CogniCustos.Ui.Localization.Localizer.Get("Avatar.Error.Unsupported");

    /// <summary>Delete the stored picture file. Null on success, else the reason.</summary>
    string? RemoveAvatar() => CogniCustos.Ui.Localization.Localizer.Get("Avatar.Error.Unsupported");

    // ---------- reader quick actions and reading preferences (design 14) ----------
    // The student's own configuration, kept in the settings file on this computer.

    /// <summary>Every quick action in the student's order (hidden ones included) and the reading preferences.</summary>
    ReaderActionSet ReaderActions() => ReaderActionDefaults.Set();

    /// <summary>Replace the list; the order is the position. Null on success, else the reason (nothing is written then).</summary>
    string? SaveReaderActions(IReadOnlyList<ReaderQuickAction> actions) =>
        CogniCustos.Ui.Localization.Localizer.Get("Settings.Reader.Error.Unsupported");

    /// <summary>Back to the six built-in actions; the reading preferences stay. Null on success.</summary>
    string? ResetReaderActions() => CogniCustos.Ui.Localization.Localizer.Get("Settings.Reader.Error.Unsupported");

    /// <summary>Keep the reading preferences. Null on success.</summary>
    string? SaveReadingPreferences(ReadingPreferences preferences) =>
        CogniCustos.Ui.Localization.Localizer.Get("Settings.Reader.Error.Unsupported");

    /// <summary>User test round 2 (12-06): the reader's three columns as the student left them (collapsed one, widths).</summary>
    ReaderLayout ReaderLayout() => CogniCustos.Ui.ViewModels.ReaderLayout.Default;

    /// <summary>Keep the reader's columns for the next start. Failing to keep them never breaks the reader.</summary>
    void SaveReaderLayout(ReaderLayout layout)
    {
    }
}
