using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>C19, design 31 part A (section 7, the interface tests): the overlap lines on a To confirm card and under an answer.</summary>
internal static partial class Program
{
    private static void ClashTests()
    {
        Test("clash_sample_card_says_what_it_overlaps_and_the_picture_card_keeps_its_two_lines", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    Localizer.SetLanguage(language);
                    var source = new DemoShellDataSource();
                    var shell = new ShellViewModel(source);
                    var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                    window.Show();
                    try
                    {
                        source.DemoImageStaged = true;
                        shell.ReloadBoards();
                        shell.Navigate(NavPage.Inbox);
                        Pump();
                        var line = string.Format(Localizer.Get("Clash.Line"), Localizer.Get("Demo.Strip2"), "10:00–11:00");
                        var sample = shell.Inbox.First(e => e.Head.Ref == "demo-2");
                        Check(sample.HasCautions && sample.Cautions.SequenceEqual([line]), $"{language}: the sample card's lines: {string.Join(" | ", sample.Cautions)}");
                        var picture = shell.Inbox.First(e => e.IsImage);
                        Check(picture.Cautions.Count == 2 && picture.Head.Clashes.Count == 0, $"{language}: the picture card's lines: {string.Join(" | ", picture.Cautions)}");
                        var drawn = window.GetVisualDescendants().OfType<ItemsControl>().Where(c => c.Name == "CardCautions" && c.IsEffectivelyVisible)
                            .SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>()).Count(t => t.Text == line);
                        Check(drawn == 1, $"{language}: the overlap line is drawn {drawn} times on the card");
                        Check(shell.Inbox.Where(e => e.Head.Ref is not ("demo-2" or "demo-image")).All(e => e.Head.Clashes.Count == 0),
                            $"{language}: another sample card has overlap lines");
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("clash_three_overlaps_show_two_lines_and_how_many_more_after_the_basis_lines", (_, _) =>
        {
            var hits = new ClashInfo[] { new("ABC123 Lecture", "14:00–15:30", false), new("", "14:30", true), new("XYZ110 Lab", "15:00–16:00", false) };
            var lines = ClashText.Lines(hits);
            var want = new[]
            {
                string.Format(Localizer.Get("Clash.Line"), "ABC123 Lecture", "14:00–15:30"),
                string.Format(Localizer.Get("Clash.Line.Waiting"), Localizer.Get("Clash.Untitled"), "14:30"),
                string.Format(Localizer.Get("Clash.More"), 1),
            };
            Check(lines.SequenceEqual(want), "three overlaps: " + string.Join(" | ", lines));
            Check(ClashText.Lines([]).Count == 0 && ClashText.Lines(hits[..2]).Count == 2, "none or two: the wrong number of lines");

            // design 31, section 4: on a card from a picture, its basis lines come first and the overlap lines after them
            var day = DateTime.Today.AddDays(9);
            var origin = new CardOrigin("next Thursday", "today", DateTime.Today, day, "14:00", false, false, true, false, false);
            var row = new CardItem("ABC123 Quiz") { Ref = "p1", Origin = origin, Clashes = hits };
            var basis = ImageCautions.Of(origin);
            var entry = new InboxEntry([row]);
            Check(basis.Count > 0 && entry.Cautions.SequenceEqual([.. basis, .. want]), "the order on a picture card: " + string.Join(" | ", entry.Cautions));
            Check(!new InboxEntry([new CardItem("Group meeting") { Ref = "p2" }]).HasCautions, "a card with no basis and no overlap has caution lines");
            Check(new InboxEntry([new CardItem("Group meeting") { Ref = "p3", Clashes = hits[..1] }]).HasCautions, "a card with an overlap alone shows no lines");
        });

        Test("clash_changed_sample_item_is_worked_out_from_the_sample_calendar", (_, _) =>
        {
            var source = new DemoShellDataSource();
            _ = new ShellViewModel(source);
            CardItem Item() => source.PendingCard().Items.First(i => i.Ref == "demo-2");
            var draft = source.PendingDraftOf(Item())!;
            var tomorrow = DateTime.Today.AddDays(1);
            // the sample calendar has the lecture 10:00–12:00 tomorrow
            Check(source.RevisePending(Item(), draft with { Date = tomorrow, Start = "10:30", End = "11:30" }) is null, "the change was not kept");
            var over = Item().Clashes;
            Check(over is [{ Waiting: false, Time: "10:00–12:00" }] && over[0].Title == Localizer.Get("Demo.Strip1"),
                "changed into the lecture: " + string.Join(" | ", over.Select(c => $"{c.Title} {c.Time} {c.Waiting}")));
            Check(source.RevisePending(Item(), draft with { Date = tomorrow, Start = "12:00", End = "13:00" }) is null && Item().Clashes.Count == 0,
                "starting when the lecture ends still overlaps");
            // R4 and R5 through the sample's look-up: a start alone is one minute (at 12:00 only the waiting item, now 12:00–13:00,
            // not the lecture that ends then); the entry being changed is left out
            var lecture = source.CalendarEntries(tomorrow, tomorrow).First(e => e.Title == Localizer.Get("Demo.Strip1"));
            var atHalfPast = source.Clashes(tomorrow, TimeSpan.FromHours(11.5), TimeSpan.FromHours(11.5));
            var atNoon = source.Clashes(tomorrow, TimeSpan.FromHours(12), TimeSpan.FromHours(12));
            Check(atHalfPast is [{ Waiting: false, Time: "10:00–12:00" }] && atNoon is [{ Waiting: true, Time: "12:00–13:00" }],
                "a start alone: " + string.Join(" | ", atHalfPast.Concat(atNoon).Select(c => $"{c.Title} {c.Time} {c.Waiting}")));
            Check(source.Clashes(tomorrow, TimeSpan.FromHours(10), TimeSpan.FromHours(11), $"{CalendarItemView.Entry}:{lecture.Id}").Count == 0,
                "the entry being changed overlaps itself");
        });

        Test("clash_line_shows_under_the_answer_once_and_not_in_it", (_, _) =>
        {
            const string clash = "和「ABC123 Lecture」（14:00–15:30）时间重叠。";
            var source = new RecordingSource { NextReply = new AssistantReply("已放进待确认：小组讨论。确认后才会写进日历。", []) { ClashLine = clash } };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
                Pump();
                shell.InputText = "12月16日下午2点到4点小组讨论，加进日历";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Pump();
                var answer = shell.Chat.Last();
                Check(answer.HasClashLine && answer.ClashLine == clash && !answer.Text.Contains("时间重叠", StringComparison.Ordinal),
                    $"the answer: '{answer.Text}', the line: '{answer.ClashLine}'");
                List<TextBlock> Lines() => window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "AnswerClash" && t.IsEffectivelyVisible).ToList();
                var shown = Lines();
                Check(shown.Count == 1 && shown[0].Text == clash, $"under the answer: {shown.Count} line(s)");

                // an answer with no overlap has nothing under it
                source.NextReply = new AssistantReply("好的。", []);
                shell.InputText = "谢谢";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Pump();
                Check(!shell.Chat.Last().HasClashLine && Lines().Count == 1, $"after a plain answer: {Lines().Count} line(s)");
            }
            finally
            {
                window.Close();
            }
        });

        Test("clash_on_a_chat_card_is_said_once_follows_to_confirm_and_one_past_the_five_cards_keeps_the_answers_line", (_, _) =>
        {
            // [C19] design 31, step 5 (R10) and ruling 2 in section 11, with C12's cards: the card's last lines say the overlap; the same
            // sentence is not said again under the answer; the card follows To confirm (R9); a proposal past the five cards keeps the line
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(language);
                    var lecture = new ClashInfo("ABC123 Lecture", "14:00–15:30", false);
                    var clash = ClashText.Lines([lecture])[0];
                    var when = $"{WhenText.Date(DateTime.Today.AddDays(2))} 14:00–16:00";
                    var source = new RecordingSource();
                    var row = ChatRow("c1", "小组讨论", when, said: new CardSaid("后天下午2点到4点", false));
                    row.Clashes = [lecture];
                    source.ExtraRows.Add(row);
                    source.NextReply = new AssistantReply("已放进待确认：小组讨论。确认后才会写进日历。", []) { Cards = ["c1"], ClashLine = clash };
                    var (shell, window) = OpenChat(source);
                    try
                    {
                        var answer = AskAndWait(shell, "后天下午2点到4点小组讨论，加进日历");
                        var card = answer.Cards.Single();
                        var basis = string.Format(Localizer.Get("Chat.Card.Said"), "后天下午2点到4点");
                        Check(card.Lines.SequenceEqual([basis, clash]), $"{language}: the card's lines: {string.Join(" / ", card.Lines)}");
                        List<TextBlock> UnderAnswers() => Shown<TextBlock>(window, "AnswerClash");
                        int Said(string sentence) => UnderAnswers().Count(t => t.Text == sentence)
                            + Shown<ItemsControl>(window, "ChatCardLines").SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>())
                                .Count(t => t.Text == sentence && t.IsEffectivelyVisible);
                        Check(answer.HasClashLine && !answer.ShowsClashLine && UnderAnswers().Count == 0 && Said(clash) == 1,
                            $"{language}: said {Said(clash)} time(s), {UnderAnswers().Count} line(s) under answers");

                        // the overlap goes (the lecture was moved): at the next read of To confirm the card no longer says it, and the
                        // answer's line, written when it was true, stays away
                        row.Clashes = [];
                        shell.ReloadBoards();
                        Pump();
                        Pump();
                        Check(card.Lines.SequenceEqual([basis]) && Said(clash) == 0 && UnderAnswers().Count == 0,
                            $"{language}: after the overlap went: {string.Join(" / ", card.Lines)}; said {Said(clash)} time(s)");

                        // six in one answer, the first and the sixth overlap: the first card says its own; no card here says the sixth's,
                        // so the line under the answer stays (the sixth is under To confirm, T17)
                        var several = string.Format(Localizer.Get("Clash.Reply.Several"), 2);
                        for (var i = 1; i <= 6; i++)
                        {
                            var one = ChatRow($"s{i}", $"ABC123 小组 {i}", when);
                            if (i is 1 or 6) one.Clashes = [lecture];
                            source.ExtraRows.Add(one);
                        }

                        source.NextReply = new AssistantReply("已放进待确认 6 条。", []) { Cards = ["s1", "s2", "s3", "s4", "s5", "s6"], ClashLine = several };
                        var six = AskAndWait(shell, "这六个小组会都加进日历");
                        Check(six.Cards.Count == 5 && six.MoreCards == 1 && six.Cards[0].Lines.SequenceEqual([clash])
                              && six.Cards.Skip(1).All(c => c.Lines.Count == 0), $"{language}: {six.Cards.Count} cards, first: {string.Join(" / ", six.Cards[0].Lines)}");
                        Check(six.ShowsClashLine && UnderAnswers() is [{ Text: var shown }] && shown == several && Said(clash) == 1,
                            $"{language}: under the answer: {string.Join(" | ", UnderAnswers().Select(t => t.Text))}; the first card's sentence said {Said(clash)} time(s)");
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });
    }
}
