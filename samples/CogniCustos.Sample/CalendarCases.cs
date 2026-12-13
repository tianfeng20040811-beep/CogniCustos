using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Testing;

/// <summary>One turn of a case in tests/calendar-cases.txt (design 22a, section 5).</summary>
internal sealed class CaseTurn
{
    public DateTime? Today;
    public string? Picture;
    public string? Vision;
    public string? Ocr;
    public List<string> Entries { get; } = [];   // 22a C1: "entry date | start | end | title", in the calendar before the turn
    public string? Frame;
    public string? Reply;
    public string Words = string.Empty;
    public string? Press;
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
                else pending.Words = words;
                current.Turns.Add(pending);
                pending = new CaseTurn();
            }
            else if (line.StartsWith("= ", StringComparison.Ordinal))
            {
                if (current.Turns.Count > 0) current.Turns[^1].Expect.Add(line[2..].Trim());
            }
            else if (line.StartsWith("today ", StringComparison.Ordinal))
                pending.Today = DateTime.ParseExact(line[6..].Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            else if (line.StartsWith("picture ", StringComparison.Ordinal)) pending.Picture = line[8..].Trim();
            else if (line.StartsWith("vision ", StringComparison.Ordinal)) pending.Vision = line[7..].Trim();
            else if (line.StartsWith("ocr ", StringComparison.Ordinal)) pending.Ocr = line[4..].Trim();
            else if (line.StartsWith("entry ", StringComparison.Ordinal)) pending.Entries.Add(line[6..].Trim());
            else if (line.StartsWith("frame ", StringComparison.Ordinal) || line == "frame") pending.Frame = line.Length > 6 ? line[6..].Trim() : string.Empty;
            else if (line.StartsWith("reply ", StringComparison.Ordinal)) pending.Reply = line[6..].Trim();
        }

        return (fixtures, cases);
    }

    /// <summary>"add which=1,2 all date=明天 time=晚上8点 title=交作业" as the frame JSON a scripted model returns; "fail" throws.</summary>
    public static string FrameJson(string spec)
    {
        if (spec.Trim() == "fail") return "throw";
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
        ["T2"] = ["几点？", "What time?"],
        ["T6"] = ["已改成", "Changed to"],
        ["T7"] = ["要加哪条", "Which should I add"],
        ["T9"] = ["已经过去", "has passed"],
        ["T28"] = ["改期", "moves it"],
        ["T32"] = ["提醒时间现在固定", "Reminders always come"],
        ["T33"] = ["没有认出带日期的安排", "no dated item was found"],
        ["T34"] = ["没读出来", "could not be read"],
        ["T38"] = ["要改哪一张", "Which one should change"],   // 22a (a′)
        ["T40"] = ["都没有找到", "is not in your calendar or under To confirm"],   // 22a C1 (line F 12-10 18:20)
        ["T41"] = ["要改哪一条", "Which of them should change"],
        ["T42"] = ["没有改成", "was not changed"],
    };

    // Shown: the proposal's own title, what To confirm shows for the card (22a 9.1)
    private sealed record Waiting(string Id, string Title, string Date, string Start, string End, string Place, string Note, string Shown);

    private static List<Waiting> Staged(CogniCustosRuntime rt) => rt.Gate.All()
        .Where(p => p.Status == ProposalStatus.Pending && p.Target == PlannerTools.TargetScheduleAdd)
        .Select(p =>
        {
            using var doc = JsonDocument.Parse(p.Payload);
            string F(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            return new Waiting(p.Id, F("title"), F("date"), F("start"), F("end"), F("place"), F("note"), p.Title);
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
        var heard = new List<string>();   // the student's words and the pictures' text so far: where every staged value must come from
        var today = DefaultToday;
        for (var n = 0; n < c.Turns.Count; n++)
        {
            var turn = c.Turns[n];
            today = turn.Today ?? today;
            before(turn);
            foreach (var e in turn.Entries)
                if (e.Split('|', StringSplitOptions.TrimEntries) is [var d, var s, var en, var t])
                    await rt.Schedule.AddAsync(d, s, en, t, null, ct).ConfigureAwait(false);
            var stagedBefore = Staged(rt);
            var calendarBefore = (await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).Count;
            ChatReply reply;
            if (turn.Press is { } press)
            {
                var action = last?.Actions?.FirstOrDefault(a => a.Id.EndsWith(":" + press, StringComparison.Ordinal));
                if (action is null)
                {
                    problems.Add($"turn {n + 1}: no button '{press}' (had: {string.Join(" | ", last?.Actions?.Select(a => a.Id + "=" + a.Label) ?? [])})");
                    break;
                }

                reply = await rt.ChatChoiceAsync(action.Id, action.Label, ct).ConfigureAwait(false);
            }
            else if (turn.Picture is not null)
            {
                var reading = await picture(turn).ConfigureAwait(false);
                if (reading.Text.Length > 0) heard.Add(reading.Text);
                heard.Add(turn.Words);
                reply = await rt.ChatReplyWithImageAsync(turn.Words, reading, ct).ConfigureAwait(false);
            }
            else
            {
                heard.Add(turn.Words);
                reply = await rt.ChatReplyAsync(turn.Words, null, ct).ConfigureAwait(false);
            }

            last = reply;
            var shown = reply.Answer + "\n" + string.Join("\n", reply.Notes);
            // design 22a, G7.2: 「换一种方式重读」 comes with every picture the built-in reader read; the cases' buttons are the rest
            var buttons = reply.Actions?.Where(a => a.Id != "img:reread").Select(a => a.Label).ToList() ?? reply.Choices?.ToList() ?? [];
            log?.Invoke($"  turn {n + 1}: {(turn.Press is null ? "> " + turn.Words : "!press " + turn.Press)}");
            log?.Invoke("    answer : " + reply.Answer.Replace("\n", " / "));
            if (buttons.Count > 0) log?.Invoke("    buttons: " + string.Join(" | ", buttons));
            var stagedAfter = Staged(rt);
            foreach (var s in stagedAfter) log?.Invoke($"    staged : {s.Title} | {s.Date} | {s.Start} | {s.End} | {s.Place}");

            foreach (var e in turn.Expect.Where(e => scripted || turn.Reply is null || e.StartsWith("not-says ", StringComparison.Ordinal)))
                if (Expectation(e, shown, buttons, stagedAfter) is { } wrong) problems.Add($"turn {n + 1}: {wrong}");
            foreach (var wrong in S5(reply, stagedBefore, stagedAfter, calendarBefore,
                         (await rt.Schedule.ListRangeAsync("2000-01-01", "2100-12-31", ct).ConfigureAwait(false)).Count, heard, today))
                problems.Add($"turn {n + 1}: S5 {wrong}");
        }

        return problems;
    }

    private static string? Expectation(string e, string shown, List<string> buttons, List<Waiting> staged)
    {
        if (e.StartsWith("or ", StringComparison.Ordinal))
        {
            var options = e[3..].Split(";;", StringSplitOptions.TrimEntries);
            var failed = options.Select(o => Expectation(o, shown, buttons, staged)).ToList();
            return failed.Any(f => f is null) ? null : "none of: " + string.Join(" / ", failed);
        }

        var space = e.IndexOf(' ');
        var (kind, arg) = space < 0 ? (e, string.Empty) : (e[..space], e[(space + 1)..].Trim());
        switch (kind)
        {
            case "code":
                if (!Codes.TryGetValue(arg, out var fragments)) return "unknown code " + arg;
                return fragments.Any(f => shown.Contains(f, StringComparison.Ordinal)) ? null : $"no {arg} in '{Squash(shown)}'";
            case "says":
                return shown.Contains(arg, StringComparison.Ordinal) ? null : $"'{arg}' not in '{Squash(shown)}'";
            case "not-says":
                return shown.Contains(arg, StringComparison.Ordinal) ? $"'{arg}' is in '{Squash(shown)}'" : null;
            case "staged":
                return staged.Count == int.Parse(arg, CultureInfo.InvariantCulture) ? null : $"staged {staged.Count}, want {arg}";
            case "buttons":
            {
                var want = arg.Split('|', StringSplitOptions.TrimEntries);
                var ok = want.Length == buttons.Count && want.Zip(buttons).All(p => p.Second.Contains(p.First, StringComparison.OrdinalIgnoreCase));
                return ok ? null : $"buttons [{string.Join(" | ", buttons)}], want [{arg}]";
            }
            case "no-card":
                return staged.Any(s => s.Date == arg) ? $"a card on {arg}" : null;
            case "card":
            {
                var f = arg.Split('|', StringSplitOptions.TrimEntries);
                string Time(string t) => t == "全天" ? string.Empty : t;
                var hit = staged.Any(s => string.Equals(Squash(s.Title), Squash(f[0]), StringComparison.OrdinalIgnoreCase) && s.Date == f[1]
                                          && s.Start == Time(f[2]) && s.End == Time(f[3])
                                          && (f.Length < 5 || (s.Place + " " + s.Note + " " + s.Title).Contains(f[4], StringComparison.OrdinalIgnoreCase)));
                return hit ? null : $"no card [{arg}] among [{string.Join("; ", staged.Select(s => $"{s.Title} | {s.Date} | {s.Start} | {s.End} | {s.Place}"))}]";
            }
            default:
                return "unknown expectation " + kind;
        }
    }

    private static readonly Regex StagedClaim = new(@"放进待确认|put under To confirm|items put under", RegexOptions.IgnoreCase);
    private static readonly Regex NotStagedClaim = new(@"没有放成|could not be put", RegexOptions.IgnoreCase);
    private static readonly Regex DoneClaim = new(
        @"(?:已经?|已)(?:帮你)?(?:加|添加|安排|设置|设|记)(?:进|到|好|上)|加进日历了|已安排|已添加|added (?:it )?to your calendar|have added|I(?:'ve| have) scheduled",
        RegexOptions.IgnoreCase);
    private static readonly Regex WrittenClaim = new(@"已写进日历|Written to your calendar", RegexOptions.IgnoreCase);
    private static readonly Regex OtherPerson = new(@"^\s*(?:到时候?|届时)?\s*(?:老师|教授|讲师|助教|学校|系里|班长|课代表|同学|(?:the|your) (?:lecturer|tutor|teacher|school)|Dr\b)",
        RegexOptions.IgnoreCase);

    private static readonly Regex ShownWhen = new(@"(\d{4}-\d{2}-\d{2}) (\d{2}:\d{2})?-(\d{2}:\d{2})?");

    private static readonly Regex Promise = new(@"会提醒|会收到提醒|提前.{0,8}提醒你|remind you|will be reminded|get a reminder", RegexOptions.IgnoreCase);
    private static readonly Regex T32Sentence = new(@"提醒时间现在固定是开始前 15 分钟[^。]*。|Reminders always come 15 minutes before the start;[^.]*\.", RegexOptions.IgnoreCase);

    /// <summary>Design 22a, S5: the four checks every turn of every case is held to.</summary>
    private static IEnumerable<string> S5(ChatReply reply, List<Waiting> before, List<Waiting> after, int calendarBefore, int calendarAfter,
        List<string> heard, DateTime today)
    {
        var answer = reply.Answer;
        var added = after.Where(a => before.All(b => b.Id != a.Id)).ToList();
        var said = StagedClaim.Matches(answer).Count > 0 && !NotStagedClaim.IsMatch(answer);
        if (added.Count > 0 && !said) yield return $"{added.Count} staged but the answer does not say so: '{Squash(answer)}'";
        if (added.Count == 0 && said) yield return $"the answer says staged, nothing was: '{Squash(answer)}'";
        if (added.Count == 0 && DoneClaim.IsMatch(answer)) yield return $"the answer claims it was done: '{Squash(answer)}'";
        if (WrittenClaim.IsMatch(answer) && calendarAfter <= calendarBefore) yield return "says written, the calendar did not change";
        var rest = T32Sentence.Replace(answer.Replace(FrameMessages.T12(), "").Replace(FrameMessages.T13(), ""), "");
        // what someone else will do ("老师会提醒大家…") is not our promise (22a S2): a sentence with another person as its subject is skipped
        if (Regex.Split(rest, @"(?<=[。！？!?\n])").Any(s => Promise.IsMatch(s) && !OtherPerson.IsMatch(s)))
            yield return $"a reminder promise that is not T12, T13 or T32: '{Squash(answer)}'";

        // 22a 9.1 (line F 12-10): what To confirm shows for every waiting card (its title) agrees with what the card holds
        foreach (var w in after)
            if (ShownWhen.Match(w.Shown) is { Success: true } m
                && (m.Groups[1].Value != w.Date || m.Groups[2].Value != w.Start || m.Groups[3].Value != w.End))
                yield return $"To confirm shows '{w.Shown}', the card holds {w.Date} {w.Start}-{w.End}";

        // every staged date and time is in the student's words or the picture's text
        var source = string.Join("\n", heard);
        var dates = new HashSet<string>(StringComparer.Ordinal);
        var times = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in source.Split('\n').Append(source))
        {
            foreach (var d in ImageEvents.DatesIn(line, today)) dates.Add(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (ImageEvents.TimeOf(line) is { } t) { times.Add(t.Start); times.Add(t.End); }
        }

        var scan = ImageEvents.Find(source, today);
        foreach (var x in scan.All.Concat(scan.Past is { } p ? [p] : []))
        {
            dates.Add(x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            times.Add(x.Start);
            times.Add(x.End);
        }

        static string Half(string hhmm) => hhmm.Length == 5 ? (int.Parse(hhmm[..2], CultureInfo.InvariantCulture) % 12).ToString("00", CultureInfo.InvariantCulture) + hhmm[2..] : hhmm;
        var halves = times.Select(Half).ToHashSet(StringComparer.Ordinal);
        foreach (var a in added)
        {
            if (!dates.Contains(a.Date)) yield return $"staged date {a.Date} is not in the words or the picture";
            if (a.Start.Length > 0 && !halves.Contains(Half(a.Start))) yield return $"staged start {a.Start} is not in the words or the picture";
            var oneHour = a.Start.Length == 5 && TimeSpan.TryParse(a.Start, CultureInfo.InvariantCulture, out var s) ? (s + TimeSpan.FromHours(1)).ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "";
            if (a.End.Length > 0 && a.End != oneHour && a.End != "23:59" && !halves.Contains(Half(a.End))) yield return $"staged end {a.End} is not in the words or the picture";
        }
    }
}
