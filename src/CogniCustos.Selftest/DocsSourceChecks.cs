using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 42 D (38's 1-9): /docs finds the source file a question is about, R11 (file names) and R12 (Chinese words). Made-up files, and the real tree read only.</summary>
internal static partial class Program
{
    private static async Task DocsSourceChecksAsync()
    {
        // outside this build's bin folder: the index leaves out every path through bin and obj
        static string Own(string name) => Path.Combine(Path.GetTempPath(), "cc-" + name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        var real = SelfDocsLayout.Resolve(AppContext.BaseDirectory);

        await Check("docs source 42 D (R11, R12): a word in the file name 3, in the text 1; plurals; module table and topic rows; frame words left out; README first", async () =>
        {
            var root = Own("docs-source");
            try
            {
                var src = Path.Combine(root, "src");
                var guide = Path.Combine(root, "guide");
                Directory.CreateDirectory(src);
                Directory.CreateDirectory(guide);
                File.Copy(Path.Combine(real.GuideRoot!, SelfDocs.ModulesFile), Path.Combine(guide, SelfDocs.ModulesFile));
                void Source(string name, string head) => File.WriteAllText(Path.Combine(src, name), head + "\npublic static class Made { }\n");
                Source("ReminderLog.cs", "/// <summary>Which notices were shown, and when.</summary>");
                Source("ReminderRules.cs", "/// <summary>When a notice is due.</summary>");
                Source("PortalService.cs", "/// <summary>Where is the portal read: it is implemented here, with the reminder of a card.</summary>");
                Source("ReaderEvidence.cs", "/// <summary>What the reader shows beside a passage.</summary>");
                Source("KnowledgeStore.cs", "/// <summary>Stored material of a course.</summary>");
                Source("McpServer.cs", "/// <summary>Tools for other programs.</summary>");
                Source("RoomBooking.cs", "/// <summary>Which room and hall: the venue and its location.</summary>");
                Source("ChineseNotes.cs", "// 在这里实现：哪里都有，是的");
                var readme = Path.Combine(root, "README.md");
                File.WriteAllText(readme, "# Made up\n\n## Portal\n\nThe portal is read once a day.\n");
                var docs = new SelfDocs(new SelfDocsLayout(root, guide, [src], readme));
                await docs.IndexAsync();

                var problems = new List<string>();
                void Expect(string query, Func<IReadOnlyList<string>, bool> ok, string why)
                {
                    var found = docs.SearchSource(query, 5).Select(h => h.Source).ToList();
                    Console.WriteLine($"      {query} -> {string.Join(", ", found)}");
                    if (!ok(found)) problems.Add($"{query}: {why}");
                }

                static bool RemindersFirst(IReadOnlyList<string> f) => f.Count >= 2 && f.Take(2).All(s => s.StartsWith("Reminder", StringComparison.Ordinal));
                Expect("where is the reminder implemented", RemindersFirst, "the two Reminder files first, not the file whose text has all five words");
                Expect("where are reminders implemented", RemindersFirst, "the plural finds them too");
                Expect("提醒在哪里实现", f => RemindersFirst(f) && !f.Contains("RoomBooking.cs") && !f.Contains("ChineseNotes.cs"),
                    "提醒 is reminder by the module table; 在哪 is not venue or room here; the Chinese characters are not search words");
                Expect("资料精读在哪里实现", f => f.FirstOrDefault() == "ReaderEvidence.cs" && !f.Contains("KnowledgeStore.cs"), "资料精读 is the reader, not also 资料");
                Expect("资料在哪里实现", f => f.FirstOrDefault() == "KnowledgeStore.cs" && !f.Contains("ReaderEvidence.cs"), "资料 is knowledge, material");
                Expect("MCP 在哪里实现", f => f.FirstOrDefault() == "McpServer.cs" && !f.Contains("ChineseNotes.cs"), "its own Latin letters, without the Chinese characters");
                Expect("where is the portal implemented", f => f.Count >= 2 && f[0].StartsWith("README.md", StringComparison.Ordinal) && f[1] == "PortalService.cs",
                    "README first (design 05, U9), then the portal file");
                Expect("where is it", f => f.SkipWhile(s => s.StartsWith("README.md", StringComparison.Ordinal)).FirstOrDefault() == "PortalService.cs",
                    "when only frame words are left, all the words count, as before");

                void Same(string what, IReadOnlyList<string> got, params string[] want)
                {
                    if (!got.SequenceEqual(want)) problems.Add($"{what}: [{string.Join(", ", got)}], wanted [{string.Join(", ", want)}]");
                }

                Same("name of CogniCustosRuntime.ChangeMissing.cs", SelfDocs.NameWords("src/CogniCustos.Core/CogniCustosRuntime.ChangeMissing.cs"), "cogni", "custo", "runtime", "change", "missing");
                Same("name of ICSWriter.cs", SelfDocs.NameWords("Views/ICSWriter.cs"), "ics", "writer");
                Same("name of ShellView.axaml.cs", SelfDocs.NameWords("ShellView.axaml.cs"), "shell", "view", "axaml");
                Same("name of a README section", SelfDocs.NameWords("README.md › Portal"));
                Same("singular", new[] { "Reminders", "entries", "class", "status", "analysis", "is", "notes" }.Select(SelfDocs.Singular).ToList(),
                    "reminder", "entry", "class", "status", "analysis", "is", "note");

                foreach (var p in problems) Console.WriteLine($"      ! {p}");
                return problems.Count == 0;
            }
            finally { Drop(root); }
        });

        await Check("docs source 42 D (R11, R12): on this program's own tree, the reminder question finds reminder files; the module table is the design's", async () =>
        {
            var problems = new List<string>();
            var table = File.ReadAllLines(Path.Combine(real.GuideRoot!, SelfDocs.ModulesFile)).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
            var want = new[]
            {
                "提醒\treminder", "日历\tcalendar schedule", "待确认\tpending approval", "资料\tknowledge material", "邮件\tmail", "门户\tportal",
                "语音\tvoice speech", "识图\timage vision", "更新\tupdate", "云端\tcloud", "学习计划\tstudy plan", "资料精读\treader",
            };
            if (!table.SequenceEqual(want)) problems.Add($"modules.tsv: {string.Join(" | ", table)}");

            var docs = new SelfDocs(real);
            await docs.IndexAsync();
            foreach (var query in new[] { "where is the reminder implemented", "提醒是在哪里实现的" })
            {
                var source = docs.SearchSource(query, 5).Where(h => !h.Source.StartsWith("README", StringComparison.Ordinal)).Take(3).Select(h => h.Source).ToList();
                Console.WriteLine($"      {query} -> {string.Join(", ", source)}");
                if (source.Count < 3 || !source.All(s => Path.GetFileName(s).Contains("Remind", StringComparison.Ordinal)))
                    problems.Add($"{query}: the first three source files are not all reminder files");
            }

            foreach (var p in problems) Console.WriteLine($"      ! {p}");
            return problems.Count == 0;
        });

        await Check("docs source 42 D (R13): asked in the conversation, three files with their first comment line; not found and no source are said; other questions go on", async () =>
        {
            var problems = new List<string>();
            var docs = new SelfDocs(real);
            await docs.IndexAsync();
            foreach (var (ask, name) in new[]
            {
                ("提醒是在哪里实现的？", "Remind"), ("日历的代码在哪个文件里", "Calendar"), ("邮件功能的源码在哪个文件", "Mail"), ("这个程序的学习计划写在哪个文件？", "Plan"),
                ("where is the reminder implemented?", "Remind"), ("Which source file is the study plan in?", "Plan"), ("what file implements the portal in this app", "Portal"),
            })
            {
                var asks = docs.AsksWhereWritten(ask);
                var files = docs.SourceFiles(ask).Files;
                Console.WriteLine($"      {ask} -> {string.Join(" | ", files.Select(f => $"{f.Path}: {(f.About.Length > 60 ? f.About[..60] : f.About)}"))}");
                if (!asks) problems.Add($"{ask}: not read as a question about the source");
                if (files.Count != 3 || !Path.GetFileName(files[0].Path).Contains(name, StringComparison.Ordinal)) problems.Add($"{ask}: the first of three is no {name} file");
                if (files.Any(f => f.About.Length == 0 || f.About.Contains('<') || f.Path.Contains("Selftest", StringComparison.Ordinal))) problems.Add($"{ask}: a file with no comment line, a tag left in it, or a test");
            }

            foreach (var other in new[]
            {
                "提醒怎么关掉？", "我的资料在哪个文件里讲了日历算法", "讲义里哪里讲了快速排序的实现", "梯度更新在哪里实现", "明天的讲座在哪里", "会议在哪个教室", "作业的代码交到哪里",
                "Where is image segmentation implemented?", "how is cloud computing implemented", "Where is the lab held on Friday?", "Which lecture explains how a scheduler is implemented?",
                // review 12-23: a course's code, a hand-in, where data is kept, other software
                "哪门课的代码是 CPT111", "门户里课程代码在哪里看", "我的数据存在哪个文件夹", "邮件附件保存在哪个文件夹", "where are my reminders stored", "Which file is my calendar saved in?",
                "Which course code is in the portal?", "Which Python module implements the calendar class?", "Where is the reader-writer lock implemented in the Linux kernel?", "资料文件夹里的源文件在哪里打开",
                "where can I see my calendar", "write source code for quicksort", "how do I update my source code",
            })
                if (docs.AsksWhereWritten(other)) problems.Add($"{other}: read as a question about the source");

            if (docs.SourceFiles("这个程序的番茄钟在哪里实现") is not { Files.Count: 0 }) problems.Add("番茄钟: a file for something the program has not");
            if (SelfDocs.FirstComment("using X;\n// plain\n/// <summary>\n/// Reads <see cref=\"ReminderLog\"/> once.\n") != "Reads ReminderLog once.") problems.Add("first comment: the summary's line with its tag taken out");
            if (SelfDocs.FirstComment("/// <summary>\n/// One that goes on\n/// to the next line. And more.\n/// </summary>") != "One that goes on to the next line.") problems.Add("first comment: the whole first sentence");
            if (SelfDocs.FirstComment("// only this\ncode") != "only this" || SelfDocs.FirstComment("code") != string.Empty) problems.Add("first comment: a plain one, or none");
            var bare = new SelfDocs(new SelfDocsLayout(real.Base, real.GuideRoot, [], null));
            await bare.IndexAsync();
            if (bare.HasSource || !docs.HasSource || !bare.AsksWhereWritten("提醒在哪里实现")) problems.Add("a copy with no source");

            // before the files are read there is nothing to say about them, "carries no source files" least of all
            if (docs.Indexed is false || new SelfDocs(real).Indexed) problems.Add("Indexed: only once the files were read");
            var rt = CogniCustosRuntime.Create(Path.Combine(AppContext.BaseDirectory, "source-asked-" + Guid.NewGuid().ToString("N")[..6]));
            rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
            await rt.Manual.IndexAsync();
            foreach (var plan in new[] { "提醒我明天问老师日历的代码写在哪个文件里", "Remind me tomorrow to ask where the reminder is implemented" })
                if ((await rt.ChatReplyAsync(plan)).Route?.Basis == "source-asked") problems.Add($"{plan}: answered from the source");
            if ((await rt.ChatReplyAsync("提醒是在哪里实现的？")).Route?.Basis != "source-asked") problems.Add("提醒是在哪里实现的？: not answered from the source");

            foreach (var p in problems) Console.WriteLine($"      ! {p}");
            return problems.Count == 0;
        });
    }
}
