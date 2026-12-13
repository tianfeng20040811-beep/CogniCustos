using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, R1–R7: a made-up file with a chosen number of pages, each with one line of text.</summary>
internal sealed class PagesReader(int pages) : IReaderService
{
    public string Title => "ABC123_L3.pdf";
    public int PageCount => pages;
    public static int NameCalls;
    public static List<int> NamedPages = [];

    public Task<IReadOnlyList<(int Page, string Name)>?> SuggestPageNamesAsync(IReadOnlyList<int> asked, CancellationToken ct = default)
    {
        NameCalls++;
        NamedPages.AddRange(asked);
        return Task.FromResult<IReadOnlyList<(int Page, string Name)>?>(asked.Select(p => (p, $"Topic {p}")).Append((999, "not asked")).ToList());
    }
    public string? Open(string path) => null;
    public ReaderPageImage Render(int page, int targetWidth) => new(new byte[40 * 40 * 4], 40, 40);
    public string PageText(int page) => page == 4 ? string.Empty : $"Use case modelling part {page}\nmore text";
    public string TextIn(int page, double x0, double y0, double x1, double y1) => string.Empty;
    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) => Task.FromResult(new ReaderOutline("summary", [new ReaderSection(1, "an outline title")]));
    public Task<string> AskAsync(int page, double x0, double y0, double x1, double y1, string question, CancellationToken ct = default) => Task.FromResult("answer");
    public void Close()
    {
    }
}

internal static partial class Program
{
    private static (ReaderViewModel Vm, Dictionary<string, ReaderPageMarks> Kept) ContentsVm(int pages, Dictionary<string, ReaderPageMarks>? kept = null, bool unreadable = false)
    {
        kept ??= [];
        var store = kept;
        var vm = new ReaderViewModel(() => new PagesReader(pages)) { LoadQuickActions = () => ReaderActionDefaults.Set().Actions };
        vm.UseMarksStore((path, count) => unreadable ? null : store.GetValueOrDefault("k") ?? ReaderPageMarks.EmptyFor("k"),
            marks => { store["k"] = marks; return null; });
        vm.OpenPreview("ABC123_L3.pdf");
        PumpUntil(() => vm.MarksReady || vm.Status.Length > 0);
        return (vm, store);
    }

    private static void ContentsTests()
    {
        Test("contents_are_one_row_per_page_named_and_flagged_and_kept", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var (vm, kept) = ContentsVm(5);
                Check(vm.MarksReady && vm.Contents.Count == 5 && vm.PageRows.All(r => r.Display == string.Format(Localizer.Get("Reader.Page.Default"), r.Page)),
                    $"{lang}: rows '{string.Join(" | ", vm.PageRows.Select(r => r.Display))}'");
                Check(vm.PageRows[0].IsCurrent && !vm.PageRows[1].IsCurrent, $"{lang}: the current row is not marked");
                Check(vm.PageRows[1].Tip == string.Format(Localizer.Get("Reader.Page.Head"), "Use case modelling part 2"), $"{lang}: the tip is '{vm.PageRows[1].Tip}'");
                Check(vm.PageRows[3].Tip == Localizer.Get("Reader.Page.NoText"), $"{lang}: a page without text has the tip '{vm.PageRows[3].Tip}'");

                // R3: rename, Esc, empty, the width limit
                var row = vm.PageRows[1];
                row.BeginRename();
                row.EditText = "需求分析";
                row.CommitRename();
                Check(row.Display == "2 · 需求分析" && row.Tip.StartsWith("需求分析\n", StringComparison.Ordinal), $"{lang}: renamed row says '{row.Display}' / '{row.Tip}'");
                Check(kept["k"].Names[2] == "需求分析", $"{lang}: the name was not kept");
                row.BeginRename();
                row.EditText = "something else";
                row.CancelRename();
                Check(row.Name == "需求分析", $"{lang}: Esc changed the name to '{row.Name}'");
                vm.PageRows[2].BeginRename();
                vm.PageRows[2].EditText = new string('长', 30);
                vm.PageRows[2].CommitRename();
                Check(vm.PageRows[2].Name!.Length == 20, $"{lang}: a 60-unit name was kept as {vm.PageRows[2].Name!.Length} characters");
                vm.PageRows[2].BeginRename();
                vm.PageRows[2].EditText = "  ";
                vm.PageRows[2].CommitRename();
                Check(vm.PageRows[2].Name is null && !kept["k"].Names.ContainsKey(3), $"{lang}: an empty name did not restore the page number");

                // R4 and R5: flags, the flag beside the page label, the filter
                vm.FlaggedOnly = true;
                Check(vm.ShowNoFlags && vm.Contents.Count == 0, $"{lang}: no A7 with nothing flagged");
                vm.FlaggedOnly = false;
                vm.PageRows[2].ToggleFlagCommand.Execute(null);
                vm.GoToPage(3);
                Pump();
                Check(vm.CurrentPageFlagged && vm.FlagCount == 1 && kept["k"].Flags.SequenceEqual([3]), $"{lang}: the flag is not shared or kept");
                vm.ToggleCurrentFlagCommand.Execute(null);
                Check(!vm.PageRows[2].IsFlagged, $"{lang}: the label's flag did not reach the row");
                vm.ToggleCurrentFlagCommand.Execute(null);
                vm.FlaggedOnly = true;
                Check(vm.Contents.Count == 1 && vm.Contents[0] == vm.PageRows[2] && vm.FilterFlaggedText == string.Format(Localizer.Get("Reader.Filter.Flagged"), 1),
                    $"{lang}: the filter shows {vm.Contents.Count} rows, '{vm.FilterFlaggedText}'");
                vm.Close();

                // R7: the same file again: names and flags come back
                var (again, _) = ContentsVm(5, kept);
                Check(again.PageRows[1].Name == "需求分析" && again.PageRows[2].IsFlagged, $"{lang}: the marks did not come back");
                again.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("contents_over_twenty_pages_fold_in_tens_and_follow_the_page", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var (vm, _) = ContentsVm(45);
            var groups = vm.Contents.OfType<ReaderPageGroupRow>().ToList();
            Check(groups.Count == 5 && groups[4].Last == 45, $"{groups.Count} groups");
            Check(vm.Contents.OfType<ReaderPageRow>().Count() == 10 && groups[0].IsExpanded && !groups[1].IsExpanded, "only the first group should be open");
            Check(groups[1].Header == "第 11–20 页", $"the head says '{groups[1].Header}'");
            vm.GoToPage(33);
            Pump();
            Check(groups[3].IsExpanded && vm.Contents.Contains(vm.PageRows[32]), "turning to page 33 did not open its group");
            vm.PageRows[32].ToggleFlagCommand.Execute(null);
            Check(groups[3].Header == "第 31–40 页 · 1 面小旗", $"the head says '{groups[3].Header}'");
            groups[3].ToggleCommand.Execute(null);
            Check(!vm.Contents.Contains(vm.PageRows[32]), "the group did not fold");
            vm.FlaggedOnly = true;
            Check(vm.Contents.Count == 1 && vm.Contents[0] == vm.PageRows[32], "the filter is grouped");
            vm.Close();
            Localizer.SetLanguage(Localizer.English);
        });

        Test("contents_without_a_file_key_say_so_and_cannot_be_marked", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var (vm, kept) = ContentsVm(5, unreadable: true);
            Check(!vm.MarksReady && vm.Status.StartsWith("页名和小旗没有存上：", StringComparison.Ordinal), $"the status is '{vm.Status}'");
            Check(!vm.PageRows[0].ToggleFlagCommand.CanExecute(null) && !vm.PageRows[0].RenameCommand.CanExecute(null) && !vm.ToggleCurrentFlagCommand.CanExecute(null),
                "a flag or a name can be set without a key");
            Check(kept.Count == 0, "something was kept");
            vm.Close();
            Localizer.SetLanguage(Localizer.English);
        });
    }
}

internal static partial class Program
{
    private static void HintTests()
    {
        Test("reader_box_with_words_says_the_next_step_and_a_result_settles_it", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var stub = new QuickReader();
                var vm = QuickReaderVm(stub);
                vm.ToggleColumnCommand.Execute("right");
                Check(vm.RightCollapsed, $"{lang}: the right column did not fold");
                vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                var expected = string.Format(Localizer.Get("Reader.Selection.Hint"), stub.Selected.Length, Math.Min(9, vm.QuickButtons.Count));
                Check(vm.SelectionIsHint && vm.SelectionLabel == expected, $"{lang}: the row says '{vm.SelectionLabel}'");
                Check(vm.SelectionTip!.Contains(stub.Selected[..20], StringComparison.Ordinal), $"{lang}: the tip is '{vm.SelectionTip}'");
                Check(vm.AskRowArmed, $"{lang}: the ask row is not armed");
                var run = vm.RunQuickAsync(vm.QuickButtons[0]);
                PumpUntil(() => run.IsCompleted);
                Pump();
                Check(!vm.AskRowArmed && !vm.RightCollapsed, $"{lang}: after a result armed {vm.AskRowArmed}, right folded {vm.RightCollapsed}");
                vm.SelectRectangle(0.2, 0.2, 0.6, 0.6);
                Check(vm.AskRowArmed, $"{lang}: a new box is not armed");
                vm.ClearSelection();
                Check(!vm.AskRowArmed && !vm.SelectionIsHint, $"{lang}: no box but still armed");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });
    }
}

internal static partial class Program
{
    private static void NamingTests()
    {
        Test("contents_names_come_from_ai_only_when_asked_and_only_as_suggestions", (_, _) =>
        {
            PagesReader.NameCalls = 0;
            PagesReader.NamedPages.Clear();
            var (vm, kept) = ContentsVm(45);
            Check(PagesReader.NameCalls == 0, "naming ran before it was asked");
            vm.GoToPage(23);
            var run = vm.SuggestNamesAsync();
            PumpUntil(() => run.IsCompleted);
            Pump();
            // open groups from the current page's group on: 21-30 only (earlier open groups are before it)
            Check(PagesReader.NamedPages.Count > 0 && PagesReader.NamedPages.All(p => p >= 21 && p <= 30),
                $"named pages {string.Join(",", PagesReader.NamedPages)}");
            Check(PagesReader.NameCalls == 1, $"{PagesReader.NameCalls} calls for 10 pages");
            var rows = vm.PageRows.Where(r => r.HasSuggestion).ToList();
            Check(rows.Count == 10 && rows.All(r => !r.HasName) && vm.SuggestionCount == 10, $"{rows.Count} suggestions");
            Check(vm.UseAllText == string.Format(Localizer.Get("Reader.Names.UseAll"), 10), vm.UseAllText);
            rows[0].UseSuggestionCommand.Execute(null);
            Check(rows[0].Name == "Topic 21" && rows[0].Display == "21 · Topic 21" && !rows[0].HasSuggestion, rows[0].Display);
            Check(kept["k"].Names.GetValueOrDefault(21) == "Topic 21", "the used name was not kept");
            rows[1].DismissSuggestionCommand.Execute(null);
            Check(!rows[1].HasSuggestion && !rows[1].HasName, "dismiss left something");
            vm.DismissAllSuggestionsCommand.Execute(null);
            Check(!vm.HasSuggestions && kept["k"].Names.Count == 1, "dismiss all changed names");
            vm.Close();
        });
    }
}
