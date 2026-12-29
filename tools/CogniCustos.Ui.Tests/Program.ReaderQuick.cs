using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>A reader whose quick actions answer what the test sets, and can be held until the test lets go.</summary>
internal sealed partial class QuickReader : IReaderService
{
    public string Selected { get; set; } = "Generalization lets a use case inherit the behaviour of a parent use case.";
    public Queue<ReaderActionResult> Results { get; } = new();
    public TaskCompletionSource? Hold { get; set; }
    public List<string> Ran { get; } = [];
    public int KeyPoints { get; private set; }

    public string Title => "SAD Lecture 5.pdf";
    public int PageCount => 5;
    public string? Open(string path) => null;
    /// <summary>Design 21, Y7: when set, a page drawn through it (null or a throw is a page that cannot be drawn).</summary>
    public Func<int, ReaderPageImage?>? RenderHook { get; set; }

    public ReaderPageImage? Render(int page, int targetWidth) => RenderHook is { } hook ? hook(page) : new(new byte[40 * 40 * 4], 40, 40);
    public string PageText(int page) => "page " + page;
    public string TextIn(int page, double x0, double y0, double x1, double y1) => Selected;
    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) => Task.FromResult(new ReaderOutline("", []));
    public async Task<string> AskAsync(int page, double x0, double y0, double x1, double y1, string question, CancellationToken ct = default)
    {
        if (Hold is { } hold) await hold.Task;
        return "**bold** answer\n\n- one\n- two";
    }

    /// <summary>Design 27, R26: where a source sentence stands, by its words.</summary>
    public Func<int, string, IReadOnlyList<PageArea>>? Places { get; set; }

    public IReadOnlyList<PageArea> PlaceOf(int page, string quote) => Places?.Invoke(page, quote) ?? [];

    /// <summary>Design 23, S10: what a typed question gets, when set.</summary>
    public ReaderAnswer? Answered { get; set; }

    public async Task<ReaderAnswer> AskCheckedAsync(int page, double x0, double y0, double x1, double y1, string question, CancellationToken ct = default) =>
        Answered ?? new ReaderAnswer(await AskAsync(page, x0, y0, x1, y1, question, ct));

    public Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default)
    {
        KeyPoints++;
        return Task.FromResult<string?>("a key point");
    }

    public async Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1, string actionId, CancellationToken ct = default)
    {
        Ran.Add(actionId);
        if (Hold is { } hold) await hold.Task;
        return Results.Count > 0 ? Results.Dequeue() : new ReaderActionResult(ReaderActionStatus.Ok, "result for " + actionId, "", "", Selected.Length, Selected.Length);
    }

    /// <summary>Design 27, 10.8: picture pages and a re-read that works or not.</summary>
    public HashSet<int> PicturePages { get; } = [];
    public bool Pictures { get; set; }
    public bool RereadWorks { get; set; } = true;
    public List<int> Reread { get; } = [];
    public bool CanReadPictures => Pictures;
    public bool IsPicturePage(int page) => PicturePages.Contains(page);

    public Task<bool> RereadPictureAsync(int page, CancellationToken ct = default)
    {
        Reread.Add(page);
        return Task.FromResult(RereadWorks);
    }

    /// <summary>Design 50, C12: whether the model marks, and what one more question gives back (null: nothing).</summary>
    public bool Marks { get; set; } = true;
    public bool MarksHighlights => Marks;
    public Func<string, CancellationToken, Task<string?>>? Mark { get; set; }
    public List<string> MarkAsked { get; } = [];

    public Task<string?> MarkHighlightsAsync(string answer, string modelId, CancellationToken ct = default)
    {
        lock (MarkAsked) MarkAsked.Add(answer);
        return Mark?.Invoke(answer, ct) ?? Task.FromResult<string?>(null);
    }

    /// <summary>Design 27, R81: the languages a map was asked for, in order.</summary>
    public List<string?> MapLanguages { get; } = [];

    public Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1, string actionId, string? mapLanguage,
        CancellationToken ct = default)
    {
        MapLanguages.Add(mapLanguage);
        return RunActionAsync(page, x0, y0, x1, y1, actionId, ct);
    }

    /// <summary>Design 27 tests: what the look-up gives (null: the default, nothing).</summary>
    public Func<IReadOnlyList<string>, CancellationToken, Task<ReaderEvidenceResult?>>? Evidence { get; set; }
    public int EvidenceCalls { get; private set; }

    public Task<ReaderEvidenceResult?> EvidenceAsync(int page, double x0, double y0, double x1, double y1, IReadOnlyList<string> points,
        string modelId, bool cloud, TimeSpan limit, CancellationToken ct = default)
    {
        EvidenceCalls++;
        return Evidence?.Invoke(points, ct) ?? Task.FromResult<ReaderEvidenceResult?>(null);
    }

    /// <summary>Design 43 tests: what the page has for a map's short nodes (null: none can be looked for).</summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string?>>? Terms { get; set; }

    public IReadOnlyList<string?> TermsOnPage(int page, IReadOnlyList<string> nodes) => Terms?.Invoke(nodes) ?? nodes.Select(_ => (string?)null).ToList();

    /// <summary>Design 46, 2-4 tests: what the textbooks have for a word, and what its translation gives.</summary>
    public Func<string, IReadOnlyList<ReaderBookTerm>>? Books { get; set; }
    public Func<ReaderBookTerm, ReaderBookTerm?>? Say { get; set; }
    public IReadOnlyList<ReaderBookTerm> BookTerms(string selection) => Books?.Invoke(selection) ?? [];
    public Task<ReaderBookTerm?> SayTermAsync(ReaderBookTerm term, CancellationToken ct = default) => Task.FromResult(Say?.Invoke(term));

    public void Close()
    {
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 14 tests: a reader other than the default stub.</summary>
    public IReaderService? ReaderOverride { get; set; }

    public List<(int Page, string Question)> StudyQuestions_ { get; } = [];

    public void StudyAsked(string path, int page, string question) => StudyQuestions_.Add((page, question));
}

/// <summary>Design 14 (8.2): the outline reader, the quick bar in the reader, and Settings › Point read.</summary>
internal static partial class Program
{
    private static ReaderViewModel QuickReaderVm(QuickReader stub, IReadOnlyList<ReaderQuickAction>? actions = null)
    {
        var vm = new ReaderViewModel(() => stub) { LoadQuickActions = () => actions ?? ReaderActionDefaults.Set().Actions };
        vm.OpenPreview("stub.pdf");
        return vm;
    }

    private static void ReaderQuickTests()
    {
        // ---------- A: pure functions ----------

        Test("mindmap_parse_reads_indented_bullets_into_three_levels", (_, _) =>
        {
            var inputs = new[]
            {
                "- Topic\n  - A\n    - a1\n  - B",
                "- Topic\n    - A\n        - a1\n    - B",
                "- Topic\n\t- A\n\t\t- a1\n\t- B",
                "* Topic\n  * A\n    * a1\n  * B",
                "1. Topic\n   1. A\n      1. a1\n   2. B",
                "# Topic\n## A\n- a1\n## B",
            };
            foreach (var input in inputs)
            {
                var map = MindMapOutline.Parse(input, "fallback");
                Check(map is { NodeCount: 4, RootAdded: false } && map.Root.Text == "Topic" && map.Root.Children.Count == 2
                      && map.Root.Children[0].Children.Single().Text == "a1", $"not read: {input.Replace("\n", " / ")}");
            }
        });

        Test("mindmap_parse_adds_a_root_when_there_are_several", (_, _) =>
        {
            var map = MindMapOutline.Parse("- Include\n  - always\n- Extend\n  - sometimes", "SAD · p12");
            Check(map is { RootAdded: true } && map.Root.Text == "SAD · p12" && map.Root.Children.Count == 2, "no root was added");
        });

        Test("mindmap_parse_flattens_deeper_levels_drops_repeats_and_caps_at_thirty", (_, _) =>
        {
            var deep = MindMapOutline.Parse("- T\n  - A\n    - B\n      - C\n        - D", "f")!;
            Check(deep.Root.Children[0].Children.Select(c => c.Text).SequenceEqual(new[] { "B", "C", "D" }), "levels below 3 were not flattened");
            var repeated = MindMapOutline.Parse("- T\n  - A\n    - A\n      - x\n  - A\n  - B", "f")!;
            Check(repeated.Root.Children.Select(c => c.Text).SequenceEqual(new[] { "A", "B" }) && repeated.Root.Children[0].Children.Single().Text == "x",
                "repeats were not dropped");
            var many = MindMapOutline.Parse("- T\n" + string.Join("\n", Enumerable.Range(1, 40).Select(i => $"  - n{i}")), "f")!;
            Check(many is { NodeCount: 30, Trimmed: true }, $"40 nodes became {many.NodeCount}");
        });

        Test("mindmap_parse_refuses_prose_and_tiny_lists", (_, _) =>
        {
            Check(MindMapOutline.Parse("This passage explains generalization in use case diagrams.", "f") is null, "prose was read as a map");
            Check(MindMapOutline.Parse("- one\n  - two", "f") is null, "two lines were a map");
        });

        Test("mindmap_markdown_key_point_and_export", (_, _) =>
        {
            var map = MindMapOutline.Parse(DemoReaderService.DemoOutline(), "f")!;
            var again = MindMapOutline.Parse(MindMapOutline.ToMarkdown(map.Root), "f")!;
            Check(MindMapOutline.ToMarkdown(again.Root) == MindMapOutline.ToMarkdown(map.Root), "markdown does not read back to the same tree");
            var point = MindMapOutline.KeyPoint(map);
            Check(point.Length <= 81 && point.StartsWith(map.Root.Text, StringComparison.Ordinal), $"key point '{point}'");
            var export = MindMapOutline.BuildExport(map.Root, "SAD.pdf", 12, new DateTime(2026, 12, 6));
            Check(export.StartsWith("# ", StringComparison.Ordinal) && export.Contains("- " + map.Root.Text) && export.Contains("2026-12-06"), "export lacks a part");
        });

        Test("reader_action_name_width_and_validation", (_, _) =>
        {
            Check(ReaderActionLimits.NameUnits("SWOT分析") == 8 && ReaderActionLimits.NameUnits("九个汉字九个汉字九") == 18, "name width is wrong");
            var six = ReaderActionDefaults.Set().Actions.ToList();
            ReaderQuickAction C(string name, string instruction = "x") => new(ReaderActionIds.NewCustom(), name, instruction, ReaderActionForms.Text, false, false, false);
            string? V(IEnumerable<ReaderQuickAction> list) => ReaderActionValidation.Check(list.ToList(), a => a.ShownName);
            Check(V(six.Append(C("九个汉字九个汉字九"))) == Localizer.Get("Settings.Reader.Error.NameLong"), "a long name passed");
            Check(V(six.Append(C(Localizer.Get("Reader.Quick.Name.explain")))) == Localizer.Get("Settings.Reader.Error.NameTaken"), "a taken name passed");
            Check(V(six.Append(C("ok", " "))) == Localizer.Get("Settings.Reader.Error.InstructionEmpty"), "an empty instruction passed");
            Check(V(six.Append(C("ok", new string('i', 401)))) == Localizer.Get("Settings.Reader.Error.InstructionLong"), "401 characters passed");
            Check(V(six.Concat(Enumerable.Range(0, 7).Select(i => C("n" + i)))) == Localizer.Get("Settings.Reader.Error.Full"), "a 13th passed");
            Check(V(six.Concat(Enumerable.Range(0, 6).Select(i => C("n" + i)))) is null, "12 were refused");
        });

        // ---------- B: the reader ----------

        Test("reader_quick_bar_lists_the_shown_actions_in_order", (_, _) =>
        {
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            Check(vm.QuickButtons.Select(b => b.Id).SequenceEqual(ReaderActionIds.BuiltIn), "the seven are not in order");
            var hidden = ReaderActionDefaults.Set().Actions.Select(a => a.Id == ReaderActionIds.Example ? a with { Hidden = true } : a).Reverse().ToList();
            vm.LoadQuickActions = () => hidden;
            vm.ReloadQuickActions();
            Check(vm.QuickButtons.Count == 6 && vm.QuickButtons[0].Id == ReaderActionIds.Approach, "hiding or order is not followed");
        });

        Test("reader_quick_buttons_need_a_text_selection", (_, _) =>
        {
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            // 12-10 walk-through ruling: with nothing boxed the press is taken, but it only says to box a part first
            Check(vm.QuickButtons[0].RunCommand.CanExecute(null) && !vm.CanRunQuick && vm.SelectionLabel == Localizer.Get("Reader.NoSelection"), "usable without a box");
            stub.Selected = "";
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            // design 27, R53: without a vision model the row also says one would read it
            Check(!vm.QuickButtons[0].RunCommand.CanExecute(null), "usable on a picture");
            Check(vm.SelectionLabel == Localizer.Get("Reader.SelectionPicture") + " " + Localizer.Get("Import.Problem.NoVision"), $"the picture row says '{vm.SelectionLabel}'");
            stub.Selected = "Generalization lets a use case inherit.";
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            Check(vm.QuickButtons.All(b => b.RunCommand.CanExecute(null)), "not usable with a text box");
        });

        Test("reader_quick_default_six_fit_one_row_in_both_languages", (vm, w) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(language);
                vm.Reader.OpenPreview("demo.pdf");
                Pump();
                var bar = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "ReaderQuickBar");
                var buttons = bar.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
                var tops = buttons.Select(b => Math.Round(b.TranslatePoint(new Avalonia.Point(0, 0), w)?.Y ?? -1)).Distinct().ToList();
                var page = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PageHost");
                // design 33 (N2): seven built-ins; Chinese still fits one row (padding 8), the English names need a second
                // row at 1280x720 even with the short names of the 12-10 ruling (about 546 of 502 px), which costs the page 42 px; ruled acceptable (待定 B, 12-10)
                var chinese = language == Localizer.Chinese;
                Check(buttons.Count == 7 && tops.Count <= (chinese ? 1 : 2), $"{language}: {buttons.Count} buttons on {tops.Count} rows");
                Check(page.Bounds.Height >= (chinese ? 440 : 390), $"{language}: the page is only {page.Bounds.Height:0} high");
                vm.Reader.Close();
            }
        });

        Test("reader_quick_action_logs_a_result_and_counts_as_a_question", (_, _) =>
        {
            var stub = new QuickReader();
            var source = new RecordingSource { ReaderOverride = stub };
            var shell = new ShellViewModel(source);
            shell.Reader.OpenPreview("stub.pdf");
            shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            var button = shell.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.Explain);
            button.RunCommand.Execute(null);
            PumpUntil(() => shell.Reader.Exchanges.Count == 1, "the result");
            var result = shell.Reader.Exchanges.Single();
            Check(result.Question == button.Name && result.IsText && result.ActionId == ReaderActionIds.Explain, "the result row is wrong");
            Check(source.StudyQuestions_.SequenceEqual(new[] { (1, button.Name) }), "the study log did not get the page and the name");
        });

        Test("reader_quick_failure_shows_the_reason_and_records_nothing", (_, _) =>
        {
            foreach (var status in new[] { ReaderActionStatus.Refused, ReaderActionStatus.Failed, ReaderActionStatus.Empty, ReaderActionStatus.TooShort, ReaderActionStatus.Missing })
            {
                var stub = new QuickReader();
                stub.Results.Enqueue(new ReaderActionResult(status, "", "", "", 10, 10));
                var source = new RecordingSource { ReaderOverride = stub };
                var shell = new ShellViewModel(source);
                shell.Reader.OpenPreview("stub.pdf");
                shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                shell.Reader.QuickButtons[0].RunCommand.Execute(null);
                PumpUntil(() => !shell.Reader.IsAsking, "the action");
                Check(shell.Reader.Status == Localizer.Get("Reader.Quick.Failed") + " " + Localizer.Get("Reader.Quick.Status." + status)
                      && shell.Reader.Exchanges.Count == 0 && source.StudyQuestions_.Count == 0, $"{status}: '{shell.Reader.Status}'");
            }
        });

        Test("reader_quick_one_request_at_a_time", (_, _) =>
        {
            var stub = new QuickReader { Hold = new TaskCompletionSource() };
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.QuickButtons[1].RunCommand.Execute(null);
            Pump();
            Check(vm.QuickButtons.All(b => !b.RunCommand.CanExecute(null)) && !vm.AskCommand.CanExecute(null)
                  && vm.FooterText == string.Format(Localizer.Get("Reader.Quick.Running"), vm.QuickButtons[1].FullName) && vm.QuickButtons[1].IsRunning,
                "buttons stayed usable while a request ran");
            stub.Hold.SetResult();
            PumpUntil(() => !vm.IsAsking, "the result");
            Check(vm.QuickButtons.All(b => b.RunCommand.CanExecute(null)) && vm.FooterText.Length == 0, "the buttons did not come back");
        });

        Test("reader_quick_result_of_a_closed_reader_is_dropped", (_, _) =>
        {
            var stub = new QuickReader { Hold = new TaskCompletionSource() };
            var source = new RecordingSource { ReaderOverride = stub };
            var shell = new ShellViewModel(source);
            shell.Reader.OpenPreview("stub.pdf");
            shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            shell.Reader.QuickButtons[0].RunCommand.Execute(null);
            Pump();
            shell.Reader.Close();
            shell.Reader.OpenPreview("other.pdf");
            stub.Hold.SetResult();
            Pump();
            Pump();
            Check(shell.Reader.Exchanges.Count == 0 && source.StudyQuestions_.Count == 0, "a result reached the next file");
        });

        Test("reader_quick_ignores_the_question_box", (_, _) =>
        {
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.Question = "my own words";
            vm.QuickButtons[0].RunCommand.Execute(null);
            PumpUntil(() => vm.Exchanges.Count == 1, "the result");
            Check(vm.Question == "my own words" && stub.Ran.Single() == ReaderActionIds.Explain, "the question box was touched");
        });

        Test("reader_mind_map_shows_a_collapsible_outline_with_the_label", (_, _) =>
        {
            var stub = new QuickReader();
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, DemoReaderService.DemoOutline(), "", "", 60, 60));
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap).RunCommand.Execute(null);
            PumpUntil(() => vm.Exchanges.Count == 1, "the result");
            var map = vm.Exchanges.Single();
            Check(map.IsMap && map.OutlineRows.Count == 10, $"rows {map.OutlineRows.Count}");
            map.OutlineRows[1].ToggleCommand.Execute(null);
            Check(map.OutlineRows.Count == 8, "folding a branch did not hide its two leaves");
            map.OutlineRows[1].ToggleCommand.Execute(null);
            map.ToggleAllCommand.Execute(null);
            Check(!map.AllExpanded && map.OutlineRows.Count == 4 && map.ToggleAllText == Localizer.Get("Reader.Map.ExpandAll"), "collapse all");
            map.ToggleAllCommand.Execute(null);
            Check(map.OutlineRows.Count == 10 && map.MapLabel == map.EvidenceLabel, "expand all or the label (design 27, R27: the look-up label)");
        });

        Test("reader_mind_map_that_cannot_be_read_is_shown_as_text", (_, _) =>
        {
            var stub = new QuickReader();
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "Just a paragraph about use cases.", "", "", 60, 60));
            var source = new RecordingSource { ReaderOverride = stub };
            var shell = new ShellViewModel(source);
            shell.Reader.OpenPreview("stub.pdf");
            shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            shell.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap).RunCommand.Execute(null);
            PumpUntil(() => shell.Reader.Exchanges.Count == 1, "the result");
            var result = shell.Reader.Exchanges.Single();
            Check(result.IsText && result.Notes.Contains(Localizer.Get("Reader.Map.Unparsed")) && source.StudyQuestions_.Count == 1, "not shown as text with the note");
        });

        Test("reader_mind_map_goes_to_the_review_sheet_as_an_outline", (_, _) =>
        {
            var stub = new QuickReader();
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, DemoReaderService.DemoOutline(), "", "", 60, 60));
            var vm = QuickReaderVm(stub);
            var saved = new List<ReviewDraft>();
            vm.SaveToReview = d => { saved.Add(d); return null; };
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap).RunCommand.Execute(null);
            PumpUntil(() => vm.Exchanges.Count == 1, "the result");
            var map = vm.Exchanges.Single();
            map.AddToReviewCommand!.Execute(null);
            PumpUntil(() => map.InReview, "the save");
            map.AddToReviewCommand.Execute(null);
            Pump();
            var draft = saved.Single();
            Check(draft.Question == map.Question && draft.Answer == MindMapOutline.ToMarkdown(map.Map!.Root) && draft.KeyPointKind == ReviewKinds.Model
                  && !draft.KeyPoint.Contains('\n') && stub.KeyPoints == 0, "the review item is wrong");
        });

        Test("reader_manage_button_asks_twice_while_an_answer_is_being_written", (_, _) =>
        {
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            var opened = 0;
            vm.OpenQuickSettings = () => opened++;
            vm.ManageQuickCommand.Execute(null);
            Check(opened == 1 && !vm.ManageArmed, "an empty log should go at once");
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.QuickButtons[0].RunCommand.Execute(null);
            PumpUntil(() => vm.Exchanges.Count == 1, "the result");
            vm.ManageQuickCommand.Execute(null);
            Check(opened == 2 && !vm.ManageArmed, "a finished result comes back with the file: no second press");

            stub.Hold = new TaskCompletionSource();
            vm.QuickButtons[0].RunCommand.Execute(null);
            vm.ManageQuickCommand.Execute(null);
            Check(opened == 2 && vm.ManageArmed && vm.Status == Localizer.Get("Reader.Quick.Manage.Warn"), "the first press should only warn");
            vm.SelectRectangle(0.2, 0.2, 0.6, 0.6);
            Check(!vm.ManageArmed, "a new box should cancel the warning");
            // every other way out asks once too, while the answer is being written (review 12-23, item 23)
            Check(!vm.ReadyToLeave() && vm.Status == Localizer.Get("Reader.Leave.Warn") && vm.ReadyToLeave(), $"leaving while an answer is written: '{vm.Status}'");
            vm.ManageQuickCommand.Execute(null);
            vm.ManageQuickCommand.Execute(null);
            Check(opened == 3, "the second press did not go");
            stub.Hold.SetResult();
            Pump();
        });

        Test("reader_results_and_question_come_back_with_the_file", (_, w) =>
        {
            var file = Path.Combine(AppContext.BaseDirectory, "cc-kept-" + Guid.NewGuid().ToString("N") + ".pdf");
            File.WriteAllText(file, "made up");
            try
            {
                var source = new RecordingSource { ReaderOverride = new QuickReader() };
                var shell = new ShellViewModel(source);
                shell.Reader.OpenPreview(file);
                shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                shell.Reader.QuickButtons[0].RunCommand.Execute(null);
                PumpUntil(() => shell.Reader.Exchanges.Count == 1, "the result");
                var result = shell.Reader.Exchanges[0];
                shell.Reader.Question = "half a question";

                shell.Navigate(NavPage.Calendar);
                Check(!shell.Reader.IsOpen && shell.Reader.Exchanges.Count == 0, "the page did not close");
                shell.Reader.OpenPreview("other.pdf");
                Check(shell.Reader.Exchanges.Count == 0 && shell.Reader.Question.Length == 0, "another file got what belongs to the first");
                shell.Reader.OpenPreview(file); // straight from one file to the other
                Check(shell.Reader.Exchanges.SingleOrDefault() == result && shell.Reader.Question == "half a question" && !result.IsLooking,
                    $"{shell.Reader.Exchanges.Count} results and '{shell.Reader.Question}' came back");

                result.AddToReviewCommand!.Execute(null);
                PumpUntil(() => result.InReview, "the review sheet");
                shell.Reader.Close();
                shell.Reader.OpenPreview(file);
                Check(result.InReview, "a point still on the sheet lost its mark");
                shell.Reader.Close();
                source.Drafts.Clear(); // removed from the sheet meanwhile
                shell.Reader.OpenPreview(file);
                Check(!result.InReview && result.CanAddToReview, "it still says it is on the review sheet");

                shell.Reader.Close();
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5));
                shell.Reader.OpenPreview(file);
                Check(shell.Reader.Exchanges.Count == 0, "results of the old text were put beside a changed file");

                shell.Reader.Question = "again";
                shell.Reader.Close();
                shell.Reader.Forget(file); // removed from the study list
                shell.Reader.OpenPreview(file);
                Check(shell.Reader.Question.Length == 0, "a removed file kept its question");
                shell.Reader.Close();
            }
            finally { File.Delete(file); }
        });

        Test("reader_quick_follows_a_language_switch", (vm, _) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.English);
            vm.Reader.OpenPreview("demo.pdf");
            vm.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.Reader.QuickButtons[0].RunCommand.Execute(null);
            PumpUntil(() => vm.Reader.Exchanges.Count == 1, "the result");
            var before = vm.Reader.Exchanges[0].Question;
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Check(vm.Reader.QuickButtons[0].Name == "讲明白" && vm.Reader.Exchanges[0].Question == before, "names did not follow, or the result changed");
            vm.SetLanguageCommand.Execute(Localizer.English);
            vm.Reader.Close();
        });

        Test("reader_typed_answer_is_shown_formatted", (vm, w) =>
        {
            var stub = new QuickReader();
            var source = new RecordingSource { ReaderOverride = stub };
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            shell.Reader.OpenPreview("stub.pdf");
            shell.Reader.AskCommand.Execute(null);
            PumpUntil(() => shell.Reader.Exchanges.Count == 1, "the answer");
            Pump();
            var text = w.GetVisualDescendants().OfType<SelectableTextBlock>().FirstOrDefault(t => t.Name == "ReaderAnswerText");
            var shown = text?.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text).Aggregate(string.Empty, (a, b) => a + b) ?? text?.Text ?? "";
            Check(text is not null && !shown.Contains("**"), $"the answer shows markup: '{shown}'");
            w.DataContext = vm;
        });

        // ---------- C: settings ----------

        Test("settings_reader_section_lists_actions_and_preferences", (vm, _) =>
        {
            var keys = vm.Settings.Sections.Select(s => s.Key).ToList();
            Check(keys.IndexOf("Section.Reader") == keys.IndexOf("Section.Model") + 1, "the section is not after Model");
            vm.OpenSettingsSection("Section.Reader");
            var r = vm.Settings.Reader;
            Check(vm.Settings.ShowReader && r.Rows.Count == 7 && r.LanguageIsAuto && r.DepthIsStandard && r.KeepTerms, "seven rows and the default preferences");
            vm.ToggleSettingsCommand.Execute(null);
        });

        Test("settings_reader_add_edit_hide_reorder_delete_reach_the_store", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var r = shell.Settings.Reader;
            r.AddCommand.Execute(null);
            r.EditName = Localizer.Get("Demo.Reader.Quick.Custom.Name");
            r.EditInstruction = Localizer.Get("Demo.Reader.Quick.Custom.Instruction");
            r.SaveEditCommand.Execute(null);
            Check(source.ReaderActions().Actions.Count == 8 && !r.IsEditing, "adding did not reach the store");
            var custom = r.Rows.Last();
            Check(!r.Rows[0].CanDelete && custom.CanDelete && !r.Rows[0].CanMoveUp, "delete or move-up is offered wrongly");
            r.Rows[1].IsShown = false;
            Check(source.ReaderActions().Actions[1].Hidden, "hiding did not reach the store");
            r.Rows[0].MoveDownCommand.Execute(null);
            Check(source.ReaderActions().Actions[0].Id == ReaderActionIds.Deep, "moving did not reach the store");
            r.Rows.Last().EditCommand.Execute(null);
            r.EditName = "Points";
            r.SaveEditCommand.Execute(null);
            Check(source.ReaderActions().Actions.Last().Name == "Points", "editing did not reach the store");
            r.Rows.Last().DeleteCommand.Execute(null);
            Check(source.ReaderActions().Actions.Count == 8 && r.Rows.Last().DeleteArmed, "one press deleted");
            r.Rows.Last().DeleteCommand.Execute(null);
            Check(source.ReaderActions().Actions.Count == 7, "two presses did not delete");
        });

        Test("settings_reader_refuses_bad_input_with_a_reason", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var r = shell.Settings.Reader;
            r.AddCommand.Execute(null);
            r.EditName = "九个汉字九个汉字九";
            r.EditInstruction = "x";
            r.SaveEditCommand.Execute(null);
            Check(r.IsEditing && r.Error == Localizer.Get("Settings.Reader.Error.NameLong") && source.ReaderActions().Actions.Count == 7, "a long name was saved");
            r.EditName = "ok";
            r.EditInstruction = " ";
            r.SaveEditCommand.Execute(null);
            Check(r.IsEditing && r.Error == Localizer.Get("Settings.Reader.Error.InstructionEmpty"), "an empty instruction was saved");
        });

        Test("settings_reader_reset_takes_two_presses", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var r = shell.Settings.Reader;
            r.AddCommand.Execute(null);
            r.EditName = "Mine";
            r.EditInstruction = "Do it.";
            r.SaveEditCommand.Execute(null);
            r.SetDepthCommand.Execute(ReadingPreferences.Brief);
            r.ResetCommand.Execute(null);
            Check(r.ResetArmed && source.ReaderActions().Actions.Count == 8, "one press reset");
            r.ResetCommand.Execute(null);
            Check(!r.ResetArmed && source.ReaderActions().Actions.Count == 7 && source.ReaderActions().Preferences.Depth == ReadingPreferences.Brief,
                "reset did not keep the preferences or did not reset");
        });

        Test("settings_reader_built_in_can_be_put_back", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var r = shell.Settings.Reader;
            r.Rows[0].EditCommand.Execute(null);
            r.EditName = "讲人话";
            r.EditInstruction = "Say it plainly.";
            r.SaveEditCommand.Execute(null);
            Check(r.Rows[0].Edited && r.Rows[0].Name == "讲人话" && source.ReaderActions().Actions[0].InstructionEdited, "the edit did not stick");
            r.Rows[0].EditCommand.Execute(null);
            Check(r.CanRestoreBuiltIn, "no way back to the original");
            r.RestoreBuiltInCommand.Execute(null);
            Check(!r.Rows[0].Edited && r.Rows[0].Name == Localizer.Get("Reader.Quick.Name.explain"), "the original did not come back");
        });

        Test("settings_reader_preferences_are_saved_at_once", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var r = shell.Settings.Reader;
            r.SetLanguageCommand.Execute(ReadingPreferences.English);
            r.KeepTerms = false;
            Check(source.ReaderActions().Preferences == new ReadingPreferences("en", "standard", false), "preferences did not reach the store");
            r.Refresh();
            Check(r.LanguageIsEnglish && !r.KeepTerms, "reopening lost the choice");
        });

        Test("settings_reader_changes_show_in_the_reader_bar", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var r = shell.Settings.Reader;
            r.AddCommand.Execute(null);
            r.EditName = "Mine";
            r.EditInstruction = "Do it.";
            r.SaveEditCommand.Execute(null);
            r.Rows[2].IsShown = false;
            shell.Reader.OpenPreview("demo.pdf");
            Check(shell.Reader.QuickButtons.Count == 7 && shell.Reader.QuickButtons.Last().Name == "Mine"
                  && shell.Reader.QuickButtons.All(b => b.Id != ReaderActionIds.Example), "the bar did not follow the settings");
            shell.Reader.Close();
        });

        Test("settings_reader_a_failed_save_puts_the_row_back", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            var r = shell.Settings.Reader;
            r.Rows[0].IsShown = false;
            Check(r.Rows[0].IsShown && r.Message.StartsWith(Localizer.Get("Settings.Reader.SaveFailed"), StringComparison.Ordinal), "the row stayed changed or no reason was given");
        });
    }
}
