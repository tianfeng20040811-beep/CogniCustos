using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 14, 8.3: quick actions through the bridge, kept in the one settings file; a map read back; constants in step.</summary>
internal static partial class SelfCheck
{
    private static bool ReaderActionChecks(string root)
    {
        try
        {
            var home = Path.Combine(root, "reader-actions");
            var runtime = CogniCustosRuntime.Create(home);
            var source = new RuntimeShellDataSource(runtime);

            // 1: the built-in defaults (seven since design 33 N2); add one, hide one, swap two, keep preferences; read back from the file
            var defaults = source.ReaderActions();
            var list = defaults.Actions.ToList();
            var custom = new ReaderQuickAction(ReaderActionIds.NewCustom(), "Exam points", "List what could be examined here.", ReaderActionForms.Text, false, false, false);
            list.Add(custom);
            list[2] = list[2] with { Hidden = true };
            (list[0], list[1]) = (list[1], list[0]);
            var saved = source.SaveReaderActions(list) is null;
            var prefsSaved = source.SaveReadingPreferences(new ReadingPreferences("en", "brief", false)) is null;
            var stateFiles = Directory.GetFiles(Path.Combine(home, "state")).Select(Path.GetFileName).OrderBy(n => n).ToList();
            var back = new RuntimeShellDataSource(CogniCustosRuntime.Create(home)).ReaderActions();
            var same = back.Actions.Select(a => (a.Id, a.Hidden)).SequenceEqual(list.Select(a => (a.Id, a.Hidden)))
                       && back.Actions.Last().Name == "Exam points" && back.Preferences == new ReadingPreferences("en", "brief", false);

            // 2: a seventh custom one and a 17-unit name are refused; reset goes back to six, preferences stay
            var full = back.Actions.ToList();
            for (var i = 0; i < 5; i++) full.Add(custom with { Id = ReaderActionIds.NewCustom(), Name = "N" + i });
            var twelve = source.SaveReaderActions(full) is null;
            var thirteen = source.SaveReaderActions(full.Append(custom with { Id = ReaderActionIds.NewCustom(), Name = "One more" }).ToList()) is not null;
            var longName = source.SaveReaderActions(back.Actions.Append(custom with { Id = ReaderActionIds.NewCustom(), Name = "SWOT分析SWOT分析a" }).ToList()) is not null;
            var reset = source.ResetReaderActions() is null;
            var afterReset = source.ReaderActions();
            var resetOk = reset && afterReset.Actions.Count == ReaderActionCatalog.BuiltIns.Count && /* design 33: seven */ afterReset.Actions.All(a => a.BuiltIn && !a.Hidden)
                          && afterReset.Preferences == new ReadingPreferences("en", "brief", false);

            // 3: a mind map through the lecture with a made-up model, read back by the outline reader
            runtime.AddModel(new ScriptModel((_, _) => "- Use cases\n  - Include\n    - always\n  - Extend\n    - on a condition\n  - Generalization"));
            var lecture = new DocLecture(runtime.Models);
            var map = lecture.RunActionAsync(new DocActionRequest("f.pdf", 3, "page", new string('w', 20) + " use case relations: include, extend and generalization",
                "mindmap", null, ReaderActionCatalog.FormMap, ReadingPrefs.From(null))).GetAwaiter().GetResult();
            var parsed = MindMapOutline.Parse(map.Text, "f · p3");
            var mapOk = map.Status == DocActionStatus.Ok && parsed is { NodeCount: 6, RootAdded: false };

            // 4: the interface and the core agree on the ids and the limits
            var constantsOk = ReaderActionLimits.MaxActions == ReaderActionRules.MaxActions
                              && ReaderActionLimits.MaxNameUnits == ReaderActionRules.MaxNameUnits
                              && ReaderActionLimits.MaxInstructionChars == ReaderActionRules.MaxInstructionChars
                              && ReaderActionIds.BuiltIn.SequenceEqual(ReaderActionCatalog.BuiltIns.Select(b => b.Id))
                              && ReaderActionLimits.NameUnits("SWOT分析") == ReaderActionRules.NameUnits("SWOT分析");

            // 5: design 27, R73 and R80: highlights off in green and a map language survive a save from the settings page,
            // which does not carry the map's language
            var p0 = source.ReaderActions().Preferences;
            var kept = source.SaveReadingPreferences(p0 with { MapLanguage = "both" }) is null
                       && source.SaveReadingPreferences(p0 with { ShowHighlights = false, HighlightColour = "green", MapLanguage = null }) is null;
            var p1 = new RuntimeShellDataSource(CogniCustosRuntime.Create(home)).ReaderActions().Preferences;
            var newPrefsOk = kept && p1.MapLanguage == "both" && !p1.ShowHighlights && p1.HighlightColour == "green";
            source.SaveReadingPreferences(p1 with { ShowHighlights = true, HighlightColour = "nonsense" });
            var p2 = source.ReaderActions().Preferences;
            newPrefsOk &= p2.ShowHighlights && p2.HighlightColour == "yellow";

            var ok = defaults.Actions.Count == ReaderActionCatalog.BuiltIns.Count && saved && prefsSaved && same && string.Join(",", stateFiles).Contains("settings.json")
                     && twelve && thirteen && longName && resetOk && mapOk && constantsOk && newPrefsOk;
            Console.WriteLine($"reader   : defaults {defaults.Actions.Count}, saved and read back {same}, state files [{string.Join(",", stateFiles)}], "
                              + $"13th refused {thirteen}, long name refused {longName}, reset {resetOk}, map {parsed?.NodeCount} nodes, constants {constantsOk}, highlights and map language kept {newPrefsOk}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("reader   : FAILED " + ex.Message);
            return false;
        }
    }
}
