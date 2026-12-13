using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 27, R7 and 5.2: page names and flags follow the file's bytes, survive a bad file and stay under the limit.</summary>
internal static partial class SelfCheck
{
    /// <summary>A PDF with a text layer, one line per page (made-up text).</summary>
    internal static void BuildTextPdf(string path, IReadOnlyList<string> pages)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        foreach (var text in pages)
        {
            // one PDF line per line break, and long lines broken at about 80 characters, so a page reads like a handout
            var page = builder.AddPage(595, 842);
            var y = 760.0;
            foreach (var line in Wrap(text))
            {
                page.AddText(line, 12, new UglyToad.PdfPig.Core.PdfPoint(50, y), font);
                y -= 18;
            }
        }
        File.WriteAllBytes(path, builder.Build());
    }

    private static IEnumerable<string> Wrap(string text)
    {
        foreach (var part in text.Split('\n'))
        {
            var rest = part.Trim();
            while (rest.Length > 80)
            {
                var cut = rest.LastIndexOf(' ', 80);
                if (cut <= 0) cut = 80;
                yield return rest[..cut];
                rest = rest[cut..].Trim();
            }

            if (rest.Length > 0) yield return rest;
        }
    }

    private static bool ReaderMarksChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "reader-marks");
            Directory.CreateDirectory(folder);
            var pdf = Path.Combine(folder, "ABC123_L3.pdf");
            File.WriteAllText(pdf, "made-up lecture bytes for the key");
            var runtime = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
            var source = new RuntimeShellDataSource(runtime);

            var first = source.ReaderMarks(pdf, 10)!;
            var empty = first.Names.Count == 0 && first.Flags.Count == 0 && first.FileKey.Length == 64;
            var saved = source.SaveReaderMarks(first with { Names = new Dictionary<int, string> { [5] = "需求分析", [12] = "too far" }, Flags = [3, 5, 5] }) is null;

            // moved and renamed: the same bytes, the same marks; a page past the end is left out
            var moved = Path.Combine(folder, "moved", "renamed.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
            File.Copy(pdf, moved, overwrite: true);
            var again = source.ReaderMarks(moved, 10)!;
            var followed = again.Names.Count == 1 && again.Names[5] == "需求分析" && again.Flags.SequenceEqual([3, 5]);
            var shorter = source.ReaderMarks(moved, 4)!.Flags.SequenceEqual([3]);

            // nothing left: no entry
            source.SaveReaderMarks(again with { Names = new Dictionary<int, string>(), Flags = [] });
            var store = new ReaderMarksStore(runtime.Root);
            var dropped = !File.ReadAllText(store.FilePath).Contains(again.FileKey, StringComparison.Ordinal);

            // a broken file is set aside and the reader starts empty
            File.WriteAllText(store.FilePath, "{ not json");
            var afterBad = source.ReaderMarks(pdf, 10);
            var setAside = afterBad is { Names.Count: 0 } && File.Exists(Path.Combine(runtime.Root, "state", "reader-marks.bad.json"));

            // the limit: the file touched longest ago goes
            var day = new DateOnly(2026, 1, 1);
            var limited = new ReaderMarksStore(Path.Combine(folder, "limit"), () => day);
            for (var i = 0; i <= ReaderMarksStore.MaxFiles; i++)
            {
                day = new DateOnly(2026, 1, 1).AddDays(i);
                limited.Save(i.ToString("x64"), new ReaderFileMarks(new Dictionary<int, string>(), [1]));
            }
            var capped = limited.Get(0.ToString("x64"), 5).IsEmpty && !limited.Get(1.ToString("x64"), 5).IsEmpty
                         && !limited.Get(ReaderMarksStore.MaxFiles.ToString("x64"), 5).IsEmpty;

            // a file that cannot be read gives no key (the reader says A15)
            var unreadable = source.ReaderMarks(Path.Combine(folder, "missing.pdf"), 3) is null;

            // R8 and R9: a page name never reaches a prompt; the outline asks for the summary only
            var lecture = Path.Combine(folder, "ABC123_L3.pdf.pdf");
            BuildTextPdf(lecture, ["Use case modelling. Actors are outside the system.", "Include and extend relations.", "Generalization of actors."]);
            var key = source.ReaderMarks(lecture, 3)!;
            source.SaveReaderMarks(key with { Names = new Dictionary<int, string> { [1] = "ZZNAME77" }, Flags = [1] });
            runtime.AddModel(new ScriptModel((_, user) => user.Contains("[第 1 页]", StringComparison.Ordinal)
                ? """{"sections":[{"page":1,"title":"Use case modelling and the actors outside the system boundary"},{"page":2,"title":"这一页讲什么的短标题"},{"page":3,"title":"Generalization"},{"page":9,"title":"Not asked"}]}"""
                : """{"summary":"A made-up lecture on use cases."}"""));
            var reader = new RuntimeReaderService(runtime);
            var prompts = new List<string>();
            reader.TracePrompts((system, user) => prompts.Add(system + " | " + user));
            reader.Open(lecture);
            var outline = reader.OutlineAsync().GetAwaiter().GetResult();
            _ = reader.RunActionAsync(1, 0, 0, 1, 1, "explain").GetAwaiter().GetResult();
            // R10, R11: example titles dropped, long ones cut to 6 words, pages outside the batch dropped
            var names = reader.SuggestPageNamesAsync([1, 2, 3]).GetAwaiter().GetResult() ?? [];
            var namesOk = names.Count == 2 && names[0] == (1, "Use case modelling and the actors") && names[1] == (3, "Generalization");
            // a small model's plain lines instead of JSON still give names (R24's loose reading)
            namesOk &= DocLecture.PageLines("第 21 页：类图简介 第 22 页：顺序图简介\nPage 23: Testing basics\nclass diagrams").Select(x => x.Page + "=" + x.Title)
                .SequenceEqual(["21=类图简介", "22=顺序图简介", "23=Testing basics"]);
            reader.Close();
            var noName = prompts.Count >= 3 && prompts.All(p => !p.Contains("ZZNAME77", StringComparison.Ordinal));
            var summaryOnly = outline.Sections.Count == 0 && outline.Summary.Length > 0 && !prompts[0].Contains("\"sections\"", StringComparison.Ordinal);

            var ok = empty && saved && followed && shorter && dropped && setAside && capped && unreadable && noName && summaryOnly && namesOk;
            Console.WriteLine($"marks    : empty at first {empty}, saved {saved}, follow the bytes {followed}, past the end left out {shorter}, "
                              + $"empty drops the entry {dropped}, bad file set aside {setAside}, limit {capped}, unreadable gives no key {unreadable}, "
                              + $"no name in {prompts.Count} prompts {noName}, outline asks for the summary only {summaryOnly}, "
                              + $"AI names cleaned {namesOk} ({string.Join("; ", names.Select(n => n.Page + "=" + n.Name))}), ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"marks    : failed: {ex.Message}");
            return false;
        }
    }
}
