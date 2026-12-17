using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 54: the parts of the pending item's dialog fold away, and stay the way the student left them.</summary>
internal static partial class Program
{
    private static InboxEntry OpenMailDetails(ShellViewModel vm)
    {
        var exam = vm.Inbox.First(e => e.IsMail && e.Mail!.Subject.StartsWith("ABC101", StringComparison.Ordinal));
        exam.Command!.Execute(exam.Head);
        Pump();
        return exam;
    }

    private static FoldSection Fold(Visual w, string name) => w.GetVisualDescendants().OfType<FoldSection>().First(f => f.Name == name);

    private static ToggleButton Head(FoldSection fold) => fold.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Name == "FoldHead");

    private static double TopOf(Visual part, Visual w) => part.TranslatePoint(new Point(0, 0), w)!.Value.Y;

    private static void FoldTests()
    {
        Test("fold_mail_details_start_folded_and_say_who_it_is_from", (vm, w) =>
        {
            OpenMailDetails(vm);
            var details = Fold(w, "DialogMailDetails");
            Check(!details.IsExpanded && Fold(w, "DialogMailText").IsExpanded && Fold(w, "DialogWrites").IsExpanded,
                "the details should start folded, the mail's text and what is written open");
            var line = details.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "FoldSummary");
            Check(line.IsEffectivelyVisible && line.Text!.Contains("abc101@cs.example.edu", StringComparison.Ordinal)
                  && line.Text.Contains(Localizer.Get("Mail.Attachments.One"), StringComparison.Ordinal), $"the folded head says: {line.Text}");
            Check(!w.GetVisualDescendants().OfType<Grid>().Any(g => g.Name == "DialogMailFacts" && g.IsEffectivelyVisible), "the facts show while folded");
            Check(Head(details).Bounds.Height >= 36, $"the head is {Head(details).Bounds.Height} high");
        });

        Test("fold_choice_is_kept_for_the_next_item_and_the_next_start", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Check(shell.PartOpen("mail.details") is null && source.Parts.Count == 0, "a part never touched already has a choice");
            shell.SetPartOpen("mail.details", true);
            shell.SetPartOpen("writes", false);
            shell.SetPartOpen("writes", false);
            Check(source.Parts is { Count: 2 } p && p["mail.details"] && !p["writes"] && source.PartWrites == 2, "the choices were not kept once each");
            var next = new ShellViewModel(source);
            Check(next.PartOpen("mail.details") == true && next.PartOpen("writes") == false, "the next start forgot them");
        });

        Test("fold_pressing_a_head_folds_it_and_the_next_dialog_opens_that_way", (vm, w) =>
        {
            OpenMailDetails(vm);
            var writes = Fold(w, "DialogWrites");
            Head(writes).IsChecked = false;
            Pump();
            var line = writes.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "FoldSummary");
            Check(!writes.IsExpanded && line.IsEffectivelyVisible && line.Text!.StartsWith("2 ", StringComparison.Ordinal), $"folded, the head must say how many: {line.Text}");
            vm.Dialog.CancelCommand.Execute(null);
            Pump();
            OpenMailDetails(vm);
            Check(!Fold(w, "DialogWrites").IsExpanded && Fold(w, "DialogMailText").IsExpanded, "the next dialog forgot the folded part, or folded another one");
        });

        Test("fold_the_head_stays_under_the_pointer", (vm, w) =>
        {
            OpenMailDetails(vm);
            var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DialogCard");
            var middle = TopOf(card, w);
            foreach (var name in new[] { "DialogMailDetails", "DialogMailText", "DialogWrites", "DialogMailText" })
            {
                var head = Head(Fold(w, name));
                var pointer = TopOf(head, w) + head.Bounds.Height / 2;
                head.IsChecked = !(head.IsChecked == true);
                Pump();
                var now = TopOf(head, w);
                Check(pointer > now && pointer < now + head.Bounds.Height, $"{name}: the pointer at {pointer:0} is off its head ({now:0} to {now + head.Bounds.Height:0})");
            }
            vm.Dialog.CancelCommand.Execute(null);
            Pump();
            foreach (var part in new[] { ("mail.details", false), ("mail.text", true), ("writes", true) }) vm.SetPartOpen(part.Item1, part.Item2);
            OpenMailDetails(vm);
            Check(Math.Abs(TopOf(card, w) - middle) < 1, "the next dialog does not open in the middle again");
        });

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        {
            Test($"fold_everything_open_still_fits_the_window_{width}x{height}", (vm, w) =>
            {
                foreach (var part in new[] { "mail.details", "mail.text", "writes" }) vm.SetPartOpen(part, true);
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    vm.ApplyLanguage(language);
                    OpenMailDetails(vm);
                    var view = w.GetVisualDescendants().OfType<ShellView>().First();
                    var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "DialogCard");
                    var last = card.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "DialogButtons");
                    Check(TopOf(card, w) >= 0 && TopOf(last, w) + last.Bounds.Height <= TopOf(view, w) + view.Bounds.Height,
                        $"{language}: the dialog leaves the window (top {TopOf(card, w):0}, buttons end {TopOf(last, w) + last.Bounds.Height:0} of {view.Bounds.Height:0})");
                    vm.Dialog.CancelCommand.Execute(null);
                    Pump();
                }
            }, width, height);
        }

        Test("fold_mail_text_says_the_date_words_once_and_ends_on_a_whole_word", (vm, w) =>
        {
            var exam = OpenMailDetails(vm);
            Check(exam.PreviewWords.StartsWith("Date :", StringComparison.Ordinal) && !exam.HasOwnEvidence
                  && exam.PreviewBefore.Length > 0 && exam.PreviewAfter.Contains("DK A", StringComparison.Ordinal), $"the date's words are not marked in the text: '{exam.PreviewWords}'");
            Check(!w.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "DialogMailEvidence" && b.IsEffectivelyVisible), "the same words are shown twice");
            var cut = new string('a', 100) + " ends here. " + new string('b', 41) + " The";
            Check(MailText.WholeWords(cut).EndsWith("ends here. …", StringComparison.Ordinal), MailText.WholeWords(cut));
            Check(MailText.WholeWords("Short text") == "Short text" && MailText.WholeWords(new string('a', 151) + ".") == new string('a', 151) + ".", "a text that was not cut was changed");
            Check(MailText.WholeWords(new string('字', 160)) == new string('字', 160) + " …", "a cut Chinese text does not say it goes on");
        });
    }
}

/// <summary>Design 54: the parts the student opened or folded.</summary>
internal sealed partial class RecordingSource
{
    public Dictionary<string, bool> Parts { get; } = [];

    public int PartWrites { get; private set; }

    public IReadOnlyDictionary<string, bool> PartsOpen() => Parts;

    public string? SetPartOpen(string part, bool open)
    {
        Parts[part] = open;
        PartWrites++;
        return null;
    }
}
