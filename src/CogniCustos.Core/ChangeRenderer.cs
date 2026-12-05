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
                _ => new ChangeNarrative(change.Target, change.Target,
                    PromptLanguage.L($"未知变更类型 {change.Target}", $"Unknown change type {change.Target}"),
                    PromptLanguage.L("目标没有对应的渲染规则", "No rendering rule for this target")),
            };
        }
        catch (Exception ex)
        {
            return new ChangeNarrative(change.Target, change.Target,
                PromptLanguage.L($"无法解析 {change.Target}", $"Cannot parse {change.Target}"), ex.Message);
        }
    }

    private static ChangeNarrative TasksAdd(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        var due = Optional(doc, "due");
        var level = Optional(doc, "level") ?? "short";
        var line = PromptLanguage.L(
            $"新增任务「{title}」（{Level(level)}）" + (due is null ? "" : $"，截止 {WithWeekday(due, due)}"),
            $"New task \"{title}\" ({Level(level)})" + (due is null ? "" : $", due {WithWeekday(due, due)}"));
        return new ChangeNarrative(change.Target, PromptLanguage.L("任务", "Task"), line, null);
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
        var line = PromptLanguage.L(
            $"新增计划「{title}」（{Level(level)}）"
            + (due is null ? "" : $"，截止 {WithWeekday(due, due)}")
            + (parent is null ? "" : $"，属于 #{parent}"),
            $"New plan item \"{title}\" ({Level(level)})"
            + (due is null ? "" : $", due {WithWeekday(due, due)}")
            + (parent is null ? "" : $", part of #{parent}"));
        return new ChangeNarrative(change.Target, PromptLanguage.L("计划", "Plan"), line, null);
    }

    private static ChangeNarrative ScheduleAdd(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var date = Required(doc, "date");
        var start = Required(doc, "start");
        var end = Required(doc, "end");
        var title = Required(doc, "title");
        var place = Optional(doc, "place");
        var day = WithWeekday(date, DateTime.TryParse(date, out var parsed) ? parsed.ToString("MM/dd") : date);
        // a dated portal event without a clock time fills the day; it is not an empty time range
        var clock = string.IsNullOrWhiteSpace(start) && string.IsNullOrWhiteSpace(end)
            ? PromptLanguage.L("全天", "all day")
            : $"{start}–{end}";
        var line = PromptLanguage.L(
            $"日程 {day} {clock}「{title}」" + (string.IsNullOrWhiteSpace(place) ? "" : $"，地点：{place}"),
            $"Calendar entry {day} {clock} \"{title}\"" + (string.IsNullOrWhiteSpace(place) ? "" : $", place: {place}"));
        return new ChangeNarrative(change.Target, PromptLanguage.L("日程", "Calendar entry"), line, null);
    }

    private static ChangeNarrative TasksComplete(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var id = doc.RootElement.GetProperty("id").GetInt32();
        return new ChangeNarrative(change.Target, PromptLanguage.L("完成", "Done"),
            PromptLanguage.L($"完成任务 #{id}", $"Mark task #{id} done"), null);
    }

    private static ChangeNarrative KbIndex(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var source = Required(doc, "source");
        var text = Optional(doc, "text") ?? "";
        var start = text.Replace('\n', ' ').Trim();
        start = SensitiveContentChecker.ClipSafely(start, 60);
        var name = SummaryName(source);
        return new ChangeNarrative(change.Target, PromptLanguage.L("知识库", "Knowledge base"),
            PromptLanguage.L($"收录到知识库「{name}」（{text.Length} 字，AI 写的）：{start}",
                $"Add \"{name}\" to the knowledge base ({text.Length} characters, written by the AI): {start}"), null);
    }

    /// <summary>A portal event that changed its date: the new row replaces the old one, which is archived.</summary>
    private static ChangeNarrative TasksUpdate(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var id = doc.RootElement.GetProperty("id").GetInt32();
        var title = Required(doc, "title");
        var due = Optional(doc, "due");
        var line = PromptLanguage.L(
            $"把任务 #{id} 更新为「{title}」" + (due is null ? "" : $"，截止 {WithWeekday(due, due)}") + "（旧记录归档，不删除）",
            $"Update task #{id} to \"{title}\"" + (due is null ? "" : $", due {WithWeekday(due, due)}") + " (the old row is archived, not deleted)");
        return new ChangeNarrative(change.Target, PromptLanguage.L("更新任务", "Update task"), line, null);
    }

    /// <summary>A portal event whose time moved: same archive rule as a task.</summary>
    private static ChangeNarrative ScheduleUpdate(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var id = doc.RootElement.GetProperty("id").GetInt32();
        var date = Required(doc, "date");
        var start = Required(doc, "start");
        var end = Required(doc, "end");
        var title = Required(doc, "title");
        var place = Optional(doc, "place");
        var day = WithWeekday(date, DateTime.TryParse(date, out var parsed) ? parsed.ToString("MM/dd") : date);
        var line = PromptLanguage.L(
            $"把日程 #{id} 更新为 {day} {start}–{end}「{title}」"
            + (string.IsNullOrWhiteSpace(place) ? "" : $"，地点：{place}") + "（旧记录归档，不删除）",
            $"Update block #{id} to {day} {start}–{end} \"{title}\""
            + (string.IsNullOrWhiteSpace(place) ? "" : $", place: {place}") + " (the old row is archived, not deleted)");
        return new ChangeNarrative(change.Target, PromptLanguage.L("更新日程", "Update calendar entry"), line, null);
    }

    /// <summary>A course document: confirming downloads it and stores it in the knowledge base.</summary>
    private static ChangeNarrative PortalFile(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var url = Required(doc, "url");
        var title = Optional(doc, "title") ?? url;
        var course = Optional(doc, "course");
        var shown = string.IsNullOrWhiteSpace(course) ? title : $"{course} · {title}";
        var line = PromptLanguage.L(
            $"从门户下载「{shown}」并收进知识库（之后回答可以引用它）",
            $"Download \"{shown}\" from the portal into the knowledge base (answers can cite it afterwards)");
        return new ChangeNarrative(change.Target, PromptLanguage.L("下载课件", "Download material"), line, null);
    }

    /// <summary>Something the portal no longer lists: archive the row it became.</summary>
    private static ChangeNarrative PortalArchive(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        var line = PromptLanguage.L(
            $"门户上已经找不到「{title}」：把对应记录归档（不删除；它再出现会重新提议）",
            $"\"{title}\" is no longer on the portal: archive the matching row (not deleted; proposed again if it returns)");
        return new ChangeNarrative(change.Target, PromptLanguage.L("门户上消失", "Gone from the portal"), line, null);
    }

    /// <summary>An AI summary is named as one, so it can never pass for the student's own file.</summary>
    public static string SummaryName(string source)
    {
        var name = source.Trim();
        return name.Contains("AI 摘要", StringComparison.Ordinal) || name.Contains("AI summary", StringComparison.OrdinalIgnoreCase)
            ? name
            : PromptLanguage.L($"{name}（AI 摘要）", $"{name} (AI summary)");
    }

    /// <summary>
    /// "2026-12-04（周五）": the program may have worked the date out from "周五前", and with the
    /// weekday beside it the student can check it before confirming (F2).
    /// </summary>
    private static string WithWeekday(string date, string shown) =>
        DateTime.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? PromptLanguage.L($"{shown}（{RelativeDates.WeekdayName(d)}）", $"{shown} ({RelativeDates.WeekdayName(d)})")
            : shown;

    private static string Required(JsonDocument doc, string name)
    {
        if (!doc.RootElement.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new ArgumentException(PromptLanguage.L($"缺少字段 '{name}'", $"Missing field '{name}'"));

        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException(PromptLanguage.L($"字段 '{name}' 为空", $"Field '{name}' is empty"));
        return text;
    }

    private static string? Optional(JsonDocument doc, string name) =>
        doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string Level(string level) => level.ToLowerInvariant() switch
    {
        "long" => PromptLanguage.L("长期", "long-term"),
        "mid" => PromptLanguage.L("中期", "mid-term"),
        "short" => PromptLanguage.L("短期", "short-term"),
        _ => PromptLanguage.L($"未知级别 {level}", $"unknown level {level}"),
    };
}
