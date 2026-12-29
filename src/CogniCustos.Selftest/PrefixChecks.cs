using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// 12-26: the built-in model's computed instructions, several at a time and kept in files. The first three need no model. The last ones run a real
/// model on the processor: COGNICUSTOS_LIVE_GGUF=&lt;model file&gt;, about a minute with the 1.5B.
/// </summary>
internal static partial class Program
{
    private static async Task PrefixChecksAsync()
    {
        static string Folder() => Path.Combine(Scratch.Root, "prefix-" + Guid.NewGuid().ToString("N")[..6]);
        static Action<string> Content(byte with) => path => File.WriteAllBytes(path, Enumerable.Repeat(with, 5000).ToArray());

        await Check("builtin prefix files: the name changes with the model, the engine, the context size and every word of the instruction", () =>
        {
            var folder = Folder();
            Directory.CreateDirectory(folder);
            var (one, two) = (Path.Combine(folder, "a.gguf"), Path.Combine(folder, "b.gguf"));
            File.WriteAllBytes(one, new byte[200_000]);
            var other = new byte[200_000];
            other[100_000] = 1; // the same size, one byte of its middle another
            File.WriteAllBytes(two, other);
            string[] names =
            [
                PrefixStore.NameFor(PrefixStore.ModelMark(one), "0.30 avx2", 6144, "read"), PrefixStore.NameFor(PrefixStore.ModelMark(two), "0.30 avx2", 6144, "read"),
                PrefixStore.NameFor(PrefixStore.ModelMark(one), "0.31 avx2", 6144, "read"), PrefixStore.NameFor(PrefixStore.ModelMark(one), "0.30 avx2", 4096, "read"),
                PrefixStore.NameFor(PrefixStore.ModelMark(one), "0.30 avx2", 6144, "read."),
            ];
            return Task.FromResult(names.Distinct().Count() == 5 && names[0] == PrefixStore.NameFor(PrefixStore.ModelMark(one), "0.30 avx2", 6144, "read"));
        });

        await Check("builtin grammar: a word list goes to the engine in plain ASCII, so a Chinese Windows reads the same as an English one (12-26)", () => Task.FromResult(
            GreedyGrammarSampler.InAscii("title ::= \"问助手\" | \"Today \U0001F600\"") == "title ::= \"\\u95EE\\u52A9\\u624B\" | \"Today \\U0001F600\"" && GreedyGrammarSampler.InAscii("a ::= \"b\"") == "a ::= \"b\""));

        await Check("builtin prefix files: six stay and the one used longest ago goes; a write that breaks off leaves the old file and nothing half", () =>
        {
            var folder = Folder();
            var store = new PrefixStore(folder);
            for (byte i = 0; i < PrefixStore.Most; i++)
            {
                if (!store.Keep("n" + i, Content(i))) return Task.FromResult(false);
                File.SetLastWriteTimeUtc(Path.Combine(folder, $"n{i}.prefix"), DateTime.UtcNow.AddHours(i - 10));
            }

            var used = new PrefixStore(folder).Find("n0"); // the oldest one is used again, in another run of the program
            var kept = store.Keep("n6", Content(6));
            var broken = store.Keep("n6", path =>
            {
                File.WriteAllText(path, "half");
                throw new IOException("the disk is full");
            });
            var files = Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).Order().ToList();
            var content = File.ReadAllBytes(Path.Combine(folder, "n6.prefix"));
            Console.WriteLine("      " + string.Join(", ", files));
            return Task.FromResult(used is not null && kept && !broken && files.SequenceEqual(["n0.prefix", "n2.prefix", "n3.prefix", "n4.prefix", "n5.prefix", "n6.prefix"])
                                   && content.Take(5000).All(b => b == 6) && new PrefixStore(folder).Find("n6") is not null);
        });

        await Check("builtin prefix files: one that is cut short, changed or empty is not handed over but taken away, and a folder that cannot be used is no error", () =>
        {
            var folder = Folder();
            var store = new PrefixStore(folder);
            var results = new List<bool>();
            foreach (var harm in new Action<string>[]
                     {
                         p => { using var f = File.OpenWrite(p); f.SetLength(3000); },
                         p => { using var f = File.OpenWrite(p); f.Position = 2500; f.WriteByte(99); },
                         p => File.WriteAllBytes(p, []),
                     })
            {
                var path = Path.Combine(folder, "x.prefix");
                var whole = store.Keep("x", Content(7)) && store.Find("x") == path;
                harm(path);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));
                results.Add(whole && store.Find("x") is null && !File.Exists(path));
            }

            var blocked = Path.Combine(folder, "a-file");
            File.WriteAllText(blocked, "not a folder");
            var none = new PrefixStore(Path.Combine(blocked, "under-it"));
            Console.WriteLine($"      taken away: {string.Join(", ", results)}");
            return Task.FromResult(results.All(r => r) && !none.Keep("x", Content(1)) && none.Find("x") is null);
        });

        if (Environment.GetEnvironmentVariable("COGNICUSTOS_LIVE_GGUF") is not { Length: > 0 } gguf)
        {
            Console.WriteLine("  -- the built-in model's instructions with a real model: not run (COGNICUSTOS_LIVE_GGUF names no model file)");
            return;
        }

        var kept = Folder();
        var short1 = IntentFrame.Output;
        var frame = PromptCatalog.Segment(PromptKeys.IntentFrame, "prefix");
        var second = "You sort sentences of a student. Answer with the form only.\n" + frame[..(frame.Length / 2)];
        (string System, string User)[] asked = [(frame, "move the group meeting to Thursday 3 pm"), (second, "delete the dentist on Friday")];

        async Task<List<(string Path, string Answer)>> Run(string? folder, int rounds)
        {
            using var model = new LlamaModelProvider(gguf) { PrefixFolder = folder };
            var got = new List<(string, string)>();
            for (var i = 0; i < rounds; i++)
                foreach (var (system, user) in asked)
                {
                    var answer = await model.CompleteConstrainedAsync(system, user, short1);
                    got.Add((LlamaModelProvider.LastFramePath!, answer));
                }

            return got;
        }

        bool Is(List<(string Path, string Answer)> run, string title, params string[] paths)
        {
            Console.WriteLine($"      {title}: {string.Join(", ", run.Select(r => r.Path))}");
            return run.Select(r => r.Path).SequenceEqual(paths);
        }

        List<(string Path, string Answer)> first = [];
        bool Same(List<(string Path, string Answer)> run) => run.Select((r, i) => r.Answer == first[i % 2].Answer).All(s => s);

        await Check("builtin prefix, real model: two instructions used in turn are each computed once, with files and without, and the answers do not change", async () =>
        {
            first = await Run(kept, 2);
            var memory = await Run(null, 2);
            foreach (var (_, answer) in first.Take(2)) Console.WriteLine("      " + answer);
            string[] paths = ["prefix built", "prefix built", "read back", "read back"];
            return Is(first, "with files", paths) && Is(memory, "in memory", paths) && Same(first) && Same(memory) && first[0].Answer != first[1].Answer && Directory.GetFiles(kept).Length == 2;
        });

        await Check("builtin prefix, real model: the next start reads both back and answers word for word the same; damaged and exchanged files are computed anew", async () =>
        {
            var next = await Run(kept, 1);
            var files = new DirectoryInfo(kept).GetFiles().OrderByDescending(f => f.Length).ToList();
            using (var f = files[0].OpenWrite())
            {
                f.Position = f.Length / 2;
                f.Write(new byte[4096].Select(_ => (byte)0x5A).ToArray());
            }

            var damaged = await Run(kept, 1);
            // a whole file under the name of another instruction: the count of its tokens gives it away
            File.Copy(files[1].FullName, files[0].FullName, overwrite: true);
            var exchanged = await Run(kept, 1);
            var after = await Run(kept, 1);
            return Is(next, "next start", "read back", "read back") && Is(damaged, "one damaged", "prefix built", "read back") && Is(exchanged, "one exchanged", "prefix built", "read back")
                   && Is(after, "after that", "read back", "read back") && Same(next) && Same(damaged) && Same(exchanged) && Same(after);
        });
    }
}
