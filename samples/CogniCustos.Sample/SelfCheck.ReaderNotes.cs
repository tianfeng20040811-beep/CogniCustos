using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>Design 27, 7.1 item 9: a note is kept with no path, a same name gets " 2", the original stays, its words are found.</summary>
    private static bool ReaderNotesChecks(string root)
    {
        try
        {
            var home = Path.Combine(root, "reader-notes");
            var runtime = CogniCustosRuntime.Create(home);
            var source = new RuntimeShellDataSource(runtime);
            var file = Path.Combine(home, "ABC123_L3.pdf");
            BuildTextPdf(file, ["Stacks.", "A stack is a last-in, first-out (LIFO) data structure."]);
            const string body = "[AI 归纳] 出自《ABC123_L3》第 2 页 · 讲明白\nA stack keeps the newest plate zorblax on top.\n依据：『A stack is a last-in, first-out (LIFO) data structure.』";
            var first = source.SaveReaderNote(new ReaderNote(file, "ABC123_L3 · 第 2 页 · 讲明白", 2, body));
            var second = source.SaveReaderNote(new ReaderNote(file, "ABC123_L3 · 第 2 页 · 讲明白", 2, body));
            var docs = runtime.KnowledgeStore!.Documents().Where(d => d.Kind == "summary").ToList();
            var kept = first.Name == "ABC123_L3 · 第 2 页 · 讲明白" && second.Name == "ABC123_L3 · 第 2 页 · 讲明白 2"
                       && docs.Count == 2 && docs.All(d => d.Path is null && d.Author == "model" && d.Representation == "summary"
                                                          && d.SourceRef!.StartsWith("reader:", StringComparison.Ordinal) && d.SourceRef.EndsWith("#p2", StringComparison.Ordinal));
            var original = File.Exists(file);
            var hits = runtime.KnowledgeStore.SearchAsync("zorblax").GetAwaiter().GetResult();
            var found = hits.Count > 0;
            var ok = kept && original && found;
            Console.WriteLine($"kb notes : kept twice with \" 2\" and no path {kept}, original still there {original}, found by its words {found}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("kb notes : FAILED " + ex.Message);
            return false;
        }
    }
}
