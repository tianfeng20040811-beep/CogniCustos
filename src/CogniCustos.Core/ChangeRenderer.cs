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
        var line = PromptLanguage.L(
            $"日程 {day} {start}–{end}「{title}」" + (string.IsNullOrWhiteSpace(place) ? "" : $"，地点：{place}"),
            $"Calendar entry {day} {start}–{end} \"{title}\"" + (string.IsNullOrWhiteSpace(place) ? "" : $", place: {place}"));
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

    // ---------- the school portal's changes (F2): the fields that will be written, no internal id ----------

    /// <summary>A deadline the portal moved: a new row with the new date, the old row archived.</summary>
    private static ChangeNarrative TasksUpdate(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        RequiredNumber(doc, "id");
        var title = Required(doc, "title");
        var due = Optional(doc, "due");
        var line = due is null
            ? PromptLanguage.L($"把任务「{title}」改为没有截止日期；原来那条归档，不删除",
                $"Change the task \"{title}\" to have no due date; the old one is archived, not deleted")
            : PromptLanguage.L($"把任务「{title}」的截止改为 {WithWeekday(due, due)}；原来那条归档，不删除",
                $"Move the task \"{title}\" to due {WithWeekday(due, due)}; the old one is archived, not deleted");
        return new ChangeNarrative(change.Target, PromptLanguage.L("任务", "Task"), line, null);
    }

    /// <summary>A calendar entry the portal moved: a new block at the new time, the old block archived.</summary>
    private static ChangeNarrative ScheduleUpdate(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        RequiredNumber(doc, "id");
        var date = Required(doc, "date");
        var start = Required(doc, "start");
        var end = Required(doc, "end");
        var title = Required(doc, "title");
        var day = WithWeekday(date, DateTime.TryParse(date, out var parsed) ? parsed.ToString("MM/dd") : date);
        var line = PromptLanguage.L(
            $"把日程「{title}」改到 {day} {start}–{end}；原来那条归档，不删除",
            $"Move the calendar entry \"{title}\" to {day} {start}–{end}; the old one is archived, not deleted");
        return new ChangeNarrative(change.Target, PromptLanguage.L("日程", "Calendar entry"), line, null);
    }

    /// <summary>A course file: downloaded once, into the knowledge base under the name shown here.</summary>
    private static ChangeNarrative PortalFile(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        Required(doc, "url");
        var title = Required(doc, "title");
        return new ChangeNarrative(change.Target, PromptLanguage.L("知识库", "Knowledge base"),
            PromptLanguage.L($"从门户下载「{title}」并收进知识库（只下载这一个文件）",
                $"Download \"{title}\" from the portal into the knowledge base (only this one file)"), null);
    }

    /// <summary>Something the portal no longer lists: hidden, never deleted.</summary>
    private static ChangeNarrative PortalArchive(Change change)
    {
        using var doc = JsonDocument.Parse(change.Payload);
        var title = Required(doc, "title");
        return new ChangeNarrative(change.Target, PromptLanguage.L("归档", "Archive"),
            PromptLanguage.L($"归档「{title}」（隐藏，不删除）", $"Archive \"{title}\" (hidden, not deleted)"), null);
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

    /// <summary>A row id the applier needs: checked here so a broken card is reported before confirming, never shown.</summary>
    private static void RequiredNumber(JsonDocument doc, string name)
    {
        if (!doc.RootElement.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            throw new ArgumentException(PromptLanguage.L($"缺少字段 '{name}'", $"Missing field '{name}'"));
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
