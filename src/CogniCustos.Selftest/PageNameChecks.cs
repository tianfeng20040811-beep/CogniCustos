using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>FB-33 (2), the 12-16 ruling on design 27 R10: page names in a shape the program owns, one key per page.</summary>
internal static partial class Program
{
    /// <summary>
    /// A local model that can be held to a shape: keeps the shapes it was given and counts the plain calls; a second shaped call
    /// gets <paramref name="shapedAgain"/> when there is one.
    /// </summary>
    private sealed class ShapedNameModel(string shaped, string plain = "", bool shapedFails = false, string? shapedAgain = null) : IConstrainedModelProvider
    {
        public List<ConstrainedOutput> Shapes { get; } = [];
        public int PlainCalls { get; private set; }
        public string Id { get; init; } = "builtin:qwen2.5-1.5b-instruct-q4_k_m";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            Shapes.Add(output);
            return shapedFails ? Task.FromException<string>(new InvalidOperationException("the grammar did not load"))
                : Task.FromResult(Shapes.Count > 1 && shapedAgain is not null ? shapedAgain : shaped);
        }

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            PlainCalls++;
            return Task.FromResult(plain);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>A made-up cloud model that answers plainly from a script.</summary>
    private sealed class CloudNameModel(string reply) : ICloudModelProvider
    {
        public int Calls { get; private set; }
        public string Id => "cloud:made-up";
        public string Endpoint => "https://cloud.example/v1";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(reply);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static IReadOnlyList<(int Page, string Text)> NamePageTexts(params int[] pages) =>
        pages.Select(p => (p, $"Week {(p + 4) / 5}: class diagrams. Page {p} explains class diagrams with one small example.")).ToList();

    /// <summary>The names for these pages in the Chinese interface, with the user prompts sent.</summary>
    private static async Task<(IReadOnlyList<LectureSection>? Names, List<string> Users)> NameWith(IModelRouter router, params int[] pages)
    {
        var was = PromptLanguage.Code;
        PromptLanguage.Set("zh");
        try
        {
            var users = new List<string>();
            var lecture = new DocLecture(router) { PromptTrace = (_, user) => users.Add(user) };
            return (await lecture.NamePagesAsync("L45.pdf", NamePageTexts(pages)), users);
        }
        finally
        {
            PromptLanguage.Set(was);
        }
    }

    private static string ShowNames(IReadOnlyList<LectureSection>? names) =>
        names is null ? "null" : string.Join("; ", names.Select(n => n.Page + "=" + n.Title));

    private static async Task PageNameChecks()
    {
        await Check("page names (FB-33): the shape is the batch's pages as keys, in order and every one required, each 2 to 40 characters", () =>
        {
            var shape = DocLecture.PageNameOutput([21, 22, 23]);
            using var schema = JsonDocument.Parse(shape.JsonSchema);
            var properties = schema.RootElement.GetProperty("properties").EnumerateObject().ToList();
            var keys = properties.Select(p => p.Name).ToList();
            var required = schema.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToList();
            var lengths = properties.All(p => p.Value.GetProperty("type").GetString() == "string"
                                              && p.Value.GetProperty("minLength").GetInt32() == 2 && p.Value.GetProperty("maxLength").GetInt32() == 40);
            var closed = !schema.RootElement.GetProperty("additionalProperties").GetBoolean();

            // the grammar: the keys in the batch's order, each followed by a name of 2 to 40 characters without quotes or line breaks
            var lines = shape.Gbnf.Split('\n');
            var root = lines[0];
            int At(string key) => root.IndexOf("\\\"" + key + "\\\": ", StringComparison.Ordinal);
            var order = root.StartsWith("root ::= \"{\"", StringComparison.Ordinal) && root.EndsWith("\"}\"", StringComparison.Ordinal)
                        && At("p21") > 0 && At("p21") < At("p22") && At("p22") < At("p23") && root.Split(" name").Length - 1 == 3;
            var name = lines.Contains("name ::= \"\\\"\" ch{2,40} \"\\\"\"")
                       && lines.Contains(IntentFrame.Gbnf.Split('\n').Single(l => l.StartsWith("ch ::=", StringComparison.Ordinal)));
            Console.WriteLine($"      keys {string.Join(",", keys)}, required {string.Join(",", required)}, 2-40 {lengths}, closed {closed}, max tokens {shape.MaxTokens}");
            Console.WriteLine($"      grammar: {string.Join(" | ", lines)}");
            return Task.FromResult(keys.SequenceEqual(["p21", "p22", "p23"]) && required.SequenceEqual(["p21", "p22", "p23"]) && lengths && closed
                                   && order && name && shape.MaxTokens >= 3 * (DocLecture.NameMaxChars + 8));
        });

        await Check("page names (FB-33): a local model that can be held is asked in that shape, never plainly; names come by key, a copied example is dropped, a long one cut (R11)", async () =>
        {
            const string longName = "一个超过十二个字的很长很长的中文标题";
            var model = new ShapedNameModel($$"""{"p21": "类图简介", "p22": "这一页讲什么的短标题", "p23": "{{longName}}"}""");
            var router = new ModelRouter();
            router.Add(model);
            var (names, users) = await NameWith(router, 21, 22, 23);
            var shaped = model.Shapes.Count == 1 && model.Shapes[0] == DocLecture.PageNameOutput([21, 22, 23]) && model.PlainCalls == 0;
            var cut = DocLecture.ClipName(longName);
            var prompt = users.Count == 1 && users[0].Contains("[第 21 页]", StringComparison.Ordinal) && users[0].Contains("\"p21\"", StringComparison.Ordinal)
                         && !users[0].Contains("\"sections\"", StringComparison.Ordinal);
            Console.WriteLine($"      shapes {model.Shapes.Count}, plain {model.PlainCalls}, names {ShowNames(names)}, prompt asks for the keys {prompt}");
            return shaped && prompt && cut.Length == 12 && ShowNames(names) == $"21=类图简介; 23={cut}";
        });

        await Check("page names (FB-33): a model that cannot be held is read by key; a page outside the batch is dropped; the older sections answer still reads", async () =>
        {
            var keyed = new PickModel(["""{"p21":"类图简介","p99":"不在这一批","p23":"测试基础"}"""]);
            var router = new ModelRouter();
            router.Add(keyed);
            var (byKey, _) = await NameWith(router, 21, 22, 23);
            var older = new PickModel(["""{"sections":[{"page":21,"title":"类图简介"},{"page":3,"title":"第三页的名字"}]}"""]);
            var router2 = new ModelRouter();
            router2.Add(older);
            var (bySections, _) = await NameWith(router2, 21, 22, 23);
            Console.WriteLine($"      by key {ShowNames(byKey)}, sections {ShowNames(bySections)}");
            return ShowNames(byKey) == "21=类图简介; 23=测试基础" && ShowNames(bySections) == "21=类图简介";
        });

        await Check("page names (FB-33): an answer cut off by the token limit keeps its finished pairs; no batch key at all is read the older ways", () =>
        {
            var cut = DocLecture.KeyedNames("{\"p21\": \"类图简介\", \"p22\": \"带\\\"引号\\\"的名字\", \"p23\": \"顺序", [21, 22, 23]);
            var none = DocLecture.KeyedNames("{\"p99\": \"别的页\"} \"p98\": \"也不是\"", [21, 22]);
            var loose = DocLecture.KeyedNames("p21 类图简介\n\"p22\" : \"顺序图简介\"", [21, 22]);
            Console.WriteLine($"      cut {ShowNames(cut)}; other keys {ShowNames(none)}; loose {ShowNames(loose)}");
            return Task.FromResult(ShowNames(cut) == "21=类图简介; 22=带\"引号\"的名字" && none is null && ShowNames(loose) == "22=顺序图简介");
        });

        await Check("page names (FB-33): the built-in model takes a shape other than the intent frame's in its main window, not the frame's kept-prefix path", async () =>
        {
            // no model file: each call stops at the missing file. Since design 40, 10.2-1 (line A, merged 12-17) the plain way marks
            // 'uncached' before it starts and the kept-prefix way marks nothing until it has an answer: with the prefix kept on, page names
            // leave 'uncached' and the intent frame nothing
            var mark = typeof(CogniCustos.Adapters.LlamaModelProvider).GetProperty(nameof(CogniCustos.Adapters.LlamaModelProvider.LastFramePath))!;
            var was = mark.GetValue(null);
            try
            {
                mark.SetValue(null, null);
                var model = new CogniCustos.Adapters.LlamaModelProvider(Path.Combine(AppContext.BaseDirectory, "no-such-model.gguf")) { CacheConstrainedPrefix = true };
                async Task<string?> PathOf(ConstrainedOutput output)
                {
                    try
                    {
                        await model.CompleteConstrainedAsync("s", "u", output);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                    }

                    return CogniCustos.Adapters.LlamaModelProvider.LastFramePath;
                }

                var names = await PathOf(DocLecture.PageNameOutput([21, 22]));
                var frame = await PathOf(IntentFrame.Output);
                Console.WriteLine($"      page names left the mark '{names}', the intent frame '{frame}'");
                return names == "uncached" && frame is null && !DocLecture.PageNameOutput([21, 22]).KeepPrefix;
            }
            finally
            {
                mark.SetValue(null, was);
            }
        });

        await Check("page names (FB-33): names mostly not in the interface language are asked once more (R11), except the built-in model's shaped answer, which comes back the same", async () =>
        {
            const string english = """{"p21":"Class diagrams","p22":"Sequence diagrams"}""";
            const string chinese = """{"p21":"类图","p22":"顺序图"}""";
            var builtin = new ShapedNameModel(english, shapedAgain: chinese);
            var router = new ModelRouter();
            router.Add(builtin);
            var (kept, builtinUsers) = await NameWith(router, 21, 22);
            var ollama = new ShapedNameModel(english, shapedAgain: chinese) { Id = "ollama:qwen2.5:3b" };
            var router2 = new ModelRouter();
            router2.Add(ollama);
            var (heldAgain, ollamaUsers) = await NameWith(router2, 21, 22);
            var plain = new PickModel([english, chinese]);
            var router3 = new ModelRouter();
            router3.Add(plain);
            var (again, plainUsers) = await NameWith(router3, 21, 22);
            Console.WriteLine($"      built-in shaped: calls {builtin.Shapes.Count}+{builtin.PlainCalls}, prompts {builtinUsers.Count}, names {ShowNames(kept)}; "
                              + $"Ollama shaped: calls {ollama.Shapes.Count}+{ollama.PlainCalls}, names {ShowNames(heldAgain)}; "
                              + $"plain: calls {plain.Calls}, prompts {plainUsers.Count}, names {ShowNames(again)}");
            return builtin.Shapes.Count == 1 && builtin.PlainCalls == 0 && builtinUsers.Count == 1 && ShowNames(kept) == "21=Class diagrams; 22=Sequence diagrams"
                   && ollama.Shapes.Count == 2 && ollama.PlainCalls == 0 && ollamaUsers.Count == 2 && ShowNames(heldAgain) == "21=类图; 22=顺序图"
                   && plain.Calls == 2 && plainUsers.Count == 2 && ShowNames(again) == "21=类图; 22=顺序图";
        });

        await Check("page names (FB-33): a shaped call that fails is asked once plainly; with a cloud model first in the chain the local one is not held", async () =>
        {
            var failing = new ShapedNameModel("", """{"p21":"类图简介"}""", shapedFails: true);
            var router = new ModelRouter();
            router.Add(failing);
            var (fallback, _) = await NameWith(router, 21, 22);
            var cloud = new CloudNameModel("""{"p21":"类图简介","p22":"顺序图简介"}""");
            var local = new ShapedNameModel("""{"p21":"本机的名字","p22":"本机的名字"}""");
            var chain = new ModelRouter();
            chain.AddFirst(cloud);
            chain.Add(local);
            var (clouded, _) = await NameWith(chain, 21, 22);
            Console.WriteLine($"      failed shape: shapes {failing.Shapes.Count}, plain {failing.PlainCalls}, names {ShowNames(fallback)}; "
                              + $"cloud first: cloud calls {cloud.Calls}, local shapes {local.Shapes.Count}, names {ShowNames(clouded)}");
            return failing.Shapes.Count == 1 && failing.PlainCalls == 1 && ShowNames(fallback) == "21=类图简介"
                   && cloud.Calls == 1 && local.Shapes.Count == 0 && local.PlainCalls == 0 && ShowNames(clouded) == "21=类图简介; 22=顺序图简介";
        });
    }
}
