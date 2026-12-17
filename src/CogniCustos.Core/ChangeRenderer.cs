using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Turns a change into the sentence a human confirms (docs/PARTITION-MODEL.md §6.4:
/// render the fields that are about to be written, not a summary).
///
/// The renderer never applies anything: it only reads the payload, so a malformed
/// payload shows up as a problem here instead of after the user pressed confirm.
/// </summary>
public static class ChangeRenderer
{
    /// <summary>
    /// 12-17 (coordinator's ruling on line C's report, 待定 887): the line as the answer says it, in this turn's answer language.
    /// A card shows <see cref="Describe"/> in the interface language; the program's sentence in the answer ("Put under To
    /// confirm: …") is in one language, the answer's, so an English question on a Chinese screen no longer reads
    /// "Put under To confirm: 日程 3月2日 周二 …".
    /// </summary>
    public static ChangeNarrative DescribeInAnswer(Change change)
    {
        var was = _inAnswer;
        _inAnswer = true;
        try
        {
            return Describe(change);
        }
        finally
        {
            _inAnswer = was;
        }
    }

    /// <summary>Set by <see cref="DescribeInAnswer"/> for the one call it makes; <see cref="Describe"/> never awaits, so the thread is enough.</summary>
    [ThreadStatic] private static bool _inAnswer;

    /// <summary>The interface language, or this turn's answer language inside <see cref="DescribeInAnswer"/>.</summary>
    private static string T(string zh, string en) => _inAnswer ? PromptLanguage.A(zh, en) : PromptLanguage.L(zh, en);

    public static ChangeNarrative Describe(Change change)
    {
        try
        {
            // the constants, not literals: "plans.add" vs "plan.add" is exactly the kind
            // of typo that would leave a card saying "unknown change" while applying fine
            return change.Target.ToLowerInvariant() switch
            {
                BuiltinTools.TargetTasksAdd => TasksAdd(change),
                PlannerTools.TargetPlanAdd => PlanAdd(change),
                PlannerTools.TargetScheduleAdd => ScheduleAdd(change),
                BuiltinTools.TargetTasksComplete => TasksComplete(change),
                BuiltinTools.TargetKbIndex => KbIndex(change),
                BuiltinTools.TargetTasksUpdate => TasksUpdate(change),
                PlannerTools.TargetScheduleUpdate => ScheduleUpdate(change),
                PortalProposals.TargetFile => PortalFile(change),
                PortalProposals.TargetArchive => PortalArchive(change),
                PortalProposals.TargetAdd => PortalAdd(change),
                PortalProposals.TargetRetime => PortalRetime(change),
                _ => new ChangeNarrative(change.Target, change.Target,
                    T($"未知变更类型 {change.Target}", $"Unknown change type {change.Target}"),
                    T("这类改动没有对应的显示方式", "No way to show this kind of change")),
            };
        }
        catch (Exception ex)
        {
            return new ChangeNarrative(change.Target, change.Target,
                T($"读不懂 {change.Target}", $"Cannot read {change.Target}"), ex.Message);
        }
    }

    private static ChangeNarrative TasksAdd(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        var due = Optional(doc, "due");
        var level = Optional(doc, "level") ?? "short";
        var line = T(
            $"新增任务「{title}」（{Level(level)}）" + (due is null ? "" : $"，截止 {WithWeekday(due, due)}"),
            $"New task \"{title}\" ({Level(level)})" + (due is null ? "" : $", due {WithWeekday(due, due)}"));
        return new ChangeNarrative(change.Target, T("任务", "Task"), line, null);
    }

    private static ChangeNarrative PlanAdd(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        var level = Optional(doc, "level") ?? "short";
        var due = Optional(doc, "due");
        var parent = doc.RootElement.TryGetProperty("parentId", out var p) && p.ValueKind == JsonValueKind.Number
            ? p.GetInt32().ToString()
            : null;
        var line = T(
            $"新增计划「{title}」（{Level(level)}）"
            + (due is null ? "" : $"，截止 {WithWeekday(due, due)}")
            + (parent is null ? "" : $"，属于 #{parent}"),
            $"New plan item \"{title}\" ({Level(level)})"
            + (due is null ? "" : $", due {WithWeekday(due, due)}")
            + (parent is null ? "" : $", part of #{parent}"));
        return new ChangeNarrative(change.Target, T("计划", "Plan"), line, null);
    }

    private static ChangeNarrative ScheduleAdd(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var date = Required(doc, "date");
        // a dated portal event without a clock time fills the day; it is not an empty time range. Both
        // times empty is that all-day entry (TW 886f9fc); one of them empty is still a broken card.
        var allDay = Optional(doc, "start") is { } from && from.Trim().Length == 0
                     && Optional(doc, "end") is { } to && to.Trim().Length == 0;
        var start = allDay ? string.Empty : Required(doc, "start");
        var end = allDay ? string.Empty : Required(doc, "end");
        var title = Required(doc, "title");
        var place = Optional(doc, "place");
        var day = WithWeekday(date, DateTime.TryParse(date, out var parsed) ? DayText(parsed) : date);
        var clock = allDay ? T("全天", "all day") : $"{start}–{end}";
        // design 26, section 4: the link's host after the place (the host only; the card cannot open it)
        var host = MeetingLinks.HostOf(Optional(doc, "link"));
        var line = T(
            $"日程 {day} {clock}「{title}」" + (string.IsNullOrWhiteSpace(place) ? "" : $"，地点：{place}") + (host.Length == 0 ? "" : $"，链接：{host}"),
            $"Calendar entry {day} {clock} \"{title}\"" + (string.IsNullOrWhiteSpace(place) ? "" : $", place: {place}") + (host.Length == 0 ? "" : $", link: {host}"));
        // a study plan block the student left out (or moved away) is shown, but says it will not be written (5.5)
        bool Flag(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        if (Flag("leftOut") || Flag("movedAway")) line = T("（已取消，不会写入）", "(left out, not written) ") + line;
        return new ChangeNarrative(change.Target, T("日程", "Calendar entry"), line, null);
    }

    private static ChangeNarrative TasksComplete(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var id = doc.RootElement.GetProperty("id").GetInt32();
        return new ChangeNarrative(change.Target, T("完成", "Done"),
            T($"完成任务 #{id}", $"Mark task #{id} done"), null);
    }

    private static ChangeNarrative KbIndex(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var source = Required(doc, "source");
        var text = Optional(doc, "text") ?? "";
        var start = text.Replace('\n', ' ').Trim();
        start = SensitiveContentChecker.ClipSafely(start, 60);
        var name = SummaryName(source);
        return new ChangeNarrative(change.Target, T("知识库", "Knowledge base"),
            T($"收进知识库「{name}」（{text.Length} 字，AI 写的）：{start}",
                $"Add \"{name}\" to the knowledge base ({text.Length} characters, written by the AI): {start}"), null);
    }

    // ---------- the school portal's changes (F2): the fields that will be written, no internal id ----------
    // One implementation for both branches: the wording and the id rule are ours (a card never shows a
    // row number), the place, the course and the "proposed again" note come from TW's version.

    /// <summary>A deadline the portal moved: a new row with the new date, the old row archived.</summary>
    private static ChangeNarrative TasksUpdate(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        RequiredNumber(doc, "id");
        var title = Required(doc, "title");
        var due = Optional(doc, "due");
        var line = due is null
            ? T($"把任务「{title}」改为没有截止日期；原来那条归档，不删除",
                $"Change the task \"{title}\" to have no due date; the old one is archived, not deleted")
            : T($"把任务「{title}」的截止改为 {WithWeekday(due, due)}；原来那条归档，不删除",
                $"Move the task \"{title}\" to due {WithWeekday(due, due)}; the old one is archived, not deleted");
        return new ChangeNarrative(change.Target, T("更新任务", "Update task"), line, null);
    }

    /// <summary>A calendar entry the portal moved: a new block at the new time, the old block archived.</summary>
    private static ChangeNarrative ScheduleUpdate(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        RequiredNumber(doc, "id");
        var date = Required(doc, "date");
        // both times empty is an all-day entry (design 12, F11); one of them empty is still a broken card
        var allDay = Optional(doc, "start") is { } from && from.Trim().Length == 0
                     && Optional(doc, "end") is { } to && to.Trim().Length == 0;
        var start = allDay ? string.Empty : Required(doc, "start");
        var end = allDay ? string.Empty : Required(doc, "end");
        var title = Required(doc, "title");
        var place = Optional(doc, "place");
        var day = WithWeekday(date, DateTime.TryParse(date, out var parsed) ? DayText(parsed) : date);
        var clockZh = allDay ? "全天" : $"{start}–{end}";
        var clockEn = allDay ? "all day" : $"{start}–{end}";
        var line = T(
            $"把日程「{title}」改到 {day} {clockZh}" + (string.IsNullOrWhiteSpace(place) ? "" : $"，地点：{place}")
            + "；原来那条归档，不删除",
            $"Move the calendar entry \"{title}\" to {day} {clockEn}" + (string.IsNullOrWhiteSpace(place) ? "" : $", place: {place}")
            + "; the old one is archived, not deleted");
        return new ChangeNarrative(change.Target, T("更新日程", "Update calendar entry"), line, null);
    }

    /// <summary>A course file: downloaded once, into the knowledge base under the name shown here (citable).</summary>
    private static ChangeNarrative PortalFile(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var url = Required(doc, "url");
        var title = Optional(doc, "title") ?? url;
        var course = Optional(doc, "course");
        // the staged title already starts with the course ("ABC101 · Course Planner"); say it once
        var shown = string.IsNullOrWhiteSpace(course) || title.StartsWith(course, StringComparison.OrdinalIgnoreCase)
            ? title
            : $"{course} · {title}";
        return new ChangeNarrative(change.Target, T("下载课件", "Download course file"),
            T($"从门户下载「{shown}」并收进知识库（只下载这一个文件）",
                $"Download \"{shown}\" from the portal into the knowledge base (only this one file)"), null);
    }

    /// <summary>Something the portal no longer lists: hidden, never deleted, proposed again if it returns.</summary>
    private static ChangeNarrative PortalArchive(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        return new ChangeNarrative(change.Target, T("门户上消失", "Gone from the portal"),
            T($"归档「{title}」（隐藏，不删除）；它在门户上再出现会重新提议",
                $"Archive \"{title}\" (hidden, not deleted); if it is back on the portal, it is proposed again"), null);
    }

    /// <summary>portal.add: the task, with its time when the portal gave one, and the all-day entry that goes with it.</summary>
    private static ChangeNarrative PortalAdd(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        var due = Required(doc, "due");
        var time = Optional(doc, "time");
        var when = WithWeekday(due, DateTime.TryParse(due, out var d) ? DayText(d) : due) + (string.IsNullOrWhiteSpace(time) ? "" : " " + time);
        return new ChangeNarrative(change.Target, T("任务和日程", "Task and calendar"),
            T($"新任务「{title}」，{when} 截止；日历上这一天标一条全天日程",
                $"New task \"{title}\", due {when}; an all-day entry on that day in your calendar"), null);
    }

    /// <summary>portal.retime: the same task (and its all-day entry) moves to the new time.</summary>
    private static ChangeNarrative PortalRetime(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        var due = Required(doc, "due");
        var time = Optional(doc, "time");
        var when = WithWeekday(due, DateTime.TryParse(due, out var d) ? DayText(d) : due) + (string.IsNullOrWhiteSpace(time) ? "" : " " + time);
        return new ChangeNarrative(change.Target, T("改时间", "New time"),
            T($"「{title}」改到 {when} 截止（同一条任务，完成状态不变；旧时间留一份归档）",
                $"\"{title}\" now due {when} (the same task, done or not as it is; the old time is kept archived)"), null);
    }

    /// <summary>An AI summary is named as one, so it can never pass for the student's own file.</summary>
    public static string SummaryName(string source)
    {
        var name = source.Trim();
        return name.Contains("AI 摘要", StringComparison.Ordinal) || name.Contains("AI summary", StringComparison.OrdinalIgnoreCase)
            ? name
            : T($"{name}（AI 摘要）", $"{name} (AI summary)");
    }

    /// <summary>
    /// "2026-12-04（周五）": the program may have worked the date out from "周五前", and with the
    /// weekday beside it the student can check it before confirming (F2).
    /// </summary>
    private static string WithWeekday(string date, string shown)
    {
        // design 12, F16: the one date format, "12月4日 周五" / "Fri 4 Dec"; a stored clock time stays after it
        var v = date.Trim();
        if (v.Length < 10 || !DateTime.TryParseExact(v[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return shown;
        var day = DayText(d);
        var clock = v[10..].Trim();
        return clock.Length == 0 ? day : TimeSpan.TryParse(clock, CultureInfo.InvariantCulture, out _) ? day + " " + clock : shown;
    }

    // design 25, 4.5 (C11): a date that is not yyyy-MM-dd but still reads is written the same way, never "12/18"
    private static string DayText(DateTime d) =>
        T(d.ToString("M月d日 ddd", CultureInfo.GetCultureInfo("zh-CN")), d.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-US")));

    private static string Required(JsonDocument doc, string name)
    {
        if (!doc.RootElement.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new ArgumentException(T($"缺少字段 '{name}'", $"Missing field '{name}'"));

        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException(T($"字段 '{name}' 为空", $"Field '{name}' is empty"));
        return text;
    }

    /// <summary>A row id the applier needs: checked here so a broken card is reported before confirming, never shown.</summary>
    private static void RequiredNumber(JsonDocument doc, string name)
    {
        if (!doc.RootElement.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            throw new ArgumentException(T($"缺少字段 '{name}'", $"Missing field '{name}'"));
    }

    private static string? Optional(JsonDocument doc, string name) =>
        doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string Level(string level) => level.ToLowerInvariant() switch
    {
        "long" => T("长期", "long-term"),
        "mid" => T("中期", "mid-term"),
        "short" => T("短期", "short-term"),
        _ => T($"未知级别 {level}", $"unknown level {level}"),
    };
}
