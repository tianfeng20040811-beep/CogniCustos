using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Design 46, 2-4: the terms of a textbook: taken by rules, kept with the book, looked up, translated on a click, gone with the book.</summary>
internal static partial class Program
{
    /// <summary>A made-up book of 30 pages: title, contents, 25 pages with one special sentence each, two glossary pages in three shapes, an index.</summary>
    private static (List<IReadOnlyList<string>> Pages, Dictionary<string, int> At) MadeUpBook(TextbookFixture.Book b)
    {
        var chinese = b.Joiner.Length == 0;
        var special = b.Defined.Select(d => d.Sentence).Concat(b.LookAlikes).ToList();
        var pages = new List<IReadOnlyList<string>>
        {
            new[] { chinese ? "弄清楚大家要什么" : "Finding Out What People Need" },
            new[] { b.Contents }.Concat(b.Titles.Select((t, i) => $"{i + 1}  {t}  {3 + i * 3}")).Append($"{b.Glossary}  28").Append($"{b.Index}  30").ToList(),
        };
        var at = new Dictionary<string, int>();
        for (var n = 3; n <= 27; n++)
        {
            var lines = new List<string>();
            if ((n - 3) % 3 == 0) lines.Add($"{(n - 3) / 3 + 1}  {b.Titles[(n - 3) / 3]}");
            for (var k = 0; k < 4; k++)
            {
                var para = Enumerable.Range(0, 4).Select(j => b.Filler[(n * 5 + k * 3 + j) % b.Filler.Length]).ToList();
                if (k == 2)
                {
                    var s = special[(n - 3) * 7 % 25];   // 7 and 25 share no factor: every sentence comes once
                    para.Insert(1 + n % 2, s);
                    at[s] = n;
                }

                lines.AddRange(Wrapped(string.Join(b.Joiner, para), chinese ? 40 : 88, chinese));
            }

            lines.Add(n.ToString());
            pages.Add(lines);
        }

        for (var part = 0; part < 2; part++)
        {
            var lines = new List<string>();
            if (part == 0) lines.Add(b.Glossary);
            for (var i = part * 10; i < part * 10 + 10; i++)
            {
                var (word, meaning) = b.Terms[i];
                if (i < 7) lines.AddRange(Wrapped(word + (chinese ? "：" : ": ") + meaning, chinese ? 30 : 60, chinese));
                else if (i < 14) lines.Add($"{word} — {meaning}");
                else lines.AddRange([word, meaning]);
            }

            lines.Add((28 + part).ToString());
            pages.Add(lines);
        }

        pages.Add([b.Index, .. b.Terms.Take(12).Select(t => t.Word).Concat(b.Defined.Take(8).Select(d => d.Word)).Order(StringComparer.Ordinal).Select((w, i) => $"{w}, {3 + i}, {i + 15}"), "30"]);
        return (pages, at);
    }

    private static IEnumerable<string> Wrapped(string text, int width, bool chinese)
    {
        if (chinese)
        {
            for (var i = 0; i < text.Length; i += width) yield return text.Substring(i, Math.Min(width, text.Length - i));
            yield break;
        }

        var line = string.Empty;
        foreach (var word in text.Split(' '))
        {
            if (line.Length > 0 && line.Length + word.Length + 1 > width)
            {
                yield return line;
                line = string.Empty;
            }

            line += (line.Length == 0 ? string.Empty : " ") + word;
        }

        if (line.Length > 0) yield return line;
    }

    private static IReadOnlyList<string> Text(IReadOnlyList<IReadOnlyList<string>> pages) => pages.Select(p => string.Join('\n', p)).ToList();

    private static async Task TextbookChecksAsync()
    {
        foreach (var (name, book) in new[] { ("English", TextbookFixture.English), ("Chinese", TextbookFixture.Chinese) })
            await Check($"textbook 2-4 (R2 to R4): a made-up {name} book gives its glossary, its defining sentences with their pages, and its index", () =>
            {
                var (pages, at) = MadeUpBook(book);
                var terms = TextbookTerms.Extract(TextbookTerms.Lines(Text(pages)));
                static string Bare(string s) => s.Replace(" ", string.Empty).ToLowerInvariant();
                var glossary = terms.Where(t => t.Source == BookTermSource.Glossary).ToList();
                var sentences = terms.Where(t => t.Source == BookTermSource.Sentence).ToList();
                // the word and its whole meaning, on the page it stands on
                var right = book.Terms.Where((t, i) => glossary.Any(g => g.Word == t.Word && Bare(g.Meaning) == Bare(t.Meaning) && g.Page == (i < 10 ? 28 : 29))).ToList();
                var defined = book.Defined.Where(d => sentences.Any(s => Bare(s.Word) == Bare(d.Word) && s.Page == at[d.Sentence] && Bare(s.Meaning) == Bare(d.Sentence))).ToList();
                var wrong = sentences.Where(s => !book.Defined.Any(d => Bare(d.Word) == Bare(s.Word) && s.Page == at[d.Sentence])).Select(s => s.Word).Concat(glossary.Where(g => book.Terms.All(t => t.Word != g.Word)).Select(g => g.Word)).ToList();
                var index = terms.Where(t => t.Source == BookTermSource.Index).ToList();
                var ok = right.Count >= 19 && defined.Count >= 12 && wrong.Count <= 2 && index.Count == 20 && index.All(t => t.Page == 30 && t.Meaning.Contains(','));
                Console.WriteLine($"      glossary {right.Count}/20, sentences {defined.Count}/15, wrong {wrong.Count} [{string.Join(", ", wrong)}], index {index.Count}"
                                  + (ok ? "" : "; missing " + string.Join(", ", book.Terms.Except(right).Select(t => t.Word).Concat(book.Defined.Except(defined).Select(d => d.Word)))));
                return Task.FromResult(ok);
            });

        await Check("textbook 2-4 (R4): what the trial on two real books taught the rule, in made-up sentences", () =>
        {
            var known = new[] { "ledger", "sprint", "tester", "caching", "backup", "server", "report", "rack" }.Select(DefinitionSentences.Form).ToHashSet();
            (string Sentence, string? Term)[] table =
            [
                ("A ledger is a shared, append-only list that every branch keeps a copy of.", "ledger"),
                ("A sprint is a short period, usually two weeks, that ends with something to show.", "sprint"),
                ("A tester is a person who looks for faults before the users do.", "tester"),
                ("As you have seen, caching is the practice of keeping a copy close to where it is needed.", "caching"),
                ("Rooms full of racks are known as Hall 2.0, and they are cooled at night.", "Hall 2.0"),
                ("What surrounds the machine and changes how it works is referred to as its setting.", "setting"),
                ("The idea of loose coupling refers to parts that can be changed one at a time.", "loose coupling"),
                ("“Quiet” hours refer to the time in which no jobs are started.", "Quiet hours"),
                ("The list is sometimes called a skip list [12].", "skip list"),
                // how something is, not what it is
                ("Backup is a priority because the disks that hold the data are old.", null),
                ("Backup is useful for offices that lose files.", null),
                ("A server is managed by a company that sells training.", null),
                ("Caching is another example of how a copy can save time that was lost.", null),
                // what is meant stands in another sentence, or is asked for
                ("This type of report refers to costs only.", null),
                ("This report is a list that nobody reads.", null),
                ("What term refers to a copy kept close by? a. cache b. ledger", null),
                ("The rack, a word used to refer to as a frame or shelf, is made of steel.", null),
                ("解耦是指让各个模块可以单独改动。", "解耦"),
                ("所谓解耦，就是不让一个模块知道另一个模块的细节。", "解耦"),
                ("循环中始终成立的条件称为不变量。", "不变量"),
                ("他的意思是指望大家明天交。", null), ("所谓的计划就是没有。", null), ("同学把它称为浪费时间。", null), ("这一次改到周五，称为第三次讨论。", null), ("你可以称为自己的那一份要收好。", null),
            ];
            var wrong = table.Select(t => (t.Sentence, t.Term, Got: DefinitionSentences.Of(t.Sentence, known)?.Term)).Where(t => t.Got != t.Term).ToList();
            foreach (var w in wrong) Console.WriteLine($"      {w.Sentence} → {w.Got ?? "none"}, not {w.Term ?? "none"}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("textbook 2-4 (R1, R6): terms come only when a file is stored as a textbook, stay on a re-import, and go with the book or the tick", () =>
        {
            var folder = Stage2Folder("book");
            try
            {
                Directory.CreateDirectory(folder);
                var problems = new List<string>();
                var kb = CogniCustosRuntime.Create(folder).KnowledgeStore!;
                var text = Text(MadeUpBook(TextbookFixture.English).Pages);
                var path = Path.Combine(folder, "Requirements.pdf");
                MaterialImport Import(bool? textbook) => new("Requirements.pdf", "material", path, text) { Textbook = textbook };

                var plain = kb.Import(Import(false));
                if (plain.Kind != "material" || kb.TermCount(plain.Id) != 0 || kb.TermsFor("Baseline").Count != 0) problems.Add($"not a textbook, yet {kb.TermCount(plain.Id)} terms");
                var book = kb.Import(Import(true));
                var many = kb.TermCount(book.Id);
                if (book.Kind != "textbook" || many < 28) problems.Add($"ticked: {book.Kind}, {many} terms");
                // the file changed and is read again without a question: it stays what it was (2-3)
                var again = kb.Import(Import(null));
                if (again.Kind != "textbook" || kb.TermCount(again.Id) != many) problems.Add($"read again: {again.Kind}, {kb.TermCount(again.Id)} terms");
                if (kb.TermsFor("Baseline") is not [{ Page: 28, Book: "Requirements.pdf" }]) problems.Add("Baseline: " + string.Join(" | ", kb.TermsFor("Baseline").Select(t => t.Meaning + " p" + t.Page)));
                // "elicitation" is in the index and in a sentence, "Actor" in the index and the glossary: the meaning is shown, not the page numbers as well
                if (kb.TermsFor("Elicitation").Any(t => t.Source == BookTermSource.Index) || kb.TermsFor("actors").Any(t => t.Source == BookTermSource.Index)) problems.Add("an index line beside a meaning");
                var off = kb.Import(Import(false));
                if (off.Kind != "material" || kb.TermsFor("Baseline").Count != 0) problems.Add($"tick taken off: {off.Kind}, {kb.TermsFor("Baseline").Count} left");
                var last = kb.Import(Import(true));
                var id = kb.TermsFor("Baseline")[0].Id;
                if (!kb.Delete(last.Id) || kb.TermsFor("Baseline").Count != 0 || kb.Term(id) is not null || TermRows(folder) != 0) problems.Add($"removed: {TermRows(folder)} rows left");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("textbook 2-4 (R5, R7, R8): a word is found by plural, spelling, short form and case; a paragraph takes at most five, the longest; the course's book first", () =>
        {
            var folder = Stage2Folder("look");
            try
            {
                Directory.CreateDirectory(folder);
                var problems = new List<string>();
                var kb = CogniCustosRuntime.Create(folder).KnowledgeStore!;
                long Book(string name, bool cloud, params string[] lines) =>
                    kb.Import(new MaterialImport(name, "material", Path.Combine(folder, name), ["Glossary\n" + string.Join('\n', lines)]) { Textbook = true, Cloud = cloud }).Id;
                var se = Book("CAT203 Software Engineering.pdf", true, "Unified Modeling Language (UML): A standard set of drawings for software.", "Use case: A story of how the system is used.",
                    "Use case diagram: A picture of all the use cases.", "Class: A plan for objects that are alike.", "Information Technology (IT): Computers and what runs on them.",
                    "Normalisation: Taking duplicate data out of tables.", "Actor: A role outside the system.", "Data dictionary: A list of every data item.");
                var ds = Book("CAT101 Programming.pdf", false, "Class: A type written by the programmer.", "Stack: A list read from one end.");

                void Finds(string selection, params string[] words)
                {
                    var got = kb.TermsFor(selection).Select(t => t.Word).ToList();
                    if (!got.SequenceEqual(words)) problems.Add($"「{selection}」 gave [{string.Join(", ", got)}]");
                }

                Finds("UML", "Unified Modeling Language (UML)");
                Finds("Unified Modelling Languages", "Unified Modeling Language (UML)");
                Finds("use cases", "Use case");
                Finds("the use case", "Use case");
                Finds("use case\ndiagram", "Use case diagram"); // boxed over the end of a line
                Finds("Normalization", "Normalisation");
                Finds("it");
                Finds("IT", "Information Technology (IT)");
                Finds("Class.", "Class", "Class");
                Finds("This sentence is far too long to be a word or a phrase of a book, so nothing is looked up for it.");
                Finds("");

                var first = kb.TermsFor("class", "CAT101")[0].Book;
                var other = kb.TermsFor("class", "CAT203")[0].Book;
                if (first != "CAT101 Programming.pdf" || other != "CAT203 Software Engineering.pdf") problems.Add($"first {first}, {other}");

                const string paragraph = "It helps when the use case diagram shows each actor. A class and a stack come later, the UML drawing and the data dictionary too; normalization is last.";
                var five = kb.TermsIn(paragraph).Select(t => t.Word).ToList();
                if (five.Count != 5 || five[0] != "Use case diagram" || five.Contains("Use case") || five.Contains("Information Technology (IT)")) problems.Add("paragraph: " + string.Join(", ", five));
                var cloud = kb.TermsIn("A class is on the stack.", cloud: true);
                if (cloud.Count != 1 || cloud[0].DocumentId != se) problems.Add("for a cloud model: " + string.Join(", ", cloud.Select(t => t.Word + " of " + t.Book)));
                if (kb.TermsIn("A class is on the stack.").Count != 2) problems.Add("for a local model the kept book is missing");
                if (kb.TermsIn("Nothing here.").Count != 0) problems.Add("terms for a paragraph without any");
                _ = ds;
                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("textbook 2-4 (rule 2): a definition is translated once, kept beside the book's words, and a book for this computer goes to a local model only", async () =>
        {
            var folder = Stage2Folder("said");
            try
            {
                Directory.CreateDirectory(folder);
                var problems = new List<string>();
                var rt = CogniCustosRuntime.Create(folder);
                var kb = rt.KnowledgeStore!;
                long Book(string name, bool cloud, string line) =>
                    kb.Import(new MaterialImport(name, "material", Path.Combine(folder, name), ["Glossary\n" + line + "\nActor: A role outside the system."]) { Textbook = true, Cloud = cloud }).Id;
                Book("Own.pdf", true, "Baseline: A version that has been agreed.");
                Book("Mailed.pdf", false, "Cohesion: How closely the parts of a module belong together.");
                StoredTerm Term(string word) => kb.TermsFor(word).Single(t => t.Word == word);

                var local = new LocalStub("**基线**：大家同意过的一个版本。");
                var router = (ModelRouter)rt.Models;
                router.AddFirst(local);
                var said = await rt.SayTermAsync(Term("Baseline"), "zh");
                if (said is not { Word: "基线", Meaning: "大家同意过的一个版本。", Language: "zh" }) problems.Add($"said: {said}");
                var kept = Term("Baseline");
                if (kept.Said != said || kept.Meaning != "A version that has been agreed.") problems.Add($"kept: {kept}");
                if (await rt.SayTermAsync(kept, "zh") != said || local.Calls != 1) problems.Add($"asked {local.Calls} times");
                // the student's word finds the book's, and the study glossary has the pair
                if (kb.TermsFor("基线") is not [{ Word: "Baseline" }]) problems.Add("基线 does not find Baseline");
                var row = StudyGlossary.Match("基线是什么意思", true, false, StudyGlossary.OwnRows(kb.SaidTerms())).Groups.FirstOrDefault(g => g.Found == "基线");
                if (row is null || !row.Sayings.SequenceEqual(["baseline"])) problems.Add("no glossary row for 基线");
                if (StudyGlossary.OwnRows([("Class", "Class"), ("UML", "图"), ("A", "甲乙")]).Count != 0) problems.Add("a pair that is no pair became a row");

                // a reply that is no translation is not kept
                foreach (var bad in new[] { "Cohesion: how the parts belong together.", "内聚", "", "内聚：" })
                {
                    if (CogniCustosRuntime.ReadSaid(bad, Term("Cohesion"), "zh") is { } taken) problems.Add($"「{bad}」 was taken as {taken}");
                }

                // a cloud model comes first: the book that came with a mail is not read out to it
                var cloud = new ScriptedCloud("内聚：云端写的一句话。");
                router.AddFirst(cloud);
                if (!rt.AnswersElsewhere) problems.Add("a cloud model in front, but the answer is said to stay here");
                var here = new LocalStub("内聚：模块里各部分联系得有多紧。", "local:here");
                router.Remove(local);
                if (await rt.SayTermAsync(Term("Cohesion"), "zh") is { } leaked) problems.Add($"with only a cloud model: {leaked}");
                router.Add(here);
                if (await rt.SayTermAsync(Term("Cohesion"), "zh") is not { Word: "内聚", Model: "local:here" } || cloud.Users.Count != 0) problems.Add($"a kept book: the cloud was asked {cloud.Users.Count} times, the local one {here.Calls}");
                if (await rt.SayTermAsync(kb.TermsFor("Actor").First(t => t.Book == "Own.pdf"), "zh") is null || cloud.Users.Count != 1) problems.Add($"an own book: the cloud was asked {cloud.Users.Count} times");
                router.Remove(cloud);
                if (rt.AnswersElsewhere) problems.Add("only a local model, but the answer is said to leave the computer");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally { Stage2Drop(folder); }
        });

        await Check("textbook 2-4 (R7): a paragraph to translate takes the book's words along as reference; a model under 7 billion parameters gets only how they were translated, right after the task; other actions get neither", async () =>
        {
            StoredTerm[] terms = [new(1, 1, "b", null, "Baseline", "A version that has been agreed.", 28, BookTermSource.Glossary, new TermSaid("基线", "大家同意过的版本。", "zh", "m"))];
            string User(string id)
            {
                const string text = "The baseline is dated and signed.";
                var request = new DocActionRequest("Notes.pdf", 3, text, text, id, null, ReaderActionCatalog.FormText, new ReadingPrefs(ReadingPrefs.Auto, ReadingPrefs.Standard, true)) { Terms = terms };
                var prompt = DocLecture.BuildActionPrompt(request, text, "")!.Value;
                return prompt.System + "\n" + prompt.User;
            }

            var with = User(ReaderActionCatalog.Translate);
            var ok = with.Contains("• Baseline", StringComparison.Ordinal) && with.Contains("基线", StringComparison.Ordinal) && with.Contains("A version that has been agreed.", StringComparison.Ordinal)
                     && !User(ReaderActionCatalog.Explain).Contains("A version that has been agreed.", StringComparison.Ordinal);
            if (!ok) Console.WriteLine("      " + with);
            // the real trial (12-24): a smaller model translates the meanings instead of the paragraph
            foreach (var (id, along) in new[] { ("builtin:qwen2.5-1.5b-instruct-q4_k_m", false), ("ollama:qwen2.5:1.5b", false), ("ollama:qwen2.5:3b", false), ("ollama:qwen2.5:7b", true), ("cloud:some-model", true) })
            {
                // the box alone stands in the student's turn; the words belong to the task (12-24)
                var (users, boxes) = (new List<string>(), new List<string>());
                var router = new ModelRouter();
                router.Add(new ShortReplyRecorder(users, boxes, id));
                const string text = "The baseline is dated and signed.";
                await new DocLecture(router).RunActionAsync(new DocActionRequest("Notes.pdf", 3, text, text, ReaderActionCatalog.Translate, null, ReaderActionCatalog.FormText,
                    new ReadingPrefs(ReadingPrefs.Auto, ReadingPrefs.Standard, true)) { Terms = terms });
                var pair = users.Count > 0 && users[0].Contains("Baseline 译作「基线」", StringComparison.Ordinal);
                if (users.Count > 0 && users[0].Contains("• Baseline", StringComparison.Ordinal) == along && pair != along
                    && boxes[0] == text + "\n\n译成：简体中文。") continue;
                Console.WriteLine($"      {id}: the meanings {(along ? "are missing" : "go along")}");
                ok = false;
            }

            // into English the words go to the 3B, not to a 1.5B: the trial of 12-24 had it write the words down and leave the paragraph out
            var before = PromptLanguage.Code;
            PromptLanguage.Set("en");
            foreach (var (id, words) in new[] { ("builtin:qwen2.5-1.5b-instruct-q4_k_m", false), ("ollama:qwen2.5:1.5b", false), ("ollama:qwen2.5:3b", true) })
            {
                var users = new List<string>();
                var router = new ModelRouter();
                router.Add(new ShortReplyRecorder(users, [], id));
                const string text = "基线定下来以后，每次改动都要先提申请，改完再测一遍。";
                await new DocLecture(router).RunActionAsync(new DocActionRequest("Notes.pdf", 3, text, text, ReaderActionCatalog.Translate, null, ReaderActionCatalog.FormText,
                    new ReadingPrefs(ReadingPrefs.Auto, ReadingPrefs.Standard, true)) { Terms = [terms[0] with { Word = "基线", Said = new TermSaid("agreed version", "-", "en", "m") }] });
                if (users.Count > 0 && users[0].Contains("like this: 基线 as \"agreed version\".", StringComparison.Ordinal) == words && !users[0].Contains("译作", StringComparison.Ordinal)) continue;
                Console.WriteLine($"      into English, {id}: the words {(words ? "are missing" : "go along")}");
                ok = false;
            }

            PromptLanguage.Set(before);

            // never translated by the student, or into another language: nothing is said of it
            foreach (var other in new[] { terms[0] with { Said = null }, terms[0] with { Said = new TermSaid("Garis dasar", "-", "ms", "m") } })
                if (DocLecture.BuildActionPrompt(new DocActionRequest("Notes.pdf", 3, "The baseline is dated.", "", ReaderActionCatalog.Translate, null, ReaderActionCatalog.FormText,
                        new ReadingPrefs(ReadingPrefs.Auto, ReadingPrefs.Standard, true)) { Terms = [other], TermWordsOnly = true }, "The baseline is dated.", "")!.Value.System is var none
                    && (none.Contains("译作", StringComparison.Ordinal) || none.Contains("Garis", StringComparison.Ordinal))) { Console.WriteLine("      " + none); ok = false; }
            return ok;
        });

        await Check("textbook 2-4: a database from before it gets the table, and its books keep their rows", () =>
        {
            var folder = Stage2Folder("up");
            try
            {
                Directory.CreateDirectory(folder);
                var kb = CogniCustosRuntime.Create(folder).KnowledgeStore!;
                kb.Import(new MaterialImport("Old book.pdf", "textbook", Path.Combine(folder, "Old book.pdf"), ["Glossary\nActor: A role outside the system.\nScope: What the project will deliver."]));
                SqliteConnection.ClearAllPools();
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "state", "cognicustos.db") }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "DROP TABLE terms; PRAGMA user_version = 23;";
                    cmd.ExecuteNonQuery();
                }

                SqliteConnection.ClearAllPools();
                var again = CogniCustosRuntime.Create(folder).KnowledgeStore!;
                var docs = again.Documents();
                var before = again.TermsFor("actor").Count;
                // its terms come when the student imports it again; nothing is read behind their back
                var id = again.Import(new MaterialImport("Old book.pdf", "material", Path.Combine(folder, "Old book.pdf"), ["Glossary\nActor: A role outside the system.\nScope: What the project will deliver."])).Id;
                var ok = docs is [{ Kind: "textbook" }] && before == 0 && again.TermCount(id) == 2;
                Console.WriteLine($"      {docs.Count} book, {before} terms before and {again.TermCount(id)} after it was imported again");
                return Task.FromResult(ok);
            }
            finally { Stage2Drop(folder); }
        });
    }

    private static int TermRows(string root)
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "state", "cognicustos.db"), Mode = SqliteOpenMode.ReadOnly }.ToString());
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM terms;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
