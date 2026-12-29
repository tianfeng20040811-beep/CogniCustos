using System.Globalization;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Where a portal deadline stands on this computer.</summary>
public enum PortalItemState { Seen, Waiting, InTasks, NotTaken }

/// <summary>One deadline the portal read found (an assignment or a test), as stored on this computer.</summary>
public sealed record PortalLocalItem(string Course, PortalEventKind Kind, string Title, string Due, string? Time, PortalItemState State);

/// <summary>What the last reads left on this computer: no network is touched to build it.</summary>
public sealed record PortalLocalView(PortalReadRow? LastRead, IReadOnlyList<PortalLocalItem> Upcoming, IReadOnlyList<string> WaitingFiles, int WaitingCards, bool ReadBefore = false);

public sealed partial class PortalService
{
    /// <summary>Deviation list A24: the stored deadlines from <paramref name="today"/> on, the waiting cards and the last read.</summary>
    public PortalLocalView LocalView(DateOnly today, int max = 15)
    {
        var last = Log?.LastWithPages();
        if (_ledger is null) return new PortalLocalView(last, [], [], 0);
        var waiting = _ledger.Waiting();
        var waitingEvents = waiting.Where(w => w.EventId is not null).Select(w => w.EventId!.Value).ToHashSet();
        var items = _ledger.Upcoming(today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), max * 3)
            .Where(e => e.Kind is PortalEventKind.Assignment or PortalEventKind.Test)
            .Take(max)
            .Select(e => new PortalLocalItem(e.Course, e.Kind, e.Title, e.Due!, e.DueTime,
                e.TaskId is not null ? PortalItemState.InTasks
                : waitingEvents.Contains(e.Id) ? PortalItemState.Waiting
                : e.Decision == "declined" ? PortalItemState.NotTaken
                : PortalItemState.Seen))
            .ToList();
        var files = waiting.Where(w => w.Kind == PortalStagedKind.File).Select(w => w.Title).ToList();
        // the read rows go after 90 days, what was read stays: with any of it here, "never read on this computer" would be false
        return new PortalLocalView(last, items, files, waiting.Count, waiting.Count > 0 || _ledger.Upcoming("0001-01-01", 1).Count > 0);
    }
}

/// <summary>
/// Deviation list A24, F1 step 2 (定方案说明 4.5): the school portal as tools of the read-only "web" MCP service.
/// <c>portal.status</c> reads only what earlier reads stored on this computer. <c>portal.read</c> starts one read the
/// way the settings button does (same path, same read record and access log); what it finds goes to To confirm as
/// before. Neither writes anything itself, so both are read tools and the read-only service offers them.
/// </summary>
public static class PortalTools
{
    public const string StatusName = "portal.status";
    public const string ReadName = "portal.read";

    public static ITool Status(PortalService portal, Func<DateTime> now) => new StatusTool(portal, now);

    /// <param name="read">The host's one read (the settings' 读取一次), answering one sentence about how it ended.</param>
    public static ITool Read(Func<CancellationToken, Task<string>> read, PortalService portal, Func<DateTime> now) => new ReadTool(read, portal, now);

    /// <summary>The view in the words the model reads (and may pass on).</summary>
    public static string Describe(PortalLocalView view, DateTime now)
    {
        var lines = new List<string>();
        lines.Add(view.LastRead is { } last
            ? PromptLanguage.L($"上次读取门户：{Day(last.StartedAt.LocalDateTime)} {last.StartedAt.LocalDateTime:HH:mm}，读了 {last.PagesRead} 页。",
                $"Last portal read: {Day(last.StartedAt.LocalDateTime)} {last.StartedAt.LocalDateTime:HH:mm}, {last.PagesRead} pages.",
                $"Bacaan portal terakhir: {Day(last.StartedAt.LocalDateTime)} {last.StartedAt.LocalDateTime:HH:mm}, {last.PagesRead} halaman.")
            : view.ReadBefore
                ? PromptLanguage.L($"最近 {PortalReadLog.KeepDays} 天没有读过门户，下面是更早读到的。", $"The portal has not been read in the last {PortalReadLog.KeepDays} days; below is what earlier reads found.",
                    $"Portal tidak dibaca dalam {PortalReadLog.KeepDays} hari kebelakangan ini; yang berikut ditemui dalam bacaan terdahulu.")
                : NeverRead());

        if (view.Upcoming.Count == 0)
            lines.Add(PromptLanguage.L("读到的内容里，今天以后没有要交的作业或测验。", "Nothing to hand in and no test from today on in what was read."));
        else
        {
            lines.Add(PromptLanguage.L("今天以后要交的作业和测验（照门户上读到的）：", "Assignments and tests from today on (as read from the portal):"));
            foreach (var i in view.Upcoming)
            {
                var kind = i.Kind == PortalEventKind.Test ? PromptLanguage.L("测验", "test") : PromptLanguage.L("作业", "assignment");
                var state = i.State switch
                {
                    PortalItemState.InTasks => PromptLanguage.L("已在任务里", "already in the tasks"),
                    PortalItemState.Waiting => PromptLanguage.L("在待确认里", "waiting in To confirm"),
                    PortalItemState.NotTaken => PromptLanguage.L("学生没有采用", "not taken by the student"),
                    _ => PromptLanguage.L("没有放进任务", "not in the tasks"),
                };
                var when = DateTime.TryParseExact(i.Due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? Day(d) : i.Due;
                if (!string.IsNullOrWhiteSpace(i.Time)) when += " " + i.Time;
                lines.Add($"- {when} {i.Course} {kind}" + PromptLanguage.L($"：{i.Title}（{state}）", $": {i.Title} ({state})"));
            }
        }

        if (view.WaitingCards > 0)
            lines.Add(PromptLanguage.L($"待确认里有 {view.WaitingCards} 张门户卡，学生确认后才会写进任务和日历。",
                $"{view.WaitingCards} portal cards wait in To confirm; nothing is written until the student confirms."));
        if (view.WaitingFiles.Count > 0)
            lines.Add(PromptLanguage.L("其中课件：", "Course files among them: ") + string.Join(PromptLanguage.L("、", ", "), view.WaitingFiles.Take(5)));
        return string.Join('\n', lines);
    }

    private static string NeverRead() => PromptLanguage.L("这台电脑上还没有读过学校门户（要先在 设置 › 学校门户 里登录并读取）。",
        "The school portal has not been read on this computer yet (sign in and read it in Settings › School portal first).");

    /// <summary>Design 50, A7: the lookup says that nothing was ever read here.</summary>
    public static bool SaysNeverRead(string status) => (status ?? string.Empty).StartsWith(NeverRead(), StringComparison.Ordinal);

    private static readonly System.Text.RegularExpressions.Regex PortalWord = new(@"门户|\bportal\b|(?<![a-z])e-?learn",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex DueWord = new(
        @"作业|测验|小测|考试|截止|要交|交了|到期|\b(?:deadlines?|due(?!\s+to\b)|assignments?|quiz(?:zes)?|tests?|exams?|submit(?:ted)?|submissions?|tugasan|kuiz)\b",
        // review A3 (12-07): English words as whole words ("example", "latest", "due to" are not about what is due)
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex ReadWord = new(
        @"重新读|再读|读一下|读一次|读取|刷新|同步|更新一下|看看有没有新|有没有新的|\b(?:re-?read|refresh|sync|check (?:it |the portal )?again|read (?:it |the portal )?(?:again|now|once))\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// A question about the portal's assignments, deadlines or tests (the chat attaches <c>portal.status</c> for it).
    /// Review S2: the portal named as a word ("relearn" is not e-learn), and the message is about what is due, so stored
    /// deadlines are not sent along with unrelated questions.
    /// </summary>
    public static bool IsPortalQuestion(string? message) =>
        message is { Length: > 0 } && PortalWord.IsMatch(message) && (DueWord.IsMatch(message) || ReadWord.IsMatch(message));

    /// <summary>Review S3/C7: the student's own words ask to read the portal again now; only then may <c>portal.read</c> go online.</summary>
    public static bool AsksToRead(string? message) =>
        message is { Length: > 0 } && PortalWord.IsMatch(message) && ReadWord.IsMatch(message);

    /// <summary>What the chat adds under the student's question: the program's lookup, to answer from and nothing beyond.</summary>
    public static string Block(string status) => PromptLanguage.L(
        "（学校门户：程序刚用 portal.status 查了这台电脑上存下的内容，照下面回答，没列出来的不要编）\n" + status,
        "(School portal: the program just looked up what is stored on this computer with portal.status; answer from it and add nothing that is not listed)\n" + status);

    private static string Day(DateTime d) =>
        PromptLanguage.L(d.ToString("M月d日 ddd", CultureInfo.GetCultureInfo("zh-CN")), d.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-US")), MalayDates.Day(d));

    private sealed class StatusTool(PortalService portal, Func<DateTime> now) : ITool
    {
        public ToolDescriptor Describe() => new(
            StatusName,
            "What the school portal reads left on this computer: assignments and tests due from today on, portal cards waiting in To confirm, and when the portal was last read. Does not go online. Use it first for questions about the portal's assignments, deadlines or tests.",
            [],
            ToolKind.Read);

        public Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
        {
            var at = now();
            var view = portal.LocalView(DateOnly.FromDateTime(at));
            return Task.FromResult(ToolResult.Ok0(PortalTools.Describe(view, at), view));
        }
    }

    private sealed class ReadTool(Func<CancellationToken, Task<string>> read, PortalService portal, Func<DateTime> now) : ITool
    {
        public ToolDescriptor Describe() => new(
            ReadName,
            "Read the school portal once now, only when the student asks to check it again. Goes online like Settings › School portal › Read once; new deadlines go to To confirm as usual. Says plainly when it cannot read (offline, not signed in).",
            [],
            ToolKind.Read);

        public async Task<ToolResult> InvokeAsync(IReadOnlyDictionary<string, string> args, CancellationToken ct = default)
        {
            string sentence;
            try
            {
                sentence = await read(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // the host answers in values; a throw is "that did not work", never a crash of the turn
                sentence = PromptLanguage.L($"这次没能读取门户（{ex.GetType().Name}）。", $"The portal could not be read this time ({ex.GetType().Name}).", $"Portal tidak dapat dibaca kali ini ({ex.GetType().Name}).");
            }

            var at = now();
            var view = portal.LocalView(DateOnly.FromDateTime(at));
            return ToolResult.Ok0(sentence + "\n" + PortalTools.Describe(view, at), view);
        }
    }
}
