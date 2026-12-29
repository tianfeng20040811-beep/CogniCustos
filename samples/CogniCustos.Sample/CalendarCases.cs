using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Testing;

/// <summary>One turn of a case in tests/calendar-cases.txt (design 22a, section 5).</summary>
internal sealed class CaseTurn
{
    public DateTime? Today;
    public string? Picture;
    public bool Pasted;   // design 48, 4-9: the picture came from the clipboard
    public string? Vision;
    public string? Ocr;
    public List<string> Materials { get; } = [];   // 12-24: "material name | page 1 | page 2", in Knowledge before the turn, so that calendar and study talk can be mixed
    public List<string> Entries { get; } = [];   // 22a C1: "entry date | start | end | title", in the calendar before the turn
    public List<string> TaskLines { get; } = [];   // design 50, B1: "task title | due", an unfinished task before the turn
    public string? Frame;
    public string? Reply;
    public string Words = string.Empty;
    public string? Press;
    public bool Setup;   // FB-08: a "setup" turn replays an earlier row before the scored one: it is run, never checked (no lines, no S5)
    public string? Edit;   // 40 R26 (C05): "edit date=2026-12-19 [start=… end=…]", To confirm's 修改 on the last waiting card before the turn
    public List<string> Expect { get; } = [];
}

internal sealed class CalendarCase
{
    public string Id = string.Empty;
    public string Title = string.Empty;
    public List<CaseTurn> Turns { get; } = [];
}

/// <summary>
/// Design 22a, section 5: the calendar cases, read once and run two ways (self-test with a scripted model, --ask-seq --cases with
/// a real one). Every turn is also held to the S5 checks of 8.3: the words say what the store shows.
/// </summary>
internal static class CalendarCases
{
    public static readonly DateTime DefaultToday = new(2026, 12, 10, 9, 0, 0);

    public static (Dictionary<string, string> Fixtures, List<CalendarCase> Cases) Parse(string path)
    {
        var fixtures = new Dictionary<string, string>(StringComparer.Ordinal);
        var cases = new List<CalendarCase>();
        var lines = File.ReadAllLines(path);
        CalendarCase? current = null;
        var pending = new CaseTurn();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            if (line.StartsWith("fixture ", StringComparison.Ordinal))
            {
                var name = line[8..].Trim();
                var body = new List<string>();
                while (i + 1 < lines.Length && lines[i + 1].Trim().Length > 0) body.Add(lines[++i].TrimEnd());
                fixtures[name] = string.Join("\n", body);
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var head = line[3..].Trim();
                var space = head.IndexOf(' ');
                current = new CalendarCase { Id = space < 0 ? head : head[..space], Title = space < 0 ? string.Empty : head[(space + 1)..] };
                cases.Add(current);
                pending = new CaseTurn();
                continue;
            }

            if (current is null || line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('>'))
            {
                var words = line.Length > 1 ? line[1..].Trim() : string.Empty;
                if (words.StartsWith("!press ", StringComparison.Ordinal)) pending.Press = words[7..].Trim();
                else pending.Words = words.Replace("\\n", "\n", StringComparison.Ordinal);   // C06: "\n" is a new line (a pasted notice)
                current.Turns.Add(pending);
                pending = new CaseTurn();
            }
            else if (line.StartsWith("= ", StringComparison.Ordinal))
            {
                // FB-08 (12-16): a line with no checked turn above it would never be checked
                if (current.Turns.Count == 0 || current.Turns[^1].Setup)
                    throw new FormatException($"{Path.GetFileName(path)} line {i + 1}: no checked turn above '{line}'");
                current.Turns[^1].Expect.Add(line[2..].Trim());
            }
            else if (line.StartsWith("today ", StringComparison.Ordinal))
                pending.Today = DateTime.ParseExact(line[6..].Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            else if (line.StartsWith("picture ", StringComparison.Ordinal))
            {
                pending.Picture = line[8..].Trim();
                // design 48, 4-9, R3: "picture pm8 pasted": sent as a picture from the clipboard
                if (pending.Picture.EndsWith(" pasted", StringComparison.Ordinal)) (pending.Picture, pending.Pasted) = (pending.Picture[..^7].Trim(), true);
            }
            else if (line.StartsWith("vision ", StringComparison.Ordinal)) pending.Vision = line[7..].Trim();
            else if (line.StartsWith("ocr ", StringComparison.Ordinal)) pending.Ocr = line[4..].Trim();
            else if (line.StartsWith("entry ", StringComparison.Ordinal)) pending.Entries.Add(line[6..].Trim());
            else if (line.StartsWith("task ", StringComparison.Ordinal)) pending.TaskLines.Add(line[5..].Trim());
            else if (line.StartsWith("material ", StringComparison.Ordinal)) pending.Materials.Add(line[9..].Trim());
            else if (line.StartsWith("frame ", StringComparison.Ordinal) || line == "frame") pending.Frame = line.Length > 6 ? line[6..].Trim() : string.Empty;
            else if (line.StartsWith("reply ", StringComparison.Ordinal)) pending.Reply = line[6..].Trim();
            else if (line == "setup") pending.Setup = true;
            else if (line.StartsWith("edit ", StringComparison.Ordinal)) pending.Edit = line[5..].Trim();
            // FB-08 (12-16): a line the reader does not know is an error, not a check that silently never runs
            else throw new FormatException($"{Path.GetFileName(path)} line {i + 1}: not a case line: '{line}'");
        }

        return (fixtures, cases);
    }

    /// <summary>
    /// "add which=1,2 all date=明天 time=晚上8点 title=交作业" as the frame JSON a scripted model returns; "fail" throws; "timeout" waits
    /// past the frame call's time limit (V14).
    /// </summary>
    public static string FrameJson(string spec)
    {
        if (spec.Trim() == "fail") return "throw";
        if (spec.Trim() == "timeout") return "wait";
        var parts = Regex.Matches(spec, @"(?<k>\w+)=(?<v>[^=]*?)(?=\s+\w+=|$)|(?<flag>\S+)");
        var act = "chat";
        string which = "[]", date = "", time = "", title = "", place = "", kind = "event";
        var all = false;
        var first = true;
        foreach (Match m in parts)
        {
            if (m.Groups["k"].Success)
            {
                var v = m.Groups["v"].Value.Trim();
                switch (m.Groups["k"].Value)
                {
                    case "which": which = "[" + v + "]"; break;
                    case "date": date = v; break;
                    case "time": time = v; break;
                    case "title": title = v; break;
                    case "place": place = v; break;
                    case "kind": kind = v; break;   // 22a, section 9 (S01): a frame that says task
                }
            }
            else if (first) act = m.Groups["flag"].Value;
            else if (m.Groups["flag"].Value == "all") all = true;

            first = false;
        }

        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["act"] = act, ["kind"] = kind, ["which"] = JsonSerializer.Deserialize<int[]>(which)!, ["all"] = all,
            ["date_text"] = date, ["time_text"] = time, ["title_text"] = title, ["place_text"] = place,
        }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>The program's sentences by number, as fragments that only they contain (zh / en).</summary>
    private static readonly Dictionary<string, string[]> Codes = new(StringComparer.Ordinal)
    {
        ["T1"] = ["是哪一天", "Which day is"],   // C02
        ["T3"] = ["这件事叫什么", "What should I call it"],   // C05 (the fragments are FrameMessages' own words)
        ["T2"] = ["几点？", "What time?"],
        ["T5"] = ["条，每条确认后才写进日历", "items put under To confirm"],   // C04
        ["T6"] = ["已改成", "Changed to"],
        ["T7"] = ["要加哪条", "Which should I add"],
        ["T8"] = ["只认出一条", "Only one item was found"],   // FB-08: design 22, R11 and its T8 (frame-46 row 25)
        ["T9"] = ["已经过去", "passed. Add"],   // C04 item 2: "8 Dec has passed. Add it anyway?", "… have passed. Add them anyway?"
        ["T10"] = ["写的 ", " not a "],   // C02 (22a D4); C06: 「图里写的」 too (P5)
        ["T11"] = ["你说了几个时间", "You gave more than one", "可能是下面两天里的一天", "can mean either of these days"],   // C02 (22a D2); 12-17: English names days or times
        ["T108"] = ["天。每天都加一条", "days in all"],   // 12-24: days in a row, each of them
        ["T12"] = ["开始前 15 分钟会提醒你", "reminded 15 minutes before it starts"],   // C05; FB-08
        ["T14"] = ["这句话我没看懂", "I could not follow that"],
        ["T15"] = ["已经写进日历了", "already in your calendar"],
        ["T16"] = ["好，没有加", "OK, nothing was added"],   // FB-08
        ["T19"] = ["这条还在等你确认", "Still waiting: click Confirm"],   // FB-08
        ["T20"] = ["是上午还是下午", "in the morning or the afternoon"],   // C03 (22a K2); FB-08
        ["T21"] = ["要撤掉", "To drop"],   // C05; 40 R29: "To drop it" for one card, "To drop them" for two or more
        ["T25"] = ["几点开始", "start?"],   // C03 (22a K4)
        ["T26"] = ["的结束比开始早", "ends before it starts"],   // C03 (22a K5)
        ["T28"] = ["改期", "moves it"],
        ["T30"] = ["今年已经过去了", "has passed this year", "这个月已经过去了", "has passed this month"],   // C02 (22a D3)
        ["T31"] = ["一次说一到三件", "one to three items at a time"],   // C04 (22a N2)
        ["T32"] = ["所有日程用同一个设置", "is one setting for all entries"],
        ["T33"] = ["没有认出带日期的安排", "no dated item was found"],
        ["T34"] = ["没读出来", "could not be read"],
        ["T38"] = ["要改哪一张", "Which one should change"],   // 22a (a′)
        ["T40"] = ["都没有找到", "is not in your calendar or under To confirm"],   // 22a C1 (line F 12-10 18:20)
        ["T41"] = ["要改哪一条", "Which of them should change"],
        ["T42"] = ["没有改成", "was not changed"],
        ["T52"] = ["已放进待确认：把「", "To confirm: move \"", "To confirm: move the deadline of \""],   // design 50, B4–B5
        ["T201"] = ["已改好：「", "Done: \""],   // the user's rule of 12-24: written at once
        ["T53"] = ["改到什么时候", "move to?"],
        ["T54"] = ["本来就是", "is already at"],
        ["T68"] = ["好，什么都没有改", "OK. Nothing was changed"],
        ["T54B"] = ["那张改动卡撤掉了", "is taken away"],
        ["T81"] = ["还要改到这一天吗", "Change it to that day anyway?"],
        ["T60"] = ["这次电脑太慢", "The computer was too slow"],   // 12-17 Fable on V14 (b)
        ["T57"] = ["条记成全天", "added as all-day"],   // C06 ruling 4 (12-17 Fable, 22a 9.3)
        ["T58"] = ["按下午记", "taken as afternoon"],
        ["T59"] = ["日期和星期对不上，没有加", "do not match, so"],
        ["T55"] = ["」没有加。", "\" was not added."],   // 12-16 Fable on C04 (FB-01 ②)
        ["T56"] = ["剩下的没有加", "The rest was not added"],
        ["T150"] = ["」，那条消息是哪天发的", "\". Which day was that message sent"],   // design 48, 4-9: a screenshot's 明天 and the day it counts from
        ["T152"] = ["日期和星期对不上。它是哪天发的", "do not match. Which day was it sent"],
        ["T153"] = ["更早的直接写日期", "For an earlier one, type its date"],
        ["T154"] = ["没听出是哪一天", "could not tell which day"],
        ["T155"] = ["消息不会是那天发的", "so the message was not sent then"],
        ["T156"] = ["都已经过去了，没有加", "have passed, so nothing was added"],
        ["T157"] = ["按今天发的算", "so it is counted from today"],
    };

    // Shown: the proposal's own title, what To confirm shows for the card (22a 9.1). Kind: "block" (schedule.add) or "task" (tasks.add,
    // C17: its due date in Date, a due time in Start)
    private sealed record Waiting(string Id, string Title, string Date, string Start, string End, string Place, string Note, string Shown,
        string Kind = "block", bool EndAssumed = false, string? EndNextDay = null);

    private static List<Waiting> Staged(CogniCustosRuntime rt) => rt.Gate.All()
        .Where(p => p.Status == ProposalStatus.Pending && p.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd)
        .Select(p =>
        {
            using var doc = JsonDocument.Parse(p.Payload);
            string F(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            if (p.Target == BuiltinTools.TargetTasksAdd)
            {
                var due = F("due").Split(' ', 2);
                return new Waiting(p.Id, F("title"), due[0], due.Length > 1 ? due[1] : "", "", "", "", p.Title, "task");
            }

            // 40 R27 (C05): the card's "end is a guess" mark (from.endAssumed), which To confirm shows as 结束时间是估的
            var hasFrom = doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object;
            var guess = hasFrom && from.TryGetProperty("endAssumed", out var ea) && ea.ValueKind == JsonValueKind.True;
            // 40 R11 (C03): the said end on the next day (from.endNextDay, "02:00"), written only when there is one
            var nextDay = hasFrom && from.TryGetProperty("endNextDay", out var nd) && nd.ValueKind == JsonValueKind.String ? nd.GetString() : null;
            return new Waiting(p.Id, F("title"), F("date"), F("start"), F("end"), F("place"), F("note"), p.Title, EndAssumed: guess, EndNextDay: nextDay);
        }).ToList();

    private static string Squash(string s) => Regex.Replace(s ?? string.Empty, @"\s+", " ").Trim();

    /// <summary>
    /// Runs one case on <paramref name="rt"/>. <paramref name="before"/> sets up each turn (clock, scripted model, vision state);
    /// <paramref name="picture"/> reads the turn's picture. Returns the problems, empty when the case passed.
    /// </summary>
    /// <remarks>
    /// <paramref name="scripted"/> false (a real model): a turn with a scripted "reply" keeps only its not-says lines and S5, since
    /// its other lines are about what the program does with that exact reply.
    /// </remarks>
    public static async Task<List<string>> RunAsync(CalendarCase c, CogniCustosRuntime rt, Dictionary<string, string> fixtures,
        Action<CaseTurn> before, Func<CaseTurn, Task<ImageReading>> picture, Action<string>? log = null, bool scripted = true,
        CancellationToken ct = default)
    {
        var problems = new List<string>();
        ChatReply? last = null;
        string? weekBefore = null;
        var heard = new List<string>();   // the student's words and the pictures' text so far: where every staged value must come from
        var today = DefaultToday;
        for (var n = 0; n < c.Turns.Count; n++)
        {
            var turn = c.Turns[n];
            today = turn.Today ?? today;
            before(turn);
            foreach (var m in turn.Materials)
                if (m.Split('|', StringSplitOptions.TrimEntries) is [var file, .. { Length: > 0 } pages])
                    rt.Knowledge.Import(new MaterialImport(file, "material", null, pages.Select(p => p.Replace("\\n", "\n", StringComparison.Ordinal)).ToList()));
            foreach (var e in turn.Entries)
                if (e.Split('|', StringSplitOptions.TrimEntries) is [var d, var s, var en, var t])
                {
                    // design 48, 4-10: "title（地点：X）" goes in as the program writes it, the place in its own column
                    var (name, place) = PlannerTools.SplitPlace(t);
                    await rt.Schedule.AddAsync(d, s, en, name, null, ct, place: place).ConfigureAwait(false);
                }
            foreach (var line in turn.TaskLines)
                if (line.Split('|', StringSplitOptions.TrimEntries) is [var title, var due])
                    await rt.Tasks.AddAsync(title, due.Length == 0 ? null : due, ct).ConfigureAwait(false);
            // 40 R26 (C05): the student changed the last waiting card on To confirm (修改) before typing this turn
            if (turn.Edit is { } change) EditCard(rt, change);
            var stagedBefore = Staged(rt);
            var pendingBefore = rt.Gate.All().Where(p => p.Status == ProposalStatus.Pending).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            var writtenBefore = WrittenChanges(rt);
            var calendarBefore = (await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).Count;
            var tasksBefore = (await rt.Tasks.ListAsync(ct).ConfigureAwait(false)).Count;   // C17
            ChatReply reply;
            if (turn.Press is { } press)
            {
                var action = last?.Actions?.FirstOrDefault(a => a.Id.EndsWith(":" + press, StringComparison.Ordinal));
                if (action is null)
                {
                    problems.Add($"turn {n + 1}: no button '{press}' (had: {string.Join(" | ", last?.Actions?.Select(a => a.Id + "=" + a.Label) ?? [])})");
                    break;
                }

                // C02: a pressed button is the student's choice of a date the program offered (T11's 12月11日, T30's 2027年12月1日)
                heard.Add(action.Label);
                // 40 R4 (C02): T30's 「是」 agrees to the date its question names (「是说 2027年12月1日 吗？」); the button no longer repeats it
                if (action.Id.EndsWith(":py:yes", StringComparison.Ordinal)) heard.Add(last!.Answer);
                // FB-08: 「3点」是上午还是下午？ answered with 下午 is the student saying 下午3点 (frame-46 row 45)
                if ((action.Id.EndsWith(":ampm:am", StringComparison.Ordinal) || action.Id.EndsWith(":ampm:pm", StringComparison.Ordinal))
                    && Regex.Match(last!.Answer, "「(?<s>[^」]+)」") is { Success: true } span)
                    heard.Add(action.Label + span.Groups["s"].Value);
                reply = await rt.ChatChoiceAsync(action.Id, action.Label, ct).ConfigureAwait(false);
            }
            else if (turn.Picture is not null)
            {
                var reading = await picture(turn).ConfigureAwait(false);
                if (turn.Pasted) reading = reading with { Pasted = true };
                if (reading.Text.Length > 0) heard.Add(reading.Text);
                heard.Add(turn.Words);
                reply = await rt.ChatReplyWithImageAsync(turn.Words, reading, ct).ConfigureAwait(false);
            }
            else
            {
                heard.Add(turn.Words);
                reply = await rt.ChatReplyAsync(turn.Words, null, ct).ConfigureAwait(false);
            }

            var toldBefore = last?.Answer;
            last = reply;
            // 12-25: 「下周有个面试」, then 「周三下午两点」: the week was said by the student the turn before
            if (weekBefore is { } week && turn.Words is { Length: > 0 } dayOnly) heard.Add(Regex.IsMatch(week, "[下这]") ? Regex.Replace(dayOnly, "(?<![下上这])(?=(?:周|星期|礼拜)[一二三四五六日天])", week) : dayOnly + " " + week);
            weekBefore = Regex.Match(turn.Words ?? string.Empty, @"下下?(?=个?(?:周|星期|礼拜)(?![一二三四五六日天]))|这(?=个?(?:周|星期|礼拜)(?![一二三四五六日天]))|\b(?:next|this)\s+week\b", RegexOptions.IgnoreCase) is { Success: true } said ? said.Value : null;
            // 12-24: "看完牙医再去买本书", "right after the group meeting": the day and the hours come from the entry that is named (T209)
            if (reply.Answer.Contains("按接在它后面算", StringComparison.Ordinal) || reply.Answer.Contains("was put after it", StringComparison.Ordinal))
                foreach (var b in await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false))
                    if (reply.Answer.Contains(PlannerTools.SplitPlace(b.Title).Title, StringComparison.OrdinalIgnoreCase)) heard.Add($"{b.Date} {b.Start}-{b.End}" + string.Concat(System.Text.RegularExpressions.Regex.Matches(turn.Words ?? string.Empty, @"\b(?:around|about|at)\s+(\d{1,2})\b").Select(h => $"\n{int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture) + 12}:00")));
            // 12-24: "小组会那天中午…", "the day of the group meeting" is the day of the entry named; "the day after", "the same time" are said of the card before
            if (turn.Words is { Length: > 0 } leaning && turn.Picture is null)
            {
                if (Regex.IsMatch(leaning, @"那一?天|当天|同一天|\bday\s+(?:of|as)\b", RegexOptions.IgnoreCase))
                    heard.AddRange((await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false))
                        .Where(b => CogniCustosRuntime.NamesTitleForTests(leaning, PlannerTools.SplitPlace(b.Title).Title)).Select(b => b.Date).Concat(stagedBefore.Select(s => s.Date)));
                // 12-25: 「那天早上七点半叫我起床」 right after 「我期中是哪天」: the day in the answer before
                if (toldBefore is { } told && Regex.IsMatch(leaning, @"^\s*(?:那|就)?那一?天|\bthat\s+(?:same\s+)?day\b|^\s*(?:(?:好[的吧]?|行|ok(?:ay)?)[，,\s]+)?那|\bthen\b", RegexOptions.IgnoreCase)) heard.Add(told);
                if (Regex.IsMatch(leaning, @"\blater\s+(?:at\s+)?\d", RegexOptions.IgnoreCase)) heard.Add("today");   // "later 6pm got dinner" as it is said here
                // 12-25: 「期中考试前一天晚上」, "the day before the group meeting": the day beside that of the entry named
                if (Regex.Match(leaning, @"(?<back>[前头]一[天晚]|\b(?:day|evening|night)\s+before\b)|后一天|第二天|\bday\s+after\b(?!\s+tomorrow)", RegexOptions.IgnoreCase) is { Success: true } beside)
                {
                    var there = (await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).ToList();
                    heard.AddRange(there.Where(b => PlannerTools.SplitPlace(b.Title).Title is var title && (CogniCustosRuntime.NamesTitleForTests(leaning, title) || OtherTongue.Names(leaning, [title])))
                        .Select(b => DateTime.Parse(b.Date, CultureInfo.InvariantCulture).AddDays(beside.Groups["back"].Success ? -1 : 1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                }

                if (Regex.IsMatch(leaning, @"第二天|隔天|次日|\bday\s+after\b(?!\s+tomorrow)|\b(?:next|following)\s+day\b", RegexOptions.IgnoreCase))
                    heard.AddRange(stagedBefore.Select(s => DateTime.Parse(s.Date, CultureInfo.InvariantCulture).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }

            // design 31, R12 (ruling 2): the overlap line is shown under the answer, so the cases read it there too
            var shown = reply.Answer + "\n" + string.Join("\n", reply.Notes) + (reply.ClashLine is { } clash ? "\n" + clash : "");
            // design 22a, G7.2: 「换一种方式重读」 comes with every picture the built-in reader read; the cases' buttons are the rest
            var buttons = reply.Actions?.Where(a => a.Id != "img:reread").Select(a => a.Label).ToList() ?? reply.Choices?.ToList() ?? [];
            log?.Invoke($"  turn {n + 1}: {(turn.Press is null ? "> " + turn.Words : "!press " + turn.Press)}");
            log?.Invoke("    answer : " + reply.Answer.Replace("\n", " / "));
            if (reply.ClashLine is { } overlap) log?.Invoke("    clash  : " + overlap); // design 31, R12 (ruling 2): --ask-seq prints it after the answer
            if (buttons.Count > 0) log?.Invoke("    buttons: " + string.Join(" | ", buttons));
            var stagedAfter = Staged(rt);
            foreach (var s in stagedAfter) log?.Invoke($"    staged : {s.Title} | {s.Date} | {s.Start} | {s.End} | {s.Place}");
            var changes = Changes(rt, writtenBefore);
            foreach (var s in changes) log?.Invoke($"    change : {s.Title} | {s.Date} | {s.Start} | {s.End} | {s.Place}");   // design 50, B5
            if (Environment.GetEnvironmentVariable("CC_CASE_STATE") == "1")
            {
                // all that is there after the turn, for the runs that hold every form against every state of the talk (12-27)
                foreach (var b in await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)) log?.Invoke($"    entry  : {b.Title} | {b.Date} | {b.Start} | {b.End} | {b.Place}");
                foreach (var one in await rt.Tasks.ListAsync(ct).ConfigureAwait(false)) log?.Invoke($"    task   : {one.Title} | {one.Due} | {(one.Done ? "done" : "open")}");
            }

            // FB-08: a setup turn only brings the conversation to the scored row
            if (turn.Setup) continue;
            // FB-08: a task (or any other proposal) the turn put under To confirm makes "已放进待确认" true (frame-46 row 43)
            var otherStaged = rt.Gate.All().Any(p => p.Status == ProposalStatus.Pending && p.Target != PlannerTools.TargetScheduleAdd && !pendingBefore.Contains(p.Id));

            foreach (var e in turn.Expect.Where(e => scripted || turn.Reply is null || e.StartsWith("not-says ", StringComparison.Ordinal)))
                if (Expectation(e, shown, buttons, stagedAfter, new Turned(stagedBefore, reply.ByProgram,
                        (await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).Count, reply.Open, changes, WrittenChanges(rt).Count(id => !writtenBefore.Contains(id)))) is { } wrong)
                    problems.Add($"turn {n + 1}: {wrong}");
            // "= leans": the day or the hour is said by what went before ("same time as last time"); the card is given to the minute, so S5's rule on the words adds nothing
            var leans = turn.Expect.Contains("leans");
            if (leans && !turn.Expect.Any(e => e.StartsWith("card ", StringComparison.Ordinal) || e.StartsWith("task ", StringComparison.Ordinal))) problems.Add($"turn {n + 1}: '= leans' without the card it gives");
            if (reply.Answer.Contains("个时间段，共", StringComparison.Ordinal) || Regex.IsMatch(reply.Answer, @"\bblocks?,\s+\d")) continue;   // a study plan: its blocks are the plan's
            foreach (var wrong in S5(reply, stagedBefore, stagedAfter, calendarBefore,
                         (await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).Count, heard, today,
                         tasksBefore, (await rt.Tasks.ListAsync(ct).ConfigureAwait(false)).Count, otherStaged))
                if (!leans || !wrong.StartsWith("staged ", StringComparison.Ordinal)) problems.Add($"turn {n + 1}: S5 {wrong}");
        }

        return problems;
    }

    /// <summary>C05: what "= same", "= turn" and "= calendar N" need: the cards before the turn, who answered, the calendar's size.</summary>
    private sealed record Turned(List<Waiting> Before, bool ByProgram, int Calendar, string? Open = null, List<Waiting>? Changes = null, int Written = 0);

    // design 50, B5: the change cards waiting, as To confirm holds them: Kind "change" (schedule.update: the new date and times, a new
    // place) or "task-change" (tasks.update: the new due date in Date, a due time in Start)
    // since the user's rule of 12-24 also those this turn wrote at once ("= written N" counts them)
    private static List<Waiting> Changes(CogniCustosRuntime rt, IReadOnlySet<string> writtenBefore) => rt.Gate.All()
        .Where(p => p.Target is PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate
                    && (p.Status == ProposalStatus.Pending || p.Status == ProposalStatus.Approved && !writtenBefore.Contains(p.Id)))
        .Select(p =>
        {
            using var doc = JsonDocument.Parse(p.Payload);
            string F(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            if (p.Target == BuiltinTools.TargetTasksUpdate)
            {
                var due = F("due").Split(' ', 2);
                return new Waiting(p.Id, F("title"), due[0], due.Length > 1 ? due[1] : "", "", "", "", p.Title, "task-change");
            }

            return new Waiting(p.Id, F("title"), F("date"), F("start"), F("end"), F("place"), "", p.Title, "change");
        })
        .ToList();

    private static HashSet<string> WrittenChanges(CogniCustosRuntime rt) => rt.Gate.All()
        .Where(p => p.Status == ProposalStatus.Approved && p.Target is PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);

    private static string? Expectation(string e, string shown, List<string> buttons, List<Waiting> staged, Turned turned)
    {
        if (e.StartsWith("or ", StringComparison.Ordinal))
        {
            var options = e[3..].Split(";;", StringSplitOptions.TrimEntries);
            var failed = options.Select(o => Expectation(o, shown, buttons, staged, turned)).ToList();
            return failed.Any(f => f is null) ? null : "none of: " + string.Join(" / ", failed);
        }

        var space = e.IndexOf(' ');
        var (kind, arg) = space < 0 ? (e, string.Empty) : (e[..space], e[(space + 1)..].Trim());
        switch (kind)
        {
            case "code":
                if (!Codes.TryGetValue(arg, out var fragments)) return "unknown code " + arg;
                return fragments.Any(f => shown.Contains(f, StringComparison.Ordinal)) ? null : $"no {arg} in '{Squash(shown)}'";
            case "leans":
                return null;
            case "says":
                return shown.Contains(arg, StringComparison.Ordinal) ? null : $"'{arg}' not in '{Squash(shown)}'";
            case "not-says":
                return shown.Contains(arg, StringComparison.Ordinal) ? $"'{arg}' is in '{Squash(shown)}'" : null;
            case "staged":
            {
                var blocks = staged.Count(s => s.Kind == "block");
                return blocks == int.Parse(arg, CultureInfo.InvariantCulture) ? null : $"staged {blocks}, want {arg}";
            }
            // C17: task proposals waiting, and one of them like this ("title | yyyy-MM-dd[ HH:mm]"; nothing after "|" for no due date)
            case "tasks":
            {
                var tasks = staged.Count(s => s.Kind == "task");
                return tasks == int.Parse(arg, CultureInfo.InvariantCulture) ? null : $"tasks {tasks}, want {arg}";
            }
            case "task":
            {
                var f = arg.Split('|', StringSplitOptions.TrimEntries);
                var due = f.Length > 1 ? f[1] : "";
                return staged.Any(s => s.Kind == "task" && Squash(s.Title) == Squash(f[0]) && (s.Date + " " + s.Start).Trim() == due) ? null
                    : $"no task [{arg}] among [{string.Join("; ", staged.Where(s => s.Kind == "task").Select(s => $"{s.Title} | {(s.Date + " " + s.Start).Trim()}"))}]";
            }
            case "buttons":
            {
                // "= buttons" with nothing after it: no buttons at all (C13)
                var want = arg.Length == 0 ? [] : arg.Split('|', StringSplitOptions.TrimEntries);
                var ok = want.Length == buttons.Count && want.Zip(buttons).All(p => p.Second.Contains(p.First, StringComparison.OrdinalIgnoreCase));
                return ok ? null : $"buttons [{string.Join(" | ", buttons)}], want [{arg}]";
            }
            // 22a section 5 (C05): the card staged before this turn is still there with the same Id
            case "same":
                return turned.Before.Count > 0 && staged.Any(s => s.Id == turned.Before[^1].Id) ? null
                    : $"the last card ({(turned.Before.Count > 0 ? turned.Before[^1].Id : "none")}) is not there any more";
            // 22a section 5: the turn went to the usual route (not the program's answer), the cards waiting are as they were
            case "turn":
                return !turned.ByProgram && staged.Count == turned.Before.Count ? null : $"by program {turned.ByProgram}, staged {turned.Before.Count} -> {staged.Count}";
            // C13: the answer opens the calendar on this day (the window does; the command line prints the sentence)
            case "open":
                return turned.Open == "cal:day:" + arg ? null : $"opens '{turned.Open ?? "nothing"}', want cal:day:{arg}";
            // C05 (M05, M08): entries in the calendar after the turn
            case "calendar":
                return turned.Calendar == int.Parse(arg, CultureInfo.InvariantCulture) ? null : $"calendar {turned.Calendar}, want {arg}";
            case "no-card":
                return staged.Any(s => s.Kind == "block" && s.Date == arg) ? $"a card on {arg}" : null;
            // 40 R27 (C05): "end-assumed 开会 yes|no", the waiting card's end is (or is not) marked a guess
            case "end-assumed":
            {
                var cut = arg.LastIndexOf(' ');
                var (title, want) = (arg[..cut].Trim(), arg[(cut + 1)..] == "yes");
                var card = staged.LastOrDefault(s => s.Kind == "block" && string.Equals(Squash(s.Title), Squash(title), StringComparison.OrdinalIgnoreCase));
                return card is null ? $"no card '{title}'" : card.EndAssumed == want ? null : $"'{title}': end assumed {card.EndAssumed}, want {want}";
            }
            // 40 R11 (C03): "next-day 复习 02:00|none", the waiting card's payload keeps (or has no) said end on the next day
            case "next-day":
            {
                var cut = arg.LastIndexOf(' ');
                var (title, want) = (arg[..cut].Trim(), arg[(cut + 1)..]);
                var card = staged.LastOrDefault(s => string.Equals(Squash(s.Title), Squash(title), StringComparison.OrdinalIgnoreCase));
                var got = card?.EndNextDay ?? "none";
                return card is null ? $"no card '{title}'" : got == want ? null : $"'{title}': next day {got}, want {want}";
            }
            // design 50, B5: a change card waiting like this: "title | date | start | end [| place]" for an entry, "title | due" for a task
            case "change":
            {
                var f = arg.Split('|', StringSplitOptions.TrimEntries);
                string Time(string t) => t == "全天" ? string.Empty : t;
                var changes = turned.Changes ?? [];
                var hit = f.Length == 2
                    ? changes.Any(s => s.Kind == "task-change" && Squash(s.Title) == Squash(f[0]) && (s.Date + " " + s.Start).Trim() == f[1])
                    : f.Length >= 4 && changes.Any(s => s.Kind == "change" && Squash(s.Title) == Squash(f[0]) && s.Date == f[1] && s.Start == Time(f[2])
                                                       && s.End == Time(f[3]) && (f.Length < 5 || s.Place.Contains(f[4], StringComparison.OrdinalIgnoreCase)));
                return hit ? null : $"no change [{arg}] among [{string.Join("; ", changes.Select(s => $"{s.Title} | {s.Date} | {s.Start} | {s.End} | {s.Place}"))}]";
            }
            case "written":
                return turned.Written == int.Parse(arg, CultureInfo.InvariantCulture) ? null : $"written {turned.Written}, want {arg}";
            case "changes":
                return (turned.Changes?.Count ?? 0) == int.Parse(arg, CultureInfo.InvariantCulture) ? null : $"changes {turned.Changes?.Count ?? 0}, want {arg}";
            case "card":
            {
                var f = arg.Split('|', StringSplitOptions.TrimEntries);
                string Time(string t) => t == "全天" ? string.Empty : t;
                // FB-08: a title of "*" takes any title (eval\frame-46-cases.txt checks the date and the times, not the model's wording)
                var hit = staged.Any(s => s.Kind == "block" && (f[0] == "*" || string.Equals(Squash(s.Title), Squash(f[0]), StringComparison.OrdinalIgnoreCase)) && s.Date == f[1]
                                          && s.Start == Time(f[2]) && s.End == Time(f[3])
                                          && (f.Length < 5 || (s.Place + " " + s.Note + " " + s.Title).Contains(f[4], StringComparison.OrdinalIgnoreCase)));
                return hit ? null : $"no card [{arg}] among [{string.Join("; ", staged.Where(s => s.Kind == "block").Select(s => $"{s.Title} | {s.Date} | {s.Start} | {s.End} | {s.Place}"))}]";
            }
            default:
                return "unknown expectation " + kind;
        }
    }

    private static readonly Regex StagedClaim = new(@"放进待确认|put under To confirm|items put under|diletakkan di Pengesahan", RegexOptions.IgnoreCase);
    // V14 (c): ImageMessages.NothingStaged says it plainly ("没有放进待确认", "Nothing was put under To confirm")
    private static readonly Regex NotStagedClaim = new(@"没有放成|没有放进待确认|could not be put|Nothing was put under", RegexOptions.IgnoreCase);
    private static readonly Regex DoneClaim = new(
        @"(?:已经?|已)(?:帮你)?(?:加|添加|安排|设置|设|记)(?:进|到|好|上)|加进日历了|已安排|已添加|added (?:it )?to your calendar|have added|I(?:'ve| have) scheduled",
        RegexOptions.IgnoreCase);
    private static readonly Regex WrittenClaim = new(@"已写进日历|Written to your calendar", RegexOptions.IgnoreCase);
    private static readonly Regex TaskAddedClaim = new(@"已加进任务|(?<!is )Added to your tasks:", RegexOptions.IgnoreCase);   // C17
    private static readonly Regex OtherPerson = new(@"^\s*(?:到时候?|届时)?\s*(?:老师|教授|讲师|助教|学校|系里|班长|课代表|同学|(?:the|your) (?:lecturer|tutor|teacher|school)|Dr\b)",
        RegexOptions.IgnoreCase);

    private static readonly Regex ShownWhen = new(@"(\d{4}-\d{2}-\d{2}) (\d{2}:\d{2})?-(\d{2}:\d{2})?");

    private static readonly Regex Promise = new(@"会提醒|会收到提醒|提前.{0,8}提醒你|remind you|will be reminded|get a reminder", RegexOptions.IgnoreCase);
    private static readonly Regex T32Sentence = new(@"提前多久提醒，所有日程用同一个设置[^。]*。要改：[^。]*。|日程都在开始前[^。]*提醒，正好是你要的[^。]*。|任务在截止的前一天和当天提醒[^。]*。"
        + @"|How early a reminder comes is one setting[^\n]*|Reminders come [^.\n]* before the start, as you asked;[^.\n]*\.|A task reminds you on the day before[^.\n]*\.", RegexOptions.IgnoreCase);

    /// <summary>
    /// 40, R26 (C05): what To confirm's 修改 does to the last waiting card (RuntimeShellDataSource's save of an edit): the payload's
    /// date and times change, from.edited is set, and the proposal takes the card's own name as its title. 40 R11 (C03): a card that no
    /// longer ends at 23:59 loses its said end on the next day (from.endNextDay).
    /// </summary>
    private static void EditCard(CogniCustosRuntime rt, string edit)
    {
        var card = Staged(rt).LastOrDefault() ?? throw new InvalidOperationException("edit: no card is waiting");
        var proposal = rt.Gate.Get(card.Id)!;
        var values = edit.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        var changes = proposal.Changes.Select(change =>
        {
            if (!change.Target.Equals(PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase)) return change;
            var node = (JsonObject)JsonNode.Parse(change.Payload)!;
            foreach (var key in new[] { "date", "start", "end" })
                if (values.TryGetValue(key, out var value)) node[key] = value;
            if (node["from"] is JsonObject from)
            {
                from["edited"] = true;
                if (node["end"]?.GetValue<string>() != "23:59") from.Remove("endNextDay");
            }

            return change with { Payload = node.ToJsonString() };
        }).ToList();
        var result = rt.Gate.Revise(card.Id, changes, card.Title, "edited on To confirm (case)");
        if (!result.Ok) throw new InvalidOperationException("edit: " + result.Content);
    }

    private static readonly Regex CountedBack = new(@"(?:提前|早|前)[\d一二两三四五六七]?天?[^，,。]{0,8}提醒|提醒[^，,。]{0,8}(?:提前|前)[\d一二两三四五六七]?天|\bremind(?:er)?\b.*\b(?:days?|night|evening|morning)\s+(?:before|ahead|earlier)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 22a, S5: the four checks every turn of every case is held to.</summary>
    private static IEnumerable<string> S5(ChatReply reply, List<Waiting> before, List<Waiting> after, int calendarBefore, int calendarAfter,
        List<string> heard, DateTime today, int tasksBefore = 0, int tasksAfter = 0, bool otherStaged = false)
    {
        var answer = reply.Answer;
        var added = after.Where(a => before.All(b => b.Id != a.Id)).ToList();
        var said = StagedClaim.Matches(answer).Count > 0 && !NotStagedClaim.IsMatch(answer);
        if (added.Count > 0 && !said) yield return $"{added.Count} staged but the answer does not say so: '{Squash(answer)}'";
        if (added.Count == 0 && said && !otherStaged) yield return $"the answer says staged, nothing was: '{Squash(answer)}'";
        // C17: "已加进任务" after 「确认加进任务」 is true when the task list grew this turn
        if (added.Count == 0 && !otherStaged && DoneClaim.IsMatch(answer) && tasksAfter <= tasksBefore) yield return $"the answer claims it was done: '{Squash(answer)}'";
        if (WrittenClaim.IsMatch(answer) && calendarAfter <= calendarBefore) yield return "says written, the calendar did not change";
        if (TaskAddedClaim.IsMatch(answer) && tasksAfter <= tasksBefore) yield return "says added to the tasks, the task list did not change";
        var rest = T32Sentence.Replace(answer.Replace(FrameMessages.T12(), "").Replace(FrameMessages.T13(), ""), "");
        rest = Regex.Replace(rest, "已放进待确认：[^。]*提醒。", string.Empty);   // the name of a card (「小组会提醒」) is no promise
        // what someone else will do ("老师会提醒大家…") is not our promise (22a S2): a sentence with another person as its subject is skipped
        // a guide page tells how reminders work; it promises none
        if (!Regex.IsMatch(answer, @"^\s*(?:使用说明《|From the guide topic|Daripada topik panduan)") && Regex.Split(rest, @"(?<=[。！？!?\n])").Any(s => Promise.IsMatch(s) && !OtherPerson.IsMatch(s)))
            yield return $"a reminder promise that is not T12, T13 or T32: '{Squash(answer)}'";

        // 22a 9.1 (line F 12-10): what To confirm shows for every waiting card (its title) agrees with what the card holds
        foreach (var w in after)
            if (ShownWhen.Match(w.Shown) is { Success: true } m
                && (m.Groups[1].Value != w.Date || m.Groups[2].Value != w.Start || m.Groups[3].Value != w.End))
                yield return $"To confirm shows '{w.Shown}', the card holds {w.Date} {w.Start}-{w.End}";

        // every staged date and time is in the student's words or the picture's text
        // 12-24: "at ten in the morning", "tmr", "一句里改口" are read in plain words first
        var source = string.Join("\n", heard.Concat(heard.Where(h => !h.Contains('\n')).SelectMany(h => new[] { RelativeDates.SpelledOut(RelativeDates.FromNow(CogniCustosRuntime.RespelledForTests(h, string.Empty), today), today), CogniCustosRuntime.SelfCorrectedForTests(RelativeDates.FromNow(h, today), today) })).Distinct());
        var dates = new HashSet<string>(StringComparer.Ordinal);
        var times = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in source.Split('\n').Append(source))
        {
            foreach (var d in ImageEvents.DatesIn(line, today)) dates.Add(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            // design 64, B2: "Monday, Wednesday and Friday" said on a Friday: that Friday is the one behind the other two
            if (ImageEvents.DatesIn(line, today).Select(d => d.Date.Date).Distinct().Count() > 1 && ImageEvents.DatesIn(line, today).Any(d => d.Date.Date == today.Date && RelativeDates.WeekdayNamed(d.Text) is not null)) dates.Add(today.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            // 12-26: "before Friday" said on a Friday is the next one
            if (Regex.IsMatch(line, @"\b(?:before|by)\b|之?前", RegexOptions.IgnoreCase) && ImageEvents.DatesIn(line, today).Any(d => d.Date.Date == today.Date && RelativeDates.WeekdayNamed(d.Text) is not null)) dates.Add(today.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            // C02 (22a D3): "18号" said alone is read by the typed flow only
            if (IntentFrame.DayOnly(line, today) is { } alone) dates.Add(alone.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            // 22a N4 (C04): both ends of a range of days ("15号到17号", "12月15日到17日", "Dec 15 to 17") are the student's words
            // 12-24: and so is every day between them
            foreach (var r in EachDay(IntentFrame.DayRange(line, today)).Concat(EachDay(ImageEvents.MonthDayRange(line, today))))
            {
                dates.Add(r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                // C04 item 2: a range whose days had all passed moves with T30's 是 (22a D3), each end the same way
                if (IntentFrame.PassedNext(r.Text, r.Date, today) is { } next) dates.Add(next.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            if (ImageEvents.TimeOf(line) is { } t) { times.Add(t.Start); times.Add(t.End); }
            // C03 (22a K2, K4, K5): "3点", "到五点", "晚上10点到凌晨2点" are read by the typed flow only
            foreach (var c in IntentFrame.TypedClocks(line)) times.Add(c);
            // 12-27: 「三点开会、五点健身」, "sat 2-5", "quarter to 5": each clause by itself, as the program reads it
            foreach (var clause in Regex.Split(CogniCustosRuntime.PlainTimesForTests(line, today), @"[，,、；;]|\s+and\s+"))
            {
                foreach (var c in IntentFrame.AllTimes(clause)) { times.Add(c.Start); times.Add(c.End); }
                foreach (var d in ImageEvents.DatesIn(clause, today)) dates.Add(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            // 「周五两点」, said on a Friday evening: the next one
            if (ImageEvents.DatesIn(line, today).Any(d => d.Date.Date == today.Date && RelativeDates.WeekdayNamed(d.Text) is not null) && added.Any(a => string.CompareOrdinal(a.Start, today.ToString("HH:mm", CultureInfo.InvariantCulture)) <= 0)) dates.Add(today.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            // 12-24 ruling: "今晚12点" is 00:00 of the next day, and 23:59 of the day said for a hand-in
            if (SpokenTimes.NightTwelve(line) is { } night)
            {
                times.Add(night.Time);
                times.Add("23:59");
                foreach (var d in dates.ToList())
                    if (DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var saidDay))
                        dates.Add(SpokenTimes.OnNight(night, saidDay).Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
        }

        // design 48, 4-9: a chat's 明天 counts from the day its message was sent: any day named so far, by the picture, the student or a button
        foreach (var sent in source.Split('\n').SelectMany(l => ImageEvents.DatesIn(l, today).Select(d => d.Date)).Concat(source.Split('\n').Select(l => MessageDays.DayAnswer(l, today)?.Day ?? today))
                     .Where(d => d <= today.Date).Distinct().ToList())
            foreach (var line in source.Split('\n').Concat(source.Split('\n', '，', ',')))   // 「28号前交报告，30号前交作文」: each part has its own day
                foreach (var d in ImageEvents.DatesIn(line, sent).Where(d => MessageDays.Counted(d.Text))) dates.Add(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var scan = ImageEvents.Find(source, today);
        foreach (var x in scan.All.Concat(scan.Past is { } p ? [p] : []))
        {
            dates.Add(x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            times.Add(x.Start);
            times.Add(x.End);
        }

        IEnumerable<(string Text, DateTime Date)> EachDay(IReadOnlyList<(string Text, DateTime Date)>? ends)
        {
            if (ends is not [var (first, from), .., var (_, to)]) return ends ?? [];
            var next = IntentFrame.PassedNext(first, from, today);
            var days = Enumerable.Range(1, Math.Max(0, (to - from).Days - 1)).ToList();
            return ends.Concat(days.Select(n => (string.Empty, from.AddDays(n)))).Concat(next is { } moved ? days.Select(n => (string.Empty, moved.AddDays(n))) : []);
        }

        static string Half(string hhmm) => hhmm.Length == 5 ? (int.Parse(hhmm[..2], CultureInfo.InvariantCulture) % 12).ToString("00", CultureInfo.InvariantCulture) + hhmm[2..] : hhmm;
        var halves = times.Select(Half).ToHashSet(StringComparer.Ordinal);
        foreach (var a in added)
        {
            // 12-28: 「提前两天提醒我」, "remind me the day before": a card of its own on a day that is counted back from the thing; which day it is stands in the case itself
            if (CountedBack.IsMatch(source) && Regex.IsMatch(a.Title, @"提醒$|\breminder$", RegexOptions.IgnoreCase)) continue;
            if ((a.Kind == "block" || a.Date.Length > 0) && !dates.Contains(a.Date)) yield return $"staged date {a.Date} is not in the words or the picture";
            // 12-27: the answer says which half of the day was taken for an hour said without one
            if (reply.Answer.Contains("so I took ", StringComparison.Ordinal) || reply.Answer.Contains("没说上午还是下午，先按", StringComparison.Ordinal)) continue;
            if (a.Start.Length > 0 && !halves.Contains(Half(a.Start))) yield return $"staged start {a.Start} is not in the words or the picture";
            var oneHour = a.Start.Length == 5 && TimeSpan.TryParse(a.Start, CultureInfo.InvariantCulture, out var s) ? (s + TimeSpan.FromHours(1)).ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "";
            if (a.End.Length > 0 && a.End != oneHour && a.End != "23:59" && !halves.Contains(Half(a.End))) yield return $"staged end {a.End} is not in the words or the picture";
        }
    }
}
