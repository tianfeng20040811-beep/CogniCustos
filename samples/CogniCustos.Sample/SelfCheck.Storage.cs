using CogniCustos.Adapters;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-7 A: Settings › 存储与数据 on a made-up data folder built the way the app builds it. The design's acceptance: after the
/// text read from scanned pages is cleared, its row is 0, and the scanned file opened again is read again. Also: the text read is
/// sized as one clear deletes it, the AI's records are counted and cleared, the models this program downloaded are listed by name
/// with the ones in use kept, and the portal's folder is placed under the data folder or named as the student's own.
/// </summary>
internal static partial class SelfCheck
{
    private static bool StorageChecks(string root)
    {
        var problems = new List<string>();
        void Expect(bool ok, string what)
        {
            if (!ok) problems.Add(what);
        }

        try
        {
            // the made-up model files are there before the program starts, as after a download: the voice input looks for its
            // file once, when it is made
            var home = Path.Combine(root, "storage");
            var builtin = Path.Combine(home, "models", "builtin");
            var speech = Path.Combine(home, "models", SpeechModelCatalog.FolderName);
            Directory.CreateDirectory(builtin);
            Directory.CreateDirectory(speech);
            var other = LocalModelCatalog.All.First(c => c.Id != LocalModelCatalog.Default.Id);
            File.WriteAllBytes(Path.Combine(builtin, LocalModelCatalog.Default.FileName), new byte[3000]);
            File.WriteAllBytes(Path.Combine(builtin, other.FileName), new byte[5000]);
            File.WriteAllText(Path.Combine(builtin, "model.json"), $$"""{"name":"{{other.FileName}}","sha256":"made-up","bytes":5000,"verified":false}""");
            File.WriteAllBytes(Path.Combine(speech, SpeechModelCatalog.Small.FileName), new byte[2000]);
            File.WriteAllBytes(Path.Combine(speech, SpeechModelCatalog.Turbo.FileName), new byte[4000]);

            var (runtime, _) = AppRuntime.Build(home, borrowLocalModel: false);
            // no graphics card in use: the voice input loads Whisper small (read on each use, so it can be set after the start)
            SettingsStore.Update(runtime.SettingsPath, s => s with { UseGpu = false });
            var vision = new OcrCountingVision("Use case diagrams show actors and the use cases they take part in.");
            runtime.Vision = vision;
            var source = new RuntimeShellDataSource(runtime, vision);
            Dictionary<StorageKind, StorageFacts> Read() => source.StorageFacts().ToDictionary(f => f.Kind);

            // 1. the six kinds, placed under the data folder
            var fresh = Read();
            Expect(fresh.Count == 6, $"{fresh.Count} kinds");
            bool Under(StorageFacts f, params string[] folders) => f.Base == StorageBase.Data && f.Folders.SequenceEqual(folders);
            Expect(fresh[StorageKind.Data] is { Bytes: > 0 } d && Under(d, "state"), $"new folder: {Show(fresh[StorageKind.Data])}");
            Expect(fresh[StorageKind.Raw] is { Bytes: 0, Count: 0 } r && Under(r, "state", "raw"), $"new folder: {Show(fresh[StorageKind.Raw])}");
            Expect(fresh[StorageKind.ReaderText] is { Bytes: 0, Count: 0 } o && Under(o, "state", "reader-ocr"), $"new folder: {Show(fresh[StorageKind.ReaderText])}");
            Expect(fresh[StorageKind.Process] is { Bytes: null, Count: 0 } p && Under(p, "state"), $"new folder: {Show(fresh[StorageKind.Process])}");
            Expect(fresh[StorageKind.PortalFiles] is { Folder: { } portalDefault } pf && Under(pf, "portal-files")
                   && portalDefault.StartsWith(Path.GetFullPath(home), StringComparison.OrdinalIgnoreCase), $"new folder: {Show(fresh[StorageKind.PortalFiles])}");

            // 2. the acceptance: a scanned file read by the vision has its row; cleared, the row is 0 and the file is read again
            var pdf = Path.Combine(root, "storage-files", "ABC123_scan.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
            BuildPicturePdf(pdf, 3);
            int ReadPages()
            {
                var before = vision.Calls;
                var reader = new RuntimeReaderService(runtime, vision);
                reader.Open(pdf);
                reader.OutlineAsync().GetAwaiter().GetResult();
                reader.Close();
                return vision.Calls - before;
            }

            var readFirst = ReadPages();
            var withText = Read()[StorageKind.ReaderText];
            var notAgain = ReadPages();
            var cleared = source.ClearReaderText();
            var afterClear = Read()[StorageKind.ReaderText];
            var readAgain = ReadPages();
            var keptAgain = Read()[StorageKind.ReaderText];
            Expect(readFirst == 3 && withText is { Bytes: > 0, Count: 1 }, $"read {readFirst} pages, the row {Show(withText)}");
            Expect(notAgain == 0, $"opened again before the clear, {notAgain} pages were read again");
            Expect(cleared is null && afterClear is { Bytes: 0, Count: 0 }, $"cleared ({cleared ?? "ok"}), the row {Show(afterClear)}");
            Expect(readAgain == 3 && keptAgain is { Bytes: > 0, Count: 1 }, $"after the clear {readAgain} pages were read, the row {Show(keptAgain)}");
            // design 53, #16: a file held open by another program is not cleared, and the clear says so
            var held = Directory.EnumerateFiles(ReaderOcrStore.Folder(runtime.Root), "*.json").First();
            string? heldSays;
            using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None))
                heldSays = source.ClearReaderText();
            Expect(heldSays is not null && File.Exists(held) && Read()[StorageKind.ReaderText].Count == 1, $"a file held open: {heldSays ?? "cleared"}");
            Expect(File.Exists(pdf), "the scanned file itself is gone");

            // 3. the text read: what one clear deletes (mail and web texts not put into the knowledge base), not the portal's or notes
            var raw = (SqliteRawStore)runtime.Raw;
            raw.Put("email", "office@example.edu", "Assignment 2 is due on Friday at 11:59 PM. " + new string('m', 2000));
            raw.Put("web", "https://test.example/notices", "Notices: the lab moves to A301. " + new string('w', 3000));
            var accepted = raw.Put("email", "office@example.edu", "Week 9 notes went into the knowledge base. " + new string('k', 4000));
            raw.SetStatus(accepted.Id, "accepted");
            raw.Put("portal", "https://portal.example.edu/course", "Course page text. " + new string('p', 6000));
            var readText = Read()[StorageKind.Raw];
            Expect(readText is { Count: 2, Bytes: > 5000 and < 9000 }, $"two texts kept: {Show(readText)}");
            var clearRead = source.ClearReadText("（原文已清除）");
            var readAfter = Read()[StorageKind.Raw];
            Expect(readAfter is { Count: 0, Bytes: 0 }, $"after 清除读到的原文 ({clearRead}): {Show(readAfter)}");

            // what the row's note says: mail put into the knowledge base is not counted; deleted there, its text is counted and cleared
            var lab = raw.Put("email", "office@example.edu", "Lab 4 moves to Thursday this week. " + new string('q', 1500));
            var documentsBefore = source.KnowledgeDocuments().Select(k => k.Id).ToHashSet();
            var put = runtime.AcceptRawAsync(lab.Id).GetAwaiter().GetResult();
            var inKnowledge = Read()[StorageKind.Raw];
            var document = source.KnowledgeDocuments().FirstOrDefault(k => !documentsBefore.Contains(k.Id));
            var deletedThere = document is not null ? source.KnowledgeDelete(document.Id) : "no new material";
            var backHere = Read()[StorageKind.Raw];
            source.ClearReadText("（原文已清除）");
            var clearedAgain = Read()[StorageKind.Raw];
            Expect(put.Ok && inKnowledge is { Count: 0, Bytes: 0 }, $"mail in the knowledge base ({put.Content}): {Show(inKnowledge)}");
            Expect(deletedThere is null && backHere is { Count: 1, Bytes: > 1500 }, $"deleted from the knowledge base ({deletedThere ?? "ok"}): {Show(backHere)}");
            Expect(clearedAgain is { Count: 0, Bytes: 0 }, $"cleared after the knowledge base: {Show(clearedAgain)}");

            // 4. the AI's records: counted, not sized; cleared with AI 笔记's clear
            var store = (SandboxStore)runtime.Sandbox;
            store.RecordRequest(new RequestTrace("When is assignment 2 due?", "builtin", [], [], "Friday at 11:59 PM."));
            store.RecordRequest(new RequestTrace("Where is the lab?", "builtin", [], [], "A301."));
            var process = Read()[StorageKind.Process];
            var (removed, clearFailed) = source.SandboxClearRequests();
            var processAfter = Read()[StorageKind.Process];
            Expect(process is { Count: 2, Bytes: null } && removed > 0 && clearFailed is null && processAfter.Count == 0,
                $"records {Show(process)}, cleared {removed} ({clearFailed ?? "ok"}), after {Show(processAfter)}");

            // 5. models this program downloaded, by name: the built-in file the router keeps and the speech file the voice loads are
            //    in use; the rest can be deleted, and model.json goes with the file it names; a download still coming is not listed
            File.WriteAllBytes(Path.Combine(builtin, "partial.gguf.downloading"), new byte[100]);
            var models = source.DownloadedModels().ToDictionary(m => m.Id);
            string Id(string folder, string file) => folder + "/" + file;
            var defaultId = Id("builtin", LocalModelCatalog.Default.FileName);
            var otherId = Id("builtin", other.FileName);
            var smallId = Id(SpeechModelCatalog.FolderName, SpeechModelCatalog.Small.FileName);
            var turboId = Id(SpeechModelCatalog.FolderName, SpeechModelCatalog.Turbo.FileName);
            Expect(models.Count == 4 && models.Keys.All(k => !k.EndsWith(".downloading", StringComparison.Ordinal) && !k.EndsWith("model.json", StringComparison.Ordinal)),
                $"listed: {string.Join(", ", models.Keys)}");
            Expect(models.GetValueOrDefault(defaultId) is { InUse: true, Bytes: 3000 } dm && dm.Name == LocalModelCatalog.Default.Name,
                $"the built-in model: {models.GetValueOrDefault(defaultId)}");
            Expect(models.GetValueOrDefault(otherId) is { InUse: false, Bytes: 5000 } om && om.Name == other.Name, $"the other built-in: {models.GetValueOrDefault(otherId)}");
            var askVariable = Environment.GetEnvironmentVariable("COGNI_ASR_MODEL");
            if (string.IsNullOrWhiteSpace(askVariable))
                Expect(models.GetValueOrDefault(smallId) is { InUse: true } && models.GetValueOrDefault(turboId) is { InUse: false, Bytes: 4000 },
                    $"speech: {models.GetValueOrDefault(smallId)} | {models.GetValueOrDefault(turboId)}");
            var modelsRow = Read()[StorageKind.Models];
            Expect(modelsRow is { Count: 4, Bytes: > 14000 } && Under(modelsRow, "models"), $"the models row {Show(modelsRow)}");

            var refused = source.DeleteDownloadedModel(defaultId);
            var gone = source.DeleteDownloadedModel("builtin/../state/cognicustos.db");
            var deleted = source.DeleteDownloadedModel(otherId);
            Expect(refused is not null && File.Exists(Path.Combine(builtin, LocalModelCatalog.Default.FileName)), "the model in use was deleted");
            Expect(gone is not null && File.Exists(Path.Combine(home, "state", "cognicustos.db")), "a file that is not a listed model was deleted");
            Expect(deleted is null && !File.Exists(Path.Combine(builtin, other.FileName)) && !File.Exists(Path.Combine(builtin, "model.json")),
                $"the other model: {deleted ?? "deleted"}, model.json left {File.Exists(Path.Combine(builtin, "model.json"))}");
            if (string.IsNullOrWhiteSpace(askVariable))
            {
                var smallRefused = source.DeleteDownloadedModel(smallId);
                string? heldModel;
                using (new FileStream(Path.Combine(speech, SpeechModelCatalog.Turbo.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
                    heldModel = source.DeleteDownloadedModel(turboId);
                Expect(heldModel is not null && File.Exists(Path.Combine(speech, SpeechModelCatalog.Turbo.FileName)), $"a model held open: {heldModel ?? "deleted"}");
                var deletedTurbo = source.DeleteDownloadedModel(turboId);
                Expect(smallRefused is not null && File.Exists(Path.Combine(speech, SpeechModelCatalog.Small.FileName)), "the speech file in use was deleted");
                Expect(deletedTurbo is null && !File.Exists(Path.Combine(speech, SpeechModelCatalog.Turbo.FileName)), $"the turbo file: {deletedTurbo ?? "deleted"}");
            }

            Expect(runtime.LocalModels.FindBuiltIn() is { Bundled: false } still && still.Choice.Id == LocalModelCatalog.Default.Id, "the built-in model is no longer found");

            // 6. a portal folder the student chose elsewhere: named as theirs, sized, and opened, never cleared
            var chosen = Path.Combine(root, "storage-portal");
            Directory.CreateDirectory(chosen);
            File.WriteAllBytes(Path.Combine(chosen, "week1.pdf"), new byte[1000]);
            var setRoot = source.SetPortalFilesRoot(chosen);
            var portal = Read()[StorageKind.PortalFiles];
            Expect(setRoot is null && portal is { Base: StorageBase.Chosen, Bytes: 1000 } && portal.Folders.Count == 0
                   && string.Equals(portal.Folder, Path.GetFullPath(chosen), StringComparison.OrdinalIgnoreCase),
                $"a chosen folder ({setRoot ?? "set"}): {Show(portal)}");

            var ok = problems.Count == 0;
            Console.WriteLine($"storage  : scanned text read {readFirst}, cleared to {afterClear.Count}, read again {readAgain}; texts {readText.Count} → {readAfter.Count}; records {process.Count} → {processAfter.Count}; models {models.Count}, ok {ok}");
            foreach (var problem in problems) Console.WriteLine("           " + problem);
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("storage  : FAILED " + ex.Message);
            return false;
        }

        static string Show(StorageFacts f) =>
            $"{f.Kind} {f.Bytes?.ToString() ?? "?"} bytes, {f.Count}, {f.Base} {string.Join("›", f.Folders)}{(f.Folder is null ? "" : " (folder)")}";
    }
}
