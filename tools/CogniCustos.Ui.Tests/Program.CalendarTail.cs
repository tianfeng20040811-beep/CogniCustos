using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 12, F16–F18: one date format on cards, the calendar says why it could not read, a paired task is asked about.</summary>
internal static partial class Program
{
    private static void CalendarTailTests()
    {
        Test("calendar_says_why_it_could_not_read_and_keeps_what_it_showed", (_, w) =>
        {
            var source = new RecordingSource { Unreadable = 2 };
            var day = DateTime.Today.AddDays(1);
            source.Items.Add(new CalendarItemView("entry:1", CalendarItemView.Entry, day, TimeSpan.FromHours(10), TimeSpan.FromHours(11), "SAD lecture"));
            var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
            var cal = shell.Calendar;
            cal.SelectDay(day);
            Check(cal.LoadNote == string.Format(Localizer.Get("Calendar.Unreadable"), 2), $"unreadable deadlines are not counted: {cal.LoadNote}");
            source.CalendarFails = true;
            cal.Reload();
            cal.SelectDay(day);
            Check(cal.LoadNote.Contains("disk busy") && cal.DayRows.Any(r => r.Title == "SAD lecture"), $"a failed read cleared the day or said nothing: {cal.LoadNote}");
            source.CalendarFails = false;
            cal.Reload();
            Check(cal.LoadNote == string.Format(Localizer.Get("Calendar.Unreadable"), 2), "the reason stayed after a good read");
        });

        Test("calendar_deleting_an_entry_paired_with_a_task_asks_about_the_task", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(2);
            source.Entries.Add(new CalendarEntry("5", day, "14:00", "16:00", "SDLC quiz"));
            source.Items.Add(new CalendarItemView("entry:5", CalendarItemView.Entry, day, TimeSpan.FromHours(14), TimeSpan.FromHours(16), "SDLC quiz", PairedRef: "deadline:7"));
            source.TaskList.Add(new TaskEntry("7", "SDLC quiz", day, false, "short"));
            var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
            var cal = shell.Calendar;
            cal.SelectDay(day);
            var row = cal.DayEntries.Single();
            row.DeleteCommand.Execute(null);
            row.DeleteCommand.Execute(null);
            Check(source.Entries.Count == 0 && cal.HasPairedTask && cal.PairedTaskText.Contains("SDLC quiz"), "deleting a paired entry did not ask about the task");
            cal.KeepPairedTaskCommand.Execute(null);
            Check(!cal.HasPairedTask && source.TaskList.Count == 1, "keep removed the task or kept asking");

            source.Entries.Add(new CalendarEntry("5", day, "14:00", "16:00", "SDLC quiz"));
            cal.SelectDay(day);
            cal.DayEntries.Single().DeleteCommand.Execute(null);
            cal.DayEntries.Single().DeleteCommand.Execute(null);
            cal.DeletePairedTaskCommand.Execute(null);
            Check(!cal.HasPairedTask && source.TaskList.Count == 0, "delete the task too did not delete it");
        });

        // user test 12-06 (#13, #17): the reader's microphone fills its question box; each way of stopping says what it should
        Test("reader_microphone_dictates_and_says_why_it_stopped", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            shell.Reader.OpenPreview("demo.pdf");
            source.DictationEnds = VoiceEnd.Silence;
            source.DictationPhrases.AddRange(["第一句", "第二句"]);
            shell.MicCommand.Execute("reader");
            PumpUntil(() => !shell.IsListening, "the dictation");
            Check(shell.Reader.Question == "第一句 第二句" && shell.Reader.VoiceHint.Length == 0 && shell.Reader.Exchanges.Count == 0,
                $"the words did not go into the reader's box, or it asked: '{shell.Reader.Question}' / '{shell.Reader.VoiceHint}'");
            foreach (var (end, key) in new[] { (VoiceEnd.NoSound, "Voice.End.NoSound"), (VoiceEnd.HeardNoText, "Voice.End.NoText"), (VoiceEnd.MaxTime, "Voice.End.MaxTime") })
            {
                source.DictationPhrases.Clear();
                source.DictationEnds = end;
                shell.MicCommand.Execute("reader");
                PumpUntil(() => !shell.IsListening, "the dictation");
                Check(shell.Reader.VoiceHint == Localizer.Get(key), $"{end}: '{shell.Reader.VoiceHint}'");
            }
            source.DictationEnds = VoiceEnd.UserStopped;
            shell.MicCommand.Execute("reader");
            PumpUntil(() => !shell.IsListening, "the dictation");
            Check(shell.Reader.VoiceHint.Length == 0, "stopping by hand said something");
            shell.Reader.Close();
        });

        Test("cards_and_plan_write_dates_the_one_way", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            try
            {
                var d = new DateTime(2026, 12, 9);
                Check(WhenText.Date(d) == "12月9日 周三" && MailText.Day(d) == "12月9日 周三", $"{WhenText.Date(d)} / {MailText.Day(d)}");
                Check(StudyPlanText.Due(d, new DateTime(2026, 11, 20)) == "12月9日 周三", StudyPlanText.Due(d, new DateTime(2026, 11, 20)));
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
            }

            var e = new DateTime(2026, 12, 9);
            Check(WhenText.Date(e) == "Wed 9 Dec", WhenText.Date(e));
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Calendar entries the day list can edit and delete (F18 tests).</summary>
    public List<CalendarEntry> Entries { get; } = [];

    /// <summary>F17: the calendar read throws.</summary>
    public bool CalendarFails { get; set; }

    /// <summary>F17: open tasks whose deadline cannot be read.</summary>
    public int Unreadable { get; set; }

    public int CalendarUnreadable() => Unreadable;

    public IReadOnlyList<CalendarEntry> CalendarEntries(DateTime from, DateTime to) =>
        Entries.Where(x => x.Date.Date >= from.Date && x.Date.Date <= to.Date).ToList();

    public string? DeleteCalendarEntry(string id) => Entries.RemoveAll(x => x.Id == id) > 0 ? null : "gone";

    /// <summary>User test 12-06 (#17): a scripted dictation: these phrases, then this end. Null: one utterance as before.</summary>
    public VoiceEnd? DictationEnds { get; set; }

    /// <summary>The words of a scripted <see cref="VoiceEnd.Failed"/>.</summary>
    public string DictationError { get; set; } = string.Empty;
    public List<string> DictationPhrases { get; } = [];

    public async Task<VoiceDictation> DictateAsync(Action<string> phrase, CancellationToken ct = default)
    {
        if (DictationEnds is not { } end)
        {
            var once = await ListenAsync(ct);
            if (once.Ok) { phrase(once.Text); return new VoiceDictation(VoiceEnd.Silence); }
            return ct.IsCancellationRequested ? new VoiceDictation(VoiceEnd.UserStopped) : new VoiceDictation(VoiceEnd.Failed, once.Error);
        }

        foreach (var p in DictationPhrases) phrase(p);
        return new VoiceDictation(end, end == VoiceEnd.Failed ? DictationError : string.Empty);
    }
}
