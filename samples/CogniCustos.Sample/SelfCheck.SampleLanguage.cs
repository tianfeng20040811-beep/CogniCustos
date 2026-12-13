using System.Text.Json;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>
    /// Design 39, Z4: a new data folder's samples are in the language of the first start (two tasks, one calendar entry,
    /// one card, the text as in the table), and opening the folder again in the other language changes nothing (R2).
    /// No window here, so the texts come from SampleTexts (R1).
    /// </summary>
    private static bool SampleLanguageChecks(string root)
    {
        var before = PromptLanguage.Code;
        try
        {
            var ok = true;
            foreach (var lang in new[] { "zh", "en" })
            {
                PromptLanguage.Set(lang == "en" ? "en-US" : "zh-CN");
                var runtime = CogniCustosRuntime.Create(Path.Combine(root, "samples-" + lang));
                _ = new RuntimeShellDataSource(runtime);
                var first = Snapshot(runtime);
                var zh = lang == "zh";
                string Title(string key) => string.Format(Pick("Sample.Format", zh), Pick(key, zh));
                var expected = new[]
                {
                    Title("Sample.Task.Review"), Title("Sample.Task.Outline"), Title("Sample.Event.Test"),
                    Title("Sample.Card.Meeting"), Pick("Sample.Card.Note", zh), Pick("Sample.Card.Place", zh),
                };
                var match = first.SequenceEqual(expected);

                PromptLanguage.Set(zh ? "en-US" : "zh-CN");
                _ = new RuntimeShellDataSource(runtime);
                var again = Snapshot(runtime);
                var kept = again.SequenceEqual(first);
                Console.WriteLine($"samples  : {lang} as in the table {match} ({string.Join(" | ", first)}), unchanged after switching {kept}");
                ok &= match && kept;
            }
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("samples  : FAILED " + ex.Message);
            return false;
        }
        finally { PromptLanguage.Set(before == "en" ? "en-US" : "zh-CN"); }
    }

    private static string Pick(string key, bool zh)
    {
        var pair = SampleTexts.All.First(p => p.Key == key);
        return zh ? pair.Zh : pair.En;
    }

    /// <summary>Task titles by due date, the calendar entry, the card's title, note and place.</summary>
    private static string[] Snapshot(CogniCustosRuntime runtime)
    {
        var tasks = runtime.Tasks.ListAsync().GetAwaiter().GetResult().OrderBy(t => t.Due).Select(t => t.Title).ToList();
        var blocks = runtime.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().Select(b => b.Title).ToList();
        var card = runtime.Gate.Pending().Single();
        var place = JsonDocument.Parse(card.Changes[0].Payload).RootElement.GetProperty("place").GetString() ?? "";
        return [.. tasks, .. blocks, card.Title, card.Summary, place];
    }
}
