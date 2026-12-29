using System.Globalization;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Short / mid / long-term planning and the day/week calendar.
/// Every write is a proposal; the calendar and the hierarchy are read back from SQLite.
/// </summary>
public static class PlannerTools
{
    public const string TargetPlanAdd = "plans.add";
    public const string TargetScheduleAdd = "schedule.add";

    /// <summary>Replace a calendar block with a corrected one; the old row is archived, never deleted.</summary>
    public const string TargetScheduleUpdate = "schedule.update";

    /// <summary>Design 48, 4-4 R6: a notice says it is called off. The entry (or the task) goes to the archive, never deleted; the undo brings it back.</summary>
    public const string TargetScheduleArchive = "schedule.archive";
    public const string TargetTasksArchive = "tasks.archive";

    /// <summary>
    /// A block's title with its place at the end, the way a model and a card read it ("标题（地点：X）", "title (place: X)").
    /// Design 48, 4-10: the place is stored in its own column now (R1, R2); this is only how it is written out (R4).
    /// </summary>
    public static string TitleWithPlace(string title, string? place) => TitleWithPlace(title, place, PromptLanguage.Code == "en");

    /// <summary>The same in a language given (Fable 12-19, pending list line 1294: the window shows the place in its own language).</summary>
    public static string TitleWithPlace(string title, string? place, bool english) =>
        string.IsNullOrWhiteSpace(place) ? title : english ? $"{title} (place: {place.Trim()})" : $"{title}（地点：{place.Trim()}）";

    /// <summary>A block as a model and a card read it: its title with its place at the end (design 48, 4-10 R4).</summary>
    public static string Shown(ScheduleBlock block) => TitleWithPlace(block.Title ?? string.Empty, block.Place);

    /// <summary>The same, in this turn's answer language: an entry named in an answer in the chat (an English question gets no 「（地点：X）」).</summary>
    public static string Told(ScheduleBlock block) => Told(block.Title ?? string.Empty, block.Place);

    public static string Told(string title, string? place) =>
        string.IsNullOrWhiteSpace(place) ? title : PromptLanguage.A($"{title}（地点：{place.Trim()}）", $"{title} (place: {place.Trim()})", $"{title} (tempat: {place.Trim()})");

    /// <summary>A calendar item as a model and a card read it: its title with its place at the end (design 48, 4-10 R4).</summary>
    public static string Shown(CalendarItem item) => TitleWithPlace(item.Title, item.Place);

    /// <summary>
    /// Design 48, 4-10 R2: the title and the place a block is written with. A place given on its own wins; without one, a
    /// place at the end of the title (a card staged before the place column) is taken off it. A blank place is none.
    /// </summary>
    public static (string Title, string? Place) TitleAndPlace(string title, string? place)
    {
        title ??= string.Empty;
        var given = string.IsNullOrWhiteSpace(place) ? null : place.Trim();
        var (bare, fromTitle) = SplitPlace(title);
        if (fromTitle is null || bare.Length == 0) return (title, given);
        if (given is null) return (bare, fromTitle);
        // the same place twice is said once; a different one in the title is part of the title
        return string.Equals(fromTitle, given, StringComparison.Ordinal) ? (bare, given) : (title, given);
    }

    /// <summary>The reverse of <see cref="TitleWithPlace"/>: reads "（地点：X）" and " (place: X)" off the end.</summary>
    public static (string Title, string? Place) SplitPlace(string title)
    {
        var text = (title ?? "").TrimEnd();
        foreach (var (open, close) in new[] { ("（地点：", "）"), (" (place: ", ")"), (" (tempat: ", ")") })
        {
            if (!text.EndsWith(close, StringComparison.Ordinal)) continue;
            var at = text.LastIndexOf(open, StringComparison.Ordinal);
            if (at <= 0) continue;
            var place = text[(at + open.Length)..^close.Length].Trim();
            return (text[..at].TrimEnd(), place.Length == 0 ? null : place);
        }

        // "Visa office @ Admin building", as students write it themselves (12-27)
        if (text.LastIndexOf(" @ ", StringComparison.Ordinal) is > 1 and var by && text[(by + 3)..].Trim() is { Length: > 0 and <= 60 } where && !System.Text.RegularExpressions.Regex.IsMatch(where, @"\.(?!\d)")) return (text[..by].TrimEnd(), where);
        return (text, null);
    }

    public static IEnumerable<ITool> Create(ISandbox sandbox, IApprovalGate gate, ITaskStore tasks, IScheduleStore schedule)
    {
        yield return new DelegateTool(
            new ToolDescriptor("plan.add",
                "Propose a plan item at a horizon: long (semester goal), mid (this month/week), short (today/tomorrow). Requires confirmation.",
                new[]
                {
                    new ToolParameter("title", "string", "What the plan item is", true),
                    new ToolParameter("level", "string", "long | mid | short", true),
                    new ToolParameter("due", "string", "Target date, e.g. 2026-12-27"),
                    new ToolParameter("parentId", "int", "Id of the longer-horizon item this belongs to"),
                }, ToolKind.Write),
            async (args, _) =>
            {
                args.TryGetValue("title", out var title);
                if (string.IsNullOrWhiteSpace(title)) return ToolResult.Fail("title is required");
                args.TryGetValue("level", out var rawLevel);
                if (!TryParseLevel(rawLevel, out var level))
                    return ToolResult.Fail(PromptLanguage.L($"level 只能是 long / mid / short（收到 '{rawLevel}'）",
                        $"level must be long / mid / short (got '{rawLevel}')"));
                args.TryGetValue("due", out var due);
                due = RelativeDates.Normalize(due, DateTime.Today); // "周五前" becomes the date
                if (BuiltinTools.UnreadableDue(due) is { } refusal) return refusal; // design 12, F15
                int? parent = args.TryGetValue("parentId", out var p) && int.TryParse(p, out var pid) ? pid : null;

                var payload = JsonSerializer.Serialize(new { title, due, level, parentId = parent });
                if (BuiltinTools.WaitingAlready(gate, TargetPlanAdd, payload) is { } same) return BuiltinTools.NotStagedAgain(same);
                var proposal = gate.Propose(PromptLanguage.L($"新增计划：{title}", $"Plan: {title}", $"Pelan: {title}"),
                    $"horizon={level}" + (due is null ? "" : $", due {due}"), TargetPlanAdd, payload);
                await sandbox.AppendThoughtAsync($"proposed plan item '{title}' ({level}) -> {proposal.Id}").ConfigureAwait(false);
                return ToolResult.Ok0($"staged as proposal {proposal.Id}. Waiting for confirmation.", proposal);
            });

        yield return new DelegateTool(
            new ToolDescriptor("plan.tree", "Show the plan as three horizons: long-term goals, mid-term items, short-term actions.",
                Array.Empty<ToolParameter>(), ToolKind.Read),
            async (_, ct) =>
            {
                var items = await tasks.ListAsync(ct).ConfigureAwait(false);
                if (items.Count == 0) return ToolResult.Ok0("(no plan items)");

                var sb = new StringBuilder();
                foreach (var (level, label) in new[]
                    {
                        ("long", PromptLanguage.L("长期", "Long-term")),
                        ("mid", PromptLanguage.L("中期", "Mid-term")),
                        ("short", PromptLanguage.L("短期", "Short-term")),
                    })
                {
                    var group = items.Where(t => t.Level == level).ToList();
                    if (group.Count == 0) continue;
                    sb.AppendLine(PromptLanguage.L($"{label}（{level}，{group.Count} 项）", $"{label} ({level}, {group.Count} items)", $"{label} ({level}, {group.Count} item)"));
                    foreach (var t in group)
                    {
                        var parent = t.ParentId is null ? "" : PromptLanguage.L($"  ↳ 属于 #{t.ParentId}", $"  ↳ part of #{t.ParentId}");
                        var due = string.IsNullOrWhiteSpace(t.Due) ? "" : $"  due {t.Due}";
                        sb.AppendLine($"  #{t.Id} {(t.Done ? "[x]" : "[ ]")} {t.Title}{due}{parent}");
                    }
                    sb.AppendLine();
                }
                return ToolResult.Ok0(sb.ToString().TrimEnd(), items);
            });

        yield return new DelegateTool(
            new ToolDescriptor("schedule.add",
                "Propose a calendar block. Requires confirmation, like every other write. "
                + "date MUST be the literal form yyyy-MM-dd (example: 2026-12-27). "
                + "start and end MUST be the literal form HH:mm (example: 09:00), never a full date-time.",
                new[]
                {
                    new ToolParameter("date", "string", "yyyy-MM-dd, e.g. 2026-12-27", true),
                    new ToolParameter("start", "string", "HH:mm, e.g. 09:00", true),
                    new ToolParameter("end", "string", "HH:mm, e.g. 11:00", true),
                    new ToolParameter("title", "string", "What happens in this block", true),
                    new ToolParameter("place", "string", "Where it happens, only if the user or the source said so; never invent one"),
                    new ToolParameter("taskId", "int", "Optional task this block serves"),
                }, ToolKind.Write),
            async (args, ct) =>
            {
                args.TryGetValue("date", out var dateRaw);
                dateRaw = RelativeDates.Normalize(dateRaw, DateTime.Today); // "下周三" becomes the date
                args.TryGetValue("start", out var startRaw);
                args.TryGetValue("end", out var endRaw);
                startRaw = SpokenTimes.Normalize(startRaw); // "下午两点" becomes 14:00
                endRaw = SpokenTimes.Normalize(endRaw);
                args.TryGetValue("title", out var title);

                if (!TryNormalizeWhen(dateRaw, startRaw, out var date, out var start, out var startNote))
                    return ToolResult.Fail(PromptLanguage.L($"start 读不成 HH:mm：'{startRaw}'",
                        $"start cannot be read as HH:mm: '{startRaw}'"));
                if (!TryNormalizeWhen(dateRaw, endRaw, out var date2, out var end, out _))
                    return ToolResult.Fail(PromptLanguage.L($"end 读不成 HH:mm：'{endRaw}'",
                        $"end cannot be read as HH:mm: '{endRaw}'"));
                if (date is null) date = date2;
                if (date is null) return ToolResult.Fail(PromptLanguage.L("date 缺失，也没法从 start/end 推出来",
                    "date is missing and cannot be worked out from start/end"));
                if (string.IsNullOrWhiteSpace(title)) return ToolResult.Fail("title is required");
                // 22a C1: this turn changes an entry that is in the calendar; nothing new is added
                if (TurnWords.AddsRefusedFor is not null)
                    return ToolResult.Fail(PromptLanguage.L("这一轮是改日历里已有的一条，不新加日程。", "This turn changes an entry already in the calendar; no new block is added."));
                // design 22a, S4 (design 22, R25): the one date and time the student said win over what the model wrote
                if (start is not null && end is not null) (date, start, end) = TurnWords.Hold(date, start, end);
                if (TurnWords.AddedBefore(title!, date)) return BuiltinTools.SameThisTurn();

                // End before start means the block crosses midnight; keep it explicit rather than guessing.
                if (TimeSpan.TryParseExact(start, @"hh\:mm", CultureInfo.InvariantCulture, out var s) &&
                    TimeSpan.TryParseExact(end, @"hh\:mm", CultureInfo.InvariantCulture, out var e) &&
                    e <= s)
                    return ToolResult.Fail(PromptLanguage.L($"end ({end}) 必须晚于 start ({start})",
                        $"end ({end}) must be later than start ({start})"));

                int? taskId = args.TryGetValue("taskId", out var t) && int.TryParse(t, out var tid) ? tid : null;
                // Serialize as plain strings: a DateTime would round-trip as "...T00:00:00"
                // and never match a stored "yyyy-MM-dd" key.
                args.TryGetValue("place", out var placeRaw);
                var place = string.IsNullOrWhiteSpace(placeRaw) ? null : placeRaw.Trim();
                var payload = JsonSerializer.Serialize(new { date, start, end, title, place, taskId });
                if (BuiltinTools.WaitingAlready(gate, TargetScheduleAdd, payload) is { } same) return BuiltinTools.NotStagedAgain(same);
                var note = startNote is null ? "" : PromptLanguage.L($"（{startNote}）", $" ({startNote})");
                var shown = TitleWithPlace(title!, place);
                var proposal = gate.Propose($"Block {date} {start}-{end}: {shown}", "calendar block" + note, TargetScheduleAdd, payload);
                await sandbox.AppendThoughtAsync($"proposed block {date} {start}-{end} '{shown}' -> {proposal.Id}").ConfigureAwait(false);
                return ToolResult.Ok0($"staged as proposal {proposal.Id}: {date} {start}-{end} {shown}. Waiting for confirmation.", proposal);
            });

        yield return new DelegateTool(
            new ToolDescriptor("schedule.day", "Show one day's calendar blocks and the tasks due that day.",
                new[] { new ToolParameter("date", "string", "yyyy-MM-dd; defaults to today") },
                ToolKind.Read),
            async (args, ct) =>
            {
                var date = args.TryGetValue("date", out var d) && TryParseDate(d, out var parsed)
                    ? parsed
                    : DateTime.Today;
                var key = date.ToString("yyyy-MM-dd");
                var blocks = await schedule.ListDayAsync(key, ct).ConfigureAwait(false);
                var allTasks = await tasks.ListAsync(ct).ConfigureAwait(false);
                // design 12, F16: the same list as the calendar page (pairs, all-day entries and deadline times as it shows them)
                var day = DateOnly.FromDateTime(date);
                var items = CalendarItems.Build(allTasks, blocks, day, day);
                var entries = items.Where(i => i.Kind == CalendarItem.Entry).ToList();
                var due = items.Where(i => i.Kind != CalendarItem.Entry).ToList();

                var sb = new StringBuilder(PromptLanguage.L($"{key}（{WeekdayZh(date)}）\n", $"{key} ({WeekdayZh(date)})\n"));
                if (entries.Count == 0) sb.AppendLine(PromptLanguage.L("  日程：空", "  Calendar: empty"));
                foreach (var e in entries)
                    sb.AppendLine($"  {ClockOf(e)}  {Shown(e)}{HasLink(e)}{(e.PairedTaskId is { } paired ? $"  (#{paired})" : "")}");
                if (due.Count > 0)
                {
                    sb.AppendLine(PromptLanguage.L("  当天截止：", "  Deadline that day: ")
                        + string.Join(PromptLanguage.L("；", "; "), due.Select(t => $"#{t.Id} {t.Title}{(t.Start is { } at ? " " + at.ToString("HH:mm", CultureInfo.InvariantCulture) : "")}")));
                }
                return ToolResult.Ok0(sb.ToString().TrimEnd(), blocks);
            });

        yield return new DelegateTool(
            new ToolDescriptor("schedule.week", "Show the week containing a date: blocks per day plus items due.",
                new[] { new ToolParameter("date", "string", "Any date in the week, yyyy-MM-dd; defaults to today") },
                ToolKind.Read),
            async (args, ct) =>
            {
                var anchor = args.TryGetValue("date", out var d) && TryParseDate(d, out var parsed) ? parsed : DateTime.Today;
                var monday = anchor.AddDays(-((int)anchor.DayOfWeek + 6) % 7);
                var sunday = monday.AddDays(6);
                var blocks = await schedule.ListRangeAsync(monday.ToString("yyyy-MM-dd"), sunday.ToString("yyyy-MM-dd"), ct)
                    .ConfigureAwait(false);
                var allTasks = await tasks.ListAsync(ct).ConfigureAwait(false);
                // design 12, F16: the same list as the calendar page
                var week = CalendarItems.Build(allTasks, blocks, DateOnly.FromDateTime(monday), DateOnly.FromDateTime(sunday));

                var sb = new StringBuilder(PromptLanguage.L($"本周 {monday:MM-dd} ~ {sunday:MM-dd}\n",
                    $"This week {monday:MM-dd} ~ {sunday:MM-dd}\n", $"Minggu ini {monday:MM-dd} ~ {sunday:MM-dd}\n"));
                for (var i = 0; i < 7; i++)
                {
                    var day = monday.AddDays(i);
                    var on = week.Where(x => x.Day == DateOnly.FromDateTime(day)).ToList();
                    if (on.Count == 0) continue;
                    sb.AppendLine($"{day:MM-dd} {WeekdayZh(day)}");
                    foreach (var e in on.Where(x => x.Kind == CalendarItem.Entry)) sb.AppendLine($"   {ClockOf(e)} {Shown(e)}{HasLink(e)}");
                    foreach (var dl in on.Where(x => x.Kind != CalendarItem.Entry))
                        sb.AppendLine($"   due #{dl.Id} {dl.Title}{(dl.Start is { } at ? " " + at.ToString("HH:mm", CultureInfo.InvariantCulture) : "")}");
                }
                if (sb.Length < 40) sb.AppendLine(PromptLanguage.L("（本周没有安排）", "(nothing planned this week)"));
                return ToolResult.Ok0(sb.ToString().TrimEnd(), blocks);
            });
    }

    /// <summary>
    /// Design 26, R21: an entry with a class link says so; the address itself never goes into a tool's text. (The blocks a
    /// tool returns as its data are not written into any prompt: only a proposal and knowledge hits are read back.)
    /// </summary>
    private static string HasLink(CalendarItem e) => e.Link is null ? string.Empty : PromptLanguage.L("（有链接）", " (has link)");

    /// <summary>"09:00-11:00", 全天 / all day, or the stored text when the clock cannot be read.</summary>
    private static string ClockOf(CalendarItem e) =>
        e.Clock == CalendarItem.AllDay ? PromptLanguage.L("全天", "all day")
        : e.Clock == CalendarItem.Timed && e.Start is { } s
            ? s.ToString("HH:mm", CultureInfo.InvariantCulture) + (e.End is { } en ? "-" + en.ToString("HH:mm", CultureInfo.InvariantCulture) : "")
            : e.RawTime;

    private static bool TryParseDate(string? value, out DateTime date)
        => DateTime.TryParseExact(value?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool TryParseTime(string? value, out TimeSpan time)
        => TimeSpan.TryParseExact(value?.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out time);

    /// <summary>
    /// Strict on purpose: a wrong level must be reported, not silently downgraded to 'short'.
    /// Numeric indices are accepted because small models frequently emit an enum index
    /// (0 = longest horizon) instead of the word, and refusing them wastes every turn.
    /// </summary>
    private static bool TryParseLevel(string? raw, out string level)
    {
        switch ((raw ?? "").Trim().ToLowerInvariant())
        {
            case "long" or "长期" or "long-term" or "0":
                level = "long"; return true;
            case "mid" or "medium" or "中期" or "mid-term" or "medium-term" or "1":
                level = "mid"; return true;
            case "short" or "短期" or "short-term" or "2":
                level = "short"; return true;
            default:
                level = ""; return false;
        }
    }

    /// <summary>
    /// Small models put a full date-time where HH:mm belongs ("2026-12-27T09:00:00")
    /// or leave date empty. Normalise instead of failing, and say so in the proposal.
    /// </summary>
    private static bool TryNormalizeWhen(string? dateRaw, string? whenRaw, out string? date, out string time, out string? note)
    {
        date = null;
        time = "";
        note = null;

        if (TryParseDate(dateRaw, out var d)) date = d.ToString("yyyy-MM-dd");

        var s = whenRaw?.Trim();
        if (string.IsNullOrEmpty(s)) return false;

        if (TimeSpan.TryParse(s, CultureInfo.InvariantCulture, out var ts) && ts < TimeSpan.FromDays(1))
        {
            time = $"{(int)ts.TotalHours:00}:{ts.Minutes:00}";
            return true;
        }

        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            time = dt.ToString("HH:mm");
            if (date is null)
            {
                date = dt.ToString("yyyy-MM-dd");
                note = PromptLanguage.L($"从 '{s}' 推导日期与时间", $"date and time worked out from '{s}'");
            }
            return true;
        }

        return false;
    }

    private static string WeekdayZh(DateTime d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => PromptLanguage.L("周一", "Mon"),
        DayOfWeek.Tuesday => PromptLanguage.L("周二", "Tue"),
        DayOfWeek.Wednesday => PromptLanguage.L("周三", "Wed"),
        DayOfWeek.Thursday => PromptLanguage.L("周四", "Thu"),
        DayOfWeek.Friday => PromptLanguage.L("周五", "Fri"),
        DayOfWeek.Saturday => PromptLanguage.L("周六", "Sat"),
        _ => PromptLanguage.L("周日", "Sun")
    };
}
