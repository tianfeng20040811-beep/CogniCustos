using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-1, R3: the numbered rows of a course plan as a model on this computer is asked about them, twelve at a time, and what is taken from its
/// answer. The days are the program's; the model only copies what a row is about and says which kind it is.
/// </summary>
public static class CoursePlanAsk
{
    public const int Batch = 12;

    private static readonly string[] Kinds = ["exam", "deadline", "holiday", "class", "other"];

    public static string System(bool chinese) => chinese
        ? "你在读一份课程的教学计划。每一行前面有编号。对每一行回答两样：what 是这一行讲的事，从这一行里原样抄几个字，不要日期、周数和分数；kind 是它的类别："
          + "exam（考试、测验、小测、答辩），deadline（要交的作业、报告、论文），holiday（放假、停课、复习周），class（讲课、实验、讨论的内容），other（别的）。"
          + "一行里既有讲课内容又有考试或要交的，算 exam 或 deadline，what 抄考试或要交的那几个字。只回答 JSON。"
        : "You are reading the plan of a course. Every row has a number. Answer two things for each row. what: what the row is about, copied word for word from "
          + "that row, a few words, with no date, no week number and no marks. kind: one of exam (exam, test, quiz, viva), deadline (an assignment, a report or a "
          + "project to hand in), holiday (a holiday, a break, no class, revision week), class (what is taught: lecture, lab, tutorial), other. A row with both a "
          + "topic and an exam or a hand-in is exam or deadline, and what copies the words of the exam or the hand-in. Answer in JSON only.";

    public static string User(IReadOnlyList<PlanRow> rows)
    {
        var text = new StringBuilder();
        for (var i = 0; i < rows.Count; i++) text.Append(i + 1).Append(". ").AppendLine(Regex.Replace(rows[i].Source, @"\s+", " ").Trim());
        return text.ToString();
    }

    /// <summary>One key a row, in order, none left out: {"r1": {"kind": "exam", "what": "Quiz 1"}, …}. The built-in model follows the grammar, Ollama the schema.</summary>
    public static ConstrainedOutput Output(int rows)
    {
        var keys = Enumerable.Range(1, rows).Select(n => "r" + n).ToList();
        var gbnf = string.Join('\n',
            "root ::= \"{\" " + string.Join(" \", \" ", keys.Select(k => "\"\\\"" + k + "\\\": \" row")) + " \"}\"",
            "row ::= \"{\\\"kind\\\": \\\"\" kind \"\\\", \\\"what\\\": \\\"\" ch{1,60} \"\\\"}\"",
            "kind ::= " + string.Join(" | ", Kinds.Select(k => "\"" + k + "\"")),
            "ch ::= [^\"\\\\\\n\\r]");
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = keys.ToDictionary(k => k, _ => (object)new Dictionary<string, object>
            {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object>
                {
                    ["kind"] = new Dictionary<string, object> { ["type"] = "string", ["enum"] = Kinds },
                    ["what"] = new Dictionary<string, object> { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 60 },
                },
                ["required"] = new[] { "kind", "what" },
                ["additionalProperties"] = false,
            }),
            ["required"] = keys,
            ["additionalProperties"] = false,
        });
        return new ConstrainedOutput(gbnf, schema, 24 + 48 * rows);
    }

    /// <summary>
    /// The rows with what is usable of the answer. <c>what</c> counts only when it stands in its row as written; else the program's own words stay. The
    /// program's word list is the floor of <c>kind</c>: an exam or a hand-in it sees is never made less by a model. And a model that calls more than a third
    /// of the topics exams or hand-ins is not telling them apart: then the kinds stay the program's.
    /// </summary>
    public static IReadOnlyList<PlanRow> Take(string? raw, IReadOnlyList<PlanRow> rows, out int answered)
    {
        answered = 0;
        var made = rows.ToList();
        var text = raw ?? string.Empty;
        var (from, to) = (text.IndexOf('{'), text.LastIndexOf('}'));
        if (from < 0 || to <= from) return made;
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text[from..(to + 1)]); }
        catch (JsonException) { return made; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return made;
            for (var i = 0; i < rows.Count; i++)
            {
                if (!doc.RootElement.TryGetProperty("r" + (i + 1), out var said) || said.ValueKind != JsonValueKind.Object) continue;
                var kind = said.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString()! : string.Empty;
                var what = said.TryGetProperty("what", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString()!.Trim() : string.Empty;
                if (!Kinds.Contains(kind)) continue;
                answered++;
                var row = rows[i];
                if (row.Kind is "exam" or "deadline" or "holiday") kind = row.Kind;
                made[i] = row with { Kind = kind, What = InRow(what, row.Source) && Fits(what, kind, row) ? CoursePlanReader.WithoutDays(what) : row.What };
            }
        }

        var topics = rows.Select((r, i) => (r, i)).Where(p => p.r.Kind is not ("exam" or "deadline" or "holiday")).Select(p => p.i).ToList();
        var raised = topics.Where(i => made[i].Kind is "exam" or "deadline").ToList();
        if (raised.Count > 1 && raised.Count * 3 > topics.Count) foreach (var i in raised) made[i] = rows[i];
        return made;
    }

    private static bool InRow(string what, string source)
    {
        static string Close(string s) => Regex.Replace(s, @"\s+", string.Empty).ToLowerInvariant();
        return what.Length > 1 && Close(source).Contains(Close(what), StringComparison.Ordinal) && CoursePlanReader.WithoutDays(what).Length > 1;
    }

    /// <summary>The name of an exam or a hand-in the program saw has its word in it ("Quiz 1", not "Normal forms").</summary>
    private static bool Fits(string what, string kind, PlanRow row) => row.Kind is not ("exam" or "deadline" or "holiday") || CoursePlanReader.KindOf(what) == kind;
}

public enum PlanGroup { Due, Holiday, Weekly }

/// <summary>What the calendar or the task list has under a name: an entry (<see cref="Task"/> false) or an open task.</summary>
public sealed record PlanExisting(bool Task, int Id, string Title, DateTime Day, string Start, string End, string? Place, string Level);

/// <summary>
/// R6: one line of the list the student ticks. <see cref="Already"/>: the calendar or the task list has it on that day. <see cref="Was"/> (R8): it has the
/// one thing of this name on another day; the line then moves that one, and adds none.
/// </summary>
public sealed record PlanEntry(int Id, PlanGroup Group, PlanRow Row, string Title, DateTime? Date, bool Ticked, bool Already, PlanExisting? Was = null)
{
    /// <summary>A hand-in is a task; everything else is an entry of the calendar.</summary>
    public bool IsTask => Row.Kind == "deadline";
}

public static class CoursePlanEntries
{
    private static readonly global::System.Text.RegularExpressions.Regex Numbered = new(@"\b(?<a>test|quiz|exam|kuiz|ujian)\s*#?(?<n>\d{1,2})\b|(?<a>测验|小测|考试)\s*(?<n>\d{1,2})", global::System.Text.RegularExpressions.RegexOptions.IgnoreCase | global::System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly global::System.Text.RegularExpressions.Regex Midterm = new(@"\b(?:mid-?\s?)?term\s+test\b|\bmid-?\s?term\b|期中", global::System.Text.RegularExpressions.RegexOptions.IgnoreCase | global::System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly global::System.Text.RegularExpressions.Regex Final = new(@"\bfinal\s+(?:exam(?:ination)?s?|test|paper)\b|期末考", global::System.Text.RegularExpressions.RegexOptions.IgnoreCase | global::System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The lines of the list: what is to be handed in and what is examined first, then the days off, then the weeks; each group by date.</summary>
    public static IReadOnlyList<PlanEntry> Of(CoursePlan plan, DateTime today, IReadOnlyList<PlanExisting> known)
    {
        var made = new List<PlanEntry>();
        var byName = known.ToLookup(k => CalendarItems.Key(k.Title));
        var inPlan = plan.Rows.GroupBy(r => CalendarItems.Key(TitleOf(r, plan.Course))).ToDictionary(g => g.Key, g => g.Count());
        foreach (var row in plan.Rows)
        {
            var group = row.Kind switch { "exam" or "deadline" => PlanGroup.Due, "holiday" => PlanGroup.Holiday, _ => PlanGroup.Weekly };
            var title = TitleOf(row, plan.Course);
            var same = byName[CalendarItems.Key(title)].ToList();
            var already = row.Date is { } day && same.Any(k => k.Day == day);
            // R8: a newer version of the plan. Only a name that stands once on both sides says which one moved ("ABC123 Lab" every week says nothing);
            // what has passed is not moved
            var was = !already && row.Date is not null && group != PlanGroup.Weekly && same is [{ } one] && one.Day >= today.Date && one.Task == (row.Kind == "deadline")
                && inPlan[CalendarItems.Key(title)] == 1 ? one : null;
            // what has passed is listed and not ticked
            var over = row.Date is { } on && (row.Until ?? on) < today.Date;
            made.Add(new PlanEntry(made.Count, group, row, title, row.Date, group != PlanGroup.Weekly && !already && !over && row.Date is not null, already, was));
        }

        // the same thing twice in one plan (a table and a list under it): once, also when one says "Midterm exam" and the other "Mid-term Exam"
        // and the midterm of a day, the final or its "Test 1", however it is called in the table and in the text: the one that says the hour, and of those the shortest name
        static string Name(PlanEntry e) => e.Row.Kind != "exam" ? Letters(e.Title) : Midterm.IsMatch(e.Title) ? "#midterm" : Final.IsMatch(e.Title) ? "#final"
            : Numbered.Match(e.Title) is { Success: true } n ? "#" + n.Groups["a"].Value.ToLowerInvariant() + n.Groups["n"].Value : Letters(e.Title);
        static string Letters(string title) => string.Concat(CalendarItems.Key(title).Where(char.IsLetterOrDigit));
        return made.GroupBy(e => Name(e) is var name && name.StartsWith('#') ? (e.Date, string.Empty, name) : (e.Date, e.Row.Start, name))
            .Select(g => g.Key.Item3.StartsWith('#') ? g.OrderBy(e => e.Row.Start.Length > 0 ? 0 : 1).ThenBy(e => e.Title.Length).First() : g.First()).OrderBy(e => e.Group).ThenBy(e => e.Date ?? DateTime.MaxValue).ThenBy(e => e.Id).ToList();
    }

    /// <summary>"ABC123 Quiz 1", "ABC123 期中放假（到 11月29日）", "ABC123 Lab 5 report (week 8, no day given)", "ABC123 Midterm test (between 9 November and 13 November, no day given)".</summary>
    public static string TitleOf(PlanRow row, string? course)
    {
        var what = row.What.Length > 0 ? row.What : row.Kind switch
        {
            "exam" => PromptLanguage.L("考试", "Exam", "Peperiksaan"), "deadline" => PromptLanguage.L("要交的作业", "Hand-in", "Serahan"), "holiday" => PromptLanguage.L("放假", "Holiday", "Cuti"), _ => PromptLanguage.L("上课内容", "Class", "Kelas"),
        };
        var title = course is null || CourseCodes.Pattern.IsMatch(what) ? what : course + " " + what;
        var whole = row.Kind == "holiday" && CoursePlanReader.TakesTheWeek(what);
        if (row.ByWeek && row.Week is { } one && (row.WeekUntil is { } last && last > one ? $"{one}–{last}" : $"{one}") is var week) return title + (whole ? PromptLanguage.L($"（第 {week} 周）", $" (week {week})", $" (minggu {week})") : PromptLanguage.L($"（第 {week} 周，没写哪天）", $" (week {week}, no day given)", $" (minggu {week}, hari tidak dinyatakan)"));
        if (row.ByWeek) return title + (whole ? string.Empty : PromptLanguage.L("（没写哪天）", " (no day given)", " (hari tidak dinyatakan)"));
        if (row.Until is not { } until || row.Date is not { } from || until <= from) return title;
        static string En(DateTime d) => d.ToString("d MMMM", global::System.Globalization.CultureInfo.InvariantCulture);
        static string Ms(DateTime d) => $"{d.Day} {CogniCustosRuntime.MalayMonths[d.Month - 1]}";
        return row.InSpan
            ? title + PromptLanguage.L($"（{from.Month}月{from.Day}日到{until.Month}月{until.Day}日之间，没写哪天）", $" (between {En(from)} and {En(until)}, no day given)", $" (antara {Ms(from)} dengan {Ms(until)}, hari tidak dinyatakan)")
            : title + PromptLanguage.L($"（到 {until.Month}月{until.Day}日）", " (until " + En(until) + ")", " (hingga " + Ms(until) + ")");
    }

    /// <summary>R7: what is written for a ticked line: a task with its due day, or an entry, all day when the plan gives no hour.</summary>
    public static Change ChangeOf(PlanEntry entry, string title, DateTime day)
    {
        var on = day.ToString("yyyy-MM-dd", global::System.Globalization.CultureInfo.InvariantCulture);
        var options = new JsonSerializerOptions { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        if (entry.Was is { } was)
        {
            // the hour of what is there stays when the plan gives none
            var start = entry.Row.Start.Length > 0 ? entry.Row.Start : was.Start;
            return was.Task
                ? new Change(BuiltinTools.TargetTasksUpdate, JsonSerializer.Serialize(new Dictionary<string, object?> { ["id"] = was.Id, ["title"] = title, ["due"] = start.Length > 0 ? on + " " + start : on, ["level"] = was.Level, ["reason"] = "a newer course plan" }, options))
                : new Change(PlannerTools.TargetScheduleUpdate, JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["id"] = was.Id, ["date"] = on, ["start"] = start, ["end"] = entry.Row.Start.Length == 0 ? was.End : entry.Row.End.Length > 0 ? entry.Row.End : IntentFrame.HourOn(start), ["title"] = title, ["reason"] = "a newer course plan",
                }, options));
        }

        if (entry.IsTask)
            return new Change(BuiltinTools.TargetTasksAdd, JsonSerializer.Serialize(new Dictionary<string, object?> { ["title"] = title, ["due"] = entry.Row.Start.Length > 0 ? on + " " + entry.Row.Start : on, ["level"] = "short" }, options));
        var end = entry.Row.Start.Length == 0 ? string.Empty : entry.Row.End.Length > 0 ? entry.Row.End : IntentFrame.HourOn(entry.Row.Start);
        // 4-4 R9: what it is, as the student saw it in the list; a holiday and what has no kind are none of the four
        return new Change(PlannerTools.TargetScheduleAdd, JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["date"] = on, ["start"] = entry.Row.Start, ["end"] = end, ["title"] = title, ["place"] = null, ["taskId"] = null, ["category"] = ScheduleCategory.OrNull(entry.Row.Kind),
        }, options));
    }
}
