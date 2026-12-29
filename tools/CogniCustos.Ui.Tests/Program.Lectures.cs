using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 47, 3-7: a recording from the file dialog to the knowledge base.</summary>
internal static partial class Program
{
    private static void LectureTests()
    {
        Test("lecture_is_asked_about_first_then_read_and_kept", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
                bool Shown(string name) => window.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible);
                shell.Navigate(NavPage.Knowledge);
                Pump();
                Check(!Shown("LectureRows"), "an empty list of recordings takes room");

                _ = shell.ImportMaterialsAsync([@"C:\made-up\week 5.m4a", @"C:\made-up\long.mp3"]);
                PumpUntil(() => shell.Lectures.IsAsking);
                Pump();
                Check(shell.Import is null, "a recording opened the dialog for documents");
                Check(source.LectureLog.Count == 0, "something was done before Start was pressed");
                Check(Find<TextBlock>("LectureStartNote").Text is { } note && note.Contains("nothing is sent") && note.Contains("consent"), "the note before the start is missing");
                Check(shell.Lectures.Offers[0].Time == "Length: 52 min. Estimated time: 19 min." && shell.Lectures.Offers[1] is { Failed: true, Time: "" },
                    "the times are wrong: " + shell.Lectures.Offers[0].Time);
                Find<ComboBox>("LectureLanguage").SelectedIndex = 2;
                Pump();
                ClickAt(window, Find<Button>("LectureStartGo"));
                Check(source.LectureLog.SequenceEqual(["start week 5.m4a en"]), "Start: " + string.Join(", ", source.LectureLog));
                Check(!shell.Lectures.IsAsking && Shown("LectureRows") && Shown("LectureStop"), "the row is not on the page");
                Check(shell.Lectures.Rows[0].State.StartsWith("0 of 52 min done") && shell.UnfinishedWork().Count == 1, "the row or the question before quitting: " + shell.Lectures.Rows[0].State);

                ClickAt(window, Find<Button>("LectureStop"));
                Check(shell.Lectures.Rows[0].CanResume && Shown("LectureResume") && !Shown("LectureStop"), "stopping did not offer to go on");
                ClickAt(window, Find<Button>("LectureResume"));
                source.Lecture(source.LectureRows[0] with { State = LectureState.Ready, DoneMinutes = 52 });
                Pump();
                ClickAt(window, Find<Button>("LectureOpen"));
                Check(Shown("LectureReadCard") && shell.Lectures.Minutes.Count == 3 && shell.Lectures.Name == "week 5", "the text does not open: " + shell.Lectures.Name);
                Check(Find<TextBlock>("LectureReadNote").Text!.Contains("Nobody has checked it"), "the text does not say that it is not checked");
                ClickAt(window, Find<Button>("LectureMinuteToggle")); // the first minute is left out
                Check(shell.Lectures.Minutes[0].Dropped, "a minute cannot be left out");

                shell.Lectures.Name = " ";
                Check(!shell.Lectures.CanKeep, "kept without a name");
                shell.Lectures.Name = "Week 5: heaps";
                source.LectureKeepFailure = "disk full";
                ClickAt(window, Find<Button>("LectureKeep"));
                Check(shell.Lectures.IsReading && shell.Lectures.Failure.Contains("disk full") && Shown("LectureReadFailure"), "a failure closed the text");
                source.LectureKeepFailure = null;
                ClickAt(window, Find<Button>("LectureKeep"));
                PumpUntil(() => !shell.Lectures.IsReading);
                Check(source.LectureLog[^1] == "keep Week 5: heaps 2,14", "kept: " + source.LectureLog[^1]);
                Check(shell.Study.Knowledge.Notice == "Added to the knowledge base: Week 5: heaps (passages: 2, not checked)" && !shell.Lectures.HasRows, shell.Study.Knowledge.Notice);
                var row = shell.Study.Knowledge.Rows.Single();
                Check(row.OriginText == "Transcript, not checked" && !row.HasWarning && row.Detail.StartsWith("52 min"), $"the row: {row.OriginText}, {row.Warning}, {row.Detail}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("lecture_is_thrown_away_only_at_the_second_press", (_, _) =>
        {
            var source = new RecordingSource();
            source.LectureRows.Add(new LectureInfo("a", "week 5.m4a", LectureState.Stopped, 20, 52, "It stopped."));
            var shell = new ShellViewModel(source);
            var row = shell.Lectures.Rows.Single();
            Check(row is { HasFailure: true, CanResume: true }, "an unfinished recording is not listed at the start");
            row.DiscardCommand.Execute(null);
            Check(row.Armed && source.LectureLog.Count == 0, "one press threw it away");
            row.DiscardCommand.Execute(null);
            Check(source.LectureLog.SequenceEqual(["discard a"]) && !shell.Lectures.HasRows, "the second press did not");
        });

        Test("lecture_over_is_said_on_another_page_only", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            var source = new RecordingSource();
            foreach (var id in new[] { "a", "b", "c", "d" }) source.LectureRows.Add(new LectureInfo(id, id + ".m4a", LectureState.Running, 5, 52, ""));
            var shell = new ShellViewModel(source);
            _ = shell.Lectures;
            string? Over(int row, LectureState state, string failure = "")
            {
                shell.ShowNotice(string.Empty);
                source.LectureRows[row] = source.LectureRows[row] with { State = state, Failure = failure };
                shell.Lectures.Refresh();
                return shell.Toast;
            }

            shell.Navigate(NavPage.Tasks);
            Check(Over(0, LectureState.Ready) == "The recording is done; see the result in Knowledge: a.m4a", "done: " + shell.Toast);
            Check(Over(1, LectureState.Stopped, "why") == "The recording was not finished; see why in Knowledge: b.m4a", "broken off: " + shell.Toast);
            Check(string.IsNullOrEmpty(Over(2, LectureState.Stopped)), "stopped by the student, and said: " + shell.Toast);
            shell.Navigate(NavPage.Knowledge);
            Check(string.IsNullOrEmpty(Over(3, LectureState.Ready)), "said where the row shows it: " + shell.Toast);
        });

        Test("lecture_source_shows_the_minute_and_opens_its_text", (_, _) =>
        {
            foreach (var (language, page) in new[] { (Localizer.Chinese, "· 第 12 分钟，未核对"), (Localizer.English, "· min 12, not checked") })
            {
                Localizer.SetLanguage(language);
                var chip = new SourceChip(new AnswerSourceInfo("9", "week 5", KnowledgeOrigin.Recording, 12, "p1", false), false, _ => Task.CompletedTask);
                Check(chip.PageText == page && chip.Tip == Localizer.Get("Source.Tip.Recording"), $"the tag says '{chip.PageText}' / '{chip.Tip}'");
            }

            Localizer.SetLanguage(Localizer.English);
            var source = new RecordingSource();
            source.KnowledgeRows.Add(new KnowledgeDocumentInfo("9", "week 5", KnowledgeOrigin.Recording, @"C:\made-up\week 5.m4a", @"C:\made-up\week 5.m4a",
                false, false, false, 52, [1, 2], 40, -1, DateTime.Today, true, false));
            var shell = new ShellViewModel(source);
            shell.OpenKnowledgeAsync("9", 12).GetAwaiter().GetResult();
            Pump();
            Check(shell.IsKnowledgePage && shell.Study.Knowledge.OnlyPageText == "Showing only minute 12", "opened: " + shell.Study.Knowledge.OnlyPageText);
        });
    }
}

internal sealed partial class RecordingSource
{
    public List<LectureInfo> LectureRows { get; } = [];
    public List<string> LectureLog { get; } = [];
    public string? LectureKeepFailure { get; set; }

    public event Action? LecturesChanged;

    public bool IsRecording(string path) => Path.GetExtension(path) is ".m4a" or ".mp3" or ".wav";

    public LectureOffer OfferLecture(string path) => new(path, Path.GetFileName(path), 52, 19, path.Contains("long") ? "Too long." : "");

    public void LectureStart(string path, string language)
    {
        LectureLog.Add($"start {Path.GetFileName(path)} {language}");
        LectureRows.Add(new LectureInfo("a", Path.GetFileName(path), LectureState.Running, 0, 52, ""));
    }

    public void LectureStop(string id) => LectureRows[0] = LectureRows[0] with { State = LectureState.Stopped };

    public void LectureResume(string id) => LectureRows[0] = LectureRows[0] with { State = LectureState.Running };

    public void LectureDiscard(string id)
    {
        LectureLog.Add("discard " + id);
        LectureRows.Clear();
    }

    /// <summary>The work moved on, as the bridge reports it.</summary>
    public void Lecture(LectureInfo now)
    {
        LectureRows[0] = now;
        LecturesChanged?.Invoke();
    }

    public IReadOnlyList<LectureInfo> Lectures() => LectureRows.ToList();

    public IReadOnlyList<LectureMinute> LectureMinutes(string id) => [new(1, "Welcome."), new(2, "A heap is a tree."), new(14, "Read chapter six.")];

    public Task<KnowledgeImportResult> LectureKeepAsync(string id, string name, IReadOnlyList<int> minutes)
    {
        if (LectureKeepFailure is { } why) return Task.FromResult(new KnowledgeImportResult([], [], why));
        LectureLog.Add($"keep {name} {string.Join(",", minutes)}");
        LectureRows.Clear();
        KnowledgeRows.Add(new KnowledgeDocumentInfo("9", name, KnowledgeOrigin.Recording, null, null, false, false, false, 52, [1], minutes.Count, -1, DateTime.Now, true, false));
        return Task.FromResult(new KnowledgeImportResult([new KnowledgeImported("9", name, 52, minutes.Count)], [], null));
    }
}
