using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Everything the user can change about wiring. Stored next to the state, never in the workspace root.</summary>
public sealed record AppSettings
{
    /// <summary>
    /// Which layout this file has. 0 means "written before 1.0.5, no version field"; the loader
    /// migrates older layouts up to <see cref="SettingsStore.CurrentVersion"/> and never mistakes
    /// an old file for a current one.
    /// </summary>
    public int SchemaVersion { get; init; }

    /// <summary>
    /// Keys this build does not know. They are written back unchanged, so a newer version's
    /// settings survive a round trip through an older build (and the reverse).
    /// </summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public System.Collections.Generic.Dictionary<string, System.Text.Json.JsonElement>? Unknown { get; init; }

    /// <summary>The interface language last chosen ("zh" / "en"); null means "use the default".</summary>
    public string? UiLanguage { get; init; }

    /// <summary>Design 03, F15: read the portal once a day while the app is open. Off by default; only the student turns it on.</summary>
    public bool PortalDailyRead { get; init; }

    /// <summary>
    /// Folder for the big things (database, knowledge base, models, downloaded material). Null
    /// means "inside the per-user folder"; the settings themselves never follow this.
    /// </summary>
    public string? DataRoot { get; init; }

    /// <summary>Which local inference the app should use: the bundled one or the user's Ollama.</summary>
    public string LocalModelSource { get; init; } = "builtin";

    /// <summary>File name of the bundled model last installed (which size the person picked).</summary>
    public string? LocalModelFile { get; init; }

    /// <summary>False: the saved cloud model is kept but not asked. True by default, so older files behave as before (design 04, M13).</summary>
    public bool CloudEnabled { get; init; } = true;

    /// <summary>The Ollama model the Vision role uses; null is the recommended one, or an installed size of it (ModelRoleService.PickVisionTag).</summary>
    public string? VisionModel { get; init; }

    /// <summary>False after the bundled model has been removed (or before it was ever installed).</summary>
    public bool BuiltInInstalled { get; init; } = true;

    /// <summary>Run the bundled model on the GPU (Vulkan) instead of the CPU.</summary>
    public bool UseGpu { get; init; }

    /// <summary>
    /// Domains the person explicitly allowed for web reading. Nothing is fetched from a host
    /// that is not covered here: a new site stays unread until it is approved, the same way the
    /// cookie plugin on this machine treats a new domain.
    /// </summary>
    public System.Collections.Generic.List<string>? WebAllowedDomains { get; init; }

    /// <summary>Pages the daily poll reads (empty = nothing to fetch from the web).</summary>
    public System.Collections.Generic.List<string>? WebSources { get; init; }

    /// <summary>Read mail from Thunderbird's local store (the default: no protocol, no password).</summary>
    public bool UseThunderbird { get; init; } = false;

    /// <summary>
    /// Whether the local model looks at what the student typed before it goes to the cloud (design 05, K9).
    /// Null follows the machine: on when a local reasoning model is registered.
    /// </summary>
    public bool? OutboundModelCheck { get; init; }

    /// <summary>Design F1: tools go through the in-process MCP services. Null or true = on; false = direct calls.</summary>
    public bool? UseMcp { get; init; }

    /// <summary>Design 23, R7: a question not found in another language's materials may ask the local model for search words. Null or true = on; only this file turns it off.</summary>
    public bool? KbModelKeywords { get; init; }

    /// <summary>Design 29, R14: the speech language, "auto", "zh" or "en"; null is auto.</summary>
    public string? SpeechLanguage { get; init; }

    /// <summary>Design 29, R19: "whisper" (the local model) or "windows"; null is whisper.</summary>
    public string? SpeechEngine { get; init; }

    /// <summary>Where course files from the portal are saved; null is the data folder's portal-files (real portal check, 12-06).</summary>
    public string? PortalFilesRoot { get; init; }

    /// <summary>A folder chosen for one course (course code → folder); a course not listed goes under the root.</summary>
    public System.Collections.Generic.Dictionary<string, string>? PortalCourseFolders { get; init; }

    /// <summary>The courses the portal showed (course code → "code name"), so each gets a folder named after it.</summary>
    public System.Collections.Generic.Dictionary<string, string>? PortalCourseNames { get; init; }

    /// <summary>
    /// Thunderbird folders the user turned off ("account/folder"). Null or empty means
    /// "read everything that was found", so a fresh profile needs no configuration.
    /// </summary>
    public System.Collections.Generic.List<string>? MutedMailFolders { get; init; }

    /// <summary>The reader's quick actions and reading preferences (design 14). Null means the defaults.</summary>
    public ReaderSettings? Reader { get; init; }

    /// <summary>Email accounts the daily fetch may read (advanced manual IMAP; see <see cref="EmailAccount"/>).</summary>
    public System.Collections.Generic.List<EmailAccount>? EmailAccounts { get; init; }

    /// <summary>Design 28, R1–R5: the important senders (normalised entries, at most 20). Only here: never in the database or a prompt.</summary>
    public System.Collections.Generic.List<string>? ImportantSenders { get; init; }

    /// <summary>Design 28, R6: mail sent on or after this day (yyyy-MM-dd) from important senders is sorted.</summary>
    public string? ImportantSince { get; init; }

    /// <summary>Folder of one-file-per-message inbox items (empty = no mail source).</summary>
    public string? InboxPath { get; init; }

    /// <summary>yyyy-MM-dd of the last automatic poll, so it runs at most once a day.</summary>
    public string? LastFetchDate { get; init; }

    /// <summary>Fixed by design: the Ollama path is the advanced, pre-filled option.</summary>
    public string OllamaBaseUrl { get; init; } = "http://127.0.0.1:11434";
    public string OllamaModel { get; init; } = "qwen2.5:7b";
    public string? PortalSidecarUrl { get; init; }

    /// <summary>The course site's dashboard, e.g. https://elearning.usm.my/sidang2627/my/ (saved when the person saves the address).</summary>
    public string? PortalSeedUrl { get; init; }

    /// <summary>
    /// The sign-in window's browser folder (portal-profile) was in use at sign-out: it is deleted at the
    /// next start, and this flag is then cleared.
    /// </summary>
    public bool PortalProfilePendingDelete { get; init; }
    public string AiName { get; init; } = "CogniCustos 助手";

    /// <summary>Study plan (UC09): the student's subject colours (a word in the task names and a colour number).</summary>
    public System.Collections.Generic.List<PlanSubjectColor>? StudyPlanColors { get; init; }

    /// <summary>Study plan: how calendar entries are drawn on the plan page ("grey" or "navy").</summary>
    public string? StudyPlanLook { get; init; }

    /// <summary>Any OpenAI-compatible endpoint. Ollama's /v1 shim works for testing the outbound gate.</summary>
    public string? CloudBaseUrl { get; init; }
    public string? CloudModel { get; init; } = "qwen2.5:7b";
    /// <summary>
    /// Design 39, Z2 (R3): always the plain key in memory; on disk it is sealed ("dpapi1:…", <see cref="SecretBox"/>). Null when
    /// there is none or the saved one cannot be opened on this computer (<see cref="SettingsStore.KeyUnreadable"/>).
    /// </summary>
    public string? CloudApiKey { get; init; }

    /// <summary>
    /// Design 39, Z2 (R5, R6): the key exactly as the file had it (sealed or, from an older file, plain). Never written as its own
    /// field; kept so that a key this computer cannot open, or one that could not be sealed, is written back unchanged. Setting a
    /// new address or clearing the cloud model must set it to null (R5: an old key must never reach a new address).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CloudApiKeyStored { get; init; }

    /// <summary>Design 24, R2c: "adaptive" (the default; null or anything else) or "fixed" (the old 1280x720 canvas scaled as a whole).</summary>
    public string? WindowLayout { get; init; }

    /// <summary>Design 21, Y5: the main window stays in front of other windows.</summary>
    public bool KeepOnTop { get; init; }

    /// <summary>
    /// Design 54, R4: the parts of a card the student opened (true) or folded (false), by name, for example "mail.details".
    /// Null in a file written before this key, or while nothing was touched.
    /// </summary>
    public System.Collections.Generic.Dictionary<string, bool>? PartsOpen { get; init; }

    /// <summary>
    /// Design 26, R18: hosts (whole names, lower case) the student said not to ask about again before a class link opens.
    /// Null in a file written before this key: no host.
    /// </summary>
    public System.Collections.Generic.List<string>? TrustedLinkHosts { get; init; }
}

/// <summary>A study plan subject colour: every task whose name contains the subject takes colour number Hue.</summary>
public sealed record PlanSubjectColor(string Subject, int Hue);


public static class SettingsStore
{
    /// <summary>Bump this when a setting is renamed or reshaped; add the step to <see cref="SettingsMigrations"/>.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// User test 12-06, round 2: the language was Chinese, the app was opened again, and it was English while the
    /// file still said "zh". The window saves on the UI thread while the daily read, the warm-up and the model
    /// probes read on other threads; a read that met a save half-way (an empty file, or the file still open for
    /// writing) used to come back as "nothing saved", so that start used the defaults, and the next save wrote
    /// those defaults over every choice. Now one process reads and writes the file one at a time, a save replaces
    /// the file in one step (a reader sees the old file or the new one, never half of it), and a file that is only
    /// busy is read again instead of being taken for broken.
    /// </summary>
    private static readonly object Gate = new();

    private const int BusyTries = 20;
    private static readonly TimeSpan BusyWait = TimeSpan.FromMilliseconds(25);

    public static AppSettings Load(string path)
    {
        lock (Gate)
        {
            if (!File.Exists(path)) return new AppSettings { SchemaVersion = CurrentVersion };

            string text;
            try
            {
                text = ReadWhenFree(path);
            }
            catch (FileNotFoundException)
            {
                return new AppSettings { SchemaVersion = CurrentVersion };
            }
            catch (Exception)
            {
                // still busy after every try (another program holds it): the file is not broken, so no copy is kept
                return new AppSettings { SchemaVersion = CurrentVersion };
            }

            try
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(text, Options)
                               ?? new AppSettings();
                // design 39, Z2 (R3–R5): opened in memory; the file's own text is kept beside it
                var stored = string.IsNullOrEmpty(settings.CloudApiKey) ? null : settings.CloudApiKey;
                var loaded = SettingsMigrations.Apply(settings) with
                {
                    SchemaVersion = CurrentVersion, CloudApiKey = SecretBox.Open(stored), CloudApiKeyStored = stored,
                };
                if (stored is not null && !SecretBox.IsSealed(stored) && SecretBox.Protector is not null)
                {
                    // R4: a plain key from an older file is sealed at once, under the same gate; a failed write is not an error
                    try
                    {
                        Save(path, loaded);
                    }
                    catch (Exception)
                    {
                    }
                }

                return loaded;
            }
            catch (Exception)
            {
                // an unreadable file must not be silently thrown away: keep a copy, then start clean
                TryKeepBroken(path);
                return new AppSettings { SchemaVersion = CurrentVersion };
            }
        }
    }

    /// <summary>
    /// Read, change and save while holding the same gate as <see cref="Load"/> and <see cref="Save"/>, so a save made
    /// elsewhere in this process cannot land in between and be lost. <paramref name="change"/> returns null to leave
    /// the file as it is. Returns what is in the file afterwards.
    /// </summary>
    public static AppSettings Update(string path, Func<AppSettings, AppSettings?> change)
    {
        lock (Gate)
        {
            var current = Load(path);
            var next = change(current);
            if (next is null) return current;
            Save(path, next);
            return next with { SchemaVersion = CurrentVersion };
        }
    }

    /// <summary>Design 39, Z2 (R5): a key was saved but this computer (or account) cannot open it; enter it again.</summary>
    public static bool KeyUnreadable(AppSettings s) =>
        string.IsNullOrEmpty(s.CloudApiKey) && SecretBox.IsSealed(s.CloudApiKeyStored) && SecretBox.Open(s.CloudApiKeyStored) is null;

    /// <summary>
    /// Design 39, Z2 (R3, R6): what goes into the file for the key: the new one sealed; an unreadable one as it was; with no way to
    /// seal (no protector, or it failed), the file's own value as it was, so the newly typed key lives only until the app closes.
    /// </summary>
    private static string? KeyForFile(AppSettings s)
    {
        if (string.IsNullOrEmpty(s.CloudApiKey)) return KeyUnreadable(s) ? s.CloudApiKeyStored : null;
        if (s.CloudApiKey == SecretBox.Open(s.CloudApiKeyStored) && SecretBox.IsSealed(s.CloudApiKeyStored)) return s.CloudApiKeyStored;
        return SecretBox.Seal(s.CloudApiKey) ?? s.CloudApiKeyStored;
    }

    public static void Save(string path, AppSettings settings)
    {
        var text = JsonSerializer.Serialize(settings with { SchemaVersion = CurrentVersion, CloudApiKey = KeyForFile(settings) }, Options);
        lock (Gate)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // written beside the file, then moved over it in one step
            var temp = path + ".saving-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8];
            File.WriteAllText(temp, text);
            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        File.Move(temp, path, overwrite: true);
                        return;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < BusyTries)
                    {
                        Thread.Sleep(BusyWait); // another program is reading it right now
                    }
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { /* a stray temp file harms nothing */ }
            }
        }
    }

    /// <summary>Reads the whole file, letting a save replace it meanwhile; a file busy for a moment is read again.</summary>
    internal static string ReadWhenFree(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
                var text = reader.ReadToEnd();
                // an empty file is what an older build leaves while it is still writing; a real empty file stays empty
                if (text.Length > 0 || attempt >= 3) return text;
            }
            catch (Exception ex) when (ex is IOException and not FileNotFoundException or UnauthorizedAccessException && attempt < BusyTries)
            {
                // busy: try again below
            }

            Thread.Sleep(BusyWait);
        }
    }

    private static void TryKeepBroken(string path)
    {
        try
        {
            var backup = Path.Combine(Path.GetDirectoryName(path)!,
                $"{Path.GetFileNameWithoutExtension(path)}.broken-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Copy(path, backup, overwrite: false);
        }
        catch (Exception)
        {
            // a backup that cannot be written must not stop the app from starting
        }
    }
}

/// <summary>
/// The upgrades one settings layout needs. Only renames/reshapes belong here; a setting that is
/// merely added needs nothing, because a missing key already means "use the default".
/// </summary>
public static class SettingsMigrations
{
    public static AppSettings Apply(AppSettings settings)
    {
        var version = settings.SchemaVersion;

        // 0 = before 1.0.5. Nothing was renamed in the first release that carries a version, so this
        // step only stamps the file; it exists as the place where the next rename goes.
        if (version < 1) settings = FromZeroToOne(settings);

        return settings;
    }

    private static AppSettings FromZeroToOne(AppSettings settings) => settings with { SchemaVersion = 1 };
}

/// <summary>Something that should remind the student now: a calendar block about to start, or a task due soon.</summary>
/// <param name="Kind"><see cref="BlockKind"/> or <see cref="TaskKind"/>.</param>
/// <param name="At">When the block starts, or when the task is due (local time).</param>
/// <param name="End">When the block ends; null for a task or a block without a usable end.</param>
/// <param name="ReminderKey">The key of design 12, 3.3, when the reminder came from <see cref="ReminderRules.Attention"/>.</param>
public sealed record DueReminder(string Kind, int Id, string Title, DateTimeOffset At, DateTimeOffset? End, string? ReminderKey = null)
{
    public const string BlockKind = "block";
    public const string TaskKind = "task";

    /// <summary>One key per item and time: a block moved to another time reminds again.</summary>
    public string Key => ReminderKey ?? $"{Kind}:{Id}:{At.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)}";
}

/// <summary>One row of the Today list (design 12, R10); rows with <see cref="Reminding"/> are the reminder cards.</summary>
/// <param name="Key">The key of 3.3; a row in no window uses <see cref="ItemRef"/>.</param>
/// <param name="Kind">"block" or "task".</param>
/// <param name="Phase">One of the phase constants on <see cref="ReminderRules"/>.</param>
/// <param name="ItemRef">The <see cref="CalendarItem.Ref"/> it comes from.</param>
/// <param name="At">A block's start (an all-day block: its day at 00:00); a deadline's time, or its day at 00:00.</param>
/// <param name="Timed">The block or deadline has a clock time.</param>
/// <param name="Reminding">In its window now and not dismissed.</param>
/// <param name="Priority">Card order, smaller first.</param>
/// <param name="OverdueDays">Today minus the due day; 0 when not overdue.</param>
/// <param name="Link">Design 26: the class link of the block it comes from; null for deadlines and for what waits in To confirm.</param>
public sealed record AttentionItem(
    string Key, string Kind, string Phase, string ItemRef, string Title, DateTime At, DateTime? End,
    bool Timed, bool Reminding, int Priority, int OverdueDays, string? Link = null);

/// <summary>
/// When something reminds the student (design 12, 3.3; proposal case T9). Pure: the caller gives the
/// clock and the dismissed keys, so the timer below, the demo application and the tests share one rule.
/// </summary>
public static class ReminderRules
{
    /// <summary>A calendar block reminds from this long before it starts …</summary>
    public static readonly TimeSpan BlockLead = TimeSpan.FromMinutes(15);

    /// <summary>… until it ends; a block without a usable end ends this long after its start.</summary>
    public static readonly TimeSpan BlockGrace = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Design 21, X11: a deadline that passed stays in the reminders, marked overdue, until the midnight that ends its day; after
    /// that it is only on the Tasks page. (Was 24 hours, O6; the 12 table of design 12, 3.3 gives way to X11.)
    /// </summary>
    public static DateTime OverdueUntil(DateOnly day) => day.AddDays(1).ToDateTime(TimeOnly.MinValue);

    public const string Later = "later", Soon = "soon", Started = "started", AllDayToday = "allday-today", Before = "before",
        DueTomorrow = "due-tomorrow", DueToday = "due-today", Overdue = "overdue";

    /// <summary>Everything that should remind at <paramref name="now"/>, soonest first (the old shell's view of <see cref="Attention"/>).</summary>
    public static IReadOnlyList<DueReminder> Due(IEnumerable<TaskItem> tasks, IEnumerable<ScheduleBlock> blocks, DateTimeOffset now) =>
        Attention(tasks, blocks, now.LocalDateTime)
            .Where(a => a.Reminding)
            .OrderBy(a => a.At)
            .Select(a => new DueReminder(a.Kind, int.Parse(a.ItemRef[(a.ItemRef.IndexOf(':') + 1)..], CultureInfo.InvariantCulture), a.Title,
                new DateTimeOffset(a.At), a.End is { } end ? new DateTimeOffset(end) : null, a.Key))
            .ToList();

    /// <summary>The Today list at <paramref name="now"/> (local time), in order. Only blocks dated today or tomorrow are looked at.</summary>
    public static IReadOnlyList<AttentionItem> Attention(
        IEnumerable<TaskItem> tasks, IEnumerable<ScheduleBlock> blocks, DateTime now, IReadOnlySet<string>? dismissed = null)
    {
        var today = DateOnly.FromDateTime(now);
        var tomorrow = today.AddDays(1);
        var near = blocks.Where(b => DateOnly.TryParseExact(b.Date?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                                     && (d == today || d == tomorrow));
        var items = CalendarItems.Build(tasks, near, DateOnly.MinValue, tomorrow);
        // design 12, F18: a study plan block whose task is done reminds no more
        var doneIds = tasks.Where(t => t.Done).Select(t => t.Id).ToHashSet();
        var finished = near.Where(b => b.TaskId is { } id && doneIds.Contains(id) && StudyPlanner.IsStudyTitle(b.Title ?? string.Empty))
            .Select(b => b.Id).ToHashSet();

        var overdue = new List<(AttentionItem Row, DateTime Order)>();
        var todays = new List<AttentionItem>();
        var tomorrows = new List<(AttentionItem Row, int Group, DateTime Order)>();

        AttentionItem Row(CalendarItem item, string kind, string phase, string? key, DateTime at, DateTime? end, bool inWindow, int priority, int overdueDays = 0)
        {
            var k = key ?? item.Ref;
            var reminding = key is not null && inWindow && dismissed?.Contains(k) != true;
            return new AttentionItem(k, kind, phase, item.Ref, item.Title, at, end, item.Clock == CalendarItem.Timed, reminding, priority, overdueDays, item.Link);
        }

        foreach (var item in items)
        {
            if (item.Kind == CalendarItem.Entry && finished.Contains(item.Id)) continue;
            var dayStart = item.Day.ToDateTime(TimeOnly.MinValue);
            var date = item.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (item.Kind == CalendarItem.Entry)
            {
                if (item.Clock == CalendarItem.Timed)
                {
                    var s = item.Day.ToDateTime(item.Start!.Value);
                    var e = item.End is { } en ? item.Day.ToDateTime(en) : s + BlockGrace;
                    var stamp = $"entry:{item.Id}:{date}T{item.Start.Value.ToString("HH:mm", CultureInfo.InvariantCulture)}";
                    AttentionItem? row = null;
                    if (now >= e) continue;
                    if (now >= s - BlockLead)
                        row = Row(item, DueReminder.BlockKind, now < s ? Soon : Started, stamp, s, item.End is null ? null : e, true, 10);
                    else if (item.Day == tomorrow && item.PairedTaskId is not null)
                        row = Row(item, DueReminder.BlockKind, Before, stamp + ":before", s, item.End is null ? null : e, true, 50);
                    else if (item.Day == today)
                        row = Row(item, DueReminder.BlockKind, Later, null, s, item.End is null ? null : e, false, 0);
                    if (row is null) continue;
                    if (item.Day == today) todays.Add(row);
                    else tomorrows.Add((row, 0, s));
                }
                else if (item.Day == today)
                {
                    todays.Add(item.Clock == CalendarItem.AllDay
                        ? Row(item, DueReminder.BlockKind, AllDayToday, $"entry:{item.Id}:{date}:allday", dayStart, null, true, 40)
                        : Row(item, DueReminder.BlockKind, Later, null, dayStart, null, false, 0));
                }
                continue;
            }

            // a deadline: T is its time, or the end of its day
            var due = item.Start is { } time
                ? $"{date}T{time.ToString("HH:mm", CultureInfo.InvariantCulture)}"
                : date;
            var at = item.Start is { } t2 ? item.Day.ToDateTime(t2) : dayStart;
            var limit = item.Start is { } t3 ? item.Day.ToDateTime(t3) : dayStart.AddDays(1);
            if (now >= limit)
            {
                // design 21, X11: kept (and reminding) until its day's midnight, then left to the Tasks page
                if (now >= OverdueUntil(item.Day)) continue;
                var days = today.DayNumber - item.Day.DayNumber;
                overdue.Add((Row(item, DueReminder.TaskKind, Overdue, $"deadline:{item.Id}:{due}:over", at, null, true, 30, days), limit));
            }
            else if (item.Day == today)
                todays.Add(Row(item, DueReminder.TaskKind, DueToday, $"deadline:{item.Id}:{due}:day", at, null, true, 20));
            else if (item.Day == tomorrow)
                tomorrows.Add((Row(item, DueReminder.TaskKind, DueTomorrow, $"deadline:{item.Id}:{due}:before", at, null, true, 60), 1, limit));
        }

        return overdue.OrderBy(o => o.Order).ThenBy(o => o.Row.Key, StringComparer.Ordinal).Select(o => o.Row)
            .Concat(todays)
            .Concat(tomorrows.OrderBy(t => t.Group).ThenBy(t => t.Order).ThenBy(t => t.Row.Key, StringComparer.Ordinal).Select(t => t.Row))
            .ToList();
    }

    /// <summary>The cards: reminding rows by priority, then time, then key.</summary>
    public static IReadOnlyList<AttentionItem> Cards(IEnumerable<AttentionItem> list) =>
        list.Where(a => a.Reminding).OrderBy(a => a.Priority).ThenBy(a => a.At).ThenBy(a => a.Key, StringComparer.Ordinal).ToList();
}

/// <summary>
/// Local reminders. Deliberately tiny: it polls the task store and raises one event
/// per task per run, so the UI can show it without owning a scheduler.
/// </summary>
public sealed class ReminderService : IDisposable
{
    private readonly ITaskStore _tasks;
    private readonly System.Threading.Timer _timer;
    private readonly HashSet<string> _fired = new();
    private readonly object _sync = new();

    public ReminderService(ITaskStore tasks, TimeSpan? interval = null)
    {
        _tasks = tasks;
        var period = interval ?? TimeSpan.FromSeconds(30);
        _timer = new System.Threading.Timer(_ => _ = CheckAsync(), null, TimeSpan.FromSeconds(2), period);
    }

    public event Action<string>? ReminderRaised;

    private async Task CheckAsync()
    {
        try
        {
            var items = await _tasks.ListAsync().ConfigureAwait(false);
            // the rule the demo application uses too (ReminderRules); this shell shows tasks only
            foreach (var reminder in ReminderRules.Due(items, [], DateTimeOffset.Now))
            {
                lock (_sync)
                {
                    if (!_fired.Add(reminder.Key)) continue;
                }
                // design 25, R10 (C11): "12月18日 周五 14:05"; this shell writes Chinese only
                var at = reminder.At.LocalDateTime;
                ReminderRaised?.Invoke($"提醒：#{reminder.Id} {reminder.Title}（{AnswerDates.When(at.Date, AnswerDates.Clock(at), null, false, code: "zh")}）");
            }
        }
        catch { /* a reminder must never crash the app */ }
    }

    public void Dispose() => _timer.Dispose();
}
