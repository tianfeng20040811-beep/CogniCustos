using System.Text.Json;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Batch A3 (design 22 P1): the intent frame and the program that acts on it.</summary>
internal static partial class Program
{
    private static IntentFrameValue Frame(string act = "add", string kind = "event", int[]? which = null, bool all = false,
        string date = "", string time = "", string title = "", string place = "") =>
        new(act, kind, which ?? [], all, date, time, title, place);

    private static async Task FrameChecksAsync()
    {
        var today = new DateTime(2026, 12, 10); // a Thursday

        await Check("frame R2: the parser takes one whole object only; a cut-off one, prose around it or an unknown act fail", () =>
        {
            const string good = """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "大后天", "time_text": "", "title_text": "坐飞机", "place_text": "", "extra": 5}""";
            var ok = IntentFrame.Parse(good) is { Act: "add", DateText: "大后天", TitleText: "坐飞机" };
            var cut = IntentFrame.Parse(good[..60]) is null;
            var prose = IntentFrame.Parse("好的：" + good) is null;
            var badAct = IntentFrame.Parse(good.Replace("\"add\"", "\"plan\"")) is null;
            var missing = IntentFrame.Parse(good.Replace("\"place_text\": \"\", ", "")) is null;
            return Task.FromResult(ok && cut && prose && badAct && missing);
        });

        await Check("frame R2: the grammar and the schema name every field; the Ollama body carries format and temperature 0", () =>
        {
            var fields = new[] { "act", "kind", "which", "all", "date_text", "time_text", "title_text", "place_text" };
            var gbnf = fields.All(f => IntentFrame.Gbnf.Contains("\\\"" + f + "\\\"", StringComparison.Ordinal))
                       && IntentFrame.Gbnf.StartsWith("root ::= ", StringComparison.Ordinal);
            var body = JsonSerializer.Serialize(OllamaModelProvider.ChatBody("qwen2.5:3b", "s", "u", 0, IntentFrame.MaxTokens, IntentFrame.JsonSchema));
            using var doc = JsonDocument.Parse(body);
            var format = doc.RootElement.TryGetProperty("format", out var f) && f.GetProperty("required").GetArrayLength() == 8;
            var options = doc.RootElement.GetProperty("options");
            var plain = !JsonSerializer.Serialize(OllamaModelProvider.ChatBody("m", "s", "u", 0.2, 700, null)).Contains("\"format\"", StringComparison.Ordinal);
            return Task.FromResult(gbnf && format && options.GetProperty("temperature").GetDouble() == 0
                                   && options.GetProperty("num_predict").GetInt32() == IntentFrame.MaxTokens && plain);
        });

        await Check("frame R3: spans not in the sentence are emptied; full-width digits and spaces still match; numbers out of range leave", () =>
        {
            var said = "１２月１５号  Quiz 2 帮我加上";
            var f = IntentFrame.Check(Frame(which: [2, 7, 2], date: "12月15号", title: "Quiz 2", time: "10:00", place: "DK1"), said, 3);
            var none = IntentFrame.Check(Frame("pick", which: [1], all: true), "都加", 0);
            var onlyAsk = IntentFrame.Check(Frame(title: "帮我加上"), "帮我加上", 0);
            var onlyDate = IntentFrame.Check(Frame(title: "明天"), "明天", 0);
            return Task.FromResult(f is { DateText: "12月15号", TitleText: "Quiz 2", TimeText: "", PlaceText: "" } && f.Which.SequenceEqual([2])
                                   && none.Which.Count == 0 && !none.All && onlyAsk.TitleText.Length == 0 && onlyDate.TitleText.Length == 0);
        });

        await Check("frame R4: an empty time span uses the sentence's one time; two times are handed back; the model's numbers are not used", () =>
        {
            var said = "我是晚上7点的飞机";
            // the model wrote 19:00, which the student never said: emptied by R3, read from the sentence by R4
            var checkedFrame = IntentFrame.Check(Frame("supply", time: "19:00"), said, 0);
            var one = IntentFrame.Read(checkedFrame, said, today);
            var two = IntentFrame.Read(Frame(), "明天下午两点或者下午四点开会", today);
            var problems = new List<string>();
            if (one is not { Start: "19:00", End: "20:00", EndAssumed: true }) problems.Add($"one {one.Start}-{one.End}");
            if (!two.SeveralTimes) problems.Add($"two times {two.Times.Count}");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("frame R4: 15:00 and 8.00pm–9.00pm are read; 三点 is unclear and 下午 makes it 15:00; 记一下下周一 is next Monday", () =>
        {
            var problems = new List<string>();
            var colon = IntentFrame.Read(Frame(time: "15:00"), "明天15:00开会", today);
            if (colon is not { Start: "15:00", AmPmUnclear: false }) problems.Add($"15:00 -> {colon.Start}");
            var dots = IntentFrame.Read(Frame(), "Thursday, 17 December 2026, 8.00pm–9.00pm", today);
            if (dots is not { Start: "20:00", End: "21:00" }) problems.Add($"8.00pm -> {dots.Start}-{dots.End}");
            var three = IntentFrame.Read(Frame(time: "3点"), "明天3点开会", today);
            if (!(three.TimeUnread || three.AmPmUnclear)) problems.Add($"3点 read as {three.Start}");
            var pm = IntentFrame.WithPeriod("3点", afternoon: true, english: false);
            if (pm is not { Start: "15:00" }) problems.Add($"下午3点 -> {pm?.Start}");
            var evening = IntentFrame.Read(Frame("supply", time: "7点"), "我是晚上7点的飞机", today);
            if (evening is not { Start: "19:00", AmPmUnclear: false }) problems.Add($"7点 inside 晚上7点 -> {evening.Start}");
            var monday = IntentFrame.Read(Frame(), "帮我记一下下周一开会", today);
            if (monday.Date != new DateTime(2026, 12, 14)) problems.Add($"记一下下周一 -> {monday.Date:MM-dd}");
            var friday = IntentFrame.Read(Frame(), "加一下周五", today);
            if (friday.Date != new DateTime(2026, 12, 11)) problems.Add($"加一下周五 -> {friday.Date:MM-dd}");
            var both = ImageEvents.DatesIn("周一下周二都有课", today).Select(d => d.Date).ToList();
            if (!both.Contains(new DateTime(2026, 12, 15))) problems.Add("周一下周二 lost next Tuesday");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("frame R23: the suffix has six lines, no picture text, at most 300 characters of the sentence", () =>
        {
            var s = IntentFrame.Suffix(today, "几点", ["Quiz 2｜12月15日 周二 10:00–11:00"], true, null, new string('字', 400));
            var lines = s.Split('\n');
            var prefix = PromptCatalog.Segment(PromptKeys.IntentFrame, "prefix");
            return Task.FromResult(lines.Length == 6 && lines[0] == "今天：2026-12-10 周四" && lines[2].StartsWith("候选：1. Quiz 2", StringComparison.Ordinal)
                                   && lines[5].Length == "学生：".Length + IntentFrame.MaxMessage
                                   && prefix.Contains("\"act\": \"pick\"", StringComparison.Ordinal));
        });
    }
}
