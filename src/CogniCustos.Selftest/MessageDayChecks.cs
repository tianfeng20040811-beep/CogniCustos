using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-9: 明天, 周五 in a screenshot of a chat are counted from the day their message was sent. Made-up chats only.</summary>
internal static partial class Program
{
    /// <summary>What <paramref name="text"/>'s items come to: "MM-dd HH:mm basis", or "ask MM-dd,MM-dd" for the day of the message, the passed one too.</summary>
    private static string DaysOf(string text, DateTime today, PictureDays? known = null)
    {
        var scan = ImageEvents.Find(text, today, "image", known);
        var items = scan.All.Concat(scan.All.Count == 0 ? scan.Undated : []).Concat(scan.Past is { } gone ? [gone] : Array.Empty<ImageEventCandidate>());
        return string.Join("; ", items.Select(c => c.Sent is { } ask ? "ask " + string.Join(",", ask.Days.Select(d => d.ToString("MM-dd")))
            : $"{c.Date:MM-dd} {c.Start} {c.Basis}".Replace("  ", " ")));
    }

    private static bool Same(params (string Got, string Want, string Of)[] rows)
    {
        foreach (var (got, want, of) in rows.Where(r => r.Got != r.Want)) Console.WriteLine($"      {of.Replace('\n', '|')} -> '{got}', want '{want}'");
        return rows.All(r => r.Got == r.Want);
    }

    private static async Task MessageDayChecksAsync()
    {
        var today = new DateTime(2026, 12, 10);   // a Thursday

        await Check("message days (R2): 明天, 周五 are counted from the nearest time row above, in every way a chat writes it, and never from today", () => Task.FromResult(Same(
            new[]
            {
                ("12月9日 14:32\n明天下午3点补课", "12-10 15:00 row"),
                ("2026年12月8日 星期二 14:30\n周五下午3点补课", "12-11 15:00 row"),
                ("2026-12-08 21:05\n后天上午9点实验课", "12-10 09:00 row"),
                ("12-08 21:05\n后天上午9点实验课", "12-10 09:00 row"),
                ("Tue, Dec 8 at 2:31 PM\nThe lab on Friday is 4pm-6pm", "12-11 16:00 row"),
                ("8 December 2026, 9:41 PM\nQuiz the day after tomorrow, 2pm-3pm", "12-10 14:00 row"),
                ("8/12/2026, 21:41\nLab class tomorrow 2pm", "12-09 14:00 row"),
                ("发布时间：2026-12-08 10:00\n明天下午3点讲座", "12-09 15:00 row"),
                ("8 Dis 2026 9:41 PM\nLab class tomorrow 2pm", "12-09 14:00 row"),
                // two messages, each by its own row
                ("12月3日 21:14\n周五下午2点小组讨论\n12月10日 08:22\n后天上午10点组会", "12-12 10:00 row; 12-04 14:00 row"),
            }.Select(r => (DaysOf(r.Item1, today), r.Item2, r.Item1))
                // the year has turned since the message
                .Append((DaysOf("12月31日 20:14\n后天上午10点组会", new DateTime(2027, 1, 2)), "01-02 10:00 row", "over the new year")).ToArray())));

        await Check("message days (R3): 昨天, a weekday, a bare clock or no row at all: the day is asked, the likeliest first; a pasted picture with no day counts from today", () => Task.FromResult(Same(
            new (string, string, PictureDays?)[]
            {
                ("昨天 14:30\n明天下午3点小组讨论", "ask 12-09,12-08", null),
                ("昨天 14:30\n明天下午3点小组讨论", "ask 12-09,12-08", new PictureDays(true)),
                ("星期二 09:10\n后天上午10点答疑课", "ask 12-08,12-01", null),
                ("Yesterday 2:30 PM\nClass test tomorrow 9am-10am", "ask 12-09,12-08", null),
                ("Dr Lim  Yesterday 2:30 PM\nClass test tomorrow 9am-10am", "ask 12-09,12-08", null),
                ("明天上午9点实验课", "ask 12-10,12-09", null),
                ("14:32\n明天上午9点实验课", "ask 12-10,12-09", null),
                ("明天上午9点实验课", "12-11 09:00 pasted", new PictureDays(true)),
                ("14:32\n明天上午9点实验课", "12-11 09:00 pasted", new PictureDays(true)),
                ("今天 14:32\n明天上午9点实验课", "12-11 09:00 pasted", new PictureDays(true)),
                // R4: 明天（周五） was said on a Thursday; pasted on a Thursday it is of today
                ("明天（周五）上午9点实验课", "ask 12-10,12-03", null),
                ("明天（周五）上午9点实验课", "12-11 09:00 pasted", new PictureDays(true)),
                ("明天（周三）上午9点实验课", "ask 12-08,12-01", new PictureDays(true)),
                // the student's own words, and the day a mail came
                ("明天上午9点实验课", "12-09 09:00 told", new PictureDays { Said = new DateTime(2026, 12, 8) }),
                ("明天上午9点实验课", "12-10 09:00 today", new PictureDays { Got = new DateTime(2026, 12, 9) }),
                ("12月8日 14:32\n明天上午9点实验课", "12-09 09:00 row", new PictureDays { Said = new DateTime(2026, 12, 1) }),
            }.Select(r => (DaysOf(r.Item1, today, r.Item3), r.Item2, r.Item1 + (r.Item3 is null ? "" : " " + r.Item3))).ToArray())));

        await Check("message days: under the name of who wrote it, an item is named by its own words before the day; who it speaks to, a place or the phone's own bar is no name", () => Task.FromResult(Same(
            new[]
            {
                ("10:21 5G\n小雨\n小组展示后天下午2点到4点，DK2\n记得带U盘", "小组展示", true),
                ("10:21 5G\n小雨\n同学们明天下午3点在DK2", "同学们", false),
                ("10:21 5G\n小雨\n大家明天下午3点DK2见", "大家", false),
                ("10:21 5G\n小雨\n明天上午9点实验课，地点Lab 3", "实验课", true),
            }.Select(r => (ImageEvents.Find(r.Item1, today).All, r.Item2, r.Item3, r.Item1))
             .Select(r => ($"{r.All.Count} {r.All.All(c => (c.Title == r.Item2) == r.Item3 && c.Title is not "小雨" && !c.Title.Contains("5G"))} [{string.Join("; ", r.All.Select(c => c.Title))}]" is var got && got.StartsWith("1 True") ? "ok" : got, "ok", r.Item4)).ToArray())));

        await Check("message days (R1): what is an item's own day or hour is no message's time: a poster, a notice, a week's timetable, days still to come", () => Task.FromResult(Same(
            new[]
            {
                ("数据库讲座\n12月18日 14:30\nDK2", "12-18 14:30 written"),
                ("ABC123 Quiz 2\nFri, 18 December 2026 10:00\nVenue: DK1", "12-18 10:00 written"),
                ("期中测验\n12月18日\n14:00-15:00\nDK1", "12-18 14:00 written"),
                ("周一 9:00 数据结构课\n周三 10:00 英语课\n周五 14:00 实验课", "12-11 14:00 today; 12-14 09:00 today; 12-16 10:00 today"),
                ("课程表\n周一\n9:00 数据结构课\n周三\n10:00 英语课\n周五\n14:00 实验课", "12-11 14:00 today; 12-14 09:00 today; 12-16 10:00 today"),
                // a message's row, and an item with a date of its own
                ("12月9日 14:32\n12月18日下午3点补课", "12-18 15:00 written"),
                ("12月9日 14:30\n12月18日下午3点补课", "12-18 15:00 written"),
                // the clock a bubble ends with is not when it happens
                ("Yesterday\nSubmit the draft tomorrow at 5pm 2:31 PM", "ask 12-09,12-08"),
            }.Select(r => (string.Join("; ", DaysOf(r.Item1, today).Split("; ").Order()), string.Join("; ", r.Item2.Split("; ").Order()), r.Item1)).ToArray())));

        await Check("message days: the typed answer to \"which day was it sent\"; other words are not that answer", () =>
        {
            string Day(string said) => MessageDays.DayAnswer(said, today) is { } d ? d.Day.ToString("MM-dd") : "-";
            string Sent(string typed) => MessageDays.SentSaid(typed, today) is { } d ? $"{d.Day:MM-dd} {typed.Replace(d.Words, "~")}" : "-";
            return Task.FromResult(Same(new[]
            {
                (Day("昨天"), "12-09", "昨天"), (Day("昨天发的"), "12-09", "昨天发的"), (Day("前天吧"), "12-08", "前天吧"), (Day("大前天"), "12-07", "大前天"), (Day("今天"), "12-10", "今天"),
                (Day("上周五"), "12-04", "上周五"), (Day("周五"), "12-04", "周五"), (Day("周二发的"), "12-08", "周二发的"), (Day("三天前"), "12-07", "三天前"), (Day("一周前"), "12-03", "一周前"),
                (Day("12月1日"), "12-01", "12月1日"), (Day("8号"), "12-08", "8号"), (Day("28号"), "11-28", "28号"), (Day("yesterday"), "12-09", "yesterday"), (Day("last Friday"), "12-04", "last Friday"),
                (Day("it was sent on Monday"), "12-07", "it was sent on Monday"), (Day("three days ago"), "12-07", "three days ago"), (Day("1 Dec"), "12-01", "1 Dec"), (Day("12月15日"), "12-15", "12月15日"),
                (Day("不记得了"), "-", "不记得了"), (Day("昨天的课讲了什么"), "-", "昨天的课讲了什么"), (Day("周五下午开会"), "-", "周五下午开会"), (Day("帮我查一下天气"), "-", "帮我查一下天气"),
                (Sent("昨天老师发的，帮我加进日历"), "12-09 ~，帮我加进日历", "昨天老师发的"), (Sent("这是周二收到的消息，加一下"), "12-08 ~，加一下", "周二收到的消息"),
                (Sent("add it, it was sent on Monday"), "12-07 add it, ~", "sent on Monday"), (Sent("帮我加到明天"), "-", "帮我加到明天"), (Sent("把周五的讲座加进日历"), "-", "把周五的讲座加进日历"),
                (Sent("昨天的讲座改到哪天了"), "-", "昨天的讲座改到哪天了"), (Sent("add the one on Friday"), "-", "add the one on Friday"),
            }));
        });

        await Check("message days (R6): the same picture again is not read twice, its 明天 is counted afresh; cleared, or a reading that found no date, it is read again", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "again-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var clock = new DateTime(2026, 12, 10, 9, 0, 0);
                rt.FrameClock = () => clock;
                var vision = new FakeVision("陈老师\n明天上午9点实验课，地点 Lab 3");
                rt.Vision = vision;
                var (png, other) = (TinyPng, TinyPng);
                async Task<string> CardAsync(byte[] picture)
                {
                    var reading = await rt.ReadImageAsync(picture) with { Pasted = true };
                    var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", reading);
                    return $"{(reading.Reused ? "again" : "read")} {rt.Gate.Get(reply.ImageProposalId ?? rt.Gate.Pending().LastOrDefault()?.Id ?? "")?.Payload[9..19]}";
                }

                var first = await CardAsync(png);
                clock = clock.AddDays(1);
                var second = await CardAsync(png);
                var third = (await rt.ReadImageAsync(other)).Reused;
                var calls = vision.Calls;
                foreach (var file in Directory.GetFiles(ReaderOcrStore.Folder(folder))) File.Delete(file);
                var cleared = (await rt.ReadImageAsync(png)).Reused;
                // what the program's own reader read, with no date in it, does not stand in the way of the vision model
                var blank = TinyPng;
                ReaderOcrStore.Save(folder, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(blank)), 1, "ABC", ImageText.BuiltInReader);
                var better = await rt.ReadImageAsync(blank);
                Console.WriteLine($"      {first} | {second} | another one {(third ? "again" : "read")} | calls {calls} | after clearing {(cleared ? "again" : "read")} | {better.Text.Length}");
                return first == "read 2026-12-11" && second == "again 2026-12-12" && !third && calls == 2 && !cleared && !better.Reused && better.Text.Length > 3;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("message days: a picture that came with a mail counts from the day of the mail, and asks nothing", async () =>
        {
            var (rt, own) = await FdRuntimeAsync("finddates-sentday", ("w1.eml", FdMail("w1", "ABC123 chat", "See the picture.", ("chat.png", "image/png", TinyPng))));
            try
            {
                var sent = rt.Mail.ByKey("mail:w1@x")?.SentAt?.LocalDateTime.Date;
                var read = new ImageReading(ImageReadOutcome.Read, "明天上午9点实验课，地点 Lab 3", false, ImageText.BuiltInReader, 900);
                rt.FrameClock = () => sent!.Value.AddDays(1).AddHours(7);
                var reply = await rt.FileDatesReplyAsync("把「chat.png」里的安排加进日历", "zh", [FdFile(rt, "w1", "chat.png")], read);
                var card = rt.Gate.Pending().FirstOrDefault(p => p.Id == reply.ImageProposalId)?.Payload ?? "";
                Console.WriteLine($"      mail of {sent:MM-dd}: '{reply.Answer}' {card}");
                return card.Contains($"\"date\":\"{sent!.Value.AddDays(1):yyyy-MM-dd}\"", StringComparison.Ordinal) && card.Contains($"\"anchor\":\"{sent.Value:yyyy-MM-dd}\"", StringComparison.Ordinal);
            }
            finally { Stage2Drop(own); }
        });
    }
}
