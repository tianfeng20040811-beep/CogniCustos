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

            // a mail put in with 收录 and then deleted from the knowledge base goes back to the text read (design 45, 1-7 A)
            var mail = runtime.Raw.Put("email", "office@example.edu", "Lab 4 moves to Thursday this week.");
            var documentsBefore = source.KnowledgeDocuments().Select(d => d.Id).ToHashSet();
            var accepted = runtime.AcceptRawAsync(mail.Id).GetAwaiter().GetResult().Ok && runtime.Raw.Get(mail.Id)?.Status == "accepted";
            var material = source.KnowledgeDocuments().FirstOrDefault(d => !documentsBefore.Contains(d.Id));

            // 12-17, the coordinator's second knowledge fix: such a material is the mail or page it was, under its title and with where
            // it was read, never the student's own file "raw:<id>"; the same in the list, under an answer and in a search
            var asMail = material is { Origin: KnowledgeOrigin.Mail, From: "office@example.edu" } && material.Name == mail.Title;
            var page = runtime.Raw.Put("web", "library.abc-uni.example", "The library opens at 8 am in the exam weeks.", "Library hours");
            var portal = runtime.Raw.Put("portal", "https://portal.abc-uni.example/ABC123/news", "The ABC123 tutorial moves to room DK B.",
                "ABC123 news");
            var kinds = new[] { (Text: page, Origin: KnowledgeOrigin.Web), (Text: portal, Origin: KnowledgeOrigin.PortalPage) }.All(x =>
            {
                var before = source.KnowledgeDocuments().Select(d => d.Id).ToHashSet();
                if (!runtime.AcceptRawAsync(x.Text.Id).GetAwaiter().GetResult().Ok) return false;
                var row = source.KnowledgeDocuments().FirstOrDefault(d => !before.Contains(d.Id));
                return row is not null && row.Origin == x.Origin && row.Name == x.Text.Title && row.From == x.Text.Source;
            });
            var stored = material is not null ? runtime.KnowledgeStore?.Document(long.Parse(material.Id)) : null;
            IReadOnlyList<AnswerSourceInfo> cites = stored is null ? [] : source.SourcesOf(new ChatReply("a", [])
            {
                Sources = [new AnswerSource(stored.Id, stored.Name, stored.Kind, stored.SourceRef, null, null, "keyword")],
            });
            var underAnswer = cites is [{ Origin: KnowledgeOrigin.Mail } cite] && cite.Name == mail.Title;
            // and through a real question: the runtime names the source by its title and keeps raw:<id> as its reference (12-17)
            var lab = source.AskReplyAsync("What is Lab 4?", new AskProgress()).GetAwaiter().GetResult();
            underAnswer &= lab?.Sources.Any(s => s.Origin == KnowledgeOrigin.Mail && s.Name == mail.Title) == true
                           && lab.Sources.All(s => !s.Name.StartsWith("raw:", StringComparison.Ordinal));
            var inSearch = source.KnowledgeSearchAsync("Thursday").GetAwaiter().GetResult()
                .Any(r => r.DocumentName == mail.Title && r.Origin == KnowledgeOrigin.Mail);
            // the 原文 dialog names the kind in the interface language, never the stored word "email" (12-17)
            var dialog = source.RawMaterial(mail.Id)?.Kind == CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Origin.Mail")
                         && source.RawMaterial(portal.Id)?.Kind == CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Origin.PortalPage");
            var shown = asMail && kinds && underAnswer && inSearch && dialog;

            var released = material is not null && source.KnowledgeDelete(material.Id) is null && runtime.Raw.Get(mail.Id)?.Status == "dismissed";

            var ok = preview.Items.Single().Problem == KnowledgeImportProblem.None && listedBefore == 0 && listed.Count == 1
                     && cited && fromReview && removed && gone && accepted && shown && released;
            Console.WriteLine($"knowledge: imported {imported.Imported.Count}, listed {listed.Count}, cited {cited}, review cited {fromReview}, removed {removed} and not cited {gone}, mail put in {accepted}, shown as what it was {shown} (list {asMail}, web and portal pages {kinds}, under an answer {underAnswer}, in a search {inSearch}, in the dialog {dialog}), given back {released}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"knowledge: failed: {ex.Message}");
            return false;
        }
    }
}
