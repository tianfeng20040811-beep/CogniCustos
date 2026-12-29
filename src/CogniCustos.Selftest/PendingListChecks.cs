using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Fable's rulings of 12-19 (pending list lines 1166 and 1244): Ollama not found, a reading limit said as it is, a model's template in the text.</summary>
internal static partial class Program
{
    private static async Task PendingListChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        await Check("ollama not found (line 1166): the installer's own place, or a folder in PATH, is found; neither is not", () =>
        {
            const string local = @"C:\made-up\Local", path = @"C:\Windows;  ""D:\tools\ai"" ;;C:\made-up\bin";
            bool With(string? there, string? localData = local, string? paths = path) => OllamaInstall.Found(localData, paths, f => f.Equals(there, StringComparison.OrdinalIgnoreCase));
            var place = With(@"C:\made-up\Local\Programs\Ollama\ollama.exe");
            var inPath = With(@"D:\tools\ai\ollama.exe") && With(@"C:\made-up\bin\ollama.exe");
            var neither = !With(null) && !With(@"E:\elsewhere\ollama.exe") && !With(null, null, null) && !With(@"C:\made-up\Local\ollama.exe");
            Console.WriteLine($"      installer's place {place}, PATH {inPath}, neither {neither}");
            return Task.FromResult(place && inPath && neither);
        });

        await Check("ollama not found (line 1166): looked for only when nothing answers at this computer's address", async () =>
        {
            var asked = 0;
            Func<bool> Look(bool found) => () => { asked++; return found; };
            var closed = "http://127.0.0.1:9";
            var gone = new OllamaVisionModel(closed) { Installed = Look(false) }.Probe();
            var stopped = new OllamaVisionModel(closed) { Installed = Look(true) }.Probe();
            var twice = asked == 2;
            var away = new OllamaVisionModel("http://192.0.2.1:11434") { Installed = Look(false) }.Probe();

            // the roles table: the same, with the list answered by the check
            var root = Own("notfound-roles");
            try
            {
                var settings = Path.Combine(root, "state", "settings.json");
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (_, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var roles = new ModelRoleService(router, local, new CloudModelService(router, settings), settings) { OllamaInstalled = Look(false) };
                var running = false;
                roles.OllamaList = (_, _) => Task.FromResult(new OllamaTags(running, running ? ["qwen2.5:3b"] : []));
                local.RegisterSaved();
                var off = await roles.SnapshotAsync(probe: true);
                roles.OllamaInstalled = Look(true);
                var there = await roles.SnapshotAsync(probe: true);
                var before = asked;
                running = true;
                var on = await roles.SnapshotAsync(probe: true);
                var notAsked = asked == before && asked == 4 && away == VisionAvailability.NotLocal;
                Console.WriteLine($"      pictures {gone}/{stopped}/{away}; roles {off[0].State}+{off[3].State}, {there[0].State}+{there[3].State}, answering {on[0].State}; looked {asked} times");
                return gone == VisionAvailability.NotFound && stopped == VisionAvailability.NotRunning && twice && notAsked
                       && off[0].State == ModelState.NotFound && off[3].State == ModelState.NotFound
                       && there[0].State == ModelState.NotRunning && there[3].State == ModelState.NotRunning && on[0].State == ModelState.Ready;
            }
            finally { Drop(root); }
        });

        await Check("ollama not found (line 1166): the reason a picture was not read says so in both languages; not running keeps its words", () =>
        {
            string Say(string state, string language)
            {
                using (new LanguageScope(language))
                    return ImageMessages.Reason(new ImageReading(ImageReadOutcome.Unavailable, "", false, "qwen3-vl:2b-instruct", 0, state));
            }

            var (zh, en) = (Say(nameof(VisionAvailability.NotFound), "zh-CN"), Say(nameof(VisionAvailability.NotFound), "en-US"));
            var (zhOff, enOff) = (Say(nameof(VisionAvailability.NotRunning), "zh-CN"), Say(nameof(VisionAvailability.NotRunning), "en-US"));
            Console.WriteLine($"      {zh} | {en} | {zhOff} | {enOff}");
            return Task.FromResult(zh == "这台电脑上没找到 Ollama" && en == "Ollama was not found on this computer" && zhOff == "Ollama 没有运行" && enOff == "Ollama is not running");
        });

        await Check("picture out of time (line 1166): the sentence gives the real limit: 1 minute for the built-in reader, 3 for a vision model, 90 seconds when the limit is 90", async () =>
        {
            string Say(ImageReading reading, string language)
            {
                using (new LanguageScope(language)) return ImageMessages.Reason(reading);
            }

            ImageReading Out(string model) => new(ImageReadOutcome.TimedOut, "", false, model, 1);
            var builtIn = Say(Out(ImageText.BuiltInReader), "zh-CN") == "超过 1 分钟还没读完，已经停止"
                          && Say(Out(ImageText.BuiltInReader), "en-US") == "it took more than 1 minute and was stopped";
            var vision = Say(Out("qwen3-vl:2b-instruct"), "zh-CN") == "超过 3 分钟还没读完，已经停止"
                         && Say(Out("qwen3-vl:2b-instruct"), "en-US") == "it took more than 3 minutes and was stopped";
            var ninety = Say(Out(ImageText.BuiltInReader) with { Limit = TimeSpan.FromSeconds(90) }, "zh-CN") == "超过 90 秒还没读完，已经停止"
                         && Say(Out(ImageText.BuiltInReader) with { Limit = TimeSpan.FromSeconds(90) }, "en-US") == "it took more than 90 seconds and was stopped";
            var both = Say(Out("qwen3-vl:2b-instruct") with { Tried = Out(ImageText.BuiltInReader) }, "zh-CN");

            // the limit a real reading was given is the one said
            var folder = Own("timed-out");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.Vision = new FakeVision("x", TimeSpan.FromSeconds(5));
                var real = await rt.ReadImageAsync(TinyPng, TimeSpan.FromSeconds(1));
                var said = Say(real, "en-US");
                Console.WriteLine($"      built-in {builtIn}, vision {vision}, ninety {ninety}; both '{both}'; a real one '{said}'");
                return builtIn && vision && ninety && both == "内置识字：超过 1 分钟还没读完，已经停止；识图模型：超过 3 分钟还没读完，已经停止"
                       && said == "it took more than 1 second and was stopped";
            }
            finally { Drop(folder); }
        });

        const string leaked = "Please的同学，麻烦把门关一下.system\nsystem\nI need to remind you that names, places, times, and numbers should not be translated.";
        await Check("template in the text (line 1244): asked once more; good the second time, that is given; twice so, one sentence and no text", async () =>
        {
            var folder = Own("template");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string message, params string[] first)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", J("chat"), where: "reply", job: "rewrite") { Says = "Please close the door.", SaysFirst = new Queue<string>(first) };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(message), model);
                }

                const string ask = "翻译成英文：同学，麻烦把门关一下。";
                var (once, one) = await Turn(ask, leaked);
                var (twice, two) = await Turn(ask, leaked, "Please close the door.<|im_end|>");
                var (plain, three) = await Turn(ask, "The system is down, and so is the user.");
                Console.WriteLine($"      once '{once.Answer}' ({one.Users.Count} calls); twice '{twice.Answer}' ({two.Users.Count}), by the program {twice.ByProgram}; plain '{plain.Answer}' ({three.Users.Count})");

                // the text made before it still stands: asked again, that text is changed, not the sentence that says it did not come out
                const string letter = "老师您好，我下周想请一天假去办签证。谢谢您的理解！";
                var talk = CogniCustosRuntime.Create(Path.Combine(folder, "talk"));
                var writer = new GuideModel("""{"about_app": false}""", J("ask"), where: "reply") { Says = "老师您好，我下周想请一天假。", Next = "edit" };
                writer.SaysFirst.Enqueue(letter);
                talk.AddModel(writer);
                var made = await talk.ChatReplyAsync("帮我写一段话，跟老师请假");
                foreach (var _ in new[] { 1, 2 }) writer.SaysFirst.Enqueue(leaked);
                var lost = await talk.ChatReplyAsync("再短一点");
                var retried = await talk.ChatReplyAsync("再短一点");
                var stands = made.Answer == letter && lost.Answer == FrameMessages.T78() && retried.Answer == writer.Says && writer.Users[^1].Contains(letter);
                Console.WriteLine($"      then '{made.Answer}' / '{lost.Answer}' / '{retried.Answer}', the letter was sent again {writer.Users[^1].Contains(letter)}");
                return stands && once.Answer == "Please close the door." && one.Users.Count == 2 && !once.ByProgram
                       && twice.Answer == FrameMessages.T78() && twice.ByProgram && two.Users.Count == 2
                       && plain.Answer == "The system is down, and so is the user." && three.Users.Count == 1;
            }
            finally { Drop(folder); }
        });

        await Check("template in the text (line 1244): the marks are told from words of the text and from what the student's own text has", () =>
        {
            (string Text, string Source, bool Leaked)[] cases =
            [
                (leaked, "同学，麻烦把门关一下。", true), ("See you.\nassistant", "再见。", true), ("See you.\n  user: ", "再见。", true), ("See you.user", "再见。", true),
                ("See you.<|endoftext|>", "再见。", true), ("明天见。assistant\n好的", "See you.", true),
                ("the system is down", "系统坏了", false), ("Log in as the user", "用用户的身份登录", false), ("Restart the operating system", "重启操作系统", false),
                ("System", "系统", false), ("system\nuser\nassistant", "系统\n用户\n助手", false), ("user:\nHow do I log in?", "用户：\n怎么登录？", false),
                ("role\nsystem\ncontent", "角色\nsystem\n内容", false), ("say <|im_end|> here", "这里写 <|im_end|>", false), ("重启system", "restart the system", false),
            ];
            var wrong = cases.Where(c => WorkNow.TemplateIn(c.Text, c.Source) != c.Leaked).Select(c => c.Text.Replace('\n', '/')).ToList();
            Console.WriteLine($"      {cases.Length} texts, wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });
    }
}
