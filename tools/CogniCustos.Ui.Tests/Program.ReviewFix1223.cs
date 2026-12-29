using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>A reader whose conversion waits until the test lets it go, for Word and PowerPoint files (review 12-23, item 17).</summary>
internal sealed class SlowConvertReader(ManualResetEventSlim done, Func<string?> result) : IReaderService
{
    public List<string> Calls { get; } = [];
    public string Title { get; private set; } = string.Empty;
    public int PageCount => 2;
    public string? ConvertsWith(string path) => path.EndsWith(".pptx", StringComparison.Ordinal) ? "PowerPoint" : null;

    public string? Convert(string path)
    {
        lock (Calls) Calls.Add("convert " + Avalonia.Threading.Dispatcher.UIThread.CheckAccess());
        done.Wait(5000);
        return result();
    }

    public string? Open(string path)
    {
        lock (Calls) Calls.Add("open " + path);
        Title = path;
        return null;
    }

    public ReaderPageImage Render(int page, int targetWidth) => new(new byte[40 * 40 * 4], 40, 40);
    public string PageText(int page) => "page " + page;
    public string TextIn(int page, double x0, double y0, double x1, double y1) => "words";
    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) => Task.FromResult(new ReaderOutline("summary", []));
    public Task<string> AskAsync(int page, double x0, double y0, double x1, double y1, string question, CancellationToken ct = default) => Task.FromResult("answer");
    public void Close() { }
}

/// <summary>The review of 12-23 (复查_课程版_四个角度.md), items 17–24: the reader, the knowledge page and the review sheet.</summary>
internal static partial class Program
{
    private static void ReviewFix1223Tests()
    {
        Test("r1223_17_a_word_file_converts_away_from_the_window_and_says_so", (_, _) =>
        {
            using var done = new ManualResetEventSlim();
            string? result = "it cannot be converted";
            var service = new SlowConvertReader(done, () => result);
            var source = new DemoShellDataSource { ReaderOverride = service };
            var shell = new ShellViewModel(source);
            var reader = shell.Reader;
            var shown = 0;
            var opening = reader.OpenAsync("deck.pptx", 1, () => shown++);
            Check(!opening.IsCompleted && !reader.IsOpen, "opening waited for the conversion on the UI thread");
            Check(shell.Toast == string.Format(Localizer.Get("Reader.Converting"), "PowerPoint") && reader.Status == shell.Toast, $"nothing says what is happening: '{shell.Toast}' / '{reader.Status}'");
            done.Set();
            PumpUntil(() => opening.IsCompleted);
            Check(opening.Result == result && !reader.IsOpen && shown == 0 && reader.Status.Contains(result!), $"a failed conversion: '{reader.Status}', shown {shown}");
            Check(!shell.HasToast, $"the converting line stayed: '{shell.Toast}'");
            Check(service.Calls.SequenceEqual(["convert False"]), $"calls: {string.Join(", ", service.Calls)}");

            result = null;
            opening = reader.OpenAsync("deck.pptx", 1, () => { shown++; Check(!reader.IsOpen, "the panels were closed after the reader appeared"); });
            PumpUntil(() => opening.IsCompleted);
            Check(opening.Result is null && reader.IsOpen && shown == 1 && reader.Status.Length == 0, $"the converted file did not open: '{reader.Status}'");
        });

        Test("r1223_18_19_a_typed_answer_comes_into_view_and_can_be_kept", (vm, _) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            ReaderExchange? shown = null;
            vm.Reader.ExchangeAdded += (_, e) => shown = e;
            vm.Reader.Question = "What is a stakeholder?\r\nAnd why does the analyst have to talk to every one of them first?";
            vm.Reader.AskAsync().GetAwaiter().GetResult();
            var exchange = vm.Reader.Exchanges.Single();
            Check(ReferenceEquals(shown, exchange), "the column was not told about the new answer");
            Check(exchange.HasEvidenceLabel && exchange.SaveToKnowledgeCommand is not null, "收进知识库 is shown without doing anything");
            ReaderNote? saved = null;
            vm.Reader.SaveNote = note => { saved = note; return new ReaderNoteSaved(note.Name, null); };
            exchange.SaveToKnowledgeCommand!.Execute(null);
            Check(saved is not null && exchange.SavedToKnowledge, "the answer was not kept");
            Check(!saved!.Name.Contains('\n') && saved.Name.Length < 100 && saved.Name.Contains("What is a stakeholder? And"), $"the note's name: '{saved.Name}'");
        });

        // real window, 12-24: from the second question on only the title of the answer was in view, its text stood below the edge
        Test("reader_log_a_new_answer_starts_at_the_top_and_stays_there_until_the_student_scrolls", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var words = "A stack gives back the newest item first, and a queue gives back the oldest one first. ";
            source.ReaderAskOverride = () => Task.FromResult(string.Concat(Enumerable.Repeat(words, 9)));
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            shell.Reader.OpenPreview("demo.pdf");
            Pump();
            var page = w.GetVisualDescendants().OfType<ReaderPage>().Single();
            var log = page.FindControl<ScrollViewer>("ReaderLogScroll")!;
            var list = page.FindControl<ItemsControl>("ReaderLogList")!;
            double Top(int i) => ((Control)list.ContainerFromIndex(i)!).TranslatePoint(default, log)!.Value.Y;
            void Ask(string question)
            {
                shell.Reader.Question = question;
                shell.Reader.AskAsync().GetAwaiter().GetResult();
                Pump();
                w.UpdateLayout();
                Pump();
            }

            for (var i = 0; i < 3; i++)
            {
                Ask($"Question {i + 1}?");
                var row = (Control)list.ContainerFromIndex(i)!;
                var whole = Top(i) >= -1 && Top(i) + row.Bounds.Height <= log.Viewport.Height + 1;
                Check(whole || Math.Abs(Top(i)) < 1.5, $"answer {i + 1} starts at {Top(i):0} of {log.Viewport.Height:0}, {row.Bounds.Height:0} high");
            }

            Check(log.Extent.Height > log.Viewport.Height * 1.5 && log.Offset.Y > 0, $"the log is not long enough to test: {log.Extent.Height:0} in {log.Viewport.Height:0}");

            // an older answer grows (its sentences in the source were found): the newest stays where it is
            var before = log.Extent.Height;
            ((Control)list.ContainerFromIndex(0)!).MinHeight = ((Control)list.ContainerFromIndex(0)!).Bounds.Height + 90;
            Pump();
            w.UpdateLayout();
            Pump();
            var last = (Control)list.ContainerFromIndex(2)!;
            Check(log.Extent.Height > before + 60, $"nothing grew: {before:0} to {log.Extent.Height:0}");
            Check(Math.Abs(Top(2)) < 1.5 || Top(2) + last.Bounds.Height <= log.Viewport.Height + 1, $"the newest answer moved to {Top(2):0} when an older one grew");

            // once the student scrolls, nothing moves the log any more
            var at = log.TranslatePoint(new Point(20, 40), w)!.Value;
            w.MouseWheel(at, new Vector(0, 1));
            Pump();
            log.Offset = new Vector(0, 10);
            ((Control)list.ContainerFromIndex(1)!).MinHeight = ((Control)list.ContainerFromIndex(1)!).Bounds.Height + 90;
            Pump();
            w.UpdateLayout();
            Pump();
            Check(Math.Abs(log.Offset.Y - 10) < 1.5, $"the log jumped to {log.Offset.Y:0} after the student had scrolled");
        });

        // real window, 12-24: the text of "Add" went black for as long as the button was held down
        Test("buttons_that_are_filled_keep_their_text_colour_under_the_pointer_and_held_down", (vm, w) =>
        {
            var seen = 0;
            var wrong = new List<string>();
            foreach (var page in new[] { "Today", "Calendar", "Tasks", "Inbox" })
            {
                vm.NavigateCommand.Execute(page);
                Pump();
                w.UpdateLayout();
                Pump();
                foreach (var button in w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Bounds.Width > 0
                    && (b.Classes.Contains("primaryAction") || b.Classes.Contains("mini") && b.Classes.Contains("filled"))).Take(4).ToList())
                {
                    var part = button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
                    string Ink() => part.Foreground?.ToString() ?? "none";
                    var still = Ink();
                    if (button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), w) is not { } at || at.Y < 0 || at.Y > w.Bounds.Height) continue;
                    w.MouseMove(at);
                    Pump();
                    if (!button.IsPointerOver) continue; // something lies over it
                    seen++;
                    var name = $"{page} '{button.Content}'";
                    if (Ink() != still) wrong.Add($"{name} under the pointer: {still} -> {Ink()}");
                    ((IPseudoClasses)button.Classes).Set(":pressed", true);
                    Pump();
                    if (Ink() != still) wrong.Add($"{name} held down: {still} -> {Ink()}");
                    ((IPseudoClasses)button.Classes).Set(":pressed", false);
                }
            }

            Check(seen >= 3, $"only {seen} filled buttons were looked at");
            Check(wrong.Count == 0, string.Join("; ", wrong));
        });

        // real window, 12-24: a double click on "Add" added one entry and then asked for its title in red
        Test("a_double_click_on_add_adds_one_and_asks_for_nothing", (vm, _) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            var calendar = vm.Calendar;
            calendar.FormTitle = "Return the headphones";
            calendar.SaveCommand.Execute(null);
            calendar.SaveCommand.Execute(null);
            Check(calendar.Message == Localizer.Get("Calendar.Done.Add") && !calendar.MessageIsError, $"after the double click the calendar says '{calendar.Message}'");
            Check(calendar.DayRows.Count(r => r.Item.Title == "Return the headphones") == 1, "the double click did not add exactly one entry");
            Thread.Sleep(CalendarViewModel.DoubleClickMs + 60);
            calendar.SaveCommand.Execute(null);
            Check(calendar.Message == Localizer.Get("Calendar.Error.Title") && calendar.MessageIsError, $"an empty title later is not asked for: '{calendar.Message}'");

            vm.Navigate(NavPage.Tasks);
            Pump();
            var tasks = vm.Tasks;
            tasks.NewTitle = "Return the headphones";
            tasks.AddCommand.Execute(null);
            tasks.AddCommand.Execute(null);
            Check(tasks.Error.Length == 0, $"after the double click the task list says '{tasks.Error}'");
            Thread.Sleep(CalendarViewModel.DoubleClickMs + 60);
            tasks.AddCommand.Execute(null);
            Check(tasks.Error == Localizer.Get("Tasks.Error.NoTitle"), $"an empty title later is not asked for: '{tasks.Error}'");
        });

        Test("r1223_21_a_panel_opened_during_the_summary_stays_open", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var outline = new TaskCompletionSource<ReaderOutline>();
            source.ReaderOutlineOverride = _ => outline.Task;
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            shell.ToggleHelpCommand.Execute(null);
            var opening = shell.Reader.OpenAsync("demo.pdf", 1, shell.ClosePanels);   // as DocumentPicker does
            Pump();
            Check(shell.Reader.IsOpen && !shell.HelpOpen, "the panel over the reader did not close as it appeared");
            shell.ToggleHelpCommand.Execute(null);
            Check(shell.HelpOpen && !opening.IsCompleted, "the summary was already there");
            outline.SetResult(new ReaderOutline("summary", []));
            PumpUntil(() => opening.IsCompleted);
            Pump();
            Check(shell.HelpOpen && shell.Reader.IsOpen, "the finished summary closed the help panel");
        });

        Test("r1223_22_a_question_without_an_answer_adds_nothing_and_keeps_the_question", (_, _) =>
        {
            var source = new DemoShellDataSource();
            (string Status, string Message) failure = (ReaderActionStatus.NoModel, string.Empty);
            source.ReaderAskOverride = () => Task.FromException<string>(new ReaderAskFailedException(failure.Status, failure.Message));
            var shell = new ShellViewModel(source);
            Pump();
            shell.Reader.OpenPreview("demo.pdf");
            Pump();
            var counted = 0;
            shell.Reader.QuestionAnswered += (_, _) => counted++;
            foreach (var status in new[] { ReaderActionStatus.NoModel, ReaderActionStatus.Failed, ReaderActionStatus.Empty })
            {
                failure = (status, string.Empty);
                shell.Reader.Question = "a long question";
                shell.Reader.AskAsync().GetAwaiter().GetResult();
                Check(shell.Reader.Status == Localizer.Get("Reader.AskFailed") + " " + Localizer.Get("Reader.Quick.Status." + status), $"{status}: '{shell.Reader.Status}'");
                Check(shell.Reader.Exchanges.Count == 0 && counted == 0 && shell.Reader.Question == "a long question" && !shell.Reader.IsAsking,
                    $"{status}: {shell.Reader.Exchanges.Count} entries, counted {counted}, box '{shell.Reader.Question}'");
            }

            failure = (ReaderActionStatus.Refused, "it stays here");
            shell.Reader.AskAsync().GetAwaiter().GetResult();
            Check(shell.Reader.Status.EndsWith("it stays here", StringComparison.Ordinal), $"the reason was dropped: '{shell.Reader.Status}'");
        });

        Test("r1223_23_leaving_the_reader_loses_nothing_so_it_asks_nothing", (vm, _) =>
        {
            void Produce()
            {
                vm.Reader.Forget("demo.pdf"); // the results of the round before come back too
                vm.Reader.OpenPreview("demo.pdf");
                Pump();
                vm.Reader.Question = "q";
                vm.Reader.AskAsync().GetAwaiter().GetResult();
                vm.Reader.Question = "half a ques";
                Pump();
            }

            foreach (var (name, leave) in new (string, Action)[]
                     {
                         ("Esc", vm.CloseTopmost),
                         ("a page in the navigation", () => vm.NavLearning.Concat(vm.NavAi).Single(i => i.Page == NavPage.Calendar).Command.Execute(null)),
                         ("settings", () => vm.ToggleSettingsCommand.Execute(null)),
                     })
            {
                Produce();
                leave();
                // design 53: finished results come back with the file, so nothing is lost and nothing is asked
                Check(!vm.Reader.IsOpen, $"{name}: it asked although nothing would be lost: '{vm.Reader.Status}'");
                vm.ClosePanels();
                vm.Reader.OpenPreview("demo.pdf");
                Check(vm.Reader.Question == "half a ques" && vm.Reader.Exchanges.Count == 1, $"{name}: {vm.Reader.Exchanges.Count} results and '{vm.Reader.Question}' came back");
                vm.Reader.Close();
                vm.Reader.OpenPreview("other.pdf");
                Check(vm.Reader.Question.Length == 0, $"{name}: the question went to another file");
                leave();
                Check(!vm.Reader.IsOpen, $"{name}: with nothing to lose it still asked");
                vm.ClosePanels();
            }
        });

        Test("r1223_16_23_a_source_tag_opens_the_source_and_the_file_being_read_keeps_its_results", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            vm.Reader.AskAsync().GetAwaiter().GetResult();
            _ = vm.OpenKnowledgeAsync("1", 2);
            PumpUntil(() => vm.Reader.DocumentPath != "demo.pdf");
            Check(vm.Reader.DocumentPath == DemoShellDataSource.DemoSadPath && vm.Reader.CurrentPage == 2, "the press did not open the source");
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            Check(vm.Reader.Exchanges.Count == 1, "the explanations of the file before are gone");
        });

        Test("r1223_24_a_half_typed_key_point_survives_another_rows_delete", (vm, _) =>
        {
            var sheet = vm.Study.Review;
            sheet.Refresh();
            var rows = sheet.AllRows().ToList();
            Check(rows.Count >= 3, "the demo sheet is too short for this test");
            var (edited, removed, saved) = (rows[0], rows[1], rows[2]);
            edited.EditCommand.Execute(null);
            edited.EditText = "my own words";
            edited.IsExpanded = true;
            removed.DeleteCommand.Execute(null);
            removed.DeleteCommand.Execute(null);
            ReviewRow Now() => sheet.AllRows().Single(r => r.Id == edited.Id);
            Check(sheet.AllRows().All(r => r.Id != removed.Id), "the other row was not deleted");
            Check(Now() is { IsEditing: true, EditText: "my own words", IsExpanded: true }, $"deleting another row: editing {Now().IsEditing}, '{Now().EditText}'");
            var other = sheet.AllRows().Single(r => r.Id == saved.Id);
            other.EditCommand.Execute(null);
            other.EditText = "a new point";
            other.SaveEditCommand.Execute(null);
            Check(sheet.AllRows().Single(r => r.Id == saved.Id) is { IsEditing: false, KeyPoint: "a new point" }, "the saved row stayed open or kept the old point");
            Check(Now().EditText == "my own words" && Now().IsEditing, "saving another row dropped the text");
            sheet.RefreshText();
            Check(Now().EditText == "my own words" && Now().IsEditing, "a language switch dropped the text");
        });

        Test("r1223_20_a_source_shows_the_passage_it_cites_marked", (first, w) =>
        {
            var source = new DemoShellDataSource();
            source.SetPassages("3", 130);
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            _ = shell.OpenKnowledgeAsync("3", null, null, "3-117");
            Pump();
            var shown = shell.Study.Knowledge.Preview.SelectMany(p => p.Passages).ToList();
            Check(shown.Count(p => p.Highlight) == 1 && shown.Single(p => p.Highlight).Id == "3-117" && shown.Count == 40, $"{shown.Count} passages shown, {shown.Count(p => p.Highlight)} marked");
            Pump();
            var marked = w.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("passage") && b.Classes.Contains("marked"));
            Check(marked is not null, "the marked passage is not drawn");
            var view = marked!.GetVisualAncestors().OfType<ScrollViewer>().First();
            var top = marked!.TranslatePoint(new Avalonia.Point(0, 0), view)!.Value.Y;
            Check(top >= -1 && top < view.Bounds.Height, $"the marked passage is off the screen: {top} in {view.Bounds.Height}");
            Check(shell.Study.Knowledge.OnlyOnePage && shell.Study.Knowledge.OnlyPageText == Localizer.Get("Knowledge.Preview.FromPassage"), "nothing says that the start is left out");
            shell.Study.Knowledge.ShowAllCommand.Execute(null);
            Check(shell.Study.Knowledge.Preview[0].Passages[0].Id == "3-1" && !shell.Study.Knowledge.OnlyOnePage, "「显示全部」 did not go back to the start");
        });
    }
}
