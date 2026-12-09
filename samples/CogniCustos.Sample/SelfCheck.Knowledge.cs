using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 06, 8.3: read and import a made-up file through the bridge, ask, see the source; a review point; removal.</summary>
internal static partial class SelfCheck
{
    private static bool KnowledgeChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "knowledge"));
            runtime.ClassifyByModel = false;
            runtime.AddModel(new ScriptModel((_, _) => """{"action":"answer","text":"参与者是系统外部的角色。"}"""));
            var source = new RuntimeShellDataSource(runtime);
            var file = Path.Combine(root, "kb-demo.md");
            File.WriteAllText(file, "用例图描述参与者和系统之间的交互。参与者是系统外部的角色，可以是人，也可以是别的系统。\f"
                                    + "include 表示一个用例总是包含另一个用例的行为；extend 表示只在某个条件下才附加的行为。");
            var preview = source.KnowledgeReadAsync([file]).GetAwaiter().GetResult();
            var listedBefore = source.KnowledgeDocuments().Count;
            var imported = source.KnowledgeImportAsync(preview.Id).GetAwaiter().GetResult();
            var listed = source.KnowledgeDocuments();
            var asked = source.AskReplyAsync("用例图里的参与者是什么？", new AskProgress()).GetAwaiter().GetResult();
            var cited = asked?.Sources.Any(s => s.Name == "kb-demo.md") == true;

            source.ReviewAdd(new ReviewDraft(@"C:\made-up\SAD 3.pdf", "SAD 3", 5, "什么是泛化", "泛化：子用例继承父用例的行为。",
                KeyPointKinds.Model, "", "讲解"));
            var review = source.AskReplyAsync("泛化是什么关系？", new AskProgress()).GetAwaiter().GetResult();
            var fromReview = review?.Sources.Any(s => s.Origin == KnowledgeOrigin.ReviewSheet && s.Page == 5) == true;

            var id = imported.Imported.FirstOrDefault()?.DocumentId ?? "";
            var removed = source.KnowledgeDelete(id) is null;
            var after = source.AskReplyAsync("用例图里的参与者是什么？", new AskProgress()).GetAwaiter().GetResult();
            var gone = after?.Sources.All(s => s.Name != "kb-demo.md") == true;

            var ok = preview.Items.Single().Problem == KnowledgeImportProblem.None && listedBefore == 0 && listed.Count == 1
                     && cited && fromReview && removed && gone;
            Console.WriteLine($"knowledge: imported {imported.Imported.Count}, listed {listed.Count}, cited {cited}, review cited {fromReview}, removed {removed} and not cited {gone}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"knowledge: failed: {ex.Message}");
            return false;
        }
    }
}
