using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 04, 8.1: routing, honest states, the cloud wait and the roles table, with made-up models only.</summary>
internal static partial class Program
{
    private sealed class SlowCloud : ICloudModelProvider
    {
        public string Endpoint => "stub://slow";
        public string Id => "cloud:slow";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public TaskCompletionSource Started { get; } = new();

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return "never";
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static async Task ModelChecksAsync()
    {
        await Check("router: replacing local models keeps the cloud model in front", () =>
        {
            var router = new ModelRouter();
            var cloud = new FailingCloud();
            router.Add(new LocalStub("a", "local:a"));
            router.AddFirst(cloud);
            router.ReplaceLocal(ModelRole.Reasoning, [new LocalStub("b", "local:b"), new LocalStub("c", "local:c")]);
            var ids = router.All.Select(p => p.Id).ToList();
            return Task.FromResult(ids.SequenceEqual(new[] { "cloud:failing", "local:b", "local:c" })
                                   && router.Resolve(ModelRole.Reasoning) is FallbackModelProvider { CloudFirst: true });
        });

        await Check("fallback: the first local model fails, the next answers with a note, and the failed one rests", async () =>
        {
            var router = new ModelRouter();
            var first = new LocalStub(null, "ollama:down");
            var second = new LocalStub("from builtin", "builtin:qwen");
            router.Add(first);
            router.Add(second);
            var chain = router.Resolve(ModelRole.Reasoning) as FallbackModelProvider;
            var reply = await ModelCalls.CompleteAsync(chain!, "s", "u", default, router);
            var again = await ModelCalls.CompleteAsync(router.Resolve(ModelRole.Reasoning), "s", "u", default, router);
            return chain is { CloudFirst: false } && reply is { Text: "from builtin", FellBack: true } && reply.ServedBy == second
                   && router.IsResting(first, out _) && first.Calls == 1 && again.Text == "from builtin"
                   && router.Evidence.Latest("ollama:down") is { Ok: false } && router.Evidence.Latest("builtin:qwen") is { Ok: true };
        });

        await Check("ollama: a missing model is not available; \"x\" and \"x:latest\" are the same; a near name is not", () =>
        {
            const string tags = """{"models":[{"name":"qwen2.5:3b"},{"name":"llava:latest"},{"name":"qwen3-vl:2b"}]}""";
            return Task.FromResult(OllamaModelProvider.Lists(tags, "qwen2.5:3b") && OllamaModelProvider.Lists(tags, "llava")
                                   && !OllamaModelProvider.Lists(tags, "qwen2.5:7b") && !OllamaModelProvider.Lists(tags, "qwen3-vl:4b")
                                   && !OllamaModelProvider.Lists("not json", "x"));
        });

        await Check("builtin: a missing file throws instead of answering", async () =>
        {
            var provider = new LlamaModelProvider(Path.Combine(AppContext.BaseDirectory, "no-such-model.gguf"));
            try
            {
                await provider.CompleteAsync("s", "u");
                return false;
            }
            catch (FileNotFoundException)
            {
                return provider.ContextSize == 4096;
            }
        });

        await Check("builtin: a Qwen3.5 file is found before the older 1.5B, the 4B before the 2B; the model the settings name stays first", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "builtin-" + Guid.NewGuid().ToString("N")[..6]);
            var bundled = Path.Combine(root, "app", "models");
            Directory.CreateDirectory(Path.Combine(bundled, "builtin"));
            var settings = Path.Combine(root, "state", "settings.json");
            try
            {
                var local = new LocalModelService(new ModelRouter(), settings, Path.Combine(root, "data", "models"), bundledModelsRoot: bundled);
                var found = new List<string?>();
                foreach (var id in new[] { "qwen2.5-1.5b", "qwen3.5-2b", "qwen3.5-4b" })
                {
                    File.WriteAllText(Path.Combine(bundled, "builtin", LocalModelCatalog.ById(id)!.FileName), id);
                    found.Add(local.FindBuiltIn()?.Choice.Id);
                }

                var (ok, _) = local.ChooseBuiltIn("qwen2.5-1.5b");
                found.Add(local.FindBuiltIn()?.Choice.Id);
                Console.WriteLine("      " + string.Join(", ", found));
                return Task.FromResult(ok && found.SequenceEqual(["qwen2.5-1.5b", "qwen3.5-2b", "qwen3.5-4b", "qwen2.5-1.5b"]));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("builtin: Qwen3.5 answers after a closed thinking part, Qwen2.5 as before; its rows are pinned to a commit with size and SHA-256", () =>
        {
            var old = ChatTemplates.For(Path.Combine("x", LocalModelCatalog.ById("qwen2.5-1.5b")!.FileName));
            var rows = LocalModelCatalog.All.Where(c => c.Id.StartsWith("qwen3.5-", StringComparison.Ordinal)).ToList();
            return Task.FromResult(old == ChatTemplates.QwenInstruct && rows.Count == 2
                && rows.All(c => ChatTemplates.For(Path.Combine("x", c.FileName)) == old + "<think>\n\n</think>\n\n"
                                 && System.Text.RegularExpressions.Regex.IsMatch(c.Url, "/resolve/[0-9a-f]{40}/" + System.Text.RegularExpressions.Regex.Escape(c.FileName) + "$")
                                 && c.Bytes > 1_000_000_000 && c.Sha256 is { Length: 64 } && c.License == "Apache-2.0"
                                 && Math.Abs(c.SizeGb - c.Bytes / 1024d / 1024 / 1024) < 0.06));
        });

        await Check("builtin: found in the data folder first, then beside the program; an older 0.5B file still counts; deleting removes only the downloaded copy", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "builtin-" + Guid.NewGuid().ToString("N")[..6]);
            var data = Path.Combine(root, "data", "models");
            var bundled = Path.Combine(root, "app", "models");
            Directory.CreateDirectory(Path.Combine(data, "builtin"));
            Directory.CreateDirectory(Path.Combine(bundled, "builtin"));
            var settings = Path.Combine(root, "state", "settings.json");
            try
            {
                File.WriteAllText(Path.Combine(bundled, "builtin", "qwen2.5-0.5b-instruct-q4_k_m.gguf"), "small");
                var local = new LocalModelService(new ModelRouter(), settings, data, bundledModelsRoot: bundled);
                var onlyBundled = local.FindBuiltIn();
                File.WriteAllText(Path.Combine(data, "builtin", "qwen2.5-0.5b-instruct-q4_k_m.gguf"), "small, downloaded");
                var both = local.FindBuiltIn();
                File.WriteAllText(Path.Combine(bundled, "builtin", "qwen2.5-1.5b-instruct-q4_k_m.gguf"), "default");
                var preferDefault = local.FindBuiltIn();
                var deleted = local.DeleteBuiltIn(out var message);
                var after = local.FindBuiltIn();
                return Task.FromResult(onlyBundled is { Bundled: true, Choice.Id: "qwen2.5-0.5b" } && both is { Bundled: false }
                                       && preferDefault is { Choice.Id: "qwen2.5-1.5b", Bundled: true }
                                       && deleted && !File.Exists(Path.Combine(data, "builtin", "qwen2.5-0.5b-instruct-q4_k_m.gguf"))
                                       && File.Exists(Path.Combine(bundled, "builtin", "qwen2.5-0.5b-instruct-q4_k_m.gguf")) && after is { Bundled: true }
                                       && LocalModelCatalog.Default.Id == "qwen3.5-2b");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("installer: a wrong size is refused and nothing is left; cancelling leaves nothing; a stalled download stops", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "install-" + Guid.NewGuid().ToString("N")[..6]);
            var choice = LocalModelCatalog.All[0] with { SizeGb = 0.000001 };
            try
            {
                var shortBody = new StubDownload(declared: 100, sent: 40, stall: false);
                var (shortOk, _) = await new BuiltInModelInstaller(root, choice, handler: shortBody).InstallAsync();
                var leftAfterShort = Directory.Exists(Path.Combine(root, "builtin")) && Directory.EnumerateFiles(Path.Combine(root, "builtin")).Any();
                var stalled = new StubDownload(declared: 100, sent: 10, stall: true);
                var (stallOk, stallMessage) = await new BuiltInModelInstaller(root, choice, TimeSpan.FromMilliseconds(300), stalled).InstallAsync();
                using var cancel = new CancellationTokenSource(200);
                var (cancelOk, _) = await new BuiltInModelInstaller(root, choice, TimeSpan.FromSeconds(30), new StubDownload(100, 10, true)).InstallAsync(null, cancel.Token);
                // 12-24: pressed when every byte is there and its checksum is being worked out: "cancelled" was said and the file stayed
                using var late = new CancellationTokenSource();
                var (lateOk, _) = await new BuiltInModelInstaller(root, choice, handler: new StubDownload(100, 100, false, late.Cancel)).InstallAsync(null, late.Token);
                var left = Directory.EnumerateFiles(Path.Combine(root, "builtin")).Any();
                var good = await new BuiltInModelInstaller(root, choice, handler: new StubDownload(100, 100, false)).InstallAsync();
                Console.WriteLine($"      stall: {stallMessage}");
                return !shortOk && !leftAfterShort && !stallOk && !cancelOk && !lateOk && !left && good.Ok && File.Exists(Path.Combine(root, "builtin", choice.FileName));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        // design 60, section 7 item 6 (line B): the seven kinds of failure in both languages, never .NET's words; the built-in model
        // (and so the speech models, the same installer) and the text reader say them, and the exception itself goes to the log
        await Check("design 60, 7.6: a failed download says why in the student's words in both languages, never .NET's; the exception goes to download-errors.log", async () =>
        {
            var was = PromptLanguage.Code;
            var root = Path.Combine(Scratch.Root, "dl-trouble-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                const string Reach = "连不上下载的网站，请看看网络";
                const string ReachEn = "The download site cannot be reached; check the network";
                var kinds = new (Exception Ex, string Zh, string En)[]
                {
                    (new HttpRequestException("No such host is known."), Reach, ReachEn),
                    (new System.Net.Sockets.SocketException(10051), Reach, ReachEn),
                    (new HttpRequestException("Response status code does not indicate success: 404 (Not Found).", null, System.Net.HttpStatusCode.NotFound),
                        "下载的网站没有给出文件（404）", "The download site did not give the file (404)"),
                    (new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."), "等了太久没有回应", "No answer for too long"),
                    (new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)), "磁盘空间不够", "Not enough disk space"),
                    (new UnauthorizedAccessException("Access to the path is denied."), "写不进数据文件夹", "The data folder cannot be written"),
                    (new InvalidDataException("End of Central Directory record could not be found."), "下载的文件是坏的，已经删掉，可以再下一次",
                        "The downloaded file is damaged and was deleted; try again"),
                    (new InvalidOperationException("Something .NET says in English."), "没有下载成功", "The download did not finish"),
                };
                foreach (var (ex, zh, en) in kinds)
                {
                    PromptLanguage.Set("zh");
                    var saidZh = DownloadTrouble.Say(ex);
                    PromptLanguage.Set("en");
                    var saidEn = DownloadTrouble.Say(ex);
                    if (saidZh != "下载失败：" + zh) problems.Add($"{ex.GetType().Name} zh: {saidZh}");
                    if (saidEn != "Download failed: " + en) problems.Add($"{ex.GetType().Name} en: {saidEn}");
                }

                PromptLanguage.Set("zh");
                var choice = LocalModelCatalog.All[0] with { SizeGb = 0.000001 };
                var (builtOk, builtSaid) = await new BuiltInModelInstaller(root, choice,
                    handler: new ThrowingHandler(new HttpRequestException("No such host is known. (huggingface.co:443)"))).InstallAsync();
                var (statusOk, statusSaid) = await new BuiltInModelInstaller(root, choice,
                    handler: new StubWebHandler("", status: System.Net.HttpStatusCode.NotFound)).InstallAsync();
                var (ocrOk, ocrSaid) = await new OcrModelInstaller(root, handler: new ThrowingHandler(new System.Net.Sockets.SocketException(10051))).InstallAsync();
                if (builtOk || builtSaid != "下载失败：" + Reach) problems.Add("built-in model: " + builtSaid);
                if (statusOk || statusSaid != "下载失败：下载的网站没有给出文件（404）") problems.Add("status: " + statusSaid);
                if (ocrOk || ocrSaid != "下载失败：" + Reach) problems.Add("text reader: " + ocrSaid);
                var log = Path.Combine(root, "download-errors.log");
                var lines = File.Exists(log) ? File.ReadAllLines(log) : [];
                if (lines.Length != 2 || !lines[0].Contains("System.Net.Http.HttpRequestException: No such host is known.", StringComparison.Ordinal)
                    || !lines[1].Contains("System.Net.Sockets.SocketException", StringComparison.Ordinal))
                    problems.Add("log: " + string.Join(" / ", lines));

                Console.WriteLine($"      {kinds.Length} kinds x 2 languages; built-in: {builtSaid}; status: {statusSaid}; text reader: {ocrSaid}; log lines {lines.Length}; problems: {string.Join(" | ", problems)}");
                return problems.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("cloud: a request that got no reply is recorded as sent-no-reply; a refused connection is still send-failed", async () =>
        {
            var audit = new MemoryAudit();
            var guard = new OutboundGuard(audit);
            try { await guard.SendAsync("stub://silent", "s", "u", (_, _, _) => throw new TimeoutException("no answer")); } catch (TimeoutException) { }
            try { await guard.SendAsync("stub://down", "s", "u", (_, _, _) => throw new HttpRequestException("refused")); } catch (HttpRequestException) { }
            return audit.Records.Select(r => r.Decision).SequenceEqual(new[] { "sent-no-reply", "send-failed" });
        });

        await Check("cloud: a server that accepts and never answers fails at the reply cap", async () =>
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            _ = Task.Run(async () =>
            {
                try { using var client = await listener.AcceptTcpClientAsync(); await Task.Delay(5000); } catch { }
            });
            var provider = new OpenAiCompatibleProvider($"http://127.0.0.1:{port}", "silent", null, replyCap: TimeSpan.FromSeconds(1));
            var started = DateTimeOffset.Now;
            try
            {
                await provider.CompleteAsync("s", "u");
                return false;
            }
            catch (TimeoutException)
            {
                return DateTimeOffset.Now - started < TimeSpan.FromSeconds(4);
            }
            finally
            {
                listener.Stop();
            }
        });

        await Check("turn: 'answer locally' stops the cloud request, does not rest the cloud, and the local model answers", async () =>
        {
            var router = new ModelRouter();
            var cloud = new SlowCloud();
            var local = new LocalStub("local answer", "builtin:qwen");
            router.Add(local);
            router.AddFirst(cloud);
            var turn = new ChatTurn();
            CloudCall? seen = null;
            turn.CloudCallChanged += call => seen ??= call;
            Task<ModelReply> answer;
            using (ChatTurn.Enter(turn))
            {
                answer = ModelCalls.CompleteAsync(router.Resolve(ModelRole.Reasoning), "s", "u", default, router);
            }
            await cloud.Started.Task;
            var stopped = turn.AnswerLocally();
            var reply = await answer;
            return stopped && turn.LocalRequested && reply is { Text: "local answer", FellBack: true } && !router.IsResting(cloud, out _);
        });

        await Check("roles: four rows in a fixed order; Ollama stopped is not-running, started again is ready after one re-check; reading never calls the cloud", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "roles-" + Guid.NewGuid().ToString("N")[..6]);
            var settings = Path.Combine(root, "state", "settings.json");
            try
            {
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", CloudModel = "m", CloudBaseUrl = "https://api.example.com", CloudApiKey = "k" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var cloud = new CloudModelService(router, settings);
                var roles = new ModelRoleService(router, local, cloud, settings);
                var running = false;
                var cloudTests = 0;
                roles.OllamaList = (_, _) => Task.FromResult(new OllamaTags(running, running ? ["qwen2.5:3b", "nomic-embed-text"] : []));
                roles.CloudTest = (_, _, _, _) => { cloudTests++; return Task.FromResult(new CloudTestResult(true, "ok", 1)); };
                roles.SpeechStatus = () => new SpeechInfo(true, "windows", "ok");
                local.RegisterSaved();
                var stopped = await roles.SnapshotAsync(probe: true);
                running = true;
                var started = await roles.SnapshotAsync(probe: true);
                var reasoning = started[0];
                return stopped.Select(r => r.Role).SequenceEqual(new[] { ModelRole.Reasoning, ModelRole.Embedding, ModelRole.SpeechToText, ModelRole.Vision })
                       && stopped[0].State == ModelState.NotRunning && reasoning.State == ModelState.Ready && reasoning.Basis == "tags"
                       && reasoning.Options.All(o => !o.Name.Contains("embed")) && started[1] is { State: ModelState.NotInstalled, InUse: false }
                       && started[3].State == ModelState.NotInstalled && reasoning.Cloud is { Configured: true, State: ModelState.Untested } && cloudTests == 0;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("design 60, R2: without Whisper small the speech row chooses Windows and greys the local model; a missing model is no fallback", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "roles-s-" + Guid.NewGuid().ToString("N")[..6]);
            var settings = Path.Combine(root, "state", "settings.json");
            try
            {
                SettingsStore.Save(settings, new AppSettings());
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var roles = new ModelRoleService(router, local, new CloudModelService(router, settings), settings);
                var here = false;
                var wants = true;
                var answering = "system";
                var small = new RoleInstallOffer("speech:whisper-small", "Whisper small", 0.19, "huggingface.co", "file");
                roles.SpeechModelHere = () => here;
                roles.SpeechWantsModel = () => wants;
                roles.SpeechStatus = () => new SpeechInfo(true, answering, "words");
                roles.SpeechInstallOffer = () => here ? null : small;
                async Task<ModelRoleStatus> Row() => (await roles.SnapshotAsync(probe: true))[2];
                var missing = await Row();
                wants = false;
                var missingWindows = await Row();
                here = true;
                wants = true;
                answering = "model:whisper-small";
                var chosen = await Row();
                wants = false;
                answering = "system";
                var windows = await Row();
                wants = true; // small is here but did not load: Windows answers instead (29 R5, T9)
                var failed = await Row();
                // 12-29: the line of the row is a sentence of the source; it follows a switch of the language without a new look for the models
                var was = PromptLanguage.Code;
                var lines = new List<string>();
                try
                {
                    roles.SpeechStatus = () => new SpeechInfo(true, "system", SpeechMessages.NotDownloaded);
                    PromptLanguage.Set("en");
                    await Row();
                    foreach (var code in new[] { "en", "ms", "zh" })
                    {
                        PromptLanguage.Set(code);
                        lines.Add((await roles.SnapshotAsync(probe: false))[2].Detail);
                    }
                }
                finally
                {
                    PromptLanguage.Set(was);
                }

                if (lines is not [var inEnglish, var inMalay, var inChinese] || !inEnglish.StartsWith("Windows speech", StringComparison.Ordinal) || !inMalay.StartsWith("Pengecaman", StringComparison.Ordinal) || !inChinese.StartsWith("现在", StringComparison.Ordinal))
                {
                    Console.WriteLine("      the line of the speech row: " + string.Join(" | ", lines));
                    return false;
                }

                bool BothOpen(ModelRoleStatus r) => r.Options.Count == 2 && r.Options.All(o => o.Enabled && o.DisabledWhy is null);
                return missing.Role == ModelRole.SpeechToText
                       && missing is { SelectedKey: "windows", AnsweringInstead: null } && missing.Install == small
                       && missing.Options[0] is { Key: "speech-model", Enabled: false, DisabledWhy: "not-installed" } && missing.Options[1].Enabled
                       && missingWindows is { SelectedKey: "windows", AnsweringInstead: null } && missingWindows.Install == small
                       && chosen is { SelectedKey: "speech-model", AnsweringInstead: null, Install: null } && BothOpen(chosen)
                       && windows is { SelectedKey: "windows", AnsweringInstead: null } && BothOpen(windows)
                       && failed is { SelectedKey: "speech-model", AnsweringInstead: "windows" } && BothOpen(failed);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("review 3 #16: the vision row asks the settings' Ollama address, agrees with the picture path's choice, and says NotLocal for another machine", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "roles-v-" + Guid.NewGuid().ToString("N")[..6]);
            var settings = Path.Combine(root, "state", "settings.json");
            try
            {
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", OllamaBaseUrl = "http://127.0.0.1:11500" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var roles = new ModelRoleService(router, local, new CloudModelService(router, settings), settings);
                var asked = new List<string>();
                string[] installed = ["qwen2.5:3b", "llava:latest"];
                roles.OllamaList = (url, _) => { asked.Add(url); return Task.FromResult(new OllamaTags(true, installed)); };
                roles.SpeechStatus = () => new SpeechInfo(true, "windows", "ok");
                roles.VisionTest = (_, _) => Task.FromResult(new RoleTestResult(true, 1, "square"));
                var llavaOnly = (await roles.SnapshotAsync(probe: true))[3];
                installed = ["qwen2.5:3b", "llava:latest", "qwen3-vl:4b-instruct", "qwen3-vl:2b"];
                var otherSize = (await roles.SnapshotAsync(probe: true))[3];
                var pick = ModelRoleService.PickVisionTag(ModelRoleService.RecommendedVision, installed);
                var askedLocal = asked.Distinct().ToList();
                SettingsStore.Save(settings, SettingsStore.Load(settings) with { OllamaBaseUrl = "http://192.0.2.10:11434" });
                asked.Clear();
                var local2 = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var roles2 = new ModelRoleService(router, local2, new CloudModelService(router, settings), settings)
                {
                    OllamaList = roles.OllamaList, SpeechStatus = roles.SpeechStatus, VisionTest = roles.VisionTest,
                };
                var remote = (await roles2.SnapshotAsync(probe: true))[3];
                var test = await roles2.TestAsync(ModelRole.Vision, false);
                Console.WriteLine($"      asked [{string.Join(",", askedLocal)}]; llava only {llavaOnly.State}; sizes {otherSize.State} {otherSize.Name} (pick {pick}); "
                                  + $"remote {remote.State} {remote.Detail}, asked {asked.Count}, test {test.Ok}");
                return askedLocal.SequenceEqual(["http://127.0.0.1:11500"])
                       && llavaOnly.State == ModelState.NotInstalled && llavaOnly.Install is null
                       && otherSize is { State: ModelState.Ready, Name: "qwen3-vl:2b" } && pick == "qwen3-vl:2b"
                       && remote is { State: ModelState.NotLocal, Detail: "http://192.0.2.10:11434", Install: null } && asked.Count == 0 && !test.Ok;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("roles: a choice is saved, deletes no file and survives a restart; cloud off is saved and not asked; a test is the row's evidence", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "roles2-" + Guid.NewGuid().ToString("N")[..6]);
            var settings = Path.Combine(root, "state", "settings.json");
            var models = Path.Combine(root, "models");
            try
            {
                Directory.CreateDirectory(Path.Combine(models, "builtin"));
                var file = Path.Combine(models, "builtin", "qwen2.5-1.5b-instruct-q4_k_m.gguf");
                File.WriteAllText(file, "model");
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", CloudModel = "m", CloudBaseUrl = "https://api.example.com", CloudApiKey = "k" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, models, (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"))
                {
                    BuiltInFactory = (path, _) => new LocalStub("built-in answer", "builtin:" + Path.GetFileNameWithoutExtension(path)),
                };
                var cloud = new CloudModelService(router, settings);
                cloud.SetFactory((u, m, k) => new FailingCloud());
                var roles = new ModelRoleService(router, local, cloud, settings);
                roles.OllamaList = (_, _) => Task.FromResult(new OllamaTags(true, ["qwen2.5:3b"]));
                local.RegisterSaved();
                var chainBefore = router.All.Select(p => p.Id).ToList();
                var chosen = await roles.ChooseAsync(ModelRole.Reasoning, "builtin:qwen2.5-1.5b");
                var test = await roles.TestAsync(ModelRole.Reasoning, cloudLine: false);
                var after = roles.Last![0];
                var off = roles.SetCloudEnabled(false);
                var cloudGone = router.All.All(p => p is not ICloudModelProvider);
                var restarted = new LocalModelService(new ModelRouter(), settings, models, null, Path.Combine(root, "app"));
                var savedOff = !SettingsStore.Load(settings).CloudEnabled;
                roles.SetCloudEnabled(true);
                var back = router.All.Any(p => p is ICloudModelProvider);
                return chainBefore.SequenceEqual(new[] { "cloud:failing", "ollama:qwen2.5:3b", "builtin:qwen2.5-1.5b-instruct-q4_k_m" })
                       && chosen.Ok && File.Exists(file) && test.Ok && after is { State: ModelState.Ready, Basis: "tested" }
                       && off.Ok && cloudGone && savedOff && back && restarted.Source == LocalModelSource.BuiltIn
                       && new AppSettings().CloudEnabled && new AppSettings().VisionModel is null;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("chat: the reply says who answered (a model, the program, or nobody)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "stamp-" + Guid.NewGuid().ToString("N")[..6]);
            var runtime = CogniCustosRuntime.Create(own);
            try
            {
                var none = await runtime.ChatReplyAsync("你好");
                var program = await runtime.ChatReplyAsync("/tasks");
                runtime.AddModel(new ScriptedChatProvider("你好，我在。"));
                var model = await runtime.ChatReplyAsync("你好");
                Console.WriteLine($"      none={none.ServedBy} program={program.ByProgram} model={model.ServedBy}");
                return none.ServedBy == "standby" && program.ByProgram && model.ServedBy is { Length: > 0 } id && id != "standby";
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("[G17] no model: the answer ends with what works without a model, in the interface language, never \"unavailable\"; " +
                    "each line's guide page is there in both languages and says its words (coordinator 12-17)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "standby-" + Guid.NewGuid().ToString("N")[..6]);
            var runtime = CogniCustosRuntime.Create(own);
            var was = PromptLanguage.Code;
            var problems = new List<string>();
            try
            {
                // pre-push review ② (12-17): the scanned-PDF clause only while the built-in text reader can read now: none attached,
                // one attached but not downloaded, one that reads
                foreach (var (reader, readable) in new (IVisionModel?, bool)[] { (null, false), (new FakeReader(null, VisionAvailability.NotInstalled), false), (new FakeReader("x"), true) })
                foreach (var (language, said, head) in new[] { ("zh", "你好", "不用模型也能做的事："), ("en", "Hello there", "What works without a model:") })
                {
                    runtime.Ocr = reader;
                    PromptLanguage.Set(language);
                    runtime.ResetConversation();   // the letter answers the first greeting of a conversation; a later one is greeted back (12-25)
                    var reply = await runtime.ChatReplyAsync(said);
                    var state = $"{language}, reader {(reader is null ? "none" : readable ? "ready" : "not installed")}";
                    if (reply.ServedBy != "standby") problems.Add($"{state}: answered by {reply.ServedBy}");
                    if (reply.Answer.Contains("unavailable", StringComparison.OrdinalIgnoreCase)) problems.Add($"{state}: says unavailable");
                    if (!reply.Answer.Contains(head, StringComparison.Ordinal)) problems.Add($"{state}: no '{head}'");
                    problems.AddRange(NoModelCatalog.Items.Select(i => "- " + i.Line(language, readable))
                        .Where(line => !reply.Answer.Contains(line, StringComparison.Ordinal)).Select(line => $"{state}: no line '{line}'"));
                    var claim = language == "zh" ? "扫描版的 PDF 照样认字" : "a scanned PDF is still read";
                    if (reply.Answer.Contains(claim, StringComparison.Ordinal) != readable) problems.Add($"{state}: '{claim}' said {!readable}");
                }
                runtime.Ocr = null;

                // ① a standby given no list says its first sentence only
                PromptLanguage.Set("zh");
                var bare = await new StandbyModelProvider().CompleteAsync("", "你好");
                if (bare.Contains('\n') || bare.Contains("不用模型", StringComparison.Ordinal) || !bare.StartsWith("现在没有能回答的模型。", StringComparison.Ordinal))
                    problems.Add("no list: " + bare);

                // every line has its page in the guide, in both languages, and the page says the words the line names (outside a
                // repository there is no guide to read, as in "guide 36 (5.4)")
                if (RepoRoot() is { } repo)
                    foreach (var item in NoModelCatalog.Items)
                        foreach (var (language, words) in new[] { ("zh", item.ZhWords), ("en", item.EnWords) })
                        {
                            var page = Path.Combine(repo, "docs", "user-guide", language, item.Page + ".md");
                            if (!File.Exists(page)) { problems.Add($"{language}/{item.Page}.md is missing"); continue; }
                            var text = File.ReadAllText(page);
                            problems.AddRange(words.Where(w => !text.Contains(w, StringComparison.Ordinal)).Select(w => $"{language}/{item.Page}.md lacks '{w}'"));
                        }

                Console.WriteLine($"      {NoModelCatalog.Items.Count} lines; problems: {string.Join(" | ", problems)}");
                return problems.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await PrefixChecksAsync();
    }

    /// <summary>A download: declares a length, sends some bytes, then ends or hangs.</summary>
    private sealed class StubDownload(long declared, int sent, bool stall, Action? atEnd = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new StreamContent(new StubStream(sent, stall, atEnd));
            content.Headers.ContentLength = declared;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>A download whose connection fails with <paramref name="failure"/> (design 60, 7.6).</summary>
    private sealed class ThrowingHandler(Exception failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromException<HttpResponseMessage>(failure);
    }

    private sealed class StubStream(int bytes, bool stall, Action? atEnd = null) : Stream
    {
        private int _left = bytes;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_left > 0)
            {
                var n = Math.Min(_left, buffer.Length);
                buffer.Span[..n].Fill(1);
                _left -= n;
                return n;
            }

            if (stall) await Task.Delay(Timeout.Infinite, ct);
            atEnd?.Invoke();
            return 0;
        }
    }
}
