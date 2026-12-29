using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Code review 12-06: one check per fixed finding, so the same mistake is caught next time.</summary>
internal static partial class Program
{
    private static async Task ReviewFixChecksAsync()
    {
        static Proposal P(string target, string payload, string title = "x") =>
            new("p-" + target, title, "y", [new Change(target, payload)], ProposalStatus.Pending, DateTimeOffset.Now);

        await Check("review C1: a typed request with a clock time or a typed note is not taken for a pasted notice; a pasted notice still is", () =>
        {
            var typed = CogniCustosRuntime.SplitAttached("下周三 15:30 跟导师开会：讨论论文第二章的修改意见和下一步计划");
            var clock = CogniCustosRuntime.SplitAttached("帮我加一个日程 明天 15:30 在图书馆和同学一起复习数据库这门课的期中考试内容");
            var pasted = CogniCustosRuntime.SplitAttached("帮我加进日历：\nCAT304W Week 9 online class\nThursday, 17 December, 5.30pm to 7pm");
            var oneLine = CogniCustosRuntime.SplitAttached("帮我加一个日程：CAT304W Week 9 online class, 17 December 5.30pm to 7pm");
            Console.WriteLine($"      typed {typed is null}; clock {clock is null}; pasted {pasted?.Words}; oneLine {oneLine?.Words}");
            return Task.FromResult(typed is null && clock is null && pasted is { Words: "帮我加进日历：" } && oneLine is { Words: "帮我加一个日程" });
        });

        await Check("review C1: a 'move' request with a notice is not staged as a new entry; two timed items are listed with a button each, and nothing is staged until one is pressed (22a P3)", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "review-c1-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                var year = DateTime.Today.Year + 1;
                var two = $"帮我加进日历：\nCAT304W lecture\n17 December {year}, 10:00-12:00\nCAT304W tutorial\n18 December {year}, 14:00-15:00";
                var staged = await rt.ChatReplyAsync(two);
                var afterTwo = rt.Gate.Pending().Count;
                var move = await rt.ChatReplyAsync($"把它挪到周五：\nCAT304W lecture\n19 December {year}, 10:00-12:00");
                var afterMove = rt.Gate.Pending().Count;
                Console.WriteLine($"      two '{staged.Answer}' pending {afterTwo}; move by program {move.ByProgram}, pending {afterMove}");
                return staged.ByProgram && afterTwo == 0 && staged.Answer.Contains("认出 2 条安排") && staged.Choices is { Count: 4 } && staged.Choices[2].Contains("都加") && staged.Choices[3].Contains("不加")
                       && !(move.ByProgram && afterMove > afterTwo);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("review T1/C3: a staged turn keeps the answer's line breaks and lists; the program's sentence is its own paragraph", () =>
        {
            PromptLanguage.Set("zh");
            var p = P(PlannerTools.TargetScheduleAdd, "{\"date\":\"2026-12-11\",\"start\":\"17:30\",\"end\":\"19:00\",\"title\":\"CAT304W 在线课\"}");
            var answer = "好的，安排如下：\n\n- 周五 17:30 在线课\n- 课前看完第 9 周讲义\n\n已经帮你添加了日程。";
            var zh = StagedTruth.Rewrite(answer, [p]);
            var en = StagedTruth.Strip("Here is the plan:\n1. Read chapter 9.\n2. Join the class. It has been added.\nGood luck.");
            Console.WriteLine($"      zh '{zh.Replace("\n", "⏎")}'; en '{en.Replace("\n", "⏎")}'");
            return Task.FromResult(zh.StartsWith("好的，安排如下：\n\n- 周五 17:30 在线课\n- 课前看完第 9 周讲义\n\n已放进待确认：")
                                   && !zh.Contains("已经帮你") && zh.EndsWith("确认后才会写进日历。")
                                   && en == "Here is the plan:\n1. Read chapter 9.\n2. Join the class.\nGood luck.");
        });

        await Check("review T2: more 'added' wordings are caught, including '日历上能看到' on its own", () =>
        {
            string[] claims = ["日历上能看到。", "我已经把它放进你的日历了。", "已经加到日历里了。", "It's been added.", "I added it to your calendar.", "I've put it in your calendar.", "Added it to your calendar."];
            string[] fine = ["你可以先看讲义。", "确认后才会写进日历。", "确认后才会加进任务。","The class is on Friday.", "Do you want me to add a reminder?"];
            var missed = claims.Where(c => !StagedTruth.Claims(c)).ToList();
            var wrong = fine.Where(StagedTruth.Claims).ToList();
            Console.WriteLine($"      missed [{string.Join(" | ", missed)}]; wrongly caught [{string.Join(" | ", wrong)}]");
            return Task.FromResult(missed.Count == 0 && wrong.Count == 0);
        });

        await Check("review T3: the closing line names where each kind goes; a task completion names the task", () =>
        {
            PromptLanguage.Set("zh");
            var done = StagedTruth.Rewrite("好。", [P(BuiltinTools.TargetTasksComplete, "{\"id\":12}", "完成任务：写实验报告")]);
            var task = StagedTruth.Rewrite("好。", [P(BuiltinTools.TargetTasksAdd, "{\"title\":\"写实验报告\",\"due\":\"2026-12-11\"}")]);
            PromptLanguage.Set("en");
            var en = StagedTruth.Rewrite("OK.", [P(PlannerTools.TargetScheduleAdd, "{\"date\":\"2026-12-11\",\"start\":\"17:30\",\"end\":\"19:00\",\"title\":\"Class\"}")]);
            PromptLanguage.Set("zh");
            Console.WriteLine($"      done '{done}'; task '{task}'; en '{en}'");
            return Task.FromResult(done.Contains("写实验报告") && done.Contains("标成完成") && !done.Contains("日历") && !done.Contains("#12")
                                   && task.Contains("加进任务") && !task.Contains("日历")
                                   && en.Contains("into the calendar only after you confirm"));
        });

        // 12-24 (line N): "Thursday" under a title longer than the lines near it was taken for the rest of its sentence: two items, one a week early
        await Check("review C6 (12-24): a weekday on a line of its own never makes an item beside a written date, read as a picture and as pasted text", () =>
        {
            (string Text, string Want)[] cases =
            [
                ("CAT304W Week 9 online class / Thursday / 17 December 2026 / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class / 17 December 2026 / Thursday / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class / Thursday / / 17 December 2026 / / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("Week 9 online class / Thursday / 17 December / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("Week 9 online class / Thursday / 17/12/2026 / 5.30pm - 7pm", "12-17 17:30-19:00"),
                ("Week 9 online class / Thursday / 5.30pm to 7pm / 17 December 2026", "12-17 17:30-19:00"),
                ("Week 9 online class / Thursday, / 17 December 2026, 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("Thursday / 17 December 2026 / 5.30pm to 7pm / Week 9 online class", "12-17 17:30-19:00"),
                ("第九周网课 / 星期四 / 12月17日 / 下午5点半到7点", "12-17 17:30-19:00"),
                ("第九周网课 / 12月17日 / 星期四 / 下午5点半到7点", "12-17 17:30-19:00"),
                ("第九周网课 / 星期四 / / 12月17日 / / 下午5点半到7点", "12-17 17:30-19:00"),
                ("第九周网课 / 星期四 / 2026年12月17日 / 17:30-19:00", "12-17 17:30-19:00"),
                ("第九周网课 / 周四 / 12月17日 17:30-19:00", "12-17 17:30-19:00"),
                ("第九周网课 / 12月17日 / 下午5点半到7点 / 星期四", "12-17 17:30-19:00"),
                ("小组讨论 / （周四） / 12月17日 / 下午3点", "12-17 15:00-16:00"),
                ("Kelas ganti / Khamis / 17 Disember 2026 / 5.30 petang", "12-17 17:30-18:30"),
                ("明天 15:00 小组讨论 / 12月20日 9:00 期末考试", "12-07 15:00-16:00 + 12-20 09:00-10:00"),
                ("Thursday / Quiz 3pm / 18 December 2026 / Lab 10am", "12-10 15:00-16:00 + 12-18 10:00-11:00"),
                ("CAT304W Week 9 online class with the whole group / Thursday / 5.30pm to 7pm / 17 December 2026", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class with the whole group / 17 December 2026 / 5.30pm to 7pm / Thursday", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class with the whole group of this year / Thursday / 17 December 2026 / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("Final presentation of the CAT304W project groups / Date: 17 December 2026 / Day: Thursday / Time: 5.30pm - 7pm / Venue: DK4", "12-17 17:30-19:00"),
                ("Final presentation of the CAT304W project groups / Day: Thursday / Date: 17 December 2026 / Time: 5.30pm - 7pm", "12-17 17:30-19:00"),
                ("Kelas ganti CAT304W minggu kesembilan / Khamis / 17 Disember 2026 / 5.30 petang", "12-17 17:30-18:30"),
                ("关于第九周数据结构课改为网课的通知 / 星期四 / 12月17日 / 下午5点半到7点", "12-17 17:30-19:00"),
                ("关于第九周数据结构课改为网课的通知 / 日期：12月17日 / 星期：四 / 时间：17:30-19:00", "12-17 17:30-19:00"),
                ("关于第九周数据结构课改为网课的通知 / 星期四 / 2026年12月17日 17:30-19:00", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class / THURSDAY / 17 DECEMBER 2026 / 5.30PM TO 7PM", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class / Thu / 17 Dec / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("CAT304W Week 9 online class / Thursday / 5.30pm to 7pm", "12-10 17:30-19:00"),
                ("第九周数据结构网课调到线上进行 / 星期四 / 下午5点半到7点", "12-10 17:30-19:00"),
                ("Thursday / 17 December 2026 / 9am Quiz / Friday / 18 December 2026 / 2pm Lab", "12-17 09:00-10:00 + 12-18 14:00-15:00"),
                ("12月17日 / 周四 / 15:00 小测 / 12月18日 / 周五 / 16:00 实验课", "12-17 15:00-16:00 + 12-18 16:00-17:00"),
                ("周四 / 12月17日 / 15:00 小测 / 周五 / 12月18日 / 16:00 实验课", "12-17 15:00-16:00 + 12-18 16:00-17:00"),
                ("12月17日 15:00 小测 / 周五 / 16:00 实验课", "12-17 15:00-16:00 + 12-11 16:00-17:00"),
                ("CAT304W Week 9 online class / Friday / 17 December 2026 / 5.30pm to 7pm", "12-17 17:30-19:00"),
                ("第九周网课 / 星期五 / 12月17日 / 下午5点半到7点", "12-17 17:30-19:00"),
                ("第九周网课 / 12月17日 / 星期五 / 下午5点半到7点", "12-17 17:30-19:00"),
            ];
            var wrong = new List<string>();
            foreach (var (text, want) in cases)
                foreach (var kind in new[] { "image", "text" })
                {
                    var scan = ImageEvents.Find(text.Replace(" / / ", "\n\n").Replace(" / ", "\n"), new DateTime(2026, 12, 6), kind);
                    var got = string.Join(" + ", scan.All.Concat(scan.Undated).Select(c => $"{c.Date:MM-dd} {c.Start}-{c.End}").Distinct());
                    if (got != want) wrong.Add($"{kind}: {text} -> [{got}], want [{want}]");
                }

            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("review C5/C6: an all-caps date and a weekday on the line above a written date both give the written date", () =>
        {
            var year = DateTime.Today.Year + 1;
            var caps = ImageEvents.Find($"CAT304W WEEK 9 CLASS\n17 DECEMBER {year}, 5:30PM-7PM", DateTime.Today);
            // a fixed today: 17 December 2026 is a Thursday (review A1: the weekday must agree with the written date)
            var split = ImageEvents.Find("CAT304W Week 9 online class\nThursday\n17 December 2026\n5.30pm to 7pm", new DateTime(2026, 12, 6));
            var lower = ImageEvents.WrittenDates("can we meet on 11 dec", DateTime.Today);
            var may = ImageEvents.WrittenDates("you may 5 times try it", DateTime.Today);
            Console.WriteLine($"      caps {caps.First?.Date:yyyy-MM-dd} {caps.First?.Start}; split {split.First?.Date:yyyy-MM-dd} {split.First?.Start}-{split.First?.End} timed {split.Timed}; lower {lower.Count}; may {may.Count}");
            return Task.FromResult(caps.First?.Date == new DateTime(year, 12, 17) && caps.First.Start == "17:30"
                                   && split.First?.Date == new DateTime(2026, 12, 17) && split.First.Start == "17:30" && split.Timed == 1
                                   && lower.Count == 1 && lower[0].Date.Month == 12 && lower[0].Date.Day == 11 && may.Count == 0);
        });

        await Check("review A1 (12-07): two items in a list keep their own dates; a weekday borrows only a written date on that weekday", () =>
        {
            var today = new DateTime(2026, 12, 6); // a Sunday
            var two = ImageEvents.Find("帮我加进日历\n明天下午3点到5点 小组讨论\n12月20日上午9点到11点 期末考试", today, "text");
            var mismatch = ImageEvents.Find("Thursday\n18 December 2026\n5pm-6pm", today);
            var asked = mismatch.First is { } odd ? IntentFrame.PictureClash(odd.SourceLine, odd.Words, odd.Date) : null;
            Console.WriteLine($"      two: first {two.First?.Date:MM-dd} {two.First?.Start} '{two.First?.Title}', timed {two.Timed}; mismatch {mismatch.First?.Date:MM-dd} of {mismatch.All.Count}, asked {asked is not null}");
            return Task.FromResult(two.First?.Date == new DateTime(2026, 12, 7) && two.First.Start == "15:00" && two.Timed == 2
                                   // 18 December 2026 is a Friday: one item, and the student is asked which of the two counts (12-24; before, "Thursday" was an item of its own)
                                   && mismatch.All.Count == 1 && asked is not null);
        });

        await Check("review T10: an item from pasted text with no title words is not called 'from a picture'", () =>
        {
            PromptLanguage.Set("zh");
            var year = DateTime.Today.Year + 1;
            var text = ImageEvents.Find($"{year}-12-17 10:00-11:00", DateTime.Today, "text");
            Console.WriteLine($"      title '{text.First?.Title}'");
            return Task.FromResult(text.First is { } f && !f.Title.Contains("图片"));
        });

        await Check("review S1: the CPU build follows the processor (avx512 → avx2 → avx → noavx), only among the folders shipped", () =>
        {
            var native = Path.Combine(AppContext.BaseDirectory, "review-s1-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                foreach (var set in new[] { "noavx", "avx", "avx2" })
                {
                    Directory.CreateDirectory(Path.Combine(native, set));
                    File.WriteAllText(Path.Combine(native, set, "llama.dll"), "x");
                }

                var all = LlamaModelProvider.CpuBuild(native, avx512: true, avx2: true, avx: true);
                var noAvx2 = LlamaModelProvider.CpuBuild(native, avx512: false, avx2: false, avx: true);
                var none = LlamaModelProvider.CpuBuild(native, avx512: false, avx2: false, avx: false);
                Console.WriteLine($"      all '{all}', no avx2 '{noAvx2}', none '{none}'");
                return Task.FromResult(all == "avx2" && noAvx2 == "avx" && none == "noavx");
            }
            finally { try { Directory.Delete(native, true); } catch { } }
        });

        await Check("review S1b: in a folder that cannot be written to, the set is loaded where it lies: the C++ runtime first, then base, cpu, vulkan, ggml; an older file beside the exe is passed by", () =>
        {
            var app = Path.Combine(AppContext.BaseDirectory, "review-s1b-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                foreach (var file in new[] { "msvcp140.dll", "vcruntime140.dll", "ggml-vulkan.dll", "ggml.dll" })
                {
                    Directory.CreateDirectory(app);
                    File.WriteAllText(Path.Combine(app, file), "x");
                }

                var cpu = LlamaModelProvider.InPlaceOrder(app, [@"C:\n\avx2\ggml.dll", @"C:\n\avx2\llama.dll", @"C:\n\avx2\ggml-cpu.dll", @"C:\n\avx2\ggml-base.dll"]);
                var gpu = LlamaModelProvider.InPlaceOrder(app, [@"C:\n\vulkan\ggml.dll", @"C:\n\vulkan\ggml-vulkan.dll", @"C:\n\vulkan\ggml-base.dll", @"C:\n\avx2\ggml-cpu.dll"]);
                string Names(IReadOnlyList<string> files) => string.Join(" ", files.Select(f => Path.GetFileName(Path.GetDirectoryName(f)) + "/" + Path.GetFileName(f))).Replace(Path.GetFileName(app), "app");
                Console.WriteLine($"      {Names(cpu)}\n      {Names(gpu)}");
                return Task.FromResult(Names(cpu) == "app/vcruntime140.dll app/msvcp140.dll avx2/ggml-base.dll avx2/ggml-cpu.dll avx2/ggml.dll"
                                       && Names(gpu) == "app/vcruntime140.dll app/msvcp140.dll vulkan/ggml-base.dll avx2/ggml-cpu.dll vulkan/ggml-vulkan.dll vulkan/ggml.dll");
            }
            finally { try { Directory.Delete(app, true); } catch { } }
        });

        await Check("review T7: a malformed call naming a registered tool is not shown as raw JSON", () =>
        {
            var (text, removed) = ToolSyntax.Remove("{\"action\":\"portal.status\",\"args\":{}}");
            Console.WriteLine($"      removed {removed}; left '{text}'");
            return Task.FromResult(removed && text.Trim().Length == 0);
        });

        await Check("review S2/S3: 'relearn' is not the portal; portal deadlines attach only for questions about what is due; portal.read only when asked", () =>
        {
            var relearn = PortalTools.IsPortalQuestion("I need to relearn this chapter, any test tips?");
            var due = PortalTools.IsPortalQuestion("门户上最近有什么作业要交？");
            var other = PortalTools.IsPortalQuestion("门户的登录窗口是什么样的？");
            var askRead = PortalTools.AsksToRead("帮我重新读一下门户");
            var notRead = PortalTools.AsksToRead("门户上最近有什么作业要交？");
            Console.WriteLine($"      relearn {relearn}; due {due}; other {other}; askRead {askRead}; notRead {notRead}");
            return Task.FromResult(!relearn && due && !other && askRead && !notRead);
        });

        await Check("reader round 2: the 1.5B's two JSON objects make one outline; the copied example title is dropped", () =>
        {
            const string raw = "{\"summary\":\"这份讲义讲系统分析入门。\"} {\"sections\":[{\"page\":1,\"title\":\"这一页讲什么的短标题\"},{\"page\":3,\"title\":\"需求类型\"}]}";
            var outline = DocLecture.ParseOutline(raw, 5);
            Console.WriteLine($"      summary '{outline?.Summary}'; sections {string.Join(" | ", outline?.Sections.Select(s => $"p{s.Page} {s.Title}") ?? [])}");
            return Task.FromResult(outline is { Summary: "这份讲义讲系统分析入门。" } && outline.Sections.Count == 1 && outline.Sections[0] is { Page: 3, Title: "需求类型" });
        });

        await Check("reader round 2: the excerpt index skips page numbers and footers", () =>
        {
            var outline = DocLecture.FallbackOutline(["- 2 -\nRequirement Types\nmore", "11/-\nPage 3 of 12\nUse Cases", "第 4 页\n© 2026 USM\n系统架构"]);
            var titles = outline.Sections.Select(s => s.Title).ToList();
            Console.WriteLine($"      {string.Join(" | ", titles)}");
            return Task.FromResult(titles.SequenceEqual(["Requirement Types", "Use Cases", "系统架构"]) && outline.Source == "fallback");
        });

        await Check("review U1: the phrase still being spoken when dictation stops is handed over, once", () =>
        {
            var tail = new SystemSpeechRecognizer.DictationTail();
            tail.Hypothesis("我想问一下");
            tail.Recognized();
            var none = tail.Take();
            tail.Hypothesis("第三章");
            tail.Hypothesis("第三章讲的是什么");
            var last = tail.Take();
            var again = tail.Take();
            Console.WriteLine($"      after a finalised phrase: {none ?? "(none)"}; at stop: {last}; again: {again ?? "(none)"}");
            return Task.FromResult(none is null && last == "第三章讲的是什么" && again is null);
        });

        await Check("review S8: the model mirror goes to a folder with a plain-ASCII path (or short path)", () =>
        {
            var chineseUser = @"C:\Users\张三\AppData\Local\CogniCustos\models";
            var first = LlamaModelProvider.PickMirrorDir([chineseUser, @"C:\ProgramData\CogniCustos\models"], _ => null);
            var shortOk = LlamaModelProvider.PickMirrorDir([chineseUser], _ => @"C:\Users\5A6F~1\AppData\Local\COGNIC~1\models");
            var none = LlamaModelProvider.PickMirrorDir([chineseUser], _ => null);
            Console.WriteLine($"      {first} | {shortOk} | {none ?? "(none)"}");
            return Task.FromResult(first == @"C:\ProgramData\CogniCustos\models" && shortOk!.StartsWith(@"C:\Users\5A6F~1") && none is null);
        });

        await Check("review S8 (12-07): the start-up says before the copy when the model will be copied, and only then", () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "s8-模型-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            // the plain-path half needs a folder whose whole path is ASCII and that can be written:
            // the program folder first (a Chinese program folder fails), then the temp folder (this
            // environment may block it); when neither works the half is skipped and says so
            static string? WritableAscii(string dir)
            {
                try
                {
                    if (!dir.All(c => c < 128)) return null;
                    var probe = Path.Combine(dir, "probe-" + Guid.NewGuid().ToString("N")[..6] + ".tmp");
                    File.WriteAllText(probe, "x");
                    File.Delete(probe);
                    return dir;
                }
                catch (Exception)
                {
                    return null;
                }
            }

            var plainDir = WritableAscii(AppContext.BaseDirectory) ?? WritableAscii(Path.GetTempPath());
            var ascii = plainDir is null ? null : Path.Combine(plainDir, "s8-plain-" + Guid.NewGuid().ToString("N")[..6] + ".gguf");
            try
            {
                string? plain = null;
                if (ascii is not null)
                {
                    File.WriteAllBytes(ascii, new byte[16]);
                    plain = LlamaModelProvider.MirrorPlan(ascii);
                }
                else Console.WriteLine("      neither the program folder nor the temp folder is a plain-ASCII path: the plain-path half is skipped");
                var chinese = Path.Combine(dir, "x-" + Guid.NewGuid().ToString("N")[..6] + ".gguf");
                File.WriteAllBytes(chinese, new byte[16]);
                var missing = LlamaModelProvider.MirrorPlan(Path.Combine(dir, "missing.gguf"));
                var plan = LlamaModelProvider.MirrorPlan(chinese);
                var shortPath = new System.Text.StringBuilder(1024);
                var aliasLength = GetShortPathNameW(chinese, shortPath, 1024);
                var hasAscii = aliasLength > 0 && shortPath.ToString().All(c => c < 128);
                Console.WriteLine($"      ascii {(ascii is null ? "(skipped)" : plain ?? "(none)")}; missing {missing ?? "(none)"}; chinese folder (8.3 alias ascii {hasAscii}): {plan ?? "(none)"}");
                // with an ASCII 8.3 alias nothing is copied, so nothing is said; without one the notice names the copy
                return Task.FromResult(plain is null && missing is null && (hasAscii ? plan is null : plan is not null && plan.Contains("MB")));
            }
            finally
            {
                try { if (ascii is not null) File.Delete(ascii); } catch { }
                try { Directory.Delete(dir, true); } catch { }
            }
        });

        await Check("review A2 (12-07): only a Vulkan native set gets GPU layers and a device pick; a CPU set never does", () =>
            Task.FromResult(!LlamaModelProvider.UsesVulkanSet("avx2") && !LlamaModelProvider.UsesVulkanSet("noavx")
                            && !LlamaModelProvider.UsesVulkanSet(null) && !LlamaModelProvider.UsesVulkanSet("default")
                            && LlamaModelProvider.UsesVulkanSet("vulkan") && LlamaModelProvider.UsesVulkanSet("vulkan+avx2")
                            && LlamaModelProvider.UsesVulkanSet("vulkan-default")));

        await Check("review A3 (12-07): portal questions need whole due words; 'example', 'latest', 'due to' are not about what is due", () =>
        {
            var no = new[] { "portal example page", "show me the latest portal news", "the portal is slow due to the network", "portal attests" };
            var yes = new[] { "any assignment due on the portal?", "portal deadlines this week", "门户上有什么作业", "is the portal quiz out", "portal tests next week" };
            var wrong = no.Where(PortalTools.IsPortalQuestion).Concat(yes.Where(m => !PortalTools.IsPortalQuestion(m))).ToList();
            if (wrong.Count > 0) Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("review A4 (12-07): a broken tool call after a staged proposal does not say nothing was done", () =>
        {
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var none = CogniCustosRuntime.BrokenToolAnswer(0);
                var staged = CogniCustosRuntime.BrokenToolAnswer(1);
                PromptLanguage.Set("en");
                var stagedEn = CogniCustosRuntime.BrokenToolAnswer(2);
                return Task.FromResult(none.Contains("什么都没有做") && !staged.Contains("什么都没有做") && staged.Contains("没有执行")
                                       && !stagedEn.Contains("nothing was done"));
            }
            finally { PromptLanguage.Set(was); }
        });

        await Check("review B5 (12-07): Office conversion messages follow the UI language and name Intensive reading, not 点读", () =>
        {
            var was = PromptLanguage.Code;
            try
            {
                var missing = Path.Combine(AppContext.BaseDirectory, "cc-b5-" + Guid.NewGuid().ToString("N") + ".docx");
                var pdf = Path.ChangeExtension(missing, ".pdf");
                PromptLanguage.Set("en");
                var en = CogniCustos.Documents.OfficePdfConverter.TryConvert(missing, pdf, TimeSpan.FromSeconds(5)) ?? string.Empty;
                PromptLanguage.Set("zh");
                var zh = CogniCustos.Documents.OfficePdfConverter.TryConvert(missing, pdf, TimeSpan.FromSeconds(5)) ?? string.Empty;
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
                var t = typeof(CogniCustos.Documents.OfficePdfConverter);
                var saveZh = t.GetField("SaveAsZh", flags)?.GetValue(null) as string ?? string.Empty;
                var saveEn = t.GetField("SaveAsEn", flags)?.GetValue(null) as string ?? string.Empty;
                Console.WriteLine($"      en: {en}; zh: {zh}");
                return Task.FromResult(en.StartsWith("File not found", StringComparison.Ordinal) && zh.StartsWith("文件不存在", StringComparison.Ordinal)
                                       && saveZh.Contains("资料精读") && !saveZh.Contains("点读") && saveEn.Contains("Intensive reading")
                                       && !saveEn.Contains("Please", StringComparison.OrdinalIgnoreCase)); // 待定 item 26: no "Please"
            }
            finally { PromptLanguage.Set(was); }
        });

        await Check("outline language (12-07): titles and summary follow the interface language; Chinese keeps the English term in brackets", () =>
        {
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var zh = DocLecture.OutlineLanguageLine();
                PromptLanguage.Set("en");
                var en = DocLecture.OutlineLanguageLine();
                // review 3 #14: the bracket example is a placeholder that ParseOutline drops when the 1.5B copies it
                var copied = DocLecture.ParseOutline("{\"summary\":\"讲义。\",\"sections\":[{\"page\":1,\"title\":\"中文术语（English Term）\"},{\"page\":2,\"title\":\"群体动力（Group Dynamics）\"}]}", 3);
                Console.WriteLine($"      sections {string.Join(" | ", copied?.Sections.Select(s => $"p{s.Page} {s.Title}") ?? [])}");
                return Task.FromResult(zh.Contains("简体中文") && zh.Contains("（English Term）") && zh.Contains("不管材料")
                                       && en.Contains("in English") && en.Contains("whatever language")
                                       && copied is { Sections.Count: 1 } && copied.Sections[0] is { Page: 2, Title: "群体动力（Group Dynamics）" });
            }
            finally { PromptLanguage.Set(was); }
        });
        await Check("picture pages (12-07): page runs read '1–3, 5'; the mark is recognised and taken off for titles", () =>
            Task.FromResult(ImagePageText.Ranges([3, 1, 2, 5]) == "1–3, 5" && ImagePageText.Ranges([4, 5]) == "4, 5" && ImagePageText.Ranges([]) == ""
                            && ImagePageText.IsMarked(ImagePageText.Mark + " 第 2 页") && !ImagePageText.IsMarked("第 2 页")
                            && ImagePageText.Unmarked(ImagePageText.Mark + " 第 2 页") == "第 2 页" && ImagePageText.Unmarked("plain") == "plain"
                            && ImagePageText.IsMarked(ImagePageText.OldMark + " 第 2 页") && ImagePageText.Unmarked(ImagePageText.OldMark + " 第 2 页") == "第 2 页"));

        await Check("picture pages (12-24): the mark reads in English outside the Chinese interface, the old one too; what is stored and recognised stays; a snippet never cuts it", async () =>
        {
            var was = PromptLanguage.Code;
            var root = Path.Combine(Path.GetTempPath(), "cc-mark-" + Guid.NewGuid().ToString("N"));
            try
            {
                var (stored, old) = (ImagePageText.Mark + " heap", ImagePageText.OldMark + " heap");
                PromptLanguage.Set("zh-CN");
                var chinese = ImagePageText.Shown(stored) == stored && ImagePageText.Shown(old) == old && ImagePageText.ShownWithin("a.pdf 第 2 页: " + stored) == "a.pdf 第 2 页: " + stored;
                PromptLanguage.Set("en-US");
                var english = ImagePageText.Shown(stored) == "[read from a picture] heap" && ImagePageText.Shown(old) == "[read from a picture] heap"
                              && ImagePageText.ShownWithin("a.pdf p.2: " + stored + " / " + old) == "a.pdf p.2: [read from a picture] heap / [read from a picture] heap"
                              && ImagePageText.Shown("a heap, not " + ImagePageText.Mark) == "a heap, not " + ImagePageText.Mark
                              && ImagePageText.Shown(null) == "" && ImagePageText.ShownWithin("plain") == "plain";
                // the word stands 43 characters in: the snippet used to begin inside the mark ("…图] ")
                var runtime = CogniCustosRuntime.Create(root);
                var text = ImagePageText.Mark + " " + new string('x', 36) + " zebra crossing";
                runtime.KnowledgeStore!.Import(new MaterialImport("scan.pdf", "material", null, [text]));
                var hit = (await runtime.Knowledge.SearchAsync("zebra", 3)).Single();
                var whole = hit.Snippet.StartsWith(ImagePageText.Mark, StringComparison.Ordinal) && hit.Text == text;
                return chinese && english && whole;
            }
            finally
            {
                PromptLanguage.Set(was);
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        });

        await Check("review C9/S7: Intel's integrated 'Arc(TM) Graphics' is not taken for a discrete card; an Arc A770 still is", () =>
        {
            var ultra = LlamaModelProvider.ChooseDevice([("Vulkan0", "Intel(R) Arc(TM) Graphics"), ("Vulkan1", "NVIDIA GeForce RTX 4060 Laptop GPU")]);
            var arc = LlamaModelProvider.ChooseDevice([("Vulkan0", "Intel(R) UHD Graphics 770"), ("Vulkan1", "Intel(R) Arc(TM) A770 Graphics")]);
            Console.WriteLine($"      ultra {ultra.Name}; arc {arc.Name}");
            return Task.FromResult(ultra.Name == "Vulkan1" && arc.Name == "Vulkan1");
        });
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint GetShortPathNameW(string longPath, System.Text.StringBuilder shortPath, uint size);
}
