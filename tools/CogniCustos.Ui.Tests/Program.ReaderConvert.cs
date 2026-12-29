using System.Diagnostics;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>12-24: Word or PowerPoint turns a file into a PDF away from the window, with a line that stays until it is done.</summary>
internal static partial class Program
{
    private static void ReaderConvertTests()
    {
        static (RecordingSource Source, ShellViewModel Shell) Made()
        {
            var source = new RecordingSource();
            source.Reader.ConvertsWithProgram = path => path.EndsWith(".pptx", StringComparison.Ordinal) ? "PowerPoint" : null;
            var shell = new ShellViewModel(source);
            Pump();
            return (source, shell);
        }

        static void Until(Func<bool> done)
        {
            for (var clock = Stopwatch.StartNew(); !done() && clock.ElapsedMilliseconds < 15000; Thread.Sleep(10)) Pump();
        }

        Test("reader_convert_runs_off_the_window_and_says_so", (_, _) =>
        {
            var (source, shell) = Made();
            var line = string.Format(Localizer.Get("Reader.Converting"), "PowerPoint");

            var clock = Stopwatch.StartNew();
            var opening = shell.Reader.OpenAsync("slides.pptx");
            Check(clock.ElapsedMilliseconds < 3000 && !opening.IsCompleted, $"the window waited {clock.ElapsedMilliseconds} ms for PowerPoint");
            Until(() => source.Reader.ConvertThread != 0);
            Check(source.Reader.ConvertThread != Environment.CurrentManagedThreadId, "it ran on the window's own thread");
            Check(shell.Toast == line && shell.HasToast, $"the line says '{shell.Toast}'");
            Check(shell.Reader.Status == line, $"the reader's own line says '{shell.Reader.Status}'");
            Check(source.Reader.Opened.Count == 0 && !shell.Reader.IsOpen, "it opened before the PDF was there");

            source.Reader.ConvertGate.Set();
            Until(() => opening.IsCompleted);
            Check(opening.IsCompleted && opening.Result is null && shell.Reader.IsOpen, "it did not open afterwards");
            Check(!shell.HasToast && !shell.Reader.HasStatus, $"a line stayed: '{shell.Toast}' '{shell.Reader.Status}'");
        });

        Test("reader_convert_failure_is_said_and_nothing_opens", (_, _) =>
        {
            var (source, shell) = Made();
            source.Reader.ConvertFailure = "PowerPoint could not open this file";
            source.Reader.ConvertGate.Set();
            var opening = shell.Reader.OpenAsync("slides.pptx");
            Until(() => opening.IsCompleted);
            Check(opening.IsCompleted && opening.Result == "PowerPoint could not open this file", "the reason did not come back");
            Check(!shell.Reader.IsOpen && source.Reader.Opened.Count == 0, "it opened all the same");
            Check(!shell.HasToast, $"the waiting line stayed: '{shell.Toast}'");
        });

        Test("reader_convert_gives_way_to_a_file_chosen_later", (_, _) =>
        {
            var (source, shell) = Made();
            var first = shell.Reader.OpenAsync("slides.pptx");
            Until(() => source.Reader.ConvertThread != 0);
            var second = shell.Reader.OpenAsync("lecture.pdf");
            Until(() => second.IsCompleted);
            Check(shell.Reader.IsOpen && !shell.HasToast, $"the second file did not take over, the line says '{shell.Toast}'");
            source.Reader.ConvertGate.Set();
            Until(() => first.IsCompleted);
            Check(first.IsCompleted && first.Result is null, "the first one reported something");
            Check(source.Reader.Opened.SequenceEqual(["lecture.pdf"]), "opened: " + string.Join(", ", source.Reader.Opened));
        });

        Test("reader_convert_does_not_reopen_a_reader_closed_meanwhile", (_, _) =>
        {
            var (source, shell) = Made();
            _ = shell.Reader.OpenAsync("lecture.pdf");
            Until(() => shell.Reader.IsOpen);
            var next = shell.Reader.OpenAsync("slides.pptx");
            Until(() => source.Reader.ConvertThread != 0);
            Check(!shell.HasToast && shell.Reader.Status == string.Format(Localizer.Get("Reader.Converting"), "PowerPoint"),
                $"the open reader's line says '{shell.Reader.Status}', the notice '{shell.Toast}'");
            shell.Reader.Close();
            source.Reader.ConvertGate.Set();
            Until(() => next.IsCompleted);
            Check(next.IsCompleted && next.Result is null && !shell.Reader.IsOpen, "the slides opened after the reader was closed");
            Check(source.Reader.Opened.SequenceEqual(["lecture.pdf"]) && !shell.HasToast && !shell.Reader.HasStatus,
                $"opened: {string.Join(", ", source.Reader.Opened)}; lines '{shell.Toast}' '{shell.Reader.Status}'");
        });
    }
}
