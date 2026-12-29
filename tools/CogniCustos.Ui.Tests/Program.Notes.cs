using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Review of 12-23, findings 1, 7, 12 and 13: a note written on the today page is stored, stays one note and is not lost.</summary>
internal static partial class Program
{
    /// <summary>The way a student adds a note: the card's plus, the words, 「保存」.</summary>
    private static void WriteNewNote(ShellViewModel vm, string text)
    {
        vm.Cards[2].AddCommand.Execute(null);
        Check(vm.Dialog.Kind == DialogKind.NoteEdit && vm.Dialog.EditorText.Length == 0, $"the plus opened {vm.Dialog.Kind} with '{vm.Dialog.EditorText}'");
        vm.Dialog.EditorText = text;
        vm.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
    }

    private static void OpenNote(ShellViewModel vm, CardItem item)
    {
        item.Command!.Execute(item);
        vm.Dialog.Buttons.First(button => button.Text == Localizer.Get("Dialog.Edit")).Command.Execute(null);
        Pump();
    }

    private static void NoteTests()
    {
        foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            Test($"note_plus_opens_an_empty_editor_and_what_is_written_is_stored_{lang}", (_, _) =>
            {
                Localizer.SetLanguage(lang);
                var source = new DemoShellDataSource();
                var vm = new ShellViewModel(source);
                var before = vm.Cards[2].Items.Select(i => i.Title).ToList();

                // nothing is made before it is saved, and an empty one is not made at all
                vm.Cards[2].AddCommand.Execute(null);
                Check(vm.Dialog.Title == Localizer.Get("Dialog.NewNote") && vm.Dialog.ShowEditor, $"the editor's title is '{vm.Dialog.Title}'");
                vm.Dialog.EditorText = "not kept";
                vm.Dialog.CancelCommand.Execute(null);
                WriteNewNote(vm, " \r\n ");
                Check(!vm.Dialog.IsOpen && vm.Cards[2].Items.Select(i => i.Title).SequenceEqual(before), "cancelling or saving nothing left a row");

                WriteNewNote(vm, "交实验报告 lab report");
                Check(!vm.Dialog.IsOpen && vm.Cards[2].Items.Count == before.Count + 1 && vm.Cards[2].Items[^1].Title == "交实验报告 lab report", "the note is not on the card");
                Check(source.SandboxSections().Single(s => s.Key == "notes").Text.Contains("交实验报告 lab report"), "the note is not in the AI notes");
                var again = new ShellViewModel(source);
                Check(again.Cards[2].Items.Count(i => i.Title == "交实验报告 lab report") == 1, "a new window does not have the note once");

                // and like any other note: opened, changed, still one
                OpenNote(vm, vm.Cards[2].Items[^1]);
                vm.Dialog.EditorText = "交实验报告，周五";
                vm.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
                Check(vm.Cards[2].Items.Count == before.Count + 1 && vm.Cards[2].Items[^1].Title == "交实验报告，周五", "changing the new note did not replace it");
                Localizer.SetLanguage(Localizer.Chinese);
            });

        Test("note_with_an_empty_line_typed_in_it_stays_one_note", (vm, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            var count = shell.Cards[2].Items.Count;
            shell.Cards[2].AddCommand.Execute(null);
            Pump();
            var box = w.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "DialogEditor");
            Check(box.IsEffectivelyVisible, "the editor is not on screen");
            box.Focus();
            w.KeyTextInput("first part");
            w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            w.KeyTextInput("second part");
            Pump();
            Check(shell.Dialog.EditorText.Replace("\r\n", "\n") == "first part\n\nsecond part", $"typed: '{shell.Dialog.EditorText}'");
            shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            shell.ReloadBoards();
            var titles = new ShellViewModel(source).Cards[2].Items.Select(i => i.Title).ToList();
            Check(titles.Count == count + 1 && shell.Cards[2].Items.Count == count + 1, $"{titles.Count - count} notes came back: {string.Join(" | ", titles)}");
            Check(titles[^1].Split('\n').Select(l => l.Trim()).SequenceEqual(["first part", "", "second part"]), $"the note reads '{titles[^1]}'");
        });

        Test("note_text_changes_only_its_own_note", (_, _) =>
        {
            void Is(string got, string want, string what) => Check(got == want, $"{what}: '{got}'");
            Is(NoteText.Change("a\n\nb", "b", 1, "c"), "a\n\nc", "change");
            Is(NoteText.Change("a\n\nb", null, -1, " c \r\n"), "a\n\nb\n\nc", "a new one");
            Is(NoteText.Change("", null, -1, "c"), "c", "the first one");
            Is(NoteText.Change("a\n\nb", "a", 0, " "), "b", "emptied");
            Is(NoteText.Change("a\n\nb", null, -1, ""), "a\n\nb", "nothing new");
            // the text moved on since the card was drawn: the place is looked for by its words, two alike by their place
            Is(NoteText.Change("new\n\na\n\nb", "a", 0, "c"), "new\n\nc\n\nb", "moved");
            Is(NoteText.Change("a\n\nb\n\na", "a", 2, "c"), "a\n\nb\n\nc", "two alike");
            Is(NoteText.Change("x\n\ny", "a", 0, "c"), "x\n\ny\n\nc", "gone meanwhile: what was typed is added, nothing replaced");
            Is(NoteText.Change("a\r\nb\r\n\r\nc", "c", 1, "d"), "a\nb\n\nd", "written on the AI notes page");
            Is(NoteText.AsOne("a\r\n\r\n\r\nb  \r\nc"), "a\n \n \nb\nc", "empty lines");
        });

        Test("note_that_cannot_be_stored_keeps_the_editor_open_and_says_why", (_, w) =>
        {
            var source = new RecordingSource { NoteFailure = Localizer.Get("Note.NotSaved") };
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            WriteNewNote(shell, "bring the lab coat");
            Pump();
            Check(shell.Dialog.Kind == DialogKind.NoteEdit && shell.Dialog.EditorText == "bring the lab coat", "the words are gone");
            var line = w.GetVisualDescendants().OfType<TextBlock>().First(b => b.Name == "DialogEditorError");
            Check(line.IsEffectivelyVisible && line.Text == Localizer.Get("Note.NotSaved"), $"the reason is not on screen: '{line.Text}'");

            source.NoteFailure = null;
            shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
            Pump();
            Check(!shell.Dialog.IsOpen && source.Edited is [(null, "bring the lab coat")], "saving again did not store it");
            shell.Cards[2].AddCommand.Execute(null);
            Check(!shell.Dialog.HasEditorError, "the old reason is still there the next time");
        });

        Test("note_being_written_is_asked_about_before_closing_and_stay_brings_it_back", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                var shell = new ShellViewModel(source);
                var window = new Window { DataContext = shell, Width = 400, Height = 300 };
                QuitGuard.Attach(window);
                window.Show();
                Pump();

                // open and unchanged, or a new one without a word: nothing to lose
                OpenNote(shell, shell.Cards[2].Items[0]);
                Check(shell.UnfinishedWork().Count == 0, $"{lang}: an unchanged note asks");
                shell.Dialog.CancelCommand.Execute(null);
                shell.Cards[2].AddCommand.Execute(null);
                Check(shell.UnfinishedWork().Count == 0, $"{lang}: an empty new note asks");
                shell.Dialog.CancelCommand.Execute(null);

                OpenNote(shell, shell.Cards[2].Items[0]);
                shell.Dialog.EditorText = "half a sentence";
                for (var press = 1; press <= 2; press++) // the X pressed again while the question is there
                {
                    window.Close();
                    Pump();
                    Check(window.IsVisible && shell.Dialog.Kind == DialogKind.QuitAsk && shell.Dialog.Body.Contains(Localizer.Get("Quit.Item.TodayNote")),
                        $"{lang}, press {press}: {shell.Dialog.Kind} '{shell.Dialog.Body}'");
                }

                shell.Dialog.CancelCommand.Execute(null); // Stay, or Esc
                Pump();
                Check(shell.Dialog.Kind == DialogKind.NoteEdit && shell.Dialog.ShowEditor && shell.Dialog.EditorText == "half a sentence"
                      && shell.Dialog.Buttons.Count == 2, $"{lang}: Stay went to {shell.Dialog.Kind} with '{shell.Dialog.EditorText}'");
                shell.Dialog.Buttons.First(button => button.Primary).Command.Execute(null);
                Check(source.Edited is [({ Title: "half a sentence" }, "half a sentence")] && !shell.Dialog.IsOpen, $"{lang}: saving after Stay did not reach the note");

                shell.Cards[2].AddCommand.Execute(null);
                shell.Dialog.EditorText = "a new one";
                window.Close();
                Pump();
                Check(window.IsVisible && shell.Dialog.Kind == DialogKind.QuitAsk, $"{lang}: a new note is lost without asking");
                shell.Dialog.Buttons[1].Command.Execute(null); // Quit anyway
                Pump();
                Check(!window.IsVisible && source.Edited.Count == 1, $"{lang}: Quit anyway did not close, or stored it");
            }

            Localizer.SetLanguage(Localizer.Chinese);
        });
    }
}
