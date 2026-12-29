using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What the model on the computer read of a sentence together with the turns before: what it is about (a name copied from the lines or words from before), and what is wanted.</summary>
public sealed record TalkReading(string About, string Kind);

/// <summary>
/// Design 64: a short sentence that leans on what was said before ("when does it end", 「那下午我就空了吧」) is read by the model on this computer together with the last two turns and the things it can
/// be about. The model writes no answer and no full sentence, only two fields; the program checks them, puts the name into the sentence and reads that with its own rules.
/// </summary>
public static class TalkReader
{
    public const string Zh = """
        学生在和学习助手说话。把学生的新话和前面说过的连起来读，填一张小表。不要回答学生。

        给你的有：今天的日期；几行，是学生日历里的日程、任务和卡片（卡片是还在等确认的提议）；前面几轮对话；这句新话。

        about：新话说的是哪件事。是上面几行里的一行，就把它的名字照抄。不在几行里，就从前面的对话里抄几个字（一个话题、一个人、一个地方）。新话自己就说全了，填 ""。
        kind：选一个
          add = 要加一条新的日程、任务或卡片（「周五也一样」「下周再来一次」也算）
          change = 上面几行里的一件事要换日子、钟点、时长、地点或截止日
          undo = 刚才改的、加的或者说的不算了，要回到原样
          drop = 上面几行里的一件事不要了、取消了，或者已经做完了
          question = 学生想知道一件事（「……吧？」「那我就有空了吧」这种也算）
          edit_text = 助手刚替学生写了一段文字，现在要改这段文字
          closing = 只有收尾的话（好、行、谢谢、知道了、哈哈、好吧）
          smalltalk = 说感受、随口一句；不用查，也不用改
        只输出 JSON。

        例子。例子里的几行是：
        - 瑜伽 | 1月6日 周三 18:00-19:00
        - 项目会 | 1月5日 周二 14:00-15:00
        - 任务：论文初稿 | 截止 1月8日 周五
        - 卡片：和小周吃饭 | 1月8日 周五 19:00-20:00

        前面：
        学生：瑜伽是哪天
        助手：是这一条：1月6日 周三 18:00-19:00 瑜伽。
        新话：能不能推到七点
        {"about": "瑜伽", "kind": "change"}

        前面：
        学生：论文初稿哪天交
        助手：是这一条：1月8日 周五 截止 论文初稿。
        新话：老师说可以到下周一，帮我改下
        {"about": "论文初稿", "kind": "change"}

        前面：
        学生：周五晚上七点和小周吃饭
        助手：已放进待确认：1月8日 周五 19:00-20:00 和小周吃饭。
        新话：周六也一样
        {"about": "和小周吃饭", "kind": "add"}

        前面：
        学生：周五晚上七点和小周吃饭
        助手：已放进待确认：1月8日 周五 19:00-20:00 和小周吃饭。
        新话：他说来不了了
        {"about": "和小周吃饭", "kind": "drop"}

        前面：
        学生：明天有什么事
        助手：1月5日 周二，日历里有 1 条： - 14:00-15:00 项目会
        新话：要开多久
        {"about": "项目会", "kind": "question"}

        前面：
        学生：明天有什么事
        助手：1月5日 周二，日历里有 1 条： - 14:00-15:00 项目会
        新话：那晚上就没事了吧
        {"about": "", "kind": "question"}

        前面：
        学生：瑜伽改到周四
        助手：已改好：「瑜伽」现在是 1月7日 周四 18:00-19:00（原来是 1月6日 周三）。
        新话：哎算了还是原来那样吧
        {"about": "瑜伽", "kind": "undo"}

        前面：
        学生：死锁是什么
        助手：死锁是两个进程互相等对方，谁也走不下去。
        学生：举个例子
        助手：两个人各拿一把钥匙，都在等对方手里那把。
        新话：懂了，这个是第几周讲的
        {"about": "死锁", "kind": "question"}

        前面：
        学生：大作业谁来评分
        助手：李老师。资料里写的是「大作业由李老师评分」。
        新话：能给他发邮件吗
        {"about": "李老师", "kind": "question"}

        前面：
        学生：哪天有空练习演讲
        助手：1月7日 周四，日历里没有安排，有空。
        新话：那就周四晚上，一个小时
        {"about": "练习演讲", "kind": "add"}

        前面：
        学生：帮我给组里写条消息，说我病了
        助手：大家好，我今天生病了，来不了。
        新话：加一句我会线上参加
        {"about": "", "kind": "edit_text"}

        前面：
        学生：论文初稿哪天交
        助手：是这一条：1月8日 周五 截止 论文初稿。
        新话：好嘞知道了
        {"about": "", "kind": "closing"}

        前面：
        学生：论文初稿哪天交
        助手：是这一条：1月8日 周五 截止 论文初稿。
        新话：啊这么快
        {"about": "论文初稿", "kind": "smalltalk"}

        新话：周二那个会改到四点了
        {"about": "项目会", "kind": "change"}

        新话：周五有什么安排
        {"about": "", "kind": "question"}

        新话：明天下午一点和小本吃饭
        {"about": "", "kind": "add"}
        """;

    public const string En = """
        A student is talking with a study assistant. Read the student's new sentence together with what was said before, and fill in a small form. Do not answer the student.

        You get: today's date; lines with the student's calendar entries, tasks and cards (a card is a proposal that still waits to be confirmed); the turns before; the new sentence.

        about: the thing the new sentence is about. If it is one of the lines, copy its name exactly. If it is not in the lines, copy a few words from the turns before (a topic, a person, a place). "" if the sentence stands on its own.
        kind: one of
          add = a new entry, task or card is wanted (also "and Friday too", "same again next week")
          change = a thing in the lines gets another day, hour, length, place or due date
          undo = what was just changed, added or said is taken back
          drop = a thing in the lines is not wanted any more, is cancelled, or is already done
          question = the student wants to know something (also "... right?", "so I am free then?")
          edit_text = the assistant has just written a text for the student, and that text is to be changed
          closing = nothing but closing words (ok, thanks, got it, fine, haha, done)
          smalltalk = a feeling or a remark; nothing to look up, nothing to change
        Output JSON only.

        Examples. Their lines are:
        - Yoga | Wed 6 Jan 18:00-19:00
        - Project meeting | Tue 5 Jan 14:00-15:00
        - task: Essay draft | due Fri 8 Jan
        - card: dinner with Omar | Fri 8 Jan 19:00-20:00

        Before:
        Student: when is yoga
        Assistant: That is this one: Wed 6 Jan, 18:00-19:00 Yoga.
        New: can we push it to 7
        {"about": "Yoga", "kind": "change"}

        Before:
        Student: when is the essay due
        Assistant: That is this one: Fri 8 Jan, due: Essay draft.
        New: prof gave us till monday, fix it
        {"about": "Essay draft", "kind": "change"}

        Before:
        Student: dinner with Omar friday 7pm
        Assistant: Put under To confirm: Fri 8 Jan, 19:00-20:00 dinner with Omar.
        New: and saturday too
        {"about": "dinner with Omar", "kind": "add"}

        Before:
        Student: dinner with Omar friday 7pm
        Assistant: Put under To confirm: Fri 8 Jan, 19:00-20:00 dinner with Omar.
        New: oh he just cancelled
        {"about": "dinner with Omar", "kind": "drop"}

        Before:
        Student: what do i have tomorrow
        Assistant: Tue 5 Jan: 1 entry in your calendar. - 14:00-15:00 Project meeting
        New: ok how long is it
        {"about": "Project meeting", "kind": "question"}

        Before:
        Student: what do i have tomorrow
        Assistant: Tue 5 Jan: 1 entry in your calendar. - 14:00-15:00 Project meeting
        New: so the evening is free right
        {"about": "", "kind": "question"}

        Before:
        Student: move yoga to thursday
        Assistant: Done: "Yoga" is now on Thu 7 Jan, 18:00-19:00 (it was Wed 6 Jan).
        New: hmm no put it back
        {"about": "Yoga", "kind": "undo"}

        Before:
        Student: what is a deadlock
        Assistant: A deadlock is when two processes each wait for the other and neither can go on.
        Student: give me an example
        Assistant: Two people each hold one key and wait for the key of the other.
        New: got it, which week do we learn that
        {"about": "deadlock", "kind": "question"}

        Before:
        Student: who marks the project
        Assistant: Dr. Lee. The material says: "Project: marked by Dr. Lee".
        New: can i email him
        {"about": "Dr. Lee", "kind": "question"}

        Before:
        Student: when am i free to practise the talk
        Assistant: Thu 7 Jan: nothing in your calendar, so you are free.
        New: thursday evening then, one hour
        {"about": "practise the talk", "kind": "add"}

        Before:
        Student: write a message to my team that i am sick
        Assistant: Hi team, I am sick today and cannot come.
        New: add that i will join online
        {"about": "", "kind": "edit_text"}

        Before:
        Student: when is the essay due
        Assistant: That is this one: Fri 8 Jan, due: Essay draft.
        New: ok cool thanks
        {"about": "", "kind": "closing"}

        Before:
        Student: when is the essay due
        Assistant: That is this one: Fri 8 Jan, due: Essay draft.
        New: ugh so soon
        {"about": "Essay draft", "kind": "smalltalk"}

        New: the tuesday meeting is at 4 now
        {"about": "Project meeting", "kind": "change"}

        New: what do i have on friday
        {"about": "", "kind": "question"}

        New: lunch with Ben tomorrow at 1
        {"about": "", "kind": "add"}
        """;

    private static readonly string[] Kinds = ["add", "change", "undo", "drop", "question", "edit_text", "closing", "smalltalk"];

    private const int MaxAbout = 40;

    private static readonly ConstrainedOutput WithText = Make(true), WithoutText = Make(false);

    /// <param name="wrote">The assistant has just written a text for the student: only then a text can be what is to be changed.</param>
    public static ConstrainedOutput Output(bool wrote) => wrote ? WithText : WithoutText;

    private static ConstrainedOutput Make(bool wrote)
    {
        var kinds = wrote ? Kinds : Kinds.Where(k => k != "edit_text").ToArray();
        var gbnf = string.Join('\n',
            "root ::= \"{\\\"about\\\": \\\"\" ch{0," + MaxAbout + "} \"\\\", \\\"kind\\\": \\\"\" kind \"\\\"}\"",
            "kind ::= " + string.Join(" | ", kinds.Select(k => "\"" + k + "\"")),
            "ch ::= [^\"\\\\\\n\\r]");
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>
            {
                ["about"] = new { type = "string", maxLength = MaxAbout },
                ["kind"] = new { type = "string", @enum = kinds },
            },
            ["required"] = new[] { "about", "kind" },
        });
        return new ConstrainedOutput(gbnf, schema, 40);
    }

    public static string System(bool chinese) => chinese ? Zh : En;

    /// <summary>The student's part: the day, the lines, the last turns (an answer cut to 200 characters) and the new sentence.</summary>
    public static string User(bool chinese, DateTime today, IReadOnlyList<string> lines, IReadOnlyList<(string Said, string Answer)> before, string said)
    {
        var text = new List<string>
        {
            chinese ? "今天：" + today.ToString("yyyy年M月d日", CultureInfo.InvariantCulture) + " " + RelativeDates.WeekdayName(today) : "Today: " + today.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture),
            chinese ? "几行：" : "Lines:",
        };
        text.AddRange(lines.Select(l => "- " + l));
        if (before.Count > 0) text.Add(chinese ? "前面：" : "Before:");
        foreach (var (asked, answer) in before)
        {
            text.Add((chinese ? "学生：" : "Student: ") + Cut(asked, 200));
            text.Add((chinese ? "助手：" : "Assistant: ") + Cut(answer, 200));
        }

        text.Add((chinese ? "新话：" : "New: ") + Cut(said, 200));
        return string.Join('\n', text);
    }

    private static string Cut(string text, int most)
    {
        var line = Regex.Replace(text, @"\s+", " ").Trim();
        return line.Length <= most ? line : line[..most] + "…";
    }

    public static TalkReading? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw[raw.IndexOf('{')..(raw.LastIndexOf('}') + 1)]);
            return doc.RootElement.TryGetProperty("about", out var about) && about.ValueKind == JsonValueKind.String && doc.RootElement.TryGetProperty("kind", out var kind)
                && kind.ValueKind == JsonValueKind.String && Kinds.Contains(kind.GetString()) ? new TalkReading(about.GetString()!.Trim(), kind.GetString()!) : null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
