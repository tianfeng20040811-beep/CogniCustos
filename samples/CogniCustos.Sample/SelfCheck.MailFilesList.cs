using System.Text;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 55, step 5: the list of files from mail, adding one to the knowledge base kept from the cloud (R22), clearing them with
/// the read text (R29) and deleting one (R4), through the real bridge in a throw-away data folder. Made-up mails only.
/// </summary>
internal static partial class SelfCheck
{
    private static string MadeUpMail(string id, string from, string subject, string fileName, string type, byte[] bytes)
    {
        var b = new StringBuilder();
        b.Append("From: ").Append(from).Append("\r\nSubject: ").Append(subject)
         .Append("\r\nDate: ").Append(DateTimeOffset.UtcNow.ToString("r", System.Globalization.CultureInfo.InvariantCulture))
         .Append("\r\nMessage-ID: <").Append(id).Append(">\r\nMIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=\"b55\"\r\n\r\n")
         .Append("--b55\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nThe file is attached.\r\n")
         .Append("--b55\r\nContent-Type: ").Append(type).Append("; name=\"").Append(fileName).Append("\"\r\nContent-Disposition: attachment; filename=\"")
         .Append(fileName).Append("\"\r\nContent-Transfer-Encoding: base64\r\n\r\n");
        foreach (var line in Convert.ToBase64String(bytes).Chunk(76)) b.Append(line).Append("\r\n");
        return b.Append("--b55--\r\n").ToString();
    }

    private static bool MailFileListBridgeChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "mailfiles5-check"));
            var source = new RuntimeShellDataSource(runtime);
            var folder = Path.Combine(root, "mailfiles5-check-mails");
            Directory.CreateDirectory(folder);
            var seats = new byte[3_000];
            new Random(55).NextBytes(seats);
            "%PDF-1.4\n"u8.CopyTo(seats);
            var notes = Encoding.UTF8.GetBytes("Use case diagrams show actors and the system. An actor is a role outside the system.");
            const string office = "\"ABC101 Office\" <office@made-up.example>";
            File.WriteAllText(Path.Combine(folder, "s1.eml"), MadeUpMail("s1-55@made-up.example", office, "ABC101 exam seats", "seats.pdf", "application/pdf", seats));
            File.WriteAllText(Path.Combine(folder, "s2.eml"), MadeUpMail("s2-55@made-up.example", office, "ABC101 exam seats again", "seats.pdf", "application/pdf", seats));
            File.WriteAllText(Path.Combine(folder, "n1.eml"), MadeUpMail("n1-55@made-up.example", "\"Made-up Classmate\" <classmate@made-up.example>",
                "Week 5 notes", "week5_notes.txt", "text/plain", notes));
            var setUp = source.SetMailFolder(folder) == MailProblem.None;
            source.MailReadAsync().GetAwaiter().GetResult();
            var rows = new[] { "s1", "s2", "n1" }.SelectMany(m => runtime.MailFiles.OfMail($"mail:{m}-55@made-up.example")).ToList();
            var taken = rows.Select(r => source.GetMailFile(r.Id)).ToList();
            var takenOk = rows.Count == 3 && taken.All(t => t.Result == MailFileGetResult.Taken && t.File?.Path is { } p && File.Exists(p));

            // 1. the list: the seat plan once with both mails and its course, the notes; the total is what they hold
            var listed = source.MailFilesListed();
            var seatRow = listed.SingleOrDefault(l => l.File.Name == "seats.pdf");
            var listOk = listed.Count == 2 && seatRow is { Course: "ABC101", Mails: 2, InKnowledge: false } && seatRow.Subject.StartsWith("ABC101 exam seats", StringComparison.Ordinal)
                         && listed.Any(l => l.File.Name == "week5_notes.txt");
            var total = source.MailFilesTotal();
            var totalOk = total == new MailFileTotals(2, seats.Length + notes.Length, false);

            // 2. 收进知识库 (R22): under the attachment's name, kept for the models here; read again without an answer it stays kept;
            //    with the switch on a cloud model may read it
            var notesPath = taken[2].File!.Path!;
            var preview = source.KnowledgeReadAsync([notesPath]).GetAwaiter().GetResult();
            var previewOk = preview is { FromMail: true, Items: [{ Name: "week5_notes.txt", Problem: KnowledgeImportProblem.None }] };
            var imported = source.KnowledgeImportAsync(preview.Id, cloudForMail: false).GetAwaiter().GetResult();
            KnowledgeDocumentInfo? Doc() => source.KnowledgeDocuments().SingleOrDefault(d => d.Name == "week5_notes.txt");
            var keptOk = imported.Imported.Count == 1 && Doc() is { Origin: KnowledgeOrigin.MailFile, Cloud: false } && runtime.KeptFromCloud(notesPath)
                         && source.MailFilesListed().Single(l => l.File.Name == "week5_notes.txt").InKnowledge;
            var again = source.KnowledgeReadAsync([notesPath]).GetAwaiter().GetResult();
            source.KnowledgeImportAsync(again.Id).GetAwaiter().GetResult();
            var stillKept = again.Items is [{ Replaces: true }] && Doc() is { Cloud: false } && source.KnowledgeDocuments().Count(d => d.Name.StartsWith("week5_notes", StringComparison.Ordinal)) == 1;
            var allowedPreview = source.KnowledgeReadAsync([notesPath]).GetAwaiter().GetResult();
            source.KnowledgeImportAsync(allowedPreview.Id, cloudForMail: true).GetAwaiter().GetResult();
            var allowedOk = Doc() is { Cloud: true } && !runtime.KeptFromCloud(notesPath);
            // Fable 12-17 ⑥: read again, the file starts with the answer it had; the reads before started off
            var remembered = source.KnowledgeReadAsync([notesPath]).GetAwaiter().GetResult();
            source.KnowledgeDiscard(remembered.Id);
            var rememberedOk = remembered.Items is [{ Replaces: true, WasCloud: true }] && preview.Items is [{ WasCloud: false }]
                               && again.Items is [{ WasCloud: false }] && Doc() is { Cloud: true };

            // 3. R29: clearing the read text counts and takes the seat plan; the notes stay and still open; reading again takes nothing
            var stored = source.ReadTextStored();
            var storedOk = stored is { Files: 1, FilesKept: 1 } && stored.FileBytes == seats.Length;
            var cleared = source.ClearReadText("(cleared)");
            source.MailReadAsync().GetAwaiter().GetResult();
            var clearOk = cleared is { Ok: true, Files: 1, FilesKept: 1 } && File.Exists(notesPath) && Doc() is { FileMissing: false }
                          && rows.Take(2).All(r => runtime.MailFiles.Get(r.Id)?.State == MailFileState.Listed)
                          && source.MailFilesListed() is [{ File.Name: "week5_notes.txt", InKnowledge: true }];

            // 4. 删掉 (R4): the notes go from this computer; the knowledge base keeps the text, its original no longer there; a file not
            //    here says so
            var removed = source.RemoveMailFile(taken[2].File!.Id);
            var removeOk = removed is null && !File.Exists(notesPath) && source.MailFilesListed().Count == 0 && source.MailFilesTotal() == new MailFileTotals(0, 0, false)
                           && Doc() is { FileMissing: true, Passages: > 0 }
                           && source.RemoveMailFile(rows[0].Id) == Localizer.Get("MailFiles.NotHere");

            var ok = setUp && takenOk && listOk && totalOk && previewOk && keptOk && stillKept && allowedOk && rememberedOk && storedOk && clearOk && removeOk;
            Console.WriteLine($"mailfiles list: taken {takenOk}, listed once with its mails {listOk}, total {totalOk} ({total}), preview from mail {previewOk}, " +
                              $"kept here {keptOk}, read again still kept {stillKept}, allowed {allowedOk}, read again starts allowed {rememberedOk}, " +
                              $"counted {storedOk}, cleared {clearOk}, deleted {removeOk}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"mailfiles list: failed with {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
