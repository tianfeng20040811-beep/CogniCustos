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
                                       && LocalModelCatalog.Default.Id == "qwen2.5-1.5b");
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
                var left = Directory.EnumerateFiles(Path.Combine(root, "builtin")).Any();
                var good = await new BuiltInModelInstaller(root, choice, handler: new StubDownload(100, 100, false)).InstallAsync();
                Console.WriteLine($"      stall: {stallMessage}");
                return !shortOk && !leftAfterShort && !stallOk && !cancelOk && !left && good.Ok && File.Exists(Path.Combine(root, "builtin", choice.FileName));
            }
            finally
            {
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
                foreach (var (language, said, head) in new[] { ("zh", "你好", "不用模型也能做的事："), ("en", "Hello there", "What works without a model:") })
                {
                    PromptLanguage.Set(language);
                    var reply = await runtime.ChatReplyAsync(said);
                    if (reply.ServedBy != "standby") problems.Add($"{language}: answered by {reply.ServedBy}");
                    if (reply.Answer.Contains("unavailable", StringComparison.OrdinalIgnoreCase)) problems.Add($"{language}: says unavailable");
                    if (!reply.Answer.Contains(head, StringComparison.Ordinal)) problems.Add($"{language}: no '{head}'");
                    problems.AddRange(NoModelCatalog.Items.Select(i => "- " + (language == "zh" ? i.Zh : i.En))
                        .Where(line => !reply.Answer.Contains(line, StringComparison.Ordinal)).Select(line => $"{language}: no line '{line}'"));
                }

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
    }

    /// <summary>A download: declares a length, sends some bytes, then ends or hangs.</summary>
    private sealed class StubDownload(long declared, int sent, bool stall) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new StreamContent(new StubStream(sent, stall));
            content.Headers.ContentLength = declared;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content });
        }
    }

    private sealed class StubStream(int bytes, bool stall) : Stream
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
            return 0;
        }
    }
}
