using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 46, 2-2: a search result opens its page at that row: scrolled into view and outlined for two seconds; a row
/// that is gone is said on the page. Each page is checked with 50 rows of its kind and the 47th searched (the
/// acceptance line of 2-2), in English and in Chinese.
/// </summary>
internal static partial class Program
{
    private static void RevealTests()
    {
        foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
        {
            Test($"reveal_pending_47th_of_50_is_scrolled_into_view_and_outlined_{lang}", (_, w) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                for (var i = 1; i <= 50; i++)
                    source.ExtraRows.Add(new CardItem($"Waiting item {i:00}", "11/29 9am – 10am", "From example.org") { Ref = $"q{i}" });
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Pending, "Waiting item 47", string.Empty, "q47"));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Pending, "Waiting item gone", string.Empty, "q99"));
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();

                OpenFirstResult(shell, "item 47");
                Check(shell.CurrentPage == NavPage.Inbox, $"the result opened {shell.CurrentPage}, not To confirm");
                var card = Revealed(w, "InboxCardRoot");
                Check(card.DataContext is InboxEntry { Head.Ref: "q47" }, "another card is outlined");
                CheckInView(card);
                CheckOutlineDrawn(w, card, $"pending-{lang}");
                CheckOutlineGoes(card);
                Check(!shell.HasToast, $"a found card said something: {shell.Toast}");

                OpenFirstResult(shell, "item gone");
                Check(shell.CurrentPage == NavPage.Inbox, "a card that is gone left the page");
                Check(SaidOnOpening() == Localizer.Get("Search.Gone"), $"a card that is gone is not said: '{SaidOnOpening()}'");
                Check(Outlined(w).Count == 0, "something is outlined for a card that is gone");
            });

            Test($"reveal_review_47th_of_50_is_uncovered_scrolled_into_view_and_outlined_{lang}", (_, w) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                for (var i = 1; i <= 50; i++)
                    source.Drafts.Add(new ReviewDraft($"C:/made-up/lecture{i % 3}.pdf", $"Lecture {i % 3}", i,
                        $"Question {i:00} on page {i}", $"Key point {i:00}", ReviewKinds.Model, string.Empty, string.Empty));
                // the test source numbers its items from 1 in the order they were added
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Review, "Question 47 on page 47", "Lecture 2|Key point 47", "47", Page: 47));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Review, "Question gone", "Lecture 9|gone", "999", Page: 1));
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();
                // the sheet covers its points (self-test), then the student goes elsewhere and searches
                shell.Navigate(NavPage.Study);
                shell.Study.ShowReviewCommand.Execute(null);
                shell.Study.Review.ToggleCoverCommand.Execute(null);
                Pump();
                Check(shell.Study.Review.Cover && shell.Study.Review.AllRows().All(r => !r.ShowKeyPoint), "the points are not covered");
                shell.Navigate(NavPage.Today);
                Pump();

                OpenFirstResult(shell, "Question 47");
                Check(shell.CurrentPage == NavPage.Study && shell.Study.ShowReview, $"the result opened {shell.CurrentPage}, not the review sheet");
                var row = Revealed(w, "ReviewRowRoot");
                Check(row.DataContext is ReviewRow { Id: "47", ShowKeyPoint: true }, "the outlined row is not item 47 with its point shown");
                Check(shell.Study.Review.AllRows().Count(r => r.ShowKeyPoint) == 1 && shell.Study.Review.Cover,
                    "other points were uncovered too, or the sheet left cover mode");
                CheckInView(row);
                // the outline stands 10 px out from the row, clear of the page chip
                CheckOutlineDrawn(w, row, $"review-{lang}");
                CheckOutlineGoes(row);

                OpenFirstResult(shell, "Question gone");
                Check(shell.CurrentPage == NavPage.Study && shell.Study.ShowReview, "an item that is gone left the review sheet");
                Check(SaidOnOpening() == Localizer.Get("Search.Gone"), $"an item that is gone is not said: '{SaidOnOpening()}'");
            });

            Test($"reveal_ai_notes_47th_record_beyond_the_30_shown_a_section_and_the_guidance_{lang}", (_, w) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                var now = DateTime.Now;
                for (var i = 1; i <= 50; i++)
                    source.RequestList.Add(new SandboxRequest(now.AddMinutes(-i), $"Asked question {i:00}", "local:test", [], [],
                        $"Answer number {i:00}.", 1000 + i, false) { Group = $"g{i}" });
                source.SectionList.Add(new SandboxSection("notes", "Kanban board notes for the week", now.AddHours(-1), false));
                source.GuidanceText = "Answer in short sentences";
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Notes, "Asked question 47", "requests", "requests:g47"));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Notes, "Kanban board notes for the week", "notes", "notes"));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Notes, "Answer in short sentences", "guidance", "guidance"));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Notes, "Asked question gone", "requests", "requests:g999"));
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();

                // the 47th record is older than the 30 the page reads: it is brought in, and the count line says so
                OpenFirstResult(shell, "question 47");
                Check(shell.CurrentPage == NavPage.Sandbox, $"the result opened {shell.CurrentPage}, not AI notes");
                var row = Revealed(w, "SandboxRequestRoot");
                Check(row.DataContext is SandboxRequestRow { Request.Group: "g47" }, "another record is outlined");
                Check(shell.Sandbox.CountText == string.Format(Localizer.Get("Sandbox.Requests.Count"), 47, 50),
                    $"the count line does not say more are shown: '{shell.Sandbox.CountText}'");
                CheckInView(row);
                CheckOutlineDrawn(w, row, $"notes-request-{lang}");
                CheckOutlineGoes(row);
                shell.Navigate(NavPage.Today);
                shell.Navigate(NavPage.Sandbox);
                Pump();
                Check(shell.Sandbox.Requests.Count == SandboxViewModel.RequestLimit, $"leaving the page did not go back to {SandboxViewModel.RequestLimit} ({shell.Sandbox.Requests.Count})");

                OpenFirstResult(shell, "Kanban");
                var section = Revealed(w, "SandboxSectionRoot");
                Check(section.DataContext is SandboxSectionRow { Key: "notes" }, "another section is outlined");
                CheckInView(section);
                CheckOutlineDrawn(w, section, $"notes-section-{lang}");
                CheckOutlineGoes(section);

                OpenFirstResult(shell, "short sentences");
                var guidance = Revealed(w, "SandboxGuidanceRoot");
                CheckInView(guidance);
                CheckOutlineDrawn(w, guidance, $"notes-guidance-{lang}");
                CheckOutlineGoes(guidance);

                OpenFirstResult(shell, "question gone");
                Check(shell.CurrentPage == NavPage.Sandbox && SaidOnOpening() == Localizer.Get("Search.Gone"), $"a record that is gone is not said: '{SaidOnOpening()}'");
                Check(Outlined(w).Count == 0, "something is outlined for a record that is gone");
            });

            Test($"reveal_task_47th_of_50_and_a_finished_one_opens_the_done_section_{lang}", (_, w) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                for (var i = 1; i <= 50; i++)
                    source.TaskList.Add(new TaskEntry($"t{i}", $"Task number {i:00}", DateTime.Today.AddDays(i), false, "short"));
                source.TaskList.Add(new TaskEntry("d1", "Finished essay outline", DateTime.Today.AddDays(-3), true, "short"));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Task, "Task number 47", string.Empty, "t47", DateTime.Today.AddDays(47)));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Task, "Finished essay outline", string.Empty, "d1", DateTime.Today.AddDays(-3), Done: true));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Task, "Task gone", string.Empty, "t999"));
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();

                OpenFirstResult(shell, "number 47");
                Check(shell.CurrentPage == NavPage.Tasks, $"the result opened {shell.CurrentPage}, not Tasks");
                var row = Revealed(w, "TaskRevealRoot");
                Check(row.DataContext is TaskRow { Id: "t47" }, "another task is outlined");
                CheckInView(row);
                CheckOutlineDrawn(w, row, $"task-{lang}");
                CheckOutlineGoes(row);

                // a finished task: the folded 已完成 section opens, and its chevron says so
                Check(!shell.Tasks.ShowDone, "the finished tasks are not folded to start with");
                OpenFirstResult(shell, "essay outline");
                Check(shell.Tasks.ShowDone && shell.Tasks.DoneChevron == "\uE70E", "the finished tasks did not open");
                var done = Revealed(w, "TaskRevealRoot");
                Check(done.DataContext is TaskRow { Id: "d1" }, "another task is outlined");
                CheckInView(done);
                CheckOutlineGoes(done);

                OpenFirstResult(shell, "Task gone");
                Check(shell.CurrentPage == NavPage.Tasks && SaidOnOpening() == Localizer.Get("Search.Gone"), $"a task that is gone is not said: '{SaidOnOpening()}'");
                Check(Outlined(w).Count == 0, "something is outlined for a task that is gone");
            });

            Test($"reveal_calendar_47th_of_50_on_a_day_is_outlined_for_two_seconds_not_marked_like_a_reminder_{lang}", (_, w) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                var day = DateTime.Today.AddDays(9);
                for (var i = 1; i <= 50; i++)
                {
                    var start = TimeSpan.FromMinutes(7 * 60 + i * 10);
                    source.Entries.Add(new CalendarEntry($"c{i}", day, start.ToString(@"hh\:mm"), start.Add(TimeSpan.FromMinutes(10)).ToString(@"hh\:mm"), $"Meeting number {i:00}"));
                }

                var at47 = TimeSpan.FromMinutes(7 * 60 + 470);
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Calendar, "Meeting number 47", string.Empty, "c47", day, at47, at47.Add(TimeSpan.FromMinutes(10))));
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Calendar, "Meeting gone", string.Empty, "c999", day));
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();

                OpenFirstResult(shell, "number 47");
                Check(shell.CurrentPage == NavPage.Calendar && shell.Calendar.SelectedDate == day, $"the result opened {shell.CurrentPage} on {shell.Calendar.SelectedDate:d}");
                var row = Revealed(w, "DayRevealRoot");
                Check(row.DataContext is CalendarDayRow { Ref: "entry:c47", IsHighlighted: false }, "another row is outlined, or it got a reminder's lasting mark");
                CheckInView(row);
                CheckOutlineDrawn(w, row, $"calendar-{lang}");
                CheckOutlineGoes(row);

                OpenFirstResult(shell, "Meeting gone");
                Check(shell.CurrentPage == NavPage.Calendar && SaidOnOpening() == Localizer.Get("Search.Gone"), $"an entry that is gone is not said: '{SaidOnOpening()}'");
                Check(Outlined(w).Count == 0, "something is outlined for an entry that is gone");
            });
        }
    }

    /// <summary>
    /// The outline is really drawn in the accent colour where the row's frame puts it: on the row's edge, or out to
    /// the left of a row with no frame (so not hidden under the row nor clipped to it). With CC_REVEAL_SHOTS set, the
    /// frame is also saved there as a PNG.
    /// </summary>
    private static void CheckOutlineDrawn(ShellWindow w, Control row, string shot)
    {
        var outset = Outset(row);
        Check(OutlineSeen(w, row, outset, shot), $"no accent-coloured outline is drawn {outset} px left of the row");
    }

    /// <summary>How far out to the left of the row its outline is drawn (the frame's negative margin).</summary>
    private static double Outset(Control row) =>
        -row.GetVisualChildren().OfType<Border>().First(b => b.Classes.Contains("revealFrame")).Margin.Left;

    private static bool OutlineSeen(ShellWindow w, Control row, double outset, string? shot = null)
    {
        Pump();
        using var frame = w.CaptureRenderedFrame();
        Check(frame is not null, "no frame was rendered");
        if (shot is not null && Environment.GetEnvironmentVariable("CC_REVEAL_SHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame!.Save(Path.Combine(dir, shot + ".png"));
        }

        var at = Rect(row, w);
        var y = (int)(at.Top + Math.Min(at.Height / 2, 20));
        using var buffer = frame!.Lock();
        var bytes = new byte[buffer.RowBytes];
        Marshal.Copy(buffer.Address + y * buffer.RowBytes, bytes, 0, bytes.Length);
        // the accent is #4C5FD5; the frame is RGBA or BGRA
        var rgba = buffer.Format == Avalonia.Platform.PixelFormat.Rgba8888;
        for (var x = (int)(at.Left - outset) - 2; x <= (int)(at.Left - outset) + 3; x++)
        {
            if (x < 0 || x >= buffer.Size.Width) continue;
            int r = bytes[x * 4 + (rgba ? 0 : 2)], g = bytes[x * 4 + 1], b = bytes[x * 4 + (rgba ? 2 : 0)];
            if (Math.Abs(r - 0x4C) + Math.Abs(g - 0x5F) + Math.Abs(b - 0xD5) < 90) return true;
        }

        return false;
    }

    /// <summary>Type the words, wait for the results, open the first one the way Enter does.</summary>
    private static readonly List<string> _saidOnOpening = [];

    /// <summary>
    /// What was said while the last result was opened. A notice goes by itself after six seconds, and on a busy computer
    /// fifty cards can take longer than that to draw: looked at afterwards, it was gone again (01-02).
    /// </summary>
    private static string SaidOnOpening() => _saidOnOpening.LastOrDefault() ?? string.Empty;

    private static void OpenFirstResult(ShellViewModel shell, string words)
    {
        void Note(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ShellViewModel.Toast) && shell.HasToast) _saidOnOpening.Add(shell.Toast);
        }

        _saidOnOpening.Clear();
        var s = shell.Search;
        s.Focused = true;
        s.Query = words;
        Await(s.RunAsync());
        Pump();
        Check(s.VisibleRows.Count > 0, $"no result for '{words}'");
        shell.PropertyChanged += Note;
        s.Enter();
        Pump();
        Pump();
        shell.PropertyChanged -= Note;
    }

    private static List<Control> Outlined(ShellWindow w) =>
        w.GetVisualDescendants().OfType<Control>().Where(c => c.Classes.Contains(RevealFrame.Class)).ToList();

    /// <summary>The one control outlined, named as the page names its rows, with an outline drawn over it.</summary>
    private static Control Revealed(ShellWindow w, string name)
    {
        var outlined = Outlined(w);
        Check(outlined.Count == 1, $"{outlined.Count} rows are outlined, not one");
        var row = outlined[0];
        Check(row.Name == name, $"the outlined control is '{row.Name}', not {name}");
        Check(RevealFrame.HasOwnFrame(row), "the row carries no outline of its own (Border.revealFrame)");
        return row;
    }

    /// <summary>The row lies inside the visible part of the list that holds it.</summary>
    private static void CheckInView(Control row)
    {
        var scroll = row.GetVisualAncestors().OfType<ScrollViewer>().First();
        var at = Rect(row, scroll);
        Check(at.Top >= -1 && at.Bottom <= scroll.Viewport.Height + 1,
            $"the row is at {at.Top:0}–{at.Bottom:0}, the list shows 0–{scroll.Viewport.Height:0} (offset {scroll.Offset.Y:0})");
    }

    /// <summary>The outline is on for two seconds, then goes (the tick's work is done here: no timers run headless).</summary>
    private static void CheckOutlineGoes(Control row)
    {
        Check(RevealFrame.Armed == TimeSpan.FromSeconds(2), $"the outline is not set to go after 2 s ({RevealFrame.Armed})");
        RevealFrame.Clear();
        Check(!row.Classes.Contains(RevealFrame.Class), "the outline stayed");
        Check(!OutlineSeen((ShellWindow)TopLevel.GetTopLevel(row)!, row, Outset(row)), "the outline is still drawn after it went");
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 46, 2-2: what the search box finds (every word in the title).</summary>
    public List<SearchResult> SearchAnswer { get; } = [];

    /// <summary>Design 46, 2-2: the AI notes page's sections, request records (newest first) and guidance.</summary>
    public List<SandboxSection> SectionList { get; } = [];
    public List<SandboxRequest> RequestList { get; } = [];
    public string GuidanceText { get; set; } = string.Empty;

    public IReadOnlyList<SandboxSection> SandboxSections() => SectionList.ToList();
    public IReadOnlyList<SandboxRequest> SandboxRequests(int limit) => RequestList.Take(limit).ToList();
    public int SandboxRequestCount() => RequestList.Count;
    public string SandboxGuidance() => GuidanceText;

    public IReadOnlyList<SearchResult> Search(string query)
    {
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return SearchAnswer.Where(r => words.All(word => r.Title.Contains(word, StringComparison.OrdinalIgnoreCase))).ToList();
    }
}
