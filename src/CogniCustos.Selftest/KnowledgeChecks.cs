using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Design 06 (8.1, P1 part): sources under an answer, review points in the knowledge base, removing a material.</summary>
internal static partial class Program
{
    private static async Task KnowledgeChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        static long Scalar(CogniCustosRuntime rt, string sql)
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(rt.Root, "state", "cognicustos.db") }.ToString());
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }

        const string Pdf = @"C:\made-up\SAD lecture 3.pdf";
        string[] pages = ["课程介绍。", "用例图描述参与者和系统之间的交互。参与者是系统外部的角色。", "include 一定执行；extend 有条件。"];

        await Check("sources: an answer carries where it came from, apart from its notes", async () =>
        {
            var folder = Own("sources");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                var stored = rt.Knowledge.Import(new MaterialImport("SAD lecture 3.pdf", "material", Pdf, pages));
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"参与者是系统外部的角色。"}"""));
                var reply = await rt.ChatReplyAsync("什么是参与者？");
                var source = reply.Sources.SingleOrDefault();
                Console.WriteLine($"      sources {reply.Sources.Count}: {source?.Name} p.{source?.Page} passage {source?.PassageId}; notes {reply.Notes.Count}");
                return source is { Name: "SAD lecture 3.pdf", Page: 2, Kind: "material", Via: "keyword" } && source.DocumentId == stored.Id
                       && source.PassageId is not null && !reply.Notes.Any(n => n.Contains("SAD lecture"))
                       && reply.Combined.Contains("SAD lecture 3.pdf 第 2 页");
            }
            finally { Drop(folder); }
        });

        await Check("sources: one tag per document and page, in the order used; a removed material is not offered", async () =>
        {
            var folder = Own("sourcesorder");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                var a = rt.Knowledge.Import(new MaterialImport("A notes.pdf", "material", @"C:\made-up\A notes.pdf",
                    ["参与者是系统外部的角色。", "参与者可以是人，也可以是别的系统。\n\n参与者和系统交互。"]));
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"参与者在系统外部。"}"""));
                var first = await rt.ChatReplyAsync("参与者是什么？");
                rt.Knowledge.Delete(a.Id);
                var after = await rt.ChatReplyAsync("参与者是什么？");
                var keys = first.Sources.Select(s => (s.DocumentId, s.Page)).ToList();
                Console.WriteLine($"      first: {string.Join(", ", first.Sources.Select(s => s.Name + " p." + s.Page))}; after removal {after.Sources.Count}");
                return first.Sources.Count >= 1 && keys.Distinct().Count() == keys.Count && after.Sources.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("sources: nothing found says knowledge base, and names keyword search", async () =>
        {
            var folder = Own("sourcesnone");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.Knowledge.Import(new MaterialImport("SAD lecture 3.pdf", "material", Pdf, pages));
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"它反射太阳光。"}"""));
                var reply = await rt.ChatReplyAsync("月亮为什么会发光？");
                // design 23, R14: the not-found note is T1 now, first above the answer, without the keyword sentence
                var note = reply.Notes.FirstOrDefault(n => n.Contains("你的资料里没查到相关内容"));
                Console.WriteLine($"      {note}");
                return note is not null && reply.Notes[0] == note && !note.Contains("按关键词查找") && !reply.Notes.Any(n => n.Contains("资料库")) && reply.Sources.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("review: a kept point is found by search, a rewrite replaces it, a removal takes it out", async () =>
        {
            var folder = Own("reviewkb");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var item = rt.Study.ReviewAdd(Pdf, "SAD lecture 3", 4, "什么是泛化", "泛化表示子用例继承父用例的行为。", KeyPointKinds.Model, "", "一大段讲解");
                var found = await rt.Knowledge.SearchAsync("泛化 继承", 3);
                var document = rt.Knowledge.Documents().FirstOrDefault(d => d.Kind == "review");
                rt.Study.ReviewUpdateKeyPoint(item.Id, "子用例沿用父用例的步骤，叫作特化关系。");
                var oldWords = await rt.Knowledge.SearchAsync("泛化 继承 父用例 行为", 3);
                var newWords = await rt.Knowledge.SearchAsync("特化 步骤", 3);
                rt.Study.ReviewRemove(item.Id);
                var gone = await rt.Knowledge.SearchAsync("特化 步骤", 3);
                var documentsAfter = rt.Knowledge.Documents().Count(d => d.Kind == "review");
                Console.WriteLine($"      found {found.Count} p.{found.FirstOrDefault()?.Page} in '{document?.Name}'; old words {oldWords.Count(h => h.Text!.Contains("继承"))}; new {newWords.Count}; after removal {gone.Count}, review materials {documentsAfter}");
                return found.Count == 1 && found[0].Page == 4 && document is { Name: "SAD lecture 3（复习表）", Pages: 0, Path: Pdf }
                       && !found[0].Text!.Contains("一大段讲解") && oldWords.All(h => !h.Text!.Contains("继承"))
                       && newWords.Count == 1 && gone.Count == 0 && documentsAfter == 0;
            }
            finally { Drop(folder); }
        });

        await Check("review: the sheet and the knowledge base change together or not at all", () =>
        {
            var folder = Own("reviewtx");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(rt.Root, "state", "cognicustos.db") }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "CREATE TRIGGER fail_review BEFORE INSERT ON kb_passages WHEN NEW.review_item_id IS NOT NULL BEGIN SELECT RAISE(ABORT, 'made-up failure'); END;";
                    cmd.ExecuteNonQuery();
                }

                var threw = false;
                try { rt.Study.ReviewAdd(Pdf, "SAD lecture 3", 4, "问题", "要点。", KeyPointKinds.Model, "", "讲解"); }
                catch (SqliteException) { threw = true; }
                var rows = rt.Study.ReviewItems().Count;
                Console.WriteLine($"      threw {threw}; review rows {rows}");
                return Task.FromResult(threw && rows == 0);
            }
            finally { Drop(folder); }
        });

        await Check("review: start-up brings older points in and removes strays", () =>
        {
            var folder = Own("reviewsync");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var db = Path.Combine(rt.Root, "state", "cognicustos.db");
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    // a point from before this batch (not in the knowledge base), and a stray passage for a point long gone
                    cmd.CommandText = """
                        INSERT INTO review_items(path, doc_title, page, question, key_point, key_point_kind, excerpt, answer, created_at, source_ref)
                        VALUES ('C:\made-up\old.pdf', 'old', 2, '', '一条旧的要点。', 'model', '', '', '2026-11-30T00:00:00Z', 'reader:x');
                        INSERT INTO kb_documents(name, kind, path, pages, empty_pages, imported_at, author, source_ref, representation, visibility)
                        VALUES ('stray（复习表）', 'review', 'C:\made-up\stray.pdf', 0, '', '2026-11-30T00:00:00Z', 'model', 'review:x', 'summary', 'K');
                        INSERT INTO kb_passages(doc_id, page, ord, text, review_item_id) VALUES (last_insert_rowid(), 1, 999, '不该在的要点', 999);
                        """;
                    cmd.ExecuteNonQuery();
                }

                SqliteConnection.ClearAllPools();
                var again = CogniCustosRuntime.Create(folder);   // start-up reconciles
                var reviewDocs = again.Knowledge.Documents().Where(d => d.Kind == "review").Select(d => d.Name).ToList();
                var strays = Scalar(again, "SELECT COUNT(*) FROM kb_passages WHERE review_item_id = 999;");
                var second = again.KnowledgeStore!.ReconcileReview(again.Study.ReviewItems());
                Console.WriteLine($"      review materials: {string.Join(", ", reviewDocs)}; strays {strays}; a second pass changes {second}");
                return Task.FromResult(reviewDocs.SequenceEqual(new[] { "old（复习表）" }) && strays == 0 && second == 0);
            }
            finally { Drop(folder); }
        });

        await Check("knowledge: removing a document removes its passages and index rows; a confirmed AI summary is listed as a summary", async () =>
        {
            var folder = Own("kbremove");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var stored = rt.Knowledge.Import(new MaterialImport("SAD lecture 3.pdf", "material", Pdf, pages));
                var before = Scalar(rt, $"SELECT COUNT(*) FROM kb_passages WHERE doc_id = {stored.Id};");
                rt.Knowledge.Delete(stored.Id);
                var passages = Scalar(rt, $"SELECT COUNT(*) FROM kb_passages WHERE doc_id = {stored.Id};");
                var index = Scalar(rt, "SELECT COUNT(*) FROM kb_search;");
                var vectors = Scalar(rt, "SELECT COUNT(*) FROM kb_vectors;");
                var stage = await rt.Tools.InvokeAsync("kb.index", new Dictionary<string, string> { ["source"] = "需求分析", ["text"] = "需求分为功能需求和非功能需求。" });
                var proposal = rt.Gate.Pending().Last();
                var applied = ((ApprovalGate)rt.Gate).Approve(proposal.Id);
                var summary = rt.Knowledge.Documents().FirstOrDefault(d => d.Kind == "summary");
                Console.WriteLine($"      passages {before} -> {passages}; index {index}; vectors {vectors}; summary '{summary?.Name}' ({summary?.Author})");
                return before > 0 && passages == 0 && index == 0 && vectors == 0 && stage.Ok && applied.Ok && summary is { Author: "model" };
            }
            finally { Drop(folder); }
        });

        await Check("knowledge (12-17): a mail put in with 收录 is called by its title wherever its passages are read (the prompt, the answer's sources and their line, the kb.search tool, the global search, the request record); it stays stored as raw:<id>", async () =>
        {
            var folder = Own("label");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                var mail = rt.Raw.Put("email", "Thunderbird · ABC/Inbox", "The ABC123 lab test moves to Thursday at 3 pm in room DK B.",
                    "ABC123 lab test moved");
                var raw = "raw:" + mail.Id;
                var accepted = (await rt.AcceptRawAsync(mail.Id)).Ok;
                var model = new ScriptedChatProvider("""{"action":"answer","text":"It moves to Thursday."}""");
                rt.AddModel(model);
                var reply = await rt.ChatReplyAsync("What is the ABC123 lab test?");
                var prompt = string.Join("\n", model.Users);
                var tool = await rt.CallToolAsync("kb.search", new Dictionary<string, string> { ["query"] = "ABC123 lab test" });
                var found = await rt.Search.SearchAsync("Thursday");
                var record = (rt.Sandbox as SandboxStore)?.Requests(5).FirstOrDefault()?.Retrieved ?? [];

                var passage = prompt.Split('\n').FirstOrDefault(l => l.StartsWith("[1] ", StringComparison.Ordinal)) ?? "";
                var inPrompt = passage.StartsWith("[1] " + mail.Title, StringComparison.Ordinal) && !prompt.Contains(raw);
                var inSources = reply.Sources is [{ } source] && source.Name == mail.Title && source.SourceRef == raw;
                var inLine = reply.Combined.Contains(mail.Title) && !reply.Combined.Contains(raw);
                var inTool = tool.Content.Contains("[" + mail.Title) && !tool.Content.Contains(raw);
                var inSearch = found.Any(h => h.Kind == SearchKind.Material && h.Title == mail.Title) && found.All(h => !h.Title.Contains(raw));
                var inRecord = record.Any(r => r.StartsWith(mail.Title, StringComparison.Ordinal)) && record.All(r => !r.Contains(raw));
                var stored = rt.KnowledgeStore?.Documents().Any(d => d.Name == raw) == true;
                Console.WriteLine($"      accepted {accepted}, stored as {raw} {stored}; prompt {inPrompt}, sources {inSources}, line {inLine}, tool {inTool}, global search {inSearch}, record {inRecord}");
                Console.WriteLine($"      the prompt's passage: {(passage.Length > 60 ? passage[..60] + "…" : passage)}");
                return accepted && stored && inPrompt && inSources && inLine && inTool && inSearch && inRecord;
            }
            finally { Drop(folder); }
        });

        await Check("knowledge (12-19, pending line 922): a mail or page put in with 收录 is matched by its title, taken whole; a file by its name as before", async () =>
        {
            var own = Own("label-match");
            Directory.CreateDirectory(own);
            try
            {
                const string moved = "It moves to Thursday at 3 pm in room DK B.";
                var titles = new Dictionary<string, string> { ["raw:7"] = "ABC123 lab test moved", ["raw:8"] = "Week 5. Lab moved to Thursday" };
                var kb = new SqliteKnowledgeBase(Path.Combine(own, "kb.db")) { Label = n => titles.GetValueOrDefault(n) };
                kb.Import(new MaterialImport("raw:7", "material", null, [moved]));
                kb.Import(new MaterialImport("raw:8", "material", null, ["Bring your coat; the room is DK C."]));
                // the asked words other than "Thursday" are only in the mail's title
                var byTitle = await kb.SearchAsync("Is the ABC123 lab test on Thursday?");
                var widened = await kb.SearchWidenedAsync("ABC123 lab test", GlossaryMatch.None, ["room"], 3);
                // a full stop in a title is no extension: "Lab moved to Thursday" still counts after "Week 5."
                var whole = await kb.SearchAsync("lab moved Thursday coat");
                // with no title to give, the stored raw:<id> is all there is, as before: the same question finds nothing
                var plain = new SqliteKnowledgeBase(Path.Combine(own, "kb2.db"));
                plain.Import(new MaterialImport("raw:7", "material", null, [moved]));
                var unnamed = await plain.SearchAsync("Is the ABC123 lab test on Thursday?");
                plain.Import(new MaterialImport("ABC123 lab test.pdf", "material", null, [moved]));
                var file = await plain.SearchAsync("Is the ABC123 lab test on Thursday?");
                string Names(IReadOnlyList<KnowledgeHit> hits) => "[" + string.Join(" | ", hits.Select(h => h.Source)) + "]";
                Console.WriteLine($"      by title {Names(byTitle)}, widened {Names(widened)}, whole title {Names(whole)}; no title {Names(unnamed)}, file {Names(file)}");
                return byTitle is [{ Source: "ABC123 lab test moved" }] && widened is [{ Source: "ABC123 lab test moved" }]
                    && whole.Any(h => h.Source == "Week 5. Lab moved to Thursday") && unnamed.Count == 0
                    && file is [{ Source: "ABC123 lab test.pdf" }];
            }
            finally { Drop(own); }
        });

        await Check("schema: v17 adds the review link, the vector table and the raw link", () =>
        {
            var folder = Own("schema17");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var version = Scalar(rt, "PRAGMA user_version;");
                var reviewColumn = Scalar(rt, "SELECT COUNT(*) FROM pragma_table_info('kb_passages') WHERE name = 'review_item_id';");
                var vectors = Scalar(rt, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'kb_vectors';");
                var raw = Scalar(rt, "SELECT COUNT(*) FROM pragma_table_info('raw_artifacts') WHERE name = 'proposal_id';");
                Console.WriteLine($"      version {version}; review link {reviewColumn}; vectors table {vectors}; raw link {raw}");
                return Task.FromResult(version == SqliteSchema.Version && reviewColumn == 1 && vectors == 1 && raw == 1);
            }
            finally { Drop(folder); }
        });
    }
}
