using Avalonia.Media;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, R70–R75 (P2-a): the AI's highlights.</summary>
internal static partial class Program
{
    private static double Luminance(string hex)
    {
        var c = Color.Parse(hex);
        double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static void HighlightTests()
    {
        Test("highlights_clean_keeps_one_to_five_good_marks_only", (_, _) =>
        {
            var five = "A ==stack== is ==LIFO==; ==push== adds, ==pop== removes, the ==top== changes.";
            Check(ReaderHighlights.Clean(five) == five && ReaderHighlights.Find(five).Count == 5, "five good marks were not kept");
            var six = five + " An ==undo list== is one.";
            Check(ReaderHighlights.Clean(six) == "A stack is LIFO; push adds, pop removes, the top changes. An undo list is one.", $"six marks: '{ReaderHighlights.Clean(six)}'");
            var code = "Use `x ==y== z` and\n```\nif (a == b) ==c==\n```\nthen ==queue==.";
            Check(ReaderHighlights.Find(code).Count == 1 && ReaderHighlights.Clean(code) == code, "marks in code counted or code changed");
            Check(ReaderHighlights.Clean("if (a == b) return;") == "if (a == b) return;", "a == b was touched");
            Check(ReaderHighlights.Clean("==This== is a ==stack==; ==IT== uses it. ==其中==，栈顶最先出去。") == "This is a ==stack==; ==IT== uses it. 其中，栈顶最先出去。", "a mark round a word that says nothing stayed, or a good one went");
            // 12-10 ruling ①: a mark across a line break loses its "==" and keeps its words; "a == b" across lines stays
            var across = "==first line\nsecond== stays";
            Check(ReaderHighlights.Find(across).Count == 0 && ReaderHighlights.Clean(across) == "first line\nsecond stays"
                  && ReaderHighlights.Strip(across) == "first line\nsecond stays", $"across lines: '{ReaderHighlights.Clean(across)}'");
            var spaced = "if (a == b\n&& c == d) ok";
            Check(ReaderHighlights.Clean(spaced) == spaced, "spaced == across lines was touched");
            var acrossCode = "```\n==x\ny==\n```";
            Check(ReaderHighlights.Clean(acrossCode) == acrossCode, "a cross-line mark in code was touched");
            Check(ReaderHighlights.Clean("==a\nb== and ==ok==") == "a\nb and ==ok==", "the cross-line mark took the good one with it");
            // 12-10 ruling ②: closing quotes and brackets at the end do not count
            var quoted = "He said ==“A stack is last in, first out.”== there.";
            Check(ReaderHighlights.Clean(quoted) == quoted && ReaderHighlights.Find(quoted).Single().Words == "“A stack is last in, first out.”",
                $"quoted sentence: '{ReaderHighlights.Clean(quoted)}'");
            Check(ReaderHighlights.Clean("==（先进先出。）==") == "==（先进先出。）==" && ReaderHighlights.Clean("==「好。」==") == "==「好。」==",
                "a closing bracket after the sentence end was refused");
            Check(ReaderHighlights.Clean("==”==") == "”", "a mark of closers only was kept");
            var sentences = "==One. Two.== and ==ok==";
            Check(ReaderHighlights.Clean(sentences) == "One. Two. and ok", $"two sentence ends kept: '{ReaderHighlights.Clean(sentences)}'");
            Check(ReaderHighlights.Clean("==A full sentence.==") == "==A full sentence.==", "one sentence end at the end was refused");
            var tooLong = "==" + new string('w', 81) + "==";
            Check(ReaderHighlights.Clean(tooLong) == new string('w', 81), "an 81-character mark was kept");
            Check(ReaderHighlights.Strip(five).Contains("A stack is LIFO") && ReaderHighlights.Brackets("==a== b") == "【a】 b"
                  && ReaderHighlights.Bold("==a== b") == "**a** b", "strip, brackets or bold went wrong");
            Check(ReaderItems.Unmarked("if (a == b) ==x==") == "if (a == b) x", "the points still use the loose rule");
            // walk of 12-29: a greeting, a line that leads in and a leave-taking are no points; the words behind a greeting stay
            string Points(string said) => string.Join(" | ", ReaderItems.Split(said, ReaderActionIds.Explain, ReaderActionForms.Text));
            var chatty = Points("Hey there! Great catch on that line. Here's the breakdown:\n\n**What it says:**\nThe first test is in Week 9.\n\nIt is worth 20%.\n\nLet me know if you want to dig into the rest of the plan!");
            Check(chatty == "**What it says:** The first test is in Week 9. | It is worth 20%.", $"a greeting was counted: '{chatty}'");
            var first = Points("Hey there! Great catch on that line. Test 1 covers Weeks 1-7.\n\nHere are the key parts:\n\nTest 1 in Week 9, covers Weeks 1-7 20%");
            Check(first == "Test 1 covers Weeks 1-7. | Test 1 in Week 9, covers Weeks 1-7 20%", $"the words behind a greeting: '{first}'");
            var zh = Points("同学你好！这一行说的是第一次测验在第 9 周。\n\n它占总分的 20%。\n\n如果还有不懂的地方，随时问我。");
            Check(zh == "这一行说的是第一次测验在第 9 周。 | 它占总分的 20%。", $"the Chinese one: '{zh}'");
            Check(Points("- Good design hides detail.\n- Hello World is a first program.\n- If you want speed, use an index.") == "Good design hides detail. | Hello World is a first program. | If you want speed, use an index.",
                "a real point was taken for a greeting");
        });

        Test("highlights_render_on_the_colour_and_go_when_off", (_, _) =>
        {
            var on = MarkdownText.ParseHighlighted("Plain **bold** and ==key words== end.", true);
            Check(on.Any(p => p.Highlighted && p.Piece.Text == "key words") && on.Where(p => !p.Highlighted).All(p => !p.Piece.Text.Contains("==")),
                "the mark was not drawn as a highlight");
            var off = MarkdownText.ParseHighlighted("Plain ==key words== end.", false);
            Check(off.All(p => !p.Highlighted) && string.Concat(off.Select(p => p.Piece.Text)) == "Plain key words end.", "highlights off still show marks");
            Check(MarkdownText.Parse("a ==b== c").Any(p => p.Text.Contains("==b==")), "the chat's Source now handles == (it must not)");
            foreach (var (name, hex) in ReaderHighlights.Colours)
            {
                var (light, dark) = (Luminance(hex), Luminance(ReaderHighlights.Ink));
                var ratio = (Math.Max(light, dark) + 0.05) / (Math.Min(light, dark) + 0.05);
                Check(ratio >= 4.5, $"{name}: contrast {ratio:F1}");
            }
        });

        Test("highlights_a_result_without_marks_is_asked_about_once_and_coloured_after_it_is_shown", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            const string plain = "A stack is last in, first out. Push adds at the top. Pop takes from the top.";
            const string marked = "==A stack is last in, first out.== Push adds at the top. Pop takes from the top.";
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            vm.OpenPreview("stub.pdf");
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            ReaderExchange Run(string action, string text, bool cloud = false)
            {
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, text, "", "", 60, 60, Cloud: cloud));
                vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == action)).GetAwaiter().GetResult();
                return vm.Exchanges[^1];
            }

            void Settle(Func<bool> done)
            {
                for (var i = 0; i < 200 && !done(); i++) { Pump(); Thread.Sleep(5); }
            }

            // shown first, without colour; then the marks come and copy follows
            var hold = new TaskCompletionSource<string?>();
            stub.Mark = (_, _) => hold.Task;
            var first = Run(ReaderActionIds.Explain, plain);
            Settle(() => stub.MarkAsked.Count > 0);
            Check(first.Answer == plain && !first.ShowsHighlightNote && stub.MarkAsked.SequenceEqual([plain]), $"before: '{first.Answer}', asked {stub.MarkAsked.Count}");
            hold.SetResult(marked);
            Settle(() => first.HasHighlights);
            Check(first.Answer == marked && first.ShowsHighlightNote && first.CopyText.StartsWith("【A stack is last in, first out.】", StringComparison.Ordinal),
                $"after: '{first.Answer}', copy '{first.CopyText}'");

            // six marks are taken away by the rules (R71), so it is asked with the words alone
            stub.Mark = (_, _) => Task.FromResult<string?>(null);
            var many = Run(ReaderActionIds.Deep, "==A== ==b== ==c== ==d== ==e== ==f== and more words here.");
            Settle(() => stub.MarkAsked.Count > 1);
            Check(stub.MarkAsked.Count == 2 && stub.MarkAsked[1] == many.Answer && !many.Answer.Contains("=="), $"dropped marks: asked {stub.MarkAsked.Count} '{many.Answer}'");

            // not asked: the model marked it, a translation, a quiz, a cloud model's answer
            var before = stub.MarkAsked.Count;
            Run(ReaderActionIds.Explain, marked);
            Run(ReaderActionIds.Translate, plain);
            Run(ReaderActionIds.Quiz, plain);
            Run(ReaderActionIds.Explain, plain, cloud: true);
            for (var i = 0; i < 20; i++) { Pump(); Thread.Sleep(5); }
            Check(stub.MarkAsked.Count == before, $"asked {stub.MarkAsked.Count - before} times where it must not");

            // a new question goes first: the one still open is given up and its result stays as it was
            CancellationToken seen = default;
            var late = new TaskCompletionSource<string?>();
            stub.Mark = (_, ct) => { seen = ct; return late.Task; };
            var given = Run(ReaderActionIds.Explain, plain);
            Settle(() => stub.MarkAsked.Count > before);
            stub.Mark = (_, _) => Task.FromResult<string?>(null);
            Run(ReaderActionIds.Example, plain);
            late.SetResult(marked);
            for (var i = 0; i < 20; i++) { Pump(); Thread.Sleep(5); }
            Check(seen.IsCancellationRequested && given.Answer == plain, $"given up {seen.IsCancellationRequested}, '{given.Answer}'");
        });

        Test("highlights_switch_is_hidden_with_a_model_that_never_marks_unless_a_result_has_colour", (window, shell) =>
        {
            var stub = new QuickReader { Marks = false };
            var vm = QuickReaderVm(stub);
            vm.OpenPreview("stub.pdf");
            Check(!vm.ShowsHighlightSwitch, "the switch is offered with a model that never marks");
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "Plain words, no colour at all here.", "", "", 60, 60));
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain)).GetAwaiter().GetResult();
            Check(!vm.ShowsHighlightSwitch, "a result without colour brought the switch back");
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "A ==stack== is last in, first out.", "", "", 60, 60));
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain)).GetAwaiter().GetResult();
            Check(vm.ShowsHighlightSwitch, "a result with colour has no switch");
            var told = 0;
            vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.ShowsHighlightSwitch)) told++; };
            stub.Marks = true;
            vm.RefreshHighlightSwitch();
            Check(told == 1 && vm.ShowsHighlightSwitch, $"the model changed: told {told}, shown {vm.ShowsHighlightSwitch}");
        });

        Test("highlights_switch_asks_no_model_and_copy_export_follow", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            vm.LoadReadingPreferences = () => new ReadingPreferences("auto", "standard", true, true, null, true, "green");
            vm.OpenPreview("stub.pdf");
            Check(vm.ShowHighlights && vm.HighlightColour == "green", "the settings' default and colour were not read");
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "A ==stack== is last in, first out.", "", "", 60, 60));
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain)).GetAwaiter().GetResult();
            var exchange = vm.Exchanges.Single();
            Check(exchange.ShowsHighlightNote && exchange.HighlightNoteText == "有颜色的是 AI 认为的重点", "the note is not shown");
            Check(exchange.CopyText.StartsWith("A 【stack】 is", StringComparison.Ordinal), $"copy with highlights: '{exchange.CopyText}'");
            Check(ReaderExport.Md(exchange, new DateTime(2026, 12, 10)).Contains("A **stack** is") && ReaderExport.Txt(exchange, new DateTime(2026, 12, 10)).Contains("A 【stack】 is"),
                "export with highlights on is wrong");
            Check(exchange.Points.All(p => !p.Contains("==")), "the points kept the marks");

            var ran = stub.Ran.Count;
            vm.ToggleHighlightsCommand.Execute(null);
            Check(!vm.ShowHighlights && !exchange.ShowHighlights && !exchange.ShowsHighlightNote && stub.Ran.Count == ran, "the switch did not turn off, or asked the model");
            Check(exchange.CopyText.StartsWith("A stack is", StringComparison.Ordinal)
                  && ReaderExport.Md(exchange, new DateTime(2026, 12, 10)).Contains("A stack is")
                  && ReaderExport.Txt(exchange, new DateTime(2026, 12, 10)).Contains("A stack is"), "copy or export still carry marks with the switch off");
        });
    }
}
