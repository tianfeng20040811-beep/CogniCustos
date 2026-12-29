using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 49, 5-2: the Malay interface text matches the English file, fits the pages, and nothing English is left over.</summary>
internal static partial class Program
{
    private static void MalayTests()
    {
        Test("malay_file_has_every_english_key_with_its_placeholders_and_no_chinese", (_, _) =>
        {
            Dictionary<string, string> Read(string code) => Regex
                .Matches(File.ReadAllText(FindSourceFile($"src/CogniCustos.Ui/Resources/Lang.{code}.axaml")), "<x:String x:Key=\"([^\"]+)\"[^>]*>([^<]*)</x:String>")
                .ToDictionary(m => m.Groups[1].Value, m => System.Net.WebUtility.HtmlDecode(m.Groups[2].Value));
            var en = Read("en");
            var ms = Read("ms");
            var missing = en.Keys.Except(ms.Keys).ToList();
            var extra = ms.Keys.Except(en.Keys).ToList();
            Check(missing.Count == 0 && extra.Count == 0, $"missing in Malay: {string.Join(", ", missing.Take(20))}; not in English: {string.Join(", ", extra.Take(20))}");
            static string Holes(string text) => string.Join(" ", Regex.Matches(text, @"\{\d[^}]*\}").Select(m => m.Value).Order());
            static string Ends(string text) => $"{text.StartsWith(' ')}{text.EndsWith(' ')}";
            var wrong = en.Where(p => Holes(p.Value) != Holes(ms[p.Key]) || Ends(p.Value) != Ends(ms[p.Key])
                                      || (p.Key != "Lang.Chinese" && p.Key != "Lang.Code.Zh" && Regex.IsMatch(ms[p.Key], @"[\u4e00-\u9fff]") && !Regex.IsMatch(p.Value, @"[\u4e00-\u9fff]")))
                .Select(p => p.Key).ToList();
            Check(wrong.Count == 0, "placeholders, spaces or language differ: " + string.Join(", ", wrong.Take(20)));
        });

        Test("malay_menu_says_it_waits_for_a_proofreader_and_no_other_language_does", (vm, w) =>
        {
            var note = w.GetVisualDescendants().OfType<LanguagePicker>().First().FindControl<TextBlock>("MalayNote");
            Check(note is not null, "the note is not in the language menu");
            foreach (var (code, shown) in new[] { ("en", false), ("ms", true), ("zh", false) })
            {
                vm.SetLanguageCommand.Execute(code);
                Pump();
                Check(Localizer.Current == code, $"the language is {Localizer.Current}, not {code}");
                Check(note!.IsVisible == shown, $"in {code} the note is {(note.IsVisible ? "shown" : "hidden")}");
            }

            vm.SetLanguageCommand.Execute("en");
            Pump();
        });

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        {
            Test($"malay_text_is_not_cut_off_{width}x{height}", (_, _) =>
            {
                var found = CutOffStates.SelectMany(s => CutOffIn(s.En, Localizer.English, width, height, then: Localizer.Malay).Select(f => $"{s.Page}: {f}")).ToList();
                foreach (var f in found) Console.WriteLine("      " + f);
                Localizer.SetLanguage(Localizer.English);
                Check(found.Count == 0, $"{found.Count} piece(s) of Malay text are cut off (listed above)");
            });
        }

        Test("malay_pages_have_no_english_interface_text_left", (_, _) =>
        {
            var found = new List<string>();
            foreach (var (page, state, _) in CutOffStates)
            {
                var mixed = new List<string>();
                CutOffIn(state, Localizer.English, 1280, 720, mixed, Localizer.Malay);
                found.AddRange(mixed.Select(f => $"{page}: {f}"));
            }

            // written before the language was switched and kept as they were: the sample file and actions, what was sent, what was just done,
            // the title of an open window, the name on an answer
            Localizer.SetLanguage(Localizer.English);
            var kept = new[] { "Assistant.Image.OnlyPicture", "Calendar.Done.Add", "Revise.Title", "Reader.Quick.Name.explain", "Demo.Reader.Summary", "Demo.Reader.Quick.Instruction",
                "Demo.Reader.Quick.Custom.Name", "Demo.Reader.Quick.Custom.Instruction" }.Select(k => Localizer.Get(k)).ToList();
            found.RemoveAll(f => f.Contains(" ReaderFileName '", StringComparison.Ordinal)
                                 || kept.Any(t => f.EndsWith("'" + (t.Length > 40 ? t[..40] + "…" : t) + "'", StringComparison.Ordinal)));
            // words of the sample questions and cards, which were made before the switch
            var sample = new[] { "Demo.Cards", "Demo.Practice.S1", "Demo.Practice.S2", "Demo.Practice.S3", "Demo.Practice.Q2", "Demo.Practice.O2" }.Select(k => Localizer.Get(k)).ToList();
            found.RemoveAll(f => Regex.Match(f, "'(.+?)…?'$") is { Success: true } said && sample.Any(s => s.Contains(said.Groups[1].Value, StringComparison.Ordinal)));
            foreach (var f in found.Distinct()) Console.WriteLine("      " + f);
            Check(found.Count == 0, $"{found.Count} text(s) stay in English (listed above)");
        });

        // a map in the interface's language, offered where the interface is Malay
        Test("malay_map_language_is_offered_in_the_malay_interface_only", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Malay);
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            string? saved = null;
            vm.LoadReadingPreferences = () => new ReadingPreferences("auto", "standard", true, true, saved);
            vm.SaveMapLanguage = l => { saved = l; return null; };
            vm.SelectRectangle(0.1, 0.2, 0.6, 0.5);
            stub.Results.Enqueue(MapResult(Outline("Rajah kes guna", "Pelakon", "Kes guna", "Hubungan")));
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            Check(vm.OffersMalayMap && vm.MapLanguageMs && !vm.MapLanguageEn, $"the Malay map lights '{vm.MapLanguage}'");
            stub.Results.Enqueue(MapResult(Outline("Use case diagram", "Actors", "Use cases", "Relations")));
            vm.SwitchMapLanguageAsync("en").GetAwaiter().GetResult();
            Check(stub.MapLanguages.LastOrDefault() == "en" && vm.MapLanguageEn && !vm.MapLanguageMs && saved == "en", $"English was not taken: '{vm.MapLanguage}', saved {saved}");
            stub.Results.Enqueue(MapResult(Outline("Rajah kes guna", "Pelakon", "Kes guna", "Hubungan")));
            vm.SwitchMapLanguageAsync("ms").GetAwaiter().GetResult();
            Check(stub.MapLanguages.LastOrDefault() == "ms" && vm.MapLanguageMs && saved == "ms", $"Malay was not taken: '{vm.MapLanguage}', saved {saved}");
            Localizer.SetLanguage(Localizer.English);
            var other = QuickReaderVm(new QuickReader());
            other.LoadReadingPreferences = () => new ReadingPreferences("auto", "standard", true, true, "ms");
            Check(!other.OffersMalayMap && other.MapLanguageEn, "the English interface offers a Malay map");
        });

        // 12-24: a package made before the proofreading does not offer the Malay interface (publish-release.ps1 -WithoutMalay)
        Test("malay_put_away_is_offered_nowhere", (vm, w) =>
        {
            Localizer.MalayPutAway = true;
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    vm.ApplyLanguage(language);
                    Pump();
                    Check(vm.Languages.Select(l => l.Code).SequenceEqual(["en", "zh"]), $"{language}: the menu has {string.Join(",", vm.Languages.Select(l => l.Code))}");
                    Check(!vm.IsMalay && Localizer.Current == language, $"{language}: the interface is in {Localizer.Current}");
                }

                Localizer.SetLanguage(Localizer.Malay); // a language saved before, handed to the window
                Pump();
                Check(Localizer.Current == Localizer.English && Localizer.Get("Nav.Today") == Localizer.GetIn("en", "Nav.Today"), $"Malay asked for: the interface is in {Localizer.Current}");
                var reader = QuickReaderVm(new QuickReader());
                reader.LoadReadingPreferences = () => new ReadingPreferences("auto", "standard", true, true, "ms");
                Check(!reader.OffersMalayMap && reader.MapLanguageEn, "a map in Malay is offered");
                Check(Localizer.GetIn("ms", "Nav.Today") != Localizer.Get("Nav.Today"), "an answer in Malay has no Malay words any more");
            }
            finally { Localizer.MalayPutAway = false; }
        });

        // 12-25: Malay is in the version that is handed out, not proofread by a person: where a student is told of it, that is said as well
        Test("malay_interface_is_only_taught_with_the_words_that_nobody_proofread_it", (_, _) =>
        {
            var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Core/MalaySentences.cs"))!, "..", ".."));
            var files = Directory.EnumerateFiles(Path.Combine(root, "docs", "user-guide"), "*.md", SearchOption.AllDirectories)
                .Concat([Path.Combine(root, "README.md"), Path.Combine(root, "docs", "release", "README-run.md")]).ToList();
            // the pages in Malay name their own language on every button for a translation; the interface is named there as "antara muka … Melayu"
            bool InMalay(string f) => Path.GetFileName(Path.GetDirectoryName(f)) == "ms";
            var named = files.Where(f => Regex.IsMatch(File.ReadAllText(f), InMalay(f) ? @"antara muka[^.\n]*Melayu|中 / EN / BM" : @"马来(?:文|语)?(?:的)?界面|Bahasa Melayu|Malay interface|interface in Malay", RegexOptions.IgnoreCase)).ToList();
            var silent = named.Where(f => !Regex.IsMatch(File.ReadAllText(f), InMalay(f) ? "belum disemak oleh manusia" : @"没有经过真人校对|No person has proofread", RegexOptions.None)).Select(f => Path.GetFileName(Path.GetDirectoryName(f)) + "/" + Path.GetFileName(f)).ToList();
            Check(files.Count > 40 && named.Count >= 3 && named.Any(InMalay) && silent.Count == 0, $"{files.Count} files read, {named.Count} name the Malay interface; not said to be unproofread in {string.Join(", ", silent)}");
        });

        // R2: a sentence is looked up by its English form, so a changed English sentence would silently be shown in English again
        Test("malay_sentences_still_match_the_english_in_the_program", (_, _) =>
        {
            var core = Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Core/MalaySentences.cs"))!;
            var root = Path.GetFullPath(Path.Combine(core, "..", ".."));
            string Joined(string text) => Regex.Replace(text, "\"\\s*\\+\\s*\"", string.Empty);
            var program = Joined(string.Concat(new[] { "src/CogniCustos.Core", "src/CogniCustos.Adapters", "src/CogniCustos.Portal.Windows", "samples/CogniCustos.Sample" }
                .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
                .Where(f => !f.Contains("obj") && Path.GetFileName(f) != "MalaySentences.cs").Select(File.ReadAllText)));
            var lines = Regex.Matches(Joined(File.ReadAllText(Path.Combine(core, "MalaySentences.cs"))), "\\[(\"(?:[^\"\\\\]|\\\\.)*\")\\] =\\s+(\"(?:[^\"\\\\]|\\\\.)*\")").ToList();
            Check(lines.Count > 400, $"only {lines.Count} lines were read from the table");
            var stale = lines.Where(m => !program.Contains(m.Groups[1].Value, StringComparison.Ordinal)).Select(m => m.Groups[1].Value).ToList();
            Check(stale.Count == 0, $"{stale.Count} English form(s) are no longer in the program: {string.Join(" | ", stale.Take(10))}");
            static string Shape(string t) => $"{t.StartsWith("\" ")}{t.EndsWith(" \"")}{Regex.Matches(t, @"\\n").Count}";
            var odd = lines.Where(m => Shape(m.Groups[1].Value) != Shape(m.Groups[2].Value) || Regex.IsMatch(m.Groups[2].Value, @"[\u4e00-\u9fff]")).Select(m => m.Groups[1].Value).ToList();
            Check(odd.Count == 0, "spaces, line breaks or language differ: " + string.Join(" | ", odd.Take(10)));
        });
    }
}
