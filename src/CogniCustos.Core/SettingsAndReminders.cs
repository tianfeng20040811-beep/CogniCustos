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

    /// <summary>
    /// Folder for the big things (database, knowledge base, models, downloaded material). Null
    /// means "inside the per-user folder"; the settings themselves never follow this.
    /// </summary>
    public string? DataRoot { get; init; }

    /// <summary>Which local inference the app should use: the bundled one or the user's Ollama.</summary>
    public string LocalModelSource { get; init; } = "builtin";

    /// <summary>File name of the bundled model last installed (which size the person picked).</summary>
    public string? LocalModelFile { get; init; }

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
    public bool UseThunderbird { get; init; } = true;

    /// <summary>
    /// Thunderbird folders the user turned off ("account/folder"). Null or empty means
    /// "read everything that was found", so a fresh profile needs no configuration.
    /// </summary>
    public System.Collections.Generic.List<string>? MutedMailFolders { get; init; }

    /// <summary>Email accounts the daily fetch may read (advanced manual IMAP; see <see cref="EmailAccount"/>).</summary>
    public System.Collections.Generic.List<EmailAccount>? EmailAccounts { get; init; }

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

    /// <summary>Study plan: the blocks the student left out of the waiting draft.</summary>
    public PlanLeftOut? StudyPlanLeftOut { get; init; }

    /// <summary>Any OpenAI-compatible endpoint. Ollama's /v1 shim works for testing the outbound gate.</summary>
    public string? CloudBaseUrl { get; init; }
    public string? CloudModel { get; init; } = "qwen2.5:7b";
    public string? CloudApiKey { get; init; }
}

/// <summary>A study plan subject colour: every task whose name contains the subject takes colour number Hue.</summary>
public sealed record PlanSubjectColor(string Subject, int Hue);

/// <summary>Which blocks (by key) of the waiting study plan the student left out.</summary>
public sealed record PlanLeftOut(string ProposalId, System.Collections.Generic.List<string> Blocks);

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

    public static AppSettings Load(string path)
    {
        if (!File.Exists(path)) return new AppSettings { SchemaVersion = CurrentVersion };

        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options)
                           ?? new AppSettings();
            return SettingsMigrations.Apply(settings) with { SchemaVersion = CurrentVersion };
        }
        catch (Exception)
        {
            // an unreadable file must not be silently thrown away: keep a copy, then start clean
            TryKeepBroken(path);
            return new AppSettings { SchemaVersion = CurrentVersion };
        }
    }

    public static void Save(string path, AppSettings settings)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path,
            JsonSerializer.Serialize(settings with { SchemaVersion = CurrentVersion }, Options));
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
public sealed record DueReminder(string Kind, int Id, string Title, DateTimeOffset At, DateTimeOffset? End)
{
    public const string BlockKind = "block";
    public const string TaskKind = "task";

    /// <summary>One key per item and time: a block moved to another time reminds again.</summary>
    public string Key => $"{Kind}:{Id}:{At.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)}";
}

/// <summary>
/// When something reminds the student (plan B5, proposal case T9). Pure: the caller gives the
/// clock and remembers what it already showed, so the timer below and the demo application
/// share one rule.
/// </summary>
public static class ReminderRules
{
    /// <summary>A calendar block reminds from this long before it starts …</summary>
    public static readonly TimeSpan BlockLead = TimeSpan.FromMinutes(15);

    /// <summary>… until this long after it started; later than that it is no reminder any more.</summary>
    public static readonly TimeSpan BlockGrace = TimeSpan.FromMinutes(5);

    /// <summary>A task reminds while it is due within this long …</summary>
    public static readonly TimeSpan TaskLead = TimeSpan.FromHours(24);

    /// <summary>… or at most this long overdue.</summary>
    public static readonly TimeSpan TaskOverdue = TimeSpan.FromHours(12);

    /// <summary>Everything that should remind at <paramref name="now"/>, soonest first.</summary>
    public static IReadOnlyList<DueReminder> Due(IEnumerable<TaskItem> tasks, IEnumerable<ScheduleBlock> blocks, DateTimeOffset now)
    {
        var due = new List<DueReminder>();
        foreach (var block in blocks)
        {
            if (!TryParseLocal(block.Date, block.Start, out var start)) continue;
            if (now < start - BlockLead || now > start + BlockGrace) continue;
            DateTimeOffset? end = TryParseLocal(block.Date, block.End, out var e) && e > start ? e : null;
            due.Add(new DueReminder(DueReminder.BlockKind, block.Id, block.Title, start, end));
        }

        foreach (var task in tasks)
        {
            if (task.Done || string.IsNullOrWhiteSpace(task.Due)) continue;
            if (!DateTimeOffset.TryParse(task.Due, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at)) continue;
            // a deadline written as a date only is due through that day, not at its first minute
            var last = task.Due.Trim().Length == 10 && at.TimeOfDay == TimeSpan.Zero ? at.AddDays(1) : at;
            if (at - now > TaskLead || now - last > TaskOverdue) continue;
            due.Add(new DueReminder(DueReminder.TaskKind, task.Id, task.Title, at, null));
        }

        return due.OrderBy(r => r.At).ToList();
    }

    private static bool TryParseLocal(string date, string time, out DateTimeOffset at)
    {
        at = default;
        if (!DateTime.TryParseExact(date + " " + time, ["yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm"], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out var local))
            return false;
        at = new DateTimeOffset(local);
        return true;
    }
}

/// <summary>
/// Local reminders. Deliberately tiny: it polls the task store and raises one event
/// per task per run, so the UI can show it without owning a scheduler.
/// </summary>
public sealed class ReminderService : IDisposable
{
    private readonly ITaskStore _tasks;
    private readonly System.Threading.Timer _timer;
    private readonly HashSet<int> _fired = new();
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
                    if (!_fired.Add(reminder.Id)) continue;
                }
                ReminderRaised?.Invoke($"提醒：#{reminder.Id} {reminder.Title}（{reminder.At:MM-dd HH:mm}）");
            }
        }
        catch { /* a reminder must never crash the app */ }
    }

    public void Dispose() => _timer.Dispose();
}
