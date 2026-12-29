using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 55, step 5: the list of files from mail, deleting one, clearing them with the read text (R29), a file from mail in the
/// knowledge base kept from the cloud (R22, R23) and found by the search (R24). Made-up mails and models only.
/// </summary>
internal static partial class Program
{
    /// <summary>Takes one made-up mail's single file out into the store; the ledger row gives the folder and the list its mail.</summary>
    private static MailFile MfTakeOne(MailFileStore store, string db, string inbox, string id, string subject, string name, byte[] bytes)
    {
        var eml = Path.Combine(inbox, id + ".eml");
        File.WriteAllText(eml, MfMail(id + "@x", subject, (name, name.EndsWith(".txt", StringComparison.Ordinal) ? "text/plain" : "application/pdf", bytes, null)));
        MfLedger(db, $"mail:{id}@x", subject, "Made-up Lecturer");
        var row = store.Record($"mail:{id}@x", "eml:" + eml, MfParts(eml)).Single();
        var (outcome, file) = store.Take(row.Id);
        return outcome == MailTakeOutcome.Taken && file is not null ? file : throw new InvalidOperationException($"{id}: {outcome}");
    }

    private static void MfSent(string db, string key, string sentAt)
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString());
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE mail_messages SET sent_at = $s WHERE key = $k;";
        cmd.Parameters.AddWithValue("$s", sentAt);
        cmd.Parameters.AddWithValue("$k", key);
        cmd.ExecuteNonQuery();
    }

    private static async Task MailFileListChecksAsync()
    {
        var lecture = MfPdf(300_001, 5);
        var other = MfPdf(4_000, 9);
        var notes = "Bring a pen."u8.ToArray();

        await Check("mail files list: one row per content with the newest mail and how many carried it; the course from the subject; the attachment's own name for a kept \"(2)\"", () =>
        {
            var folder = Stage2Folder("mf5-list");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                var inbox = Directory.CreateDirectory(Path.Combine(folder, "inbox")).FullName;
                MfTakeOne(store, db, inbox, "m1", "ABC123 notes 1", "lecture.pdf", lecture);
                var second = MfTakeOne(store, db, inbox, "m2", "ABC123 notes 2", "lecture.pdf", lecture);
                var renamed = MfTakeOne(store, db, inbox, "m3", "ABC123 notes 3", "lecture.pdf", other);
                MfTakeOne(store, db, inbox, "m4", "Club news", "notes.txt", notes);
                MfSent(db, "mail:m2@x", "2026-12-16T10:00:00+08:00");
                var listed = store.Listed();
                var said = string.Join(", ", listed.Select(l => $"{l.File.Name}@{l.File.MailKey}x{l.Mails}/{l.Course ?? "none"}"));
                var problems = new List<string>();
                if (said != "notes.txt@mail:m4@xx1/none, lecture.pdf@mail:m3@xx1/ABC123, lecture.pdf@mail:m2@xx2/ABC123") problems.Add(said);
                var shared = listed.Single(l => l.File.Id == second.Id);
                if (shared is not { Subject: "ABC123 notes 2", Sender: "Made-up Lecturer" } || shared.Sent?.ToOffset(TimeSpan.FromHours(8)).Hour != 10)
                    problems.Add($"the mail: {shared.Subject} / {shared.Sender} / {shared.Sent}");
                if (renamed.Path != Path.Combine("ABC123", "lecture (2).pdf") || store.NameAt(renamed.Path!) != "lecture.pdf"
                    || store.NameAt(renamed.Path!.Replace('\\', '/')) != "lecture.pdf" || store.NameAt(Path.Combine("ABC123", "none.pdf")) is not null)
                    problems.Add($"name at {renamed.Path}: {store.NameAt(renamed.Path!)}");
                Console.WriteLine("      " + (problems.Count == 0 ? said + "; lecture (2).pdf is lecture.pdf" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files delete: the copy goes and every mail that carried it lists it again; a file open elsewhere stays; an emptied course folder goes, the root stays", () =>
        {
            var folder = Stage2Folder("mf5-remove");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var root = Path.Combine(folder, "mail-files");
                var store = new MailFileStore(db, root);
                var inbox = Directory.CreateDirectory(Path.Combine(folder, "inbox")).FullName;
                var first = MfTakeOne(store, db, inbox, "m1", "ABC123 notes 1", "lecture.pdf", lecture);
                MfTakeOne(store, db, inbox, "m2", "ABC123 notes 2", "lecture.pdf", lecture);
                var club = MfTakeOne(store, db, inbox, "m4", "Club news", "notes.txt", notes);
                var problems = new List<string>();
                var clubFile = store.FullPath(club)!;
                using (File.Open(clubFile, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    if (store.Remove(club.Id)) problems.Add("a file open elsewhere was reported deleted");
                }

                if (!File.Exists(clubFile) || store.Get(club.Id)?.State != MailFileState.Taken) problems.Add("the open file did not stay taken");
                var lectureFile = store.FullPath(first)!;
                if (!store.Remove(first.Id)) problems.Add("the lecture was not deleted");
                if (File.Exists(lectureFile)) problems.Add("the lecture is still on disk");
                // R4: the 500 MB line counts what is kept now, at once
                if (store.TakenBytes() != notes.Length) problems.Add("taken bytes after the delete " + store.TakenBytes());
                var states = string.Join(",", new[] { "m1", "m2" }.SelectMany(m => store.OfMail($"mail:{m}@x")).Select(f => $"{f.Name}={f.State.ToString().ToLowerInvariant()}"));
                if (states != "lecture.pdf=listed,lecture.pdf=listed") problems.Add("the mails: " + states);
                if (Directory.Exists(Path.GetDirectoryName(lectureFile))) problems.Add("the empty ABC123 folder stayed");
                if (!Directory.Exists(root)) problems.Add("the root went");
                if (store.Remove(first.Id)) problems.Add("a listed file was deleted again");
                if (!store.Remove(club.Id) || store.Listed().Count != 0) problems.Add("the club notes did not go once free");
                if (!Directory.Exists(root)) problems.Add("the root went at the end");
                Console.WriteLine("      " + (problems.Count == 0 ? "open file kept; lecture gone, listed in both mails; ABC123 folder gone, root kept" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files clear (R29): each content counted once with its size; files in the knowledge base stay; one open elsewhere stays taken; the names stay on the mails", () =>
        {
            var folder = Stage2Folder("mf5-clear");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                var inbox = Directory.CreateDirectory(Path.Combine(folder, "inbox")).FullName;
                var a = MfTakeOne(store, db, inbox, "m1", "ABC123 notes 1", "lecture.pdf", lecture);
                MfTakeOne(store, db, inbox, "m2", "ABC123 notes 2", "lecture.pdf", lecture);
                var b = MfTakeOne(store, db, inbox, "m3", "ABC123 seats", "seats.pdf", other);
                var c = MfTakeOne(store, db, inbox, "m4", "Club news", "notes.txt", notes);
                var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { b.Path!.Replace('\\', '/') };
                var problems = new List<string>();
                var count = store.ClearCount(keep);
                if (count != new MailFilesClear(2, lecture.Length + notes.Length, 1)) problems.Add("count " + count);
                MailFilesClear locked;
                using (File.Open(store.FullPath(c)!, FileMode.Open, FileAccess.Read, FileShare.None))
                    locked = store.Clear(keep);
                if (locked != new MailFilesClear(1, lecture.Length, 1)) problems.Add("with one open " + locked);
                if (store.Get(c.Id)?.State != MailFileState.Taken || store.Get(a.Id)?.State != MailFileState.Listed) problems.Add("states after the first clear");
                var rest = store.Clear(keep);
                if (rest != new MailFilesClear(1, notes.Length, 1)) problems.Add("then " + rest);
                if (store.Get(b.Id) is not { State: MailFileState.Taken } kept || !File.Exists(store.FullPath(kept)!)) problems.Add("the file in the knowledge base went");
                var names = string.Join(",", new[] { "m1", "m2", "m4" }.SelectMany(m => store.OfMail($"mail:{m}@x")).Select(f => $"{f.Name}={f.State.ToString().ToLowerInvariant()}"));
                if (names != "lecture.pdf=listed,lecture.pdf=listed,notes.txt=listed") problems.Add("the mails: " + names);
                if (store.ClearCount(keep) != new MailFilesClear(0, 0, 1)) problems.Add("after: " + store.ClearCount(keep));
                Console.WriteLine("      " + (problems.Count == 0 ? $"{count}; open file waited; kept seats.pdf; names stay" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("knowledge base: a file from mail is kept from the cloud unless allowed; read again without an answer it keeps the choice; the column starts at yes", () =>
        {
            var folder = Stage2Folder("mf5-kb");
            try
            {
                var kb = new SqliteKnowledgeBase(Path.Combine(folder, "kb.db"));
                var path = Path.Combine(folder, "mail-files", "ABC123", "seats.pdf");
                var own = kb.Import(new MaterialImport("own notes.txt", "material", Path.Combine(folder, "own notes.txt"), ["参与者是系统外部的角色。"]));
                var kept = kb.Import(new MaterialImport("seats.pdf", "material", path, ["座位表：B 厅第 7 排。"], SourceRef: @"mailfile:ABC123\seats.pdf") { Cloud = false });
                var problems = new List<string>();
                if (own.Cloud != true || kept.Cloud != false || !kb.KeptFromCloud().SetEquals([kept.Id])) problems.Add($"first: own {own.Cloud}, kept {kept.Cloud}");
                var again = kb.Import(new MaterialImport("seats.pdf", "material", path, ["座位表：B 厅第 8 排。"]));
                if (again.Cloud != false || again.SourceRef != @"mailfile:ABC123\seats.pdf" || !kb.KeptFromCloud().SetEquals([again.Id])) problems.Add($"read again: {again.Cloud} {again.SourceRef}");
                var allowed = kb.Import(new MaterialImport("seats.pdf", "material", path, ["座位表：B 厅第 8 排。"]) { Cloud = true });
                if (allowed.Cloud != true || kb.KeptFromCloud().Count != 0 || kb.Documents().Any(d => !d.Cloud)) problems.Add("allowed: " + allowed.Cloud);
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "kb.db") }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT dflt_value FROM pragma_table_info('kb_documents') WHERE name = 'cloud';";
                    if (Convert.ToString(cmd.ExecuteScalar()) != "1") problems.Add("the column default is " + cmd.ExecuteScalar());
                }

                Console.WriteLine("      " + (problems.Count == 0 ? "kept, kept again, allowed; default 1" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("runtime: a file under mail-files is kept from the cloud until it is in the knowledge base with a yes; a path saved before the data folder moved is still known", () =>
        {
            var own = Stage2Folder("mf5-rt");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var below = Path.Combine("ABC123", "seats.pdf");
                var path = Path.Combine(rt.MailFiles.Root, below);
                var moved = Path.Combine(@"C:\made-up\old-data", MailFileStore.FolderName, below);
                var problems = new List<string>();
                if (rt.BelowMailFiles(path) != below || rt.BelowMailFiles(moved) != below || rt.BelowMailFiles(Path.Combine(own, "notes.pdf")) is not null)
                    problems.Add($"below: {rt.BelowMailFiles(path)} / {rt.BelowMailFiles(moved)}");
                if (!rt.KeptFromCloud(path) || rt.KeptFromCloud(Path.Combine(own, "notes.pdf"))) problems.Add("not in the knowledge base: kept " + rt.KeptFromCloud(path));
                rt.Knowledge.Import(new MaterialImport("seats.pdf", "material", moved, ["座位表。"], SourceRef: "mailfile:" + below) { Cloud = false });
                if (!rt.KeptFromCloud(path) || !rt.MailFilesInKnowledge().SetEquals([below])) problems.Add("kept: " + string.Join(",", rt.MailFilesInKnowledge()));
                rt.Knowledge.Import(new MaterialImport("seats.pdf", "material", moved, ["座位表。"]) { Cloud = true });
                if (rt.KeptFromCloud(path)) problems.Add("allowed, it is still kept");
                Console.WriteLine("      " + (problems.Count == 0 ? $"{below} known from the old folder; kept until allowed" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(own); }
        });

        await Check("R30 (待定 1016): a file from mail saved before the data folder moved is found again, so the study plan suggests it; a path that steps out of mail-files, or is under no such folder, is not", () =>
        {
            var own = Stage2Folder("mf-r30");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var below = Path.Combine("ABC123", "ABC123_seat_plan.pdf");
                var file = Path.Combine(rt.MailFiles.Root, below);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, "%PDF-1.4 made-up"u8.ToArray());
                var outside = Path.Combine(own, "outside.pdf");
                File.WriteAllBytes(outside, "%PDF-1.4 made-up"u8.ToArray());
                string Old(params string[] rest) => Path.Combine([@"C:\made-up\old-data", .. rest]);
                rt.Knowledge.Import(new MaterialImport("ABC123_seat_plan.pdf", "material", Old(MailFileStore.FolderName, below), ["座位表。"],
                    SourceRef: "mailfile:" + below));
                rt.Knowledge.Import(new MaterialImport("outside.pdf", "material", Old(MailFileStore.FolderName, "..", "outside.pdf"), ["外面。"]));
                rt.Knowledge.Import(new MaterialImport("lost.pdf", "material", Old("other", below), ["别处。"]));
                var documents = rt.KnowledgeStore!.Documents();
                var found = documents.ToDictionary(d => d.Name, d => KnowledgeFiles.Find(d, rt.Root));
                var suggested = StudyMaterials.Candidates(documents, rt.Root).Select(m => m.File).ToList();
                Console.WriteLine($"      found [{string.Join(" | ", found.Select(f => $"{f.Key} -> {(f.Value is null ? "none" : Path.GetRelativePath(own, f.Value))}"))}]; suggested {suggested.Count}");
                return Task.FromResult(found["ABC123_seat_plan.pdf"] == file && found["outside.pdf"] is null && found["lost.pdf"] is null
                                       && suggested.SequenceEqual([file]));
            }
            finally { Stage2Drop(own); }
        });

        await Check("chat (acceptance 9): a cloud turn gets no word of a file from mail kept here — the local model answers and says so; without one it is left out, also from kb.search; allowed, the cloud may read it", async () =>
        {
            var own = Stage2Folder("mf5-chat");
            try
            {
                var problems = new List<string>();
                const string question = "什么是参与者？";
                MaterialImport Kept(bool? cloud) => new("seats.pdf", "material", Path.Combine(own, "mail-files", "ABC123", "seats.pdf"),
                    ["用例图描述参与者和系统之间的交互。参与者是系统外部的角色。KEPTZ42"], SourceRef: @"mailfile:ABC123\seats.pdf") { Cloud = cloud };

                // a cloud model first and a local one behind it: the local one answers this turn
                var rt = CogniCustosRuntime.Create(Path.Combine(own, "a"));
                rt.ClassifyByModel = false;
                rt.Knowledge.Import(Kept(false));
                var local = new ScriptedChatProvider("""{"action":"answer","text":"参与者是系统外部的角色 [1]。"}""");
                var cloud = new CapturingCloud();
                rt.AddModel(local);
                ((ModelRouter)rt.Models).AddFirst(cloud);
                var reply = await rt.ChatReplyAsync(question);
                if (cloud.Users.Count != 0) problems.Add("the cloud was asked");
                if (!local.Users.Any(u => u.Contains("KEPTZ42", StringComparison.Ordinal))) problems.Add("the local model did not get the passage");
                if (!reply.Notes.Any(n => n.Contains("本机模型回答", StringComparison.Ordinal))) problems.Add("not said: " + string.Join(" | ", reply.Notes));

                // only a cloud model: the kept passage is left out, a passage of the student's own is not; kb.search too
                var only = CogniCustosRuntime.Create(Path.Combine(own, "b"));
                only.ClassifyByModel = false;
                only.Knowledge.Import(Kept(false));
                only.Knowledge.Import(new MaterialImport("own notes.txt", "material", null, ["参与者是系统外部的角色。OPENZ7"]));
                var scripted = new ScriptedCloud("""{"action":"tool","tool":"kb.search","args":{"query":"参与者"}}""", """{"action":"answer","text":"参与者是外部角色。"}""");
                ((ModelRouter)only.Models).AddFirst(scripted);
                var left = await only.ChatReplyAsync(question);
                var all = string.Join("\n", scripted.Users);
                if (all.Contains("KEPTZ42", StringComparison.Ordinal)) problems.Add("the cloud got the kept passage");
                if (!scripted.Users[0].Contains("OPENZ7", StringComparison.Ordinal)) problems.Add("the student's own passage was left out too");
                // what kb.search handed back, after the calls the model made
                var lookedUp = scripted.Users.Count > 1 && scripted.Users[1].IndexOf("--- 你已经调用的工具与结果 ---", StringComparison.Ordinal) is var at and >= 0
                    ? scripted.Users[1][at..] : string.Empty;
                if (!lookedUp.Contains("OPENZ7", StringComparison.Ordinal)) problems.Add("kb.search did not hand back the student's own passage: " + scripted.Users.Count);
                if (!left.Notes.Any(n => n.Contains("没有用上", StringComparison.Ordinal))) problems.Add("not said: " + string.Join(" | ", left.Notes));

                // the student allowed it: the cloud reads it
                only.Knowledge.Import(Kept(true));
                var allowedCloud = new CapturingCloud();
                ((ModelRouter)only.Models).AddFirst(allowedCloud);
                await only.ChatReplyAsync(question);
                if (!allowedCloud.Users.Any(u => u.Contains("KEPTZ42", StringComparison.Ordinal))) problems.Add("allowed, the cloud still did not get it");

                // a local model that saw it cannot pass it to cloud.ask
                var asker = CogniCustosRuntime.Create(Path.Combine(own, "c"));
                asker.ClassifyByModel = false;
                asker.Knowledge.Import(Kept(false));
                asker.AddModel(new ScriptedChatProvider("""{"action":"tool","tool":"cloud.ask","args":{"text":"KEPTZ42 参与者是什么"}}""",
                    """{"action":"answer","text":"参与者是外部角色。"}"""));
                var askCloud = new CapturingCloud();
                asker.AddCloud(askCloud);
                await asker.ChatReplyAsync(question);
                if (askCloud.Users.Any(u => u.Contains("KEPTZ42", StringComparison.Ordinal))) problems.Add("cloud.ask carried it out");

                Console.WriteLine("      " + (problems.Count == 0 ? "local answered with a note; left out without one (kb.search too); allowed went; cloud.ask held" : string.Join("; ", problems)));
                return problems.Count == 0;
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });

        await Check("reader (R23): a file from mail is explained by the model on this computer, never the cloud; with none it says why", async () =>
        {
            var problems = new List<string>();
            var router = new ModelRouter();
            var local = new ScriptedChatProvider("本机的解释。");
            var cloud = new CapturingCloud();
            router.Add(local);
            router.AddFirst(cloud);
            var lecture = new DocLecture(router) { KeepFromCloud = () => true };
            var question = new DocQuestion("seats.pdf", 1, "座位表：B 厅第 7 排。KEPTZ42", "B 厅第 7 排", "这是什么意思？");
            var answer = await lecture.AskAsync(question, null);
            if (cloud.Users.Count != 0 || !local.Users.Any(u => u.Contains("B 厅", StringComparison.Ordinal))) problems.Add($"kept: cloud {cloud.Users.Count}, local {local.Users.Count}");
            lecture.KeepFromCloud = () => false;
            await lecture.AskAsync(question, null);
            if (cloud.Users.Count != 1) problems.Add("an own file did not go to the chosen cloud model");

            var cloudOnly = new ModelRouter();
            var lonely = new CapturingCloud();
            cloudOnly.AddFirst(lonely);
            var none = await new DocLecture(cloudOnly) { KeepFromCloud = () => true }.AskAsync(question, null);
            if (lonely.Users.Count != 0 || !none.Contains("来自邮件", StringComparison.Ordinal)) problems.Add($"no local model: cloud {lonely.Users.Count}, '{none[..Math.Min(80, none.Length)]}'");
            Console.WriteLine("      " + (problems.Count == 0 ? $"local answered ('{answer.Trim()[..Math.Min(12, answer.Trim().Length)]}'); own file to the cloud; none here said why" : string.Join("; ", problems)));
            return problems.Count == 0;
        });

        await Check("global search (R24): a file from mail is found by its name once, with the mail's subject; one only listed is not", async () =>
        {
            var own = Stage2Folder("mf5-search");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var db = ((SqliteTaskStore)rt.Tasks).DbPath;
                var inbox = Directory.CreateDirectory(Path.Combine(own, "inbox")).FullName;
                MfTakeOne(rt.MailFiles, db, inbox, "m1", "ABC123 notes 1", "seating_plan.pdf", lecture);
                var newest = MfTakeOne(rt.MailFiles, db, inbox, "m2", "ABC123 notes 2", "seating_plan.pdf", lecture);
                var eml = Path.Combine(inbox, "m3.eml");
                File.WriteAllText(eml, MfMail("m3@x", "Club news", ("seating_rules.pdf", "application/pdf", other, null)));
                rt.MailFiles.Record("mail:m3@x", "eml:" + eml, MfParts(eml));
                var hits = (await rt.Search.SearchAsync("seating")).Where(h => h.Kind == SearchKind.MailFile).ToList();
                var said = string.Join(", ", hits.Select(h => $"{h.Title}|{h.Detail}|{h.Ref}|{h.Date}"));
                var ok = hits.Count == 1 && hits[0].Title == "seating_plan.pdf" && hits[0].Detail == "ABC123 notes 2" && hits[0].Ref == newest.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                         && hits[0].Date == DateOnly.FromDateTime(DateTime.Now);
                // the date beside the subject is the mail's, as the list shows it; the day it was taken out only when the mail has none
                const string sent = "2026-12-10T09:00:00+08:00";
                MfSent(db, "mail:m2@x", sent);
                var dated = (await rt.Search.SearchAsync("seating")).Where(h => h.Kind == SearchKind.MailFile).ToList();
                ok &= dated.Count == 1 && dated[0].Date == DateOnly.FromDateTime(DateTimeOffset.Parse(sent, System.Globalization.CultureInfo.InvariantCulture).LocalDateTime);
                // in the list's order: a mail's files in their order in it (12-17 window pass: the search gave them backwards)
                var eml5 = Path.Combine(inbox, "m5.eml");
                File.WriteAllText(eml5, MfMail("m5@x", "GHI305 Tutorial 3",
                    ("handout_part1.pdf", "application/pdf", MfPdf(900, 51), null), ("handout_part2.pdf", "application/pdf", MfPdf(900, 52), null)));
                MfLedger(db, "mail:m5@x", "GHI305 Tutorial 3", "Made-up Tutor");
                foreach (var part in rt.MailFiles.Record("mail:m5@x", "eml:" + eml5, MfParts(eml5)))
                    ok &= rt.MailFiles.Take(part.Id).Outcome == MailTakeOutcome.Taken;
                var handouts = (await rt.Search.SearchAsync("handout")).Where(h => h.Kind == SearchKind.MailFile).Select(h => h.Title).ToList();
                ok &= handouts.SequenceEqual(["handout_part1.pdf", "handout_part2.pdf"]);
                Console.WriteLine("      handouts: " + string.Join(", ", handouts));
                Console.WriteLine("      " + said + " ; sent " + string.Join(", ", dated.Select(h => h.Date)));
                return ok;
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });

        await Check("clearing read text (R29, acceptance 8): the files from mail go with it, the one in the knowledge base stays and still opens; reading the mail again takes nothing out", async () =>
        {
            var own = Stage2Folder("mf5-r29");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Directory.CreateDirectory(Path.Combine(own, "inbox")).FullName;
                File.WriteAllText(Path.Combine(inbox, "m1.eml"), MfMail("m1@x", "ABC123 week 5", MfLecturer, "", "<p>Slides for this week.</p>",
                    ("lecture.pdf", "application/pdf", lecture, null), ("notes.pdf", "application/pdf", MfPdf(2_000, 2), null),
                    ("seats.pdf", "application/pdf", other, null)));
                var poller = new InfoPoller(rt.Raw, rt.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"),
                    mail: rt.Mail, important: () => (["lecturer@cs.example.edu"], null)) { Files = rt.MailFiles };
                var first = (await poller.RunAsync(new DateTime(2026, 12, 17))).Mail!;
                var files = rt.MailFiles.OfMail("mail:m1@x");
                var seats = files.Single(f => f.Name == "seats.pdf");
                var seatsPath = rt.MailFiles.FullPath(seats)!;
                rt.Knowledge.Import(new MaterialImport("seats.pdf", "material", seatsPath, ["座位表。"], SourceRef: "mailfile:" + seats.Path) { Cloud = false });
                var problems = new List<string>();
                var stored = rt.ReadTextStored();
                if (first.FilesTaken != 3 || stored.Files != 2 || stored.FileBytes != lecture.Length + 2_000 || stored.FilesKept != 1)
                    problems.Add($"before: taken {first.FilesTaken}, stored {stored}");
                var cleared = rt.ClearReadText("（原文已清除）");
                if (!cleared.Ok || cleared.Cleared.Files != 2 || cleared.Cleared.FilesKept != 1) problems.Add("cleared " + cleared.Cleared);
                var after = string.Join(",", rt.MailFiles.OfMail("mail:m1@x").Select(f => $"{f.Name}={f.State.ToString().ToLowerInvariant()}"));
                if (after != "lecture.pdf=listed,notes.pdf=listed,seats.pdf=taken") problems.Add("after: " + after);
                if (!File.Exists(seatsPath) || rt.Knowledge.Documents().Single().Path is not { } kbPath || !File.Exists(kbPath)) problems.Add("the knowledge base file does not open");
                var again = (await poller.RunAsync(new DateTime(2026, 12, 17))).Mail!;
                var still = string.Join(",", rt.MailFiles.OfMail("mail:m1@x").Select(f => f.State.ToString().ToLowerInvariant()));
                if (again.FilesTaken != 0 || still != "listed,listed,taken") problems.Add($"read again: taken {again.FilesTaken}, {still}");
                Console.WriteLine("      " + (problems.Count == 0 ? $"{stored.Files} files ({stored.FileBytes} bytes) went, seats.pdf stayed; read again took {again.FilesTaken}" : string.Join("; ", problems)));
                return problems.Count == 0;
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });
    }
}
