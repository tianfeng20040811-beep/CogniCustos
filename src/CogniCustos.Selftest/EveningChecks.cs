using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>12-17: "今晚八点开组会" was asked "是哪一天？", "周五晚七点" morning or afternoon. The words students say for tonight and tomorrow morning.</summary>
    private static async Task EveningChecksAsync()
    {
        await Check("typed time: tonight, tomorrow morning and a bare 晚 or 早 before the hour say the day and the half of the day (12-17)", async () =>
        {
            var today = new DateTime(2026, 12, 17);   // a Thursday
            var cases = new (string Sentence, string Date, string Start, string End)[]
            {
                ("今晚八点开组会", "12-17", "20:00", ""), ("明晚七点和阿明吃饭", "12-18", "19:00", ""), ("周五晚七点聚餐", "12-18", "19:00", ""), ("明早九点考试", "12-18", "09:00", ""),
                ("12月22日晚8点讲座", "12-22", "20:00", ""), ("今晚7:30 开会", "12-17", "19:30", ""), ("周四晚 7 点半 答疑", "12-17", "19:30", ""), ("周六早 10 点体检", "12-19", "10:00", ""),
                ("今晚上八点开会", "12-17", "20:00", ""), ("明早上九点到十一点上课", "12-18", "09:00", "11:00"), ("今晚七点到九点自习", "12-17", "19:00", "21:00"), ("周五晚8:00-9:30 排练", "12-18", "20:00", "21:30"),
                ("今晚开组会", "12-17", "", ""), ("今晚上课", "12-17", "", ""), ("明天晚上七点半看电影", "12-18", "19:30", ""), ("后天下午两点", "12-19", "14:00", ""),
                ("tonight at 8 we meet", "12-17", "20:00", ""), ("dinner tomorrow evening at 7:30", "12-18", "19:30", ""), ("the quiz is tomorrow morning at 9", "12-18", "09:00", ""), ("call at 8 in the evening on Friday", "12-18", "20:00", ""),
                ("Friday evening from 7 to 9", "12-18", "19:00", "21:00"), ("this afternoon at 3", "12-17", "15:00", ""),
                // not an hour of the evening, not a time at all
                ("周五我晚一点到", "12-18", "", ""), ("周五最晚9点交", "12-18", "", ""), ("read chapter 5 tonight", "12-17", "", ""), ("movie tonight, 8pm", "12-17", "20:00", ""), ("昨晚没睡好", "12-16", "", ""),
            };
            var wrong = new List<string>();
            foreach (var (sentence, date, start, end) in cases)
            {
                var days = ImageEvents.DatesIn(sentence, today).Select(d => d.Date.ToString("MM-dd")).Distinct().ToList();
                var time = SpokenTimes.FindAll(sentence) is [var one] ? (one.Start, one.End ?? "")
                    : ImageEvents.TimeOf(sentence) is { AmPmUnclear: false } read && IntentFrame.SaysHalfOfDay(read.Text) ? (read.Start, read.EndAssumed ? "" : read.End) : ("", "");
                if (days is not [var day] || day != date || time.Item1 != start || time.Item2 != end) wrong.Add($"{sentence} -> {string.Join(",", days)} {time.Item1} {time.Item2}");
            }

            // through the flow: the model copies "今晚" and "八点"; the card has the day and the evening
            var folder = Path.Combine(AppContext.BaseDirectory, "evening-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                foreach (var (sentence, frame, day, start, where, place) in new[]
                {
                    ("明晚八点开组会", """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "明晚", "time_text": "八点", "title_text": "组会", "place_text": ""}""", 1, "20:00", "plan", ""),
                    ("明早九点考试", """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "明早九点", "title_text": "考试", "place_text": ""}""", 1, "09:00", "plan", ""),
                    // evaluation C13 on 1.1.1 (12-24, 3B): read as an add, then the model said that its result is wanted in the answer, and it was only said back
                    ("明晚八点线上开小组会", """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "明晚", "time_text": "八点", "title_text": "线上开小组会", "place_text": ""}""", 1, "20:00", "reply", ""),
                    // 12-24: the built-in model and the 7B leave out the room behind the comma
                    ("ABC123 quiz 2 tomorrow 9am, DK1", """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "tomorrow", "time_text": "9am", "title_text": "ABC123 quiz 2", "place_text": ""}""", 1, "09:00", "plan", "DK1"),
                    ("明早九点考试，在图书馆三楼", """{"act": "add", "kind": "event", "which": [], "all": false, "date_text": "明早", "time_text": "九点", "title_text": "考试", "place_text": ""}""", 1, "09:00", "plan", "图书馆三楼"),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: where));
                    var reply = await runtime.ChatReplyAsync(sentence);
                    var card = runtime.Gate.Pending() is [{ Payload: var payload }] ? payload : "";
                    if (!card.Contains(DateTime.Today.AddDays(day).ToString("yyyy-MM-dd")) || !card.Contains($"\"start\":\"{start}\"") || place.Length > 0 && !System.Text.RegularExpressions.Regex.Unescape(card).Contains(place)) wrong.Add($"{sentence} -> {reply.Answer.Split('\n')[0]} {card}");
                }
            }
            finally { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

            Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}");
            return wrong.Count == 0;
        });
    }
}
