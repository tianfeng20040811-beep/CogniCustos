using System.Text;
using CogniCustos.Core;
using CogniCustos.Documents;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Review 12-23, items 15, 16, 22, 26 and 27, on the real reader service and knowledge base: a file that cannot be opened changes
/// nothing about the one on screen, one failed Office file says nothing about the next one, and a failed write can be tried again.
/// </summary>
internal static partial class SelfCheck
{
    private static bool ReaderFileChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "reader-files");
            Directory.CreateDirectory(folder);
            var pdf = Path.Combine(folder, "ABC123_L1.pdf");
            BuildPicturePdf(pdf, 2);
            var broken = Path.Combine(folder, "broken.pdf");
            File.WriteAllText(broken, "%PDF-1.7 cut off");
            var locked = Path.Combine(folder, "locked.docx");
            File.WriteAllBytes(locked, [0xD0, 0xCF, 0x11, 0xE0, .. new byte[600], .. Encoding.Unicode.GetBytes("EncryptedPackage"), .. new byte[100]]);
            var runtime = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
            runtime.ClassifyByModel = false;

            var reader = new RuntimeReaderService(runtime);
            var opened = reader.Open(pdf) is null;
            var said = reader.Open(broken);
            var saidLocked = reader.ConvertsWith(locked) == "Word" ? reader.Convert(locked) : null;
            var stays = reader is { Title: "ABC123_L1.pdf", PageCount: 2 } && reader.Render(2, 300) is not null;
            var words = said is not null && !said.Contains("Exception") && !said.Contains("pdf error", StringComparison.OrdinalIgnoreCase)
                        && saidLocked == OfficePdfConverter.ProtectedText;
            reader.Close();
            string? thrown = null;
            try { _ = reader.AskAsync(1, 0, 0, 1, 1, "?").GetAwaiter().GetResult(); }
            catch (ReaderAskFailedException ex) { thrown = ex.Status; }

            // each cause has its own sentence, and Office's own words stay in the log
            var notes = new[] { "ERR start: x", "ERR open: secret-path", "ERR save: x" }.Select(r => OfficePdfConverter.Reason(r, "Word")).ToList() is var reasons
                        && reasons.Distinct().Count() == 3 && reasons.All(r => r.Contains("Word") && !r.Contains("secret-path") && !r.Contains("ERR"));

            // the knowledge base: the cause of a protected file, and a write that fails and is tried again
            var data = new RuntimeShellDataSource(runtime);
            var note = Path.Combine(folder, "notes.txt");
            File.WriteAllText(note, "The waterfall model has five phases, and each one ends before the next begins.");
            var preview = data.KnowledgeReadAsync([locked, note]).GetAwaiter().GetResult();
            var causes = preview.Items[0].Problem == KnowledgeImportProblem.Protected && preview.Items[1].Problem == KnowledgeImportProblem.None;
            KnowledgeImportResult first, second;
            using (var hold = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Directory.GetFiles(folder, "cognicustos.db", SearchOption.AllDirectories).Single()))
            {
                hold.Open();
                using var take = hold.CreateCommand();
                take.CommandText = "ALTER TABLE kb_passages RENAME TO kb_passages_away;";
                take.ExecuteNonQuery();
                first = data.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
                take.CommandText = "ALTER TABLE kb_passages_away RENAME TO kb_passages;";
                take.ExecuteNonQuery();
                second = data.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
            }

            var again = first is { Imported.Count: 0, Failure: not null } && !first.Failure.Contains("SQLite", StringComparison.OrdinalIgnoreCase)
                        && second is { Imported.Count: 1, Failure: null };
            var ok = opened && stays && words && thrown == ReaderActionStatus.Failed && notes && causes && again;
            Console.WriteLine($"files    : a failed file leaves the open one usable {stays}, cause without library text {words}, question without a file '{thrown}', "
                              + $"Office notes {notes}, protected file named {causes}, failed write tried again {again}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"files    : failed: {ex.GetType().Name} {ex.Message}");
            return false;
        }
    }
}
