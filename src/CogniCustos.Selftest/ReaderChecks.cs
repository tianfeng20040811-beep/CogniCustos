using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 64: short sentences that are only understood by what was said before. The model's part is scripted; what is tested is what the program does with it.</summary>
internal static partial class Program
{
    /// <summary>Answers the reader with what is scripted for the sentence, a remark with a word back, and everything else as talk.</summary>
    private sealed class ReaderModel(string id, IReadOnlyDictionary<string, string> readings, string word, bool trained = false) : IConstrainedModelProvider
    {
        public List<string> Read { get; } = [];

        /// <summary>The sentences the first step (<see cref="MeaningReader"/>) was asked to understand.</summary>
        public List<string> Asked { get; } = [];
        public int PlainCalls { get; private set; }
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public bool HasReader => trained;
        public bool HasTalker => readings.Keys.Any(k => k.StartsWith("text:", StringComparison.Ordinal));

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            PlainCalls++;
            return Task.FromResult(word);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (output.KeepPrefix) return Task.FromResult(J("chat"));
            if (system == MeaningReader.System(true) || system == MeaningReader.System(false) || system == MeaningReader.TrainedSystem)
            {
                var words = user[(user.LastIndexOf('\n') + 1)..];
                words = words[(words.IndexOfAny([':', '：']) + 1)..].Trim();
                Asked.Add(words);
                if (!readings.TryGetValue(words, out var meant) || !meant.StartsWith("mean:", StringComparison.Ordinal)) return Task.FromResult("""{"about_app": false}""");
                if (meant == "mean:timeout") throw new OperationCanceledException();
                // "mean:order|Group meeting|Move Group meeting half an hour later.", and where it isn't sure of the kind "mean:chat||~0.60~order|Group meeting|Move Group meeting half an hour later."
                static string Row(string of)
                {
                    var row = of.Split('|');
                    return System.Text.Json.JsonSerializer.Serialize(new { lean = row[1], kind = row[0], say = row.Length > 2 && row[2].Length > 0 ? row[2].Split("//") : [] });
                }
                var parts9 = meant[5..].Split('~');
                return Task.FromResult(parts9.Length == 3 ? $"{Row(parts9[0])}\t{parts9[1]}\t{Row(parts9[2])}" : Row(meant[5..]));
            }

            // the search words of a question in the other language ("kw:<question>"), and whether a sentence is on the program or on a subject ("kind:<question>")
            if (system == PromptCatalog.Segment(PromptKeys.KbKeywords, "en") || system == PromptCatalog.Segment(PromptKeys.KbKeywords, "zh"))
                return Task.FromResult(readings.TryGetValue("kw:" + user.Trim(), out var searched) ? searched : string.Empty);
            if (output == GuidePick.KindOutput && readings.FirstOrDefault(r => r.Key.StartsWith("kind:", StringComparison.Ordinal) && user.Contains(r.Key[5..], StringComparison.Ordinal)) is { Key: not null, Value: { } kind9 })
                return Task.FromResult("{\"kind\": \"" + kind9 + "\"}");

            // what the small file for talk writes: "text:<wish>" has the message and how sure it was ("Hi Ben, I can't come tonight.~-0.20")
            if (output.ByTalker)
            {
                var wish = user[(user.LastIndexOf('\n') + 1)..];
                wish = wish[(wish.IndexOfAny([':', '：']) + 1)..].Trim();
                return Task.FromResult(readings.TryGetValue("text:" + wish, out var note) ? note.Replace('~', '\t') : "\t-9");
            }

            // one of the sentences the program worked out: "pick:<question>" has the words it is known by and the share
            if (readings.Keys.Any(k => k.StartsWith("pick:", StringComparison.Ordinal)) && user.Contains("1. ", StringComparison.Ordinal) && readings.FirstOrDefault(r => r.Key.StartsWith("pick:", StringComparison.Ordinal) && user.Contains(r.Key[5..], StringComparison.Ordinal)) is { Key: not null, Value: { } picks })
            {
                var row1 = user.Split('\n').FirstOrDefault(r => r.Contains(picks.Split('~')[0], StringComparison.Ordinal));
                return Task.FromResult((row1 is null ? "0" : row1[..row1.IndexOf('.')]) + "\t" + picks.Split('~')[1]);
            }

            // the sentence of a guide page: "guide:<question>" has the words it is known by and the share ("No reminders after~0.90")
            if (user.StartsWith("The guide page \"", StringComparison.Ordinal) || user.StartsWith("说明书《", StringComparison.Ordinal))
            {
                var rows = user.Split('\n');
                var asked9 = rows[^1][(rows[^1].IndexOfAny([':', '：']) + 1)..].Trim();
                if (!readings.TryGetValue("guide:" + asked9, out var pick)) return Task.FromResult("0\t0.30");
                var (words9, share) = (pick.Split('~')[0], pick.Split('~')[1]);
                return Task.FromResult((rows.FirstOrDefault(r => words9.Length > 0 && r.Contains(words9, StringComparison.Ordinal)) is { } row9 ? row9[..row9.IndexOf('.')] : "0") + "\t" + share);
            }

            if (system != TalkReader.System(true) && system != TalkReader.System(false)) return Task.FromResult("""{"about_app": false}""");
            var said = user[(user.LastIndexOf('\n') + 1)..];
            said = said[(said.IndexOfAny([':', '：']) + 1)..].Trim();
            Read.Add(said);
            var of = readings.TryGetValue(said, out var known) ? known : "|question";
            if (of == "timeout") throw new OperationCanceledException();
            if (of == "broken") return Task.FromResult("{\"about\": \"Dentist\", \"ki");
            var parts = of.Split('|');
            return Task.FromResult(System.Text.Json.JsonSerializer.Serialize(new { about = parts[0], kind = parts[1] }));
        }
    }

    /// <summary>One conversation in the home the unseen talks were written for: Friday 25 December 2026, 17:20.</summary>
    /// <param name="Said">The sentences in order; "!name" presses the button of the last answer with that label.</param>
    /// <param name="Readings">Sentence and what the model reads of it, "about|kind".</param>
    /// <param name="Wants">"says X", "not X", "has day hour-hour title", "due day title", "card day hour-hour title", "quotes X" (the words a card says it is based on), "cards N", "read N" (how often the reader was asked), "asked N" (how often the first step was), "plain N".</param>
    private sealed record TalkCase(string Name, bool Chinese, string[] Said, (string Said, string Reading)[] Readings, string[] Wants, string Model = "ollama:reader-test", string Word = "嗯。", bool Plan = false, bool Lecture = false, bool Trained = false, string? Page = null, bool Empty = false, bool EnglishLecture = false);

    private static async Task<List<string>> TalkCaseAsync(TalkCase c)
    {
        var wrong = new List<string>();
        var folder = Path.Combine(AppContext.BaseDirectory, "reader-" + Guid.NewGuid().ToString("N")[..6]);
        var was = PromptLanguage.Code;
        try
        {
            PromptLanguage.Set(c.Chinese ? "zh" : "en");
            var runtime = CogniCustosRuntime.Create(folder);
            runtime.FrameClock = () => new DateTime(2026, 12, 25, 17, 20, 0);
            if (c.Trained) runtime.ReadsBeside = true;   // the reader of the package: trained for this one step
            var log = new List<string>();
            runtime.Log += log.Add;
            foreach (var (day, start, end, title) in c.Empty ? [] : c.Chinese
                ? new[] { ("2026-12-28", "10:00", "10:30", "看牙医"), ("2026-12-29", "15:00", "16:00", "小组会"), ("2027-01-08", "09:00", "11:00", "ABC221 期末考试") }
                : [("2026-12-28", "10:00", "10:30", "Dentist"), ("2026-12-29", "15:00", "16:00", "Group meeting"), ("2027-01-08", "09:00", "11:00", "ABC221 final exam")])
                await runtime.Schedule.AddAsync(day, start, end, title, null);
            if (!c.Empty) await runtime.Tasks.AddAsync(c.Chinese ? "实验三报告" : "Lab report 3", "2026-12-30");
            if (!c.Empty) await runtime.Tasks.AddAsync(c.Chinese ? "还图书馆的书" : "Return library book", "2026-12-28");
            if (c.Plan) runtime.KnowledgeStore!.Import(new MaterialImport(c.Chinese ? "ABC221 教学计划.pdf" : "ABC221 plan.pdf", "material", Path.Combine(folder, "plan.pdf"), [c.Chinese
                ? "ABC221 数据库系统\n授课老师：谭老师\n考核：小测一 5%，小测二 5%，作业 20%，期中考试 20%，期末考试 50%\n第5周 SQL 连接；小测一\n第8周 期中考试（第1至7周）\n第11周 交作业\n第14周 事务；小测二\n迟交：每天扣10%，最多3天"
                : "ABC221 Database Systems\nLecturer: Dr. Tan\nAssessment: Quiz 1 5%, Quiz 2 5%, Assignment 20%, Mid-term test 20%, Final exam 50%\nWeek 5 SQL joins; Quiz 1\nWeek 8 Mid-term test (Weeks 1-7)\nWeek 11 Assignment due\nWeek 14 Transactions; Quiz 2\nLate work: 10% per day, up to 3 days."]));
            if (c.Page is { } page9) runtime.KnowledgeStore!.Import(new MaterialImport(c.Chinese ? "市场调研 教学计划.pdf" : "HIS230 plan.pdf", "material", Path.Combine(folder, "page.pdf"), [page9]));
            if (c.Lecture || c.EnglishLecture) runtime.KnowledgeStore!.Import(new MaterialImport(c.Chinese && !c.EnglishLecture ? "第三讲 规范化.pdf" : "Lecture 3 Normalisation.pdf", "material", Path.Combine(folder, "lecture.pdf"), [c.Chinese && !c.EnglishLecture
                ? "第三讲 规范化\n规范化把一张表拆开，让每件事只存一次。\n第一范式（1NF）：每个格子只有一个值，没有重复的组。\n外键指向另一张表的主键。"
                : "Lecture 3: Normalisation\nNormalisation splits a table so that every fact is stored once.\nFirst normal form (1NF): every cell holds one value, and there are no repeating groups.\nA foreign key points to the primary key of another table."]));
            // the short sentences of design 64 are of a model that writes no wish of its own: one with 3B in its name (12-26)
            var model = new ReaderModel(c.Model == "ollama:reader-test" && c.Readings.Length > 0 && !c.Readings.Any(r => r.Reading.StartsWith("mean:", StringComparison.Ordinal)) ? "ollama:reader-test-3b" : c.Model, c.Readings.ToDictionary(r => r.Said, r => r.Reading), c.Word, c.Trained && c.Model.EndsWith("-2b", StringComparison.Ordinal));
            runtime.AddModel(model);
            // "asked N" counts the first look only: what the rules did by themselves is read once more afterwards, and that reading is held by the answer (12-27)
            var (again, second) = (0, false);
            runtime.Log += line => { if (!second && line.StartsWith("meaning: a second look", StringComparison.Ordinal)) (second, again) = (true, again - model.Asked.Count); };
            ChatReply reply = new(string.Empty, []);
            foreach (var said in c.Said)
            {
                reply = said.StartsWith('!') ? reply.Actions?.FirstOrDefault(a => a.Label.StartsWith(said[1..], StringComparison.Ordinal)) is { } button ? await runtime.ChatChoiceAsync(button.Id, button.Label) : reply with { Answer = "no button " + said }
                    : await runtime.ChatReplyAsync(said);
                if (second) (second, again) = (false, again + model.Asked.Count);
            }
            var entries = (await runtime.Schedule.ListRangeAsync("2026-12-01", "2027-12-31")).Select(b => $"{b.Date} {b.Start}-{b.End} {b.Title}").ToList();
            var tasks = (await runtime.Tasks.ListAsync()).Where(t => !t.Done).Select(t => $"{t.Due} {t.Title}").ToList();
            var cards = runtime.Gate.Pending().SelectMany(p => p.Changes).Select(x =>
            {
                var root = System.Text.Json.JsonDocument.Parse(x.Payload).RootElement;
                string F(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString()! : string.Empty;
                return $"{F("date")}{F("due")} {F("start")}-{F("end")} {F("title")}";
            }).ToList();
            var quotes = runtime.Gate.Pending().SelectMany(p => p.Changes).Select(x => System.Text.Json.JsonDocument.Parse(x.Payload).RootElement.TryGetProperty("from", out var from) && from.TryGetProperty("words", out var w) ? w.GetString() : null).ToList();
            foreach (var want in c.Wants)
            {
                var (what, value) = (want.Split(' ')[0], want[(want.IndexOf(' ') + 1)..]);
                var fine = what switch
                {
                    "says" => reply.Answer.Contains(value, StringComparison.OrdinalIgnoreCase),
                    "not" => !reply.Answer.Contains(value, StringComparison.OrdinalIgnoreCase),
                    "has" => entries.Contains(value),
                    "due" => tasks.Contains(value),
                    "card" => cards.Contains(value),
                    "quotes" => quotes.Contains(value),
                    "cards" => cards.Count == int.Parse(value),
                    "read" => model.Read.Count == int.Parse(value),
                    "plain" => model.PlainCalls == int.Parse(value),
                    "asked" => model.Asked.Count - again == int.Parse(value),
                    "log" => log.Any(l => l.Contains(value, StringComparison.Ordinal)),
                    _ => false,
                };
                if (!fine) wrong.Add($"{c.Name}: \"{want}\" — {reply.Answer.Replace("\n", " / ")} | {string.Join("; ", cards)} | {string.Join("; ", entries.Take(3))} | {string.Join("; ", tasks)} | asked {string.Join(", ", model.Asked)} | read {string.Join(", ", model.Read)} | {string.Join(" # ", log.TakeLast(7))}");
            }
        }
        catch (Exception ex)
        {
            wrong.Add($"{c.Name}: {ex.GetType().Name} {ex.Message}");
        }
        finally
        {
            PromptLanguage.Set(was);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { }
        }

        return wrong;
    }

    private static async Task ReaderChecks()
    {
        const string Dentist = "has 2026-12-28 10:00-10:30 Dentist", Meeting = "has 2026-12-29 15:00-16:00 Group meeting", Book = "due 2026-12-28 Return library book";
        const string Tooth = "has 2026-12-28 10:00-10:30 看牙医", Huddle = "has 2026-12-29 15:00-16:00 小组会", Books = "due 2026-12-28 还图书馆的书";

        async Task All(string name, params TalkCase[] cases) => await Check(name, async () =>
        {
            var wrong = new List<string>();
            foreach (var c in cases) wrong.AddRange(await TalkCaseAsync(c));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
        });

        await All("reader (design 64, 3.6 no. 1): a short sentence that leans on the talk does what was meant, with the days and hours of the student",
            new("dentist after all", false, ["im not going to the dentist on monday", "oh wait no i should go, my tooth still hurts"], [("oh wait no i should go, my tooth still hurts", "Dentist|undo")], [Dentist, "says still there", "cards 0"]),
            new("wednesday too", false, ["add gym on sunday 7am", "and wednesday too same time"], [("and wednesday too same time", "gym|add")], ["cards 2", "card 2026-12-27 07:00-08:00 gym", "card 2026-12-30 07:00-08:00 gym"]),
            new("renewed", false, ["what day is the library book due", "renewed it, change it to 1 jan"], [("renewed it, change it to 1 jan", "Return library book|change")], ["due 2027-01-01 Return library book", "due 2026-12-30 Lab report 3"]),
            new("half an hour", false, ["whats on tuesday", "push it back half an hour"], [("push it back half an hour", "Group meeting|change")], ["has 2026-12-29 15:30-16:30 Group meeting"]),
            new("and back", false, ["whats on tuesday", "push it back half an hour", "hmm no undo that"], [("push it back half an hour", "Group meeting|change"), ("hmm no undo that", "Group meeting|undo")], [Meeting]),
            new("two more days", false, ["when is lab report due", "we got 2 more days, change it"], [("we got 2 more days, change it", "Lab report 3|change")], ["due 2027-01-01 Lab report 3", Book]),
            new("brunch", false, ["dinner with my parents on new years eve 7pm", "and brunch next day at 11"], [("and brunch next day at 11", "dinner with my parents|add")], ["cards 2", "card 2026-12-31 19:00-20:00 dinner with my parents", "card 2027-01-01 11:00-12:00 brunch"]),
            new("put back", true, ["周二那个会推迟半小时", "哎不用了，改回来吧"], [("哎不用了，改回来吧", "小组会|undo")], [Huddle]),
            new("afternoon", true, ["周一看完牙想去剪头发，十一点，帮我记上", "要不改下午吧，四点"], [("要不改下午吧，四点", "剪头发|change")], ["cards 1", "card 2026-12-28 16:00-17:00 去剪头发", Tooth]),
            new("not yet", true, ["后天晚上八点和佳佳看电影", "时间还没定呢，先别加了"], [("时间还没定呢，先别加了", "|drop")], ["cards 1", "says 忽略", Huddle]),
            new("already bought", true, ["帮我记一下，27号要给乐乐买生日礼物", "哦已经买好啦"], [("哦已经买好啦", "给乐乐买生日礼物|drop")], ["cards 0"]),
            new("she says three", true, ["考完试那天下午两点想跟佳佳去逛街，加一下", "她说三点"], [("她说三点", "跟佳佳去逛街|change")], ["cards 1", "card 2027-01-08 15:00-16:00 跟佳佳去逛街"]),
            new("two hours", true, ["下周哪天有空复习期末", "那就周四下午，两个小时", "两点开始"], [("那就周四下午，两个小时", "复习期末|add"), ("两点开始", "复习期末|change")], ["cards 1", "card 2026-12-31 14:00-16:00 复习期末"]),
            new("take it off", true, ["小组会取消了", "那你把它从日历拿掉啊"], [("那你把它从日历拿掉啊", "小组会|drop")], [Huddle, "says 删", "not 已删除"]),
            new("the hour of thursday", false, ["can you move the group meeting to thursday", "what time is it on thursday then"], [("what time is it on thursday then", "Group meeting|question")], ["has 2026-12-31 15:00-16:00 Group meeting", "says 15:00"]),
            new("its end", false, ["whats the group meeting about?", "when does it end"], [("when does it end", "Group meeting|change")], [Meeting, "says 16:00", "cards 0"]),
            new("reminded", false, ["whats the group meeting about?", "when does it end", "will it remind me before that"], [("when does it end", "Group meeting|change"), ("will it remind me before that", "Group meeting|question")], [Meeting, "says 15 minutes", "cards 0"]),
            new("reminded, zh", true, ["这个有闹钟吗", "那周一看牙会提醒我吗"], [("那周一看牙会提醒我吗", "看牙医|question")], [Tooth, "says 看牙医", "says 15 分钟", "cards 0"]));

        await All("reader (no. 2): closing words with nothing open get a word back; no model is asked and the last answer is not told again",
            new("good thanks", false, ["can you move the group meeting to thursday", "what time is it on thursday then", "good thanks"], [], ["says You're welcome", "not 15:00", "plain 0"]),
            new("ok cool", false, ["what day is the library book due", "ok cool"], [("ok cool", "Return library book|drop")], ["says OK.", "not 28 Dec", Book, "plain 0", "read 0"]),
            new("haha ok", false, ["whats on tuesday", "haha ok"], [], ["says OK.", "not 15:00", "plain 0", "read 0"]),
            new("行", true, ["周二有什么", "行"], [("行", "小组会|undo")], ["says 好的", "not 15:00", Huddle, "plain 0", "read 0"]),
            new("可以了", true, ["实验三报告什么时候交", "可以了"], [], ["says 好的", "not 12月30日", "plain 0", "read 0"]),
            new("知道了谢谢", true, ["周二有什么", "知道了谢谢"], [], ["says 不客气", "not 15:00", "plain 0", "read 0"]));

        await All("reader (no. 3, 8): a sentence that says everything itself is not read with the talk, and the built-in model is never asked for it",
            new("lunch", false, ["whats on tuesday", "lunch with Mei tomorrow 1pm"], [("lunch with Mei tomorrow 1pm", "Group meeting|change")], ["read 0", "card 2026-12-26 13:00-14:00 lunch with Mei", Meeting]),
            new("finished", false, ["whats on tuesday", "finished the lab report!!"], [("finished the lab report!!", "Group meeting|drop")], ["read 0", Meeting]),
            new("not going", false, ["whats on tuesday", "im not going to the dentist on monday"], [("im not going to the dentist on monday", "Group meeting|drop")], ["read 0", Meeting, Dentist]),
            new("看牙", true, ["周二有什么", "看牙改到周三吧"], [("看牙改到周三吧", "小组会|change")], ["read 0", "has 2026-12-30 10:00-10:30 看牙医", Huddle]),
            new("built-in", false, ["im not going to the dentist on monday", "oh wait no i should go, my tooth still hurts"], [("oh wait no i should go, my tooth still hurts", "Dentist|drop")], ["read 0", Dentist, "cards 0"], "builtin:reader-test"),
            new("built-in, closing", true, ["周二有什么", "行"], [], ["says 好的", "read 0", "plain 0"], "builtin:reader-test"));

        await All("reader (no. 4 to 7): what the model points at is believed only when it is there and was spoken of; a question changes nothing",
            new("V1", true, ["今天星期几", "那就改到周三吧"], [("那就改到周三吧", "项目会|change")], ["cards 0", Tooth, Huddle]),
            new("V2", false, ["whats on tuesday", "actually change it to friday"], [("actually change it to friday", "Return library book|change")], [Book]),
            new("V3", true, ["周一几点看牙医", "那十一点能赶去图书馆还书吧"], [("那十一点能赶去图书馆还书吧", "看牙医|change")], [Tooth, Books, "cards 0"]),
            new("V5", false, ["move the group meeting to thursday", "make it an hour earlier"], [("make it an hour earlier", "Dentist|change")], [Dentist, "has 2026-12-31 14:00-15:00 Group meeting"]));

        await All("reader (no. 9 to 14): no answer or a broken one goes on as before, a card stays when it was only agreed to, a text is a text",
            new("timeout", false, ["whats on tuesday", "hmm and that one then"], [("hmm and that one then", "timeout")], ["cards 0", Meeting, Dentist, Book]),
            new("broken", false, ["whats on tuesday", "hmm and that one then"], [("hmm and that one then", "broken")], ["cards 0", Meeting, Dentist, Book]),
            new("V6", true, ["周日上午十点打球", "那行吧"], [("那行吧", "打球|drop")], ["cards 1", "card 2026-12-27 10:00-11:00 打球"]),
            new("V6, en", false, ["add gym on sunday 7am", "ok cool"], [("ok cool", "gym|drop")], ["cards 1", "card 2026-12-27 07:00-08:00 gym"]),
            new("V7", false, ["what time is the dentist", "then coffee with Ravi at 3"], [("then coffee with Ravi at 3", "Dentist|change")], [Dentist, Meeting]),
            new("D2a", true, ["周日上午十点打球", "周二有什么", "实验三报告什么时候交", "算了不想了"], [("算了不想了", "|drop")], ["cards 1", Huddle]),
            new("F0", false, ["write a short text to Dina asking if she can bring her charger on tuesday", "also lunch with Mei tomorrow 1pm"], [("also lunch with Mei tomorrow 1pm", "|edit_text")], ["cards 1", "card 2026-12-26 13:00-14:00 lunch with Mei"]),
            new("F0, a question", true, ["帮我写条群消息，催大家把自己那部分交上来", "周二有什么安排"], [("周二有什么安排", "|edit_text")], ["says 小组会", "cards 0"]),
            new("the text's day", false, ["write a short text to Dina asking if she can bring her charger on tuesday", "change tuesday to monday"], [("change tuesday to monday", "Return library book|change")], [Book, "says Monday", "not Tuesday", "cards 0"]));

        await All("small talk (design 64, 4): a remark gets a word back from a model that is not one of the smallest, never a claim or a day; the smallest is not asked",
            new("a word", false, ["ugh im so tired"], [], ["says Sounds like a long day", "plain 1", "cards 0"], Word: "Sounds like a long day. Get some rest!"),
            new("a claim", false, ["ugh im so tired"], [], ["not added", "cards 0"], Word: "I've added a rest to your calendar."),
            new("a day", true, ["好累啊"], [], ["not 12月31日", "cards 0"], Word: "辛苦了，你12月31日有个考试。"),
            new("built-in", true, ["好累啊"], [], ["plain 0", "cards 0"], "builtin:reader-test"));

        await All("a card for each day (design 64, B2), and the one of a day dropped or moved: the others stay as they are",
            new("three", false, ["add gym on monday wednesday and friday at 6pm"], [], ["cards 3", "card 2026-12-28 18:00-19:00 gym", "card 2026-12-30 18:00-19:00 gym", "card 2027-01-01 18:00-19:00 gym"]),
            new("not friday, wednesday 7", false, ["add gym on monday wednesday and friday at 6pm", "drop the friday one", "and make wednesday 7pm"], [], ["cards 3", "card 2026-12-28 18:00-19:00 gym", "card 2026-12-30 19:00-20:00 gym", "card 2027-01-01 18:00-19:00 gym"]),
            new("pressed", true, ["周一周三周五晚上六点健身", "周五那次不要了", "!忽略这一条"], [], ["cards 2", "card 2026-12-28 18:00-19:00 健身", "card 2026-12-30 18:00-19:00 健身"]),
            new("pressed, then moved", true, ["周一周三周五晚上六点健身", "周五那次不要了", "!忽略这一条", "周三改到七点"], [], ["cards 2", "card 2026-12-28 18:00-19:00 健身", "card 2026-12-30 19:00-20:00 健身"]));

        await Check("own classes: 「我有什么课」 is answered from the calendar, also with a course plan in the library and right behind a word from a model", async () =>
        {
            var wrong = await TalkCaseAsync(new("classes", true, ["好累啊", "我有什么课"], [], ["says 日历里", "says 看牙医"], Word: "辛苦了，歇一会儿吧。"));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
        });
    }
}
