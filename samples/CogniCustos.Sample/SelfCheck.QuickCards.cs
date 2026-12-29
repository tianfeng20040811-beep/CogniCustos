using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 47, 3-3, the acceptance through the bridge: the words of a real PDF, cards with their page, the covered test's order, a card
/// changed, the export, an older version of the file, and everything gone with the document.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary><c>--check-cards</c>: this check alone, in its own throw-away folder. No model is needed.</summary>
    public static int RunQuickCards()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var root = Path.Combine(Environment.CurrentDirectory, "artifacts", "card-check");
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        Directory.CreateDirectory(root);
        Program.BuildAvaloniaApp().SetupWithoutStarting(); // the texts are compiled resources; nothing is shown
        var ok = QuickCardBridgeChecks(root);
        Console.WriteLine(ok ? "OK: quick cards" : "CHECK FAIL");
        return ok ? 0 : 1;
    }

    private static bool QuickCardBridgeChecks(string root)
    {
        try
        {
            var home = Path.Combine(root, "quick-cards");
            var runtime = CogniCustosRuntime.Create(home);
            var source = new RuntimeShellDataSource(runtime);
            var file = Path.Combine(home, "ABC123_L4.pdf");
            string[] pages =
            [
                "Verification refers to checking that the product matches its specification.",
                "Validation is defined as checking that the product meets the needs of its users.",
                "The difference between verification and validation is the thing you compare with.",
            ];
            BuildTextPdf(file, pages);
            source.StudyOpened(file, "ABC123_L4", 3);

            var plan = source.QuickCardWordsAsync(file, "ABC123_L4", CancellationToken.None).GetAwaiter().GetResult().Plan!;
            var pair = plan.Words.FirstOrDefault(w => w.OtherPage > 0);
            var none = plan.Find("zorblax");
            var words = plan.Words.Count(w => w.OtherPage == 0) == 2 && pair is { Page: 1, OtherPage: 2 } && none is null;
            foreach (var word in plan.Words) plan.MakeAsync(word.Key, CancellationToken.None).GetAwaiter().GetResult();
            var twice = plan.MakeAsync(plan.Words[0].Key, CancellationToken.None).GetAwaiter().GetResult() is { Card: null, Failure: null };
            var cards = source.QuickCardsAsync(file).GetAwaiter().GetResult();
            var made = cards.Count == 3 && twice && cards.All(c => c.Quote.Length > 0 && c is { Page: > 0, State: "new", Edited: false, ByModel: false, OldVersion: false })
                       && cards.Where(c => c.Other is null).All(c => c.Line.Length is > 0 and <= CardMaker.EnLine);

            var changed = source.QuickCardEdit(cards[0].Id, "my own words", "") is null && source.QuickCardState(cards[0].Id, "again") is null
                          && source.QuickCardDelete(cards[^1].Id) is null && source.QuickCardDelete(cards[^1].Id) is not null;
            var all = source.AllQuickCards();
            BuildTextPdf(file, [.. pages, "One page more."]);
            var after = source.QuickCardsAsync(file).GetAwaiter().GetResult();
            var stored = changed && all.Count == 2 && after.Count == 2 && after.All(c => c.OldVersion) && after.Any(c => c is { Line: "my own words", Edited: true, State: "again" });
            var gone = source.StudyForget(file) is null && source.AllQuickCards().Count == 0;
            var ok = words && made && stored && gone;
            Console.WriteLine($"cards    : words {words} ({string.Join(", ", plan.Words.Select(w => $"{w.Front} p{w.Page}"))}), made once each {made}, changed and kept {stored}, gone with the document {gone}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("cards    : FAILED " + ex.Message);
            return false;
        }
    }
}
