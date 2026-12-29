using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 50, part C: the small items left over (C1, C2, C6, C8, C9, C12; C16 in SmallItemDateChecks.cs; C10 and C14 in the sample's --check).</summary>
internal static partial class Program
{
    private static async Task SmallItemChecks()
    {
        await ReadAnswerChecks(); // C1
        await NativeLogChecks(); // C2
        await CancelledDownloadChecks(); // C6
        await AnswerDateChecks(); // C16
        await MailNightChecks(); // C8
        await OldDataChecks(); // C9
        await HighlightPickChecks(); // C12
    }

    /// <summary>One made-up mail as a file; <paramref name="daysFromNow"/> is when it was sent.</summary>
    private static string SmallMail(string id, string subject, string body, int daysFromNow = -1) =>
        $"From: Course Office <office@example.edu>\r\nSubject: {subject}\r\nDate: {SentOn(daysFromNow, 9)}\r\nMessage-ID: <{id}@example.edu>\r\n"
        + $"Content-Type: text/plain; charset=utf-8\r\n\r\n{body}\r\n";

    private static async Task ReadAnswerChecks()
    {
        await Check("50 C1: after 清除读到的邮件和网页原文 no request record, work log or note file holds the mail's title or text; the questions, other answers and what the student pasted stay", async () =>
        {
            var own = Stage2Folder("c1-clear");
            try
            {
                var rt = CogniCustosRuntime.Create(Path.Combine(own, "data"));
                var inbox = Path.Combine(own, "mail");
                Directory.CreateDirectory(inbox);
                const string title = "Harbour studies field trip", body = "Crimson otters queue politely by the jetty";
                File.WriteAllText(Path.Combine(inbox, "01.eml"), SmallMail("c1a", "Re: " + title, $"The trip is on {AheadDay(6)} from 09:00 - 11:00 at DK A. {body}."));
                File.WriteAllText(Path.Combine(inbox, "02.eml"), SmallMail("c1b", "Quiz", "Quiz notes are on the course page."));
                SettingsStore.Save(rt.SettingsPath, SettingsStore.Load(rt.SettingsPath) with { InboxPath = inbox, LastFetchDate = "2000-01-01" });
                rt.SetMailFolder(inbox);
                var read = await rt.RunMailReadAsync();
                var evidence = rt.Mail.OfRead(read.ReadId).Single(f => f.Subject.EndsWith(title, StringComparison.Ordinal)).Evidence ?? "(none)";

                // a real turn: the model looks the mail up (raw.search), answers with its words, and is asked once more after the clear
                var model = new ScriptedChatProvider("{\"action\":\"tool\",\"tool\":\"raw.search\",\"args\":{\"query\":\"Harbour\"}}", "The mail says: " + body + ".", "Fine.");
                rt.AddModel(model);
                var reply = await rt.ChatReplyAsync("Where is the harbour text I got?");
                var store = (SandboxStore)rt.Sandbox;
                var kept = store.Requests().FirstOrDefault();
                // records as earlier versions wrote them: no name in what was looked up
                store.RecordRequest(new RequestTrace("old: what came in this week", "local:x", ["notes.pdf p.1: something"], [title], $"You got \"{title.ToUpperInvariant()}\" from the office."));
                store.RecordRequest(new RequestTrace("old: when is it", "local:x", [], [], "It says:\n" + evidence.Replace(" ", "  ")));
                store.RecordRequest(new RequestTrace("listed", "program:mail", ["mail.ledger"], [], "2 listed"));
                store.RecordRequest(new RequestTrace($"I pasted: {title}. {body}.", "local:x", [], [], "Thanks, that is clear."));
                store.RecordRequest(new RequestTrace("other", "local:x", ["notes.pdf p.2: heap"], ["Read chapter 3"], "Quiz one covers heaps; the harbour studies field tripod is in room 2."));
                await store.AppendThoughtAsync($"proposed task '{title}' -> P9");
                await store.AppendThoughtAsync($"user: I pasted: {title}");
                await store.AppendThoughtAsync("drafted a study plan -> P1");
                await store.WriteSectionAsync("notes", "Read chapter 3 first.");

                // design 57, R12: the text the program keeps for 「再短一点」 goes too
                var wrote = typeof(CogniCustosRuntime).GetField("_wrote", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                wrote.SetValue(rt, body);
                var outcome = rt.ClearReadText("（原文已清除）");
                var after = store.Requests();
                string Of(string start) => after.Single(r => r.Question.StartsWith(start, StringComparison.Ordinal)).Answer;
                await rt.ChatReplyAsync("And what about that one?");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var state = Directory.GetFiles(Path.Combine(rt.Root, "state"), "*", SearchOption.TopDirectoryOnly)
                    .Where(f => Path.GetFileName(f).StartsWith("cognicustos.db", StringComparison.Ordinal) || Path.GetFileName(f) == "proposals.json").ToList();
                // the body stands only in the question the student pasted: once in the database, nowhere in the files
                var bodyInDb = state.Sum(f => Count(MkShared(f), body));
                var texts = File.ReadAllText(store.ThoughtsPath) + File.ReadAllText(store.DocumentPath);
                var thoughts = File.ReadAllLines(store.ThoughtsPath).Where(l => l.StartsWith("- [", StringComparison.Ordinal)).ToList();
                var told = model.Users[^1];
                Console.WriteLine($"      read {read.NewMails}; the turn looked up [{string.Join(" | ", kept?.Retrieved ?? [])}] and said '{reply.Answer}'; evidence '{evidence}'; cleared {outcome.Ok}");
                foreach (var r in after) Console.WriteLine($"        {r.Question} -> {r.Answer} [{string.Join(" | ", r.Proposals)}]");
                Console.WriteLine($"      the body in the database: {bodyInDb}; thoughts: {string.Join(" / ", thoughts.Select(t => t[24..]))}");
                Console.WriteLine($"      told the model after: {told.Contains(body, StringComparison.Ordinal)}");
                var gone = PromptLanguage.L("（已随原文一起清除）", "(Cleared together with the text it came from)");
                return read.NewMails == 2 && wrote.GetValue(rt) is null && kept is not null && SandboxStore.FromReadText(kept.Retrieved) && reply.Answer.Contains(body) && outcome.Ok
                       && Of("Where is") == gone && Of("old: what") == gone && Of("old: when") == gone && Of("listed") == gone
                       && after.Single(r => r.Question.StartsWith("old: what", StringComparison.Ordinal)).Proposals is [var plan] && plan == gone
                       && Of("I pasted") == "Thanks, that is clear." && Of("other").StartsWith("Quiz one covers heaps", StringComparison.Ordinal)
                       && after.Single(r => r.Question.StartsWith("I pasted", StringComparison.Ordinal)).Question.Contains(body)
                       && bodyInDb == 1 && Count(texts, body) == 0 && Count(texts, title) == 1
                       && thoughts.Any(t => t.Contains("user: I pasted: " + title, StringComparison.Ordinal)) && thoughts.Any(t => t.EndsWith("-> P1", StringComparison.Ordinal))
                       && texts.Contains("Read chapter 3 first.", StringComparison.Ordinal) && !told.Contains(body, StringComparison.Ordinal);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });

        await Check("50 C1: a cleared answer is read in the interface's language, its words are gone from the file; a second clear changes nothing more", () =>
        {
            var own = Stage2Folder("c1-words");
            try
            {
                var store = new SandboxStore(Path.Combine(own, "sandbox"), Path.Combine(own, "state", "cognicustos.db"));
                const string said = "secret otters";
                store.RecordRequest(new RequestTrace("q", "local:x", ["raw.search: raw #3"], [], string.Concat(Enumerable.Repeat(said + " ", 20))));
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); // a new connection, so nothing earlier set secure_delete on it
                var first = store.ClearReadAnswers([]);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var left = Directory.GetFiles(Path.Combine(own, "state")).Sum(f => Count(MkShared(f), said));
                var second = store.ClearReadAnswers([]);
                var stored = store.Requests().Single().Answer;
                var words = SandboxStore.ReadWords(["Re: Fwd: 期末考试安排通知", "回复：Quiz", "  Week  5\n plan ", null, "Quiz 2"]);
                var shown = SandboxStore.AnswerShown(stored);
                Console.WriteLine($"      cleared {first} then {second}, {left} left in the file: '{stored}' shown as '{shown}'; words [{string.Join(" | ", words)}]");
                return Task.FromResult(first == 1 && second == 0 && left == 0 && stored == PromptLanguage.L("（已随原文一起清除）", "(Cleared together with the text it came from)")
                                       && SandboxStore.AnswerShown("（已随原文一起清除）") == SandboxStore.AnswerShown("(Cleared together with the text it came from)")
                                       && SandboxStore.AnswerShown("secret") == "secret"
                                       && words.SequenceEqual(["期末考试安排通知", "Week 5 plan", "Quiz 2"])
                                       && SandboxStore.Repeats("See quiz 2, please", ["Quiz 2"]) && !SandboxStore.Repeats("Quiz 20", ["Quiz 2"])
                                       && SandboxStore.Repeats("关于《期末考试安排通知》的信", words));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });
    }

    private static async Task NativeLogChecks()
    {
        await Check("50 C2: a damaged model file: nothing on the error stream, the library's errors in the program's log by file name, and a sentence the student can act on", async () =>
        {
            var own = Stage2Folder("c2 native log");
            // its own name, so a copy the program makes of it for a folder with Chinese in its path is known by it
            var name = "c2-damaged-" + Guid.NewGuid().ToString("N")[..8] + ".gguf";
            try
            {
                Directory.CreateDirectory(own);
                var file = Path.Combine(own, name);
                await File.WriteAllBytesAsync(file, [.. "GGUF"u8, 3, 0, 0, 0, .. Enumerable.Range(0, 4096).Select(i => (byte)(i * 37 + 11))]);
                var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
                };
                if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                    start.ArgumentList.Add(typeof(Program).Assembly.Location);
                start.Environment[LoadOnlyVariable] = file;
                using var child = System.Diagnostics.Process.Start(start)!;
                var said = child.StandardOutput.ReadToEndAsync();
                var errors = child.StandardError.ReadToEndAsync();
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                await child.WaitForExitAsync(limit.Token);
                var (output, stderr) = (await said, await errors);
                Console.WriteLine($"      error stream: {stderr.Length} characters '{stderr.Trim()}'");
                foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries)) Console.WriteLine("        " + line.TrimEnd());
                return child.ExitCode == 0 && stderr.Trim().Length == 0
                       && output.Contains("LOG model library: ", StringComparison.Ordinal) && output.Contains(name, StringComparison.Ordinal)
                       && output.Contains("FAILED InvalidOperationException", StringComparison.Ordinal)
                       && !output.Contains(own, StringComparison.OrdinalIgnoreCase) && !output.Contains(own.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)
                       && !output.Contains(":\\", StringComparison.Ordinal) && !output.Contains(":/", StringComparison.Ordinal);
            }
            finally
            {
                Stage2Drop(own);
                if (CogniCustos.Adapters.LlamaModelProvider.ProbeMirror() is { } mirror && File.Exists(Path.Combine(mirror, name))) File.Delete(Path.Combine(mirror, name));
            }
        });

        await Check("50 C2: a path in the library's words is cut to its file name; other words stay", () =>
        {
            (string From, string To)[] cases =
            [
                (@"failed to load model from C:\Users\Li Hua\AppData\Local\models\a b.gguf", "failed to load model from a b.gguf"),
                ("failed to load model from D:/课程 资料/models/a.gguf", "failed to load model from a.gguf"),
                (@"failed to open '\\server\share\m\a.gguf': No such file", "failed to open 'a.gguf': No such file"),
                ("gguf_init_from_reader: invalid magic characters: 'ab', expected 'GGUF'", "gguf_init_from_reader: invalid magic characters: 'ab', expected 'GGUF'"),
                ("n_ctx: 4096, ratio 3/4", "n_ctx: 4096, ratio 3/4"),
            ];
            var wrong = cases.Where(c => CogniCustos.Adapters.NativeModelLog.WithoutFolders(c.From) != c.To).ToList();
            foreach (var (from, to) in wrong) Console.WriteLine($"      '{from}' -> '{CogniCustos.Adapters.NativeModelLog.WithoutFolders(from)}', not '{to}'");
            return Task.FromResult(wrong.Count == 0);
        });
    }

    private static async Task CancelledDownloadChecks()
    {
        await Check("50 C6: a download cancelled half way or as its last byte arrives leaves no file; the model in use and the settings stay", async () =>
        {
            var own = Stage2Folder("c6");
            try
            {
                var choice = LocalModelCatalog.All[0] with { SizeGb = 0.000001, Sha256 = null };
                var builtin = Path.Combine(own, "builtin");
                Directory.CreateDirectory(builtin);
                File.WriteAllText(Path.Combine(builtin, "in-use.gguf"), "the model in use");
                var results = new List<string>();
                foreach (var at in new[] { 0.1, 1.0 })
                {
                    using var cancel = new CancellationTokenSource();
                    // pressed when the bar shows this much: at 1.0 the whole file is here and only its check is left
                    var bar = new SyncProgress<double>(f => { if (f >= at) cancel.Cancel(); });
                    var (ok, message) = await new BuiltInModelInstaller(own, choice, TimeSpan.FromSeconds(30), new StubDownload(100, at < 1 ? 10 : 100, at < 1)).InstallAsync(bar, cancel.Token);
                    results.Add($"at {at}: ok {ok}, left [{string.Join(", ", Directory.GetFiles(builtin).Select(Path.GetFileName))}], '{message}'");
                }

                foreach (var line in results) Console.WriteLine("      " + line);
                return results.All(r => r.Contains("ok False, left [in-use.gguf]", StringComparison.Ordinal))
                       && File.ReadAllText(Path.Combine(builtin, "in-use.gguf")) == "the model in use";
            }
            finally
            {
                Stage2Drop(own);
            }
        });
    }

    /// <summary>A model that can be held to a shape: gives the answers in turn and keeps what it was asked.</summary>
    private sealed class NumberModel(string id, params string[] answers) : IConstrainedModelProvider
    {
        private int _next;

        public List<(string System, string User, ConstrainedOutput Shape)> Asked { get; } = [];
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => throw new InvalidOperationException("asked without a shape");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            Asked.Add((system, user, output));
            return Task.FromResult(answers[Math.Min(_next++, answers.Length - 1)]);
        }
    }

    private static async Task HighlightPickChecks()
    {
        await Check("50 C12: the sentences of an explanation: no heading, list lead, code, formula or half a bold run; a decimal and e.g. do not cut one", () =>
        {
            const string text = "### 栈\n栈是**后进先出**的结构。它只在栈顶操作！\n分三步：\n1. 入栈把元素放到栈顶。\n2. 出栈取走栈顶的元素，栈空时不能出栈。\n- 时间都是 O(1)。\n```\npush(a);  把 a 放进去。\n```\n因为 a == b 所以相等。\n"
                                + "The factor is 0.75 by default. Use a table, e.g. a hash table, for lookups.\n> \"Quoted words end here.\" Then more words follow";
            var got = HighlightPick.Sentences(text).Select(s => text.Substring(s.Index, s.Length)).ToList();
            string[] want =
            [
                "栈是**后进先出**的结构。", "它只在栈顶操作！", "入栈把元素放到栈顶。", "出栈取走栈顶的元素，栈空时不能出栈。", "时间都是 O(1)。",
                "The factor is 0.75 by default.", "Use a table, e.g. a hash table, for lookups.", "\"Quoted words end here.\"", "Then more words follow",
            ];
            if (!got.SequenceEqual(want)) foreach (var g in got) Console.WriteLine("      [" + g + "]");
            return Task.FromResult(got.SequenceEqual(want));
        });

        await Check("50 C12: one more question marks 1 to 3 whole sentences and changes no word; asked only of a local model of 3B or more held to the numbers", async () =>
        {
            var router = new ModelRouter();
            var lecture = new DocLecture(router);
            const string text = "栈是后进先出的结构。**入栈**把元素放到栈顶。出栈取走栈顶的元素。栈空时不能出栈。\n比如叠盘子。撤销功能就用它。浏览器的后退也用它。";
            var model = new NumberModel("ollama:qwen2.5:3b", "{\"s\": [4, 1, 4, 99]}", "{\"s\": [2]}", "{\"s\": []}");
            var first = await lecture.MarkHighlightsAsync(text, model);
            var second = await lecture.MarkHighlightsAsync(text, model);
            var third = await lecture.MarkHighlightsAsync(text, model);
            var ok1 = first == "==栈是后进先出的结构。==**入栈**把元素放到栈顶。出栈取走栈顶的元素。==栈空时不能出栈。==\n比如叠盘子。撤销功能就用它。浏览器的后退也用它。";
            var ok2 = second == text.Replace("**入栈**把元素放到栈顶。", "==**入栈**把元素放到栈顶。==");
            var asked = model.Asked[0];
            var ok3 = asked.User.Contains("[2] 入栈把元素放到栈顶。", StringComparison.Ordinal) && asked.User.Contains("最多 3 句", StringComparison.Ordinal)
                      && asked.Shape.Gbnf.Contains("\"7\"", StringComparison.Ordinal) && !asked.Shape.Gbnf.Contains("\"8\"", StringComparison.Ordinal) && asked.Shape.JsonSchema.Contains("\"maxItems\":3", StringComparison.Ordinal);
            // English result, English question; a result of two sentences may colour one; one sentence is not asked about
            var english = new NumberModel("ollama:qwen2.5:7b", "{\"s\": [2, 1]}");
            var two = await lecture.MarkHighlightsAsync("A stack is last in, first out. An undo list is one.", english);
            var ok4 = two == "A stack is last in, first out. ==An undo list is one.==" && english.Asked[0].User.Contains("At most 1", StringComparison.Ordinal);
            var one = await lecture.MarkHighlightsAsync("A stack is last in, first out.", english);
            // never asked: the small ones, a model that cannot be held, none
            var small = new[] { "builtin:qwen2.5-1.5b-instruct-q4_k_m", "ollama:qwen2.5:1.5b", "builtin:some-model" }.Select(id => new NumberModel(id, "{\"s\": [1]}")).ToList();
            var silent = true;
            foreach (var m in small) silent &= await lecture.MarkHighlightsAsync(text, m) is null && m.Asked.Count == 0 && !HighlightPick.Marks(m);
            silent &= await lecture.MarkHighlightsAsync(text, new StandbyModelProvider()) is null && await lecture.MarkHighlightsAsync(text, null) is null;
            var marks = HighlightPick.Marks(new NumberModel("ollama:qwen2.5:3b", "")) && HighlightPick.Marks(new NumberModel("ollama:some-model", ""))
                        && HighlightPick.Marks(new NumberModel("builtin:qwen2.5-7b-instruct-q4_k_m", "")) && HighlightPick.Marks(new NumberModel("cloud:made-up", ""));
            if (!(ok1 && ok2 && ok3 && ok4 && third is null && one is null && silent && marks))
                Console.WriteLine($"      1 {ok1} [{first}] 2 {ok2} [{second}] 3 {ok3} 4 {ok4} [{two}] none {third is null} one {one is null} silent {silent} marks {marks}");
            return ok1 && ok2 && ok3 && ok4 && third is null && one is null && silent && marks;
        });
    }

    private static async Task OldDataChecks()
    {
        await Check("50 C9: old data is asked about only when this data folder is new and none was named; the answer decides, and an answer once given is not asked again", () =>
        {
            const string old = @"C:\made-up\CogniCustos-old\data";
            (bool Explicit, bool Empty, string? Old, bool? Answer, OldDataStep Want)[] cases =
            [
                (false, true, old, null, OldDataStep.Ask),
                (false, true, old, true, OldDataStep.BringOver),
                (false, true, old, false, OldDataStep.StartFresh),
                (false, true, null, null, OldDataStep.None),
                (false, true, null, true, OldDataStep.None),
                (false, false, old, null, OldDataStep.None),
                (false, false, old, true, OldDataStep.None),
                (true, true, old, null, OldDataStep.None),
                (true, true, old, true, OldDataStep.None),
            ];
            var wrong = cases.Where(c => DataHome.NextStep(c.Explicit, c.Empty, c.Old, c.Answer) != c.Want).ToList();
            foreach (var c in wrong) Console.WriteLine($"      {c} -> {DataHome.NextStep(c.Explicit, c.Empty, c.Old, c.Answer)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("50 C9: a command run before the question leaves the folder new, the folder it worked in goes at the start that follows, and the copy reports how far it is", () =>
        {
            var own = Stage2Folder("c9");
            try
            {
                var old = Path.Combine(own, "CogniCustos-old", "data");
                var home = Path.Combine(own, "home");
                Directory.CreateDirectory(Path.Combine(old, "state"));
                File.WriteAllText(Path.Combine(old, "state", "settings.json"), "{}");
                File.WriteAllBytes(Path.Combine(old, "state", "notes.bin"), new byte[4096]);
                var used = new DateTime(2026, 11, 3, 4, 5, 6, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(Path.Combine(old, "state", "settings.json"), used);

                // the command's own folder, with data in it as a run leaves it
                var side = Path.Combine(home, DataHome.NotAskedFolderName, "state");
                Directory.CreateDirectory(side);
                File.WriteAllText(Path.Combine(side, "settings.json"), "{ }");
                var stillNew = DataHome.IsEmptyData(home);

                // start fresh: nothing copied, the side folder gone
                var fresh = DataHome.Prepare(home);
                var freshOk = !fresh.Migrated && !Directory.EnumerateFileSystemEntries(home).Any() && !File.Exists(Path.Combine(old, DataHome.MovedFileName));

                Directory.CreateDirectory(side);
                var steps = new List<double>();
                var brought = DataHome.Prepare(home, old, null, new SyncProgress<double>(steps.Add));
                var broughtOk = brought.Migrated && File.Exists(Path.Combine(home, "state", "notes.bin")) && !Directory.Exists(Path.Combine(home, DataHome.NotAskedFolderName))
                                && File.Exists(Path.Combine(old, "state", "notes.bin")) && File.ReadAllText(Path.Combine(old, DataHome.MovedFileName)).Contains("to: " + home, StringComparison.Ordinal);
                Console.WriteLine($"      still new {stillNew}; fresh {freshOk}; brought {broughtOk}, progress {steps.FirstOrDefault()} to {steps.LastOrDefault()} in {steps.Count} steps; last used {DataHome.LastUsed(old):O}");
                return Task.FromResult(stillNew && freshOk && broughtOk && steps.Count >= 2 && steps[0] == 0 && steps[^1] == 1 && DataHome.LastUsed(old) == used);
            }
            finally
            {
                Stage2Drop(own);
            }
        });
    }

    private static async Task MailNightChecks()
    {
        await Check("50 C8: a time span in a mail is read as the same words typed are; one to 12 or later at night ends at 23:59 with the end kept", () =>
        {
            var k = new InfoKeywords();
            (string Text, string? Want, string? NextDay)[] cases =
            [
                ("周六晚上9点到12点 跨年晚会", "21:00-23:59", "00:00"),
                ("晚上10点到2点", "22:00-23:59", "02:00"),
                ("晚上九点半至十二点", "21:30-23:59", "00:00"),
                ("晚上10点到凌晨2点", "22:00-23:59", "02:00"),
                ("Movie night 9pm to 12", "21:00-23:59", "00:00"),
                ("Movie night 10pm - 2am", "22:00-23:59", "02:00"),
                ("值班 22:00-2:00", "22:00-23:59", "02:00"),
                ("下午2点到4点讲座", "14:00-16:00", null),
                ("晚上8点到10点", "20:00-22:00", null),
                ("上午9点半到11点", "09:30-11:00", null),
                ("9点到11点讲座", "09:00-11:00", null),
                ("上午十一点到一点", "11:00-13:00", null),
                // as before: the day's end as a deadline, a bare 3点 is not read, one time is one hour, the clock form first
                ("20日晚上12点前交", "23:59-23:59", null),
                ("3点到5点讨论", null, null),
                ("明天9点开会", "09:00-10:00", null),
                ("Class 9:00 - 10:30, 晚上9点到12点 party", "09:00-10:30", null),
                ("3pm to 2pm", null, null),
                ("以下9点到11点要求", null, null),
            ];
            var wrong = new List<string>();
            foreach (var (text, want, next) in cases)
            {
                var got = k.FindTime(text, out _, out var nextDay) is { } t ? $"{t.Start}-{t.End}" : null;
                if (got != want && !(want == "23:59-23:59" && got?.StartsWith("23:59", StringComparison.Ordinal) == true) || nextDay != next) wrong.Add($"{text} -> {got ?? "none"}, next day {nextDay ?? "none"}");
            }

            foreach (var line in wrong) Console.WriteLine("      " + line);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("50 C8: a mail that says 晚上9点到12点 makes one entry 21:00 to 23:59 and its card says the mail goes on to 00:00; 作业 by 晚上12点 is due that day", async () =>
        {
            var own = Stage2Folder("c8");
            var rt = CogniCustosRuntime.Create(own);
            try
            {
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                var day = AheadDay(6);
                File.WriteAllText(Path.Combine(inbox, "01.eml"), SmallMail("c8a", "学生会跨年活动通知", $"跨年活动 {day} 晚上9点到12点，地点：学生活动中心。请准时参加。"));
                File.WriteAllText(Path.Combine(inbox, "02.eml"), SmallMail("c8b", "作业截止通知", $"数据结构作业 {day} 晚上12点前交。"));
                File.WriteAllText(Path.Combine(inbox, "03.eml"), SmallMail("c8c", "讲座通知", $"讲座 {day} 3点开始，地点：DK A。"));
                SettingsStore.Save(rt.SettingsPath, SettingsStore.Load(rt.SettingsPath) with { InboxPath = inbox, LastFetchDate = "2000-01-01" });
                rt.SetMailFolder(inbox);
                var read = await rt.RunMailReadAsync();
                var cards = rt.Gate.Pending();
                string Entry(string word) => string.Join(" ", cards.Where(c => c.Title.Contains(word, StringComparison.Ordinal)).SelectMany(c => c.Changes)
                    .Where(c => c.Target == PlannerTools.TargetScheduleAdd).Select(c => System.Text.Json.JsonDocument.Parse(c.Payload).RootElement)
                    .Select(e => $"{e.GetProperty("date").GetString()} {e.GetProperty("start").GetString()}-{e.GetProperty("end").GetString()}"));
                var party = cards.Single(c => c.Title.Contains("跨年", StringComparison.Ordinal));
                foreach (var c in cards) Console.WriteLine($"      {c.Title} | entry '{Entry(c.Title)}' | {c.Summary.Replace("\n", " / ")}");
                return read.NewMails == 3 && Entry("跨年") == $"{day} 21:00-23:59" && party.Summary.Contains(InfoPoller.T142("00:00", true), StringComparison.Ordinal)
                       && Entry("作业") == "" && Entry("讲座") == ""
                       && cards.Count(c => c.Summary.Contains(InfoPoller.T142("00:00", true), StringComparison.Ordinal)) == 1;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });
    }

    private const string LoadOnlyVariable = "CC_SELFTEST_LOAD";

    /// <summary>C2: asks the model file one question and says what came: the program's own log lines, then the answer or the failure.</summary>
    private static async Task<int> LoadOnly(string model)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        CogniCustos.Adapters.NativeModelLog.Sink = line => Console.WriteLine("LOG " + line);
        using var provider = new CogniCustos.Adapters.LlamaModelProvider(model, gpuLayers: 0, preferVulkan: false);
        try
        {
            Console.WriteLine("ANSWER " + await provider.CompleteAsync("s", "u"));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAILED {ex.GetType().Name}: {ex.Message}");
        }

        return 0;
    }

    private static int Count(string text, string part)
    {
        var n = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }
}
