using Avalonia;
using Avalonia.Controls;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, 7.2 item 5: the look-up after a result, its labels, skip, compare, and the jump.</summary>
internal static partial class Program
{
    private static ReaderEvidenceResult Found(IReadOnlyList<string> points) => new(
        points.Select((p, i) => new ReaderEvidencePoint(i + 1, p, i == 0 ? ReaderEvidenceStates.Found : ReaderEvidenceStates.NotFound,
            i == 0 ? "Generalization lets a use case inherit the behaviour" : "")).ToList(),
        ReaderEvidenceOutcomes.Checked, 0, false);

    private static void EvidenceTests()
    {
        Test("evidence_runs_after_a_result_can_be_skipped_and_compared_again", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var gate = new TaskCompletionSource();
                var stub = new QuickReader();
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok,
                    "- Generalization lets **a use case** inherit.\n- Include always runs the other use case.", "", "", 60, 60));
                stub.Evidence = async (points, ct) =>
                {
                    await gate.Task.WaitAsync(ct);
                    return Found(points);
                };
                var vm = QuickReaderVm(stub);
                vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
                PumpUntil(() => run.IsCompleted);
                Pump();
                var ex = vm.Exchanges.Last();
                PumpUntil(() => ex.IsLooking);
                Check(ex.IsLooking && ex.LookingText == string.Format(Localizer.Get("Reader.Evidence.Looking"), ex.Page) && !vm.IsAsking,
                    $"{lang}: E1 while looking ({ex.IsLooking}, asking {vm.IsAsking})");
                Check(ex.Points.Count == 2, $"{lang}: {ex.Points.Count} points");
                ex.SkipCommand!.Execute(null);
                PumpUntil(() => !ex.IsLooking);
                Pump();
                Check(ex.EvidenceLabel == Localizer.Get("Reader.Evidence.NotChecked") && ex.CanCompare, $"{lang}: after skip '{ex.EvidenceLabel}', compare {ex.CanCompare}");
                gate.TrySetResult();
                ex.CompareCommand!.Execute(null);
                PumpUntil(() => ex.HasEvidenceRows);
                Pump();
                Check(ex.EvidenceLabel == string.Format(Localizer.Get("Reader.Evidence.Checked"), 1, 2, ex.Page) && !ex.CanCompare,
                    $"{lang}: after compare '{ex.EvidenceLabel}'");
                var rows = ex.EvidenceRows.ToList();
                Check(rows[0].IsFound && rows[0].Line.Contains("Generalization lets", StringComparison.Ordinal)
                      && rows[1].Line == Localizer.Get("Reader.Evidence.NotFound"), $"{lang}: rows '{rows[0].Line}' / '{rows[1].Line}'");
                Check(rows[0].Point == "Generalization lets a use case inherit.", $"{lang}: the point reads '{rows[0].Point}'"); // 12-29: no stars around bold words
                // FB-17 (iii), 12-16: a point with none says the look-up did not find it, not that the page lacks it (on 1.5B it is
                // often the look-up that missed), and sends the student to the page
                Check(rows[1].Line.Contains(lang == Localizer.Chinese ? "没有自动找到" : "found automatically", StringComparison.Ordinal)
                      && rows[1].Line.Contains(lang == Localizer.Chinese ? "对照原文" : "against the page", StringComparison.Ordinal),
                    $"{lang}: a point with none reads '{rows[1].Line}'");
                rows[0].JumpCommand.Execute(null);
                Check(vm.Notice == string.Format(Localizer.Get("Reader.Evidence.NoPlace"), ex.Page), $"{lang}: jump says '{vm.Notice}'");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("evidence_skips_translation_custom_and_switched_off", (_, _) =>
        {
            var stub = new QuickReader { Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(Found(points)) };
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Translate));
            PumpUntil(() => run.IsCompleted);
            Pump();
            var translated = vm.Exchanges.Last();
            Check(stub.EvidenceCalls == 0 && translated.EvidenceLabel == Localizer.Get("Reader.Evidence.Translation") && !translated.CanCompare,
                $"translation: {stub.EvidenceCalls} calls, '{translated.EvidenceLabel}'");
            vm.LoadAutoEvidence = () => false;
            run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
            PumpUntil(() => run.IsCompleted);
            Pump();
            var off = vm.Exchanges.Last();
            Check(stub.EvidenceCalls == 0 && off.EvidenceLabel == Localizer.Get("Reader.Evidence.NotChecked") && off.CanCompare,
                $"E12 off: {stub.EvidenceCalls} calls, '{off.EvidenceLabel}'");
            var manual = vm.LookUpAsync(off);
            PumpUntil(() => manual.IsCompleted);
            Pump();
            Check(stub.EvidenceCalls == 1 && off.HasEvidenceRows, "the button still works with E12 off");
            vm.Close();
        });

        Test("evidence_without_a_local_model_has_no_compare_button", (_, _) =>
        {
            var stub = new QuickReader
            {
                Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(new ReaderEvidenceResult(
                    points.Select((p, i) => new ReaderEvidencePoint(i + 1, p, ReaderEvidenceStates.NotAsked, "")).ToList(),
                    ReaderEvidenceOutcomes.NotChecked, 0, false, NoModel: true)),
            };
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
            PumpUntil(() => run.IsCompleted);
            var ex = vm.Exchanges.Last();
            PumpUntil(() => !ex.IsLooking && stub.EvidenceCalls == 1);
            Pump();
            Check(ex.EvidenceLabel == Localizer.Get("Reader.Evidence.NotChecked") && !ex.CanCompare && !ex.HasEvidenceRows,
                $"no model: '{ex.EvidenceLabel}', compare {ex.CanCompare}");
            vm.Close();
        });
    }
}

internal static partial class Program
{
    private static void NotesExportTests()
    {
        Test("result_saves_to_knowledge_once_and_exports_as_text", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var stub = new QuickReader();
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok,
                    "## Use cases\n**Generalization** lets a use case ==inherit== behaviour.\n```\nif (a == b) x();\n```\n#include <io>", "", "", 60, 60));
                var vm = QuickReaderVm(stub);
                var notes = new List<ReaderNote>();
                vm.SaveNote = note =>
                {
                    notes.Add(note);
                    return new ReaderNoteSaved(note.Name, null);
                };
                vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
                PumpUntil(() => run.IsCompleted);
                var ex = vm.Exchanges.Last();
                PumpUntil(() => !ex.IsLooking);
                Pump();
                Check(ex.CanSaveToKnowledge && ex.KnowledgeButtonText == Localizer.Get("Reader.Kb.Save"), $"{lang}: '{ex.KnowledgeButtonText}'");
                ex.SaveToKnowledgeCommand!.Execute(null);
                ex.SaveToKnowledgeCommand!.Execute(null);
                Check(notes.Count == 1 && !ex.CanSaveToKnowledge && ex.SavedToKnowledge
                      && ex.KnowledgeSavedNote == string.Format(Localizer.Get("Reader.Kb.SavedNote"), notes[0].Name), $"{lang}: {notes.Count} saves, '{ex.KnowledgeSavedNote}'");
                var body = notes[0].Body;
                Check(body.StartsWith(string.Format(Localizer.Get("Reader.Kb.Head"), "SAD Lecture 5", ex.Page, ex.Question), StringComparison.Ordinal)
                      && body.Contains(Localizer.Get("Reader.Kb.Boxed"), StringComparison.Ordinal) && !body.Contains("==inherit==", StringComparison.Ordinal)
                      && body.TrimEnd().EndsWith(ex.EvidenceLabel, StringComparison.Ordinal), $"{lang}: body '{body}'");
                // design 27, R74: highlights shown (the default) give 【…】 in the .txt; switched off, the words alone
                Check(ReaderExport.Txt(ex, new DateTime(2026, 12, 10)).Contains("use case 【inherit】 behaviour.", StringComparison.Ordinal), $"{lang}: txt with highlights");
                ex.ShowHighlights = false;
                var txt = ReaderExport.Txt(ex, new DateTime(2026, 12, 10));
                Check(txt.Contains("Generalization lets a use case inherit behaviour.", StringComparison.Ordinal) && !txt.Contains("##", StringComparison.Ordinal)
                      && txt.Contains("if (a == b) x();", StringComparison.Ordinal) && txt.Contains("#include <io>", StringComparison.Ordinal)
                      && txt.TrimEnd().EndsWith("2026-12-10", StringComparison.Ordinal), $"{lang}: txt '{txt}'");
                var md = ReaderExport.Md(ex, new DateTime(2026, 12, 10));
                Check(md.StartsWith("# ", StringComparison.Ordinal) && md.Contains("> " + ex.EvidenceLabel, StringComparison.Ordinal), $"{lang}: md '{md}'");
                Check(ex.CopyText.EndsWith(ex.EvidenceLabel, StringComparison.Ordinal), $"{lang}: the copy does not end with the label");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });
    }
}

internal static partial class Program
{
    private static void ReaderLanguageTests()
    {
        // design 27, 7.2 (5): a press on a source line jumps and marks the sentence; the next page and a new box take the mark away
        Test("evidence_source_line_marks_the_sentence_on_the_page_until_the_next_page_or_box", (_, _) =>
        {
            var asked = new List<string>();
            var stub = new QuickReader
            {
                Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(Found(points)),
                Places = (_, quote) =>
                {
                    asked.Add(quote);
                    return [new PageArea(0.2, 0.3, 0.8, 0.34), new PageArea(0.2, 0.35, 0.5, 0.39)];
                },
            };
            var source = new RecordingSource { ReaderOverride = stub };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.Navigate(NavPage.Study);
                var vm = shell.Reader;
                vm.OpenPreview("stub.pdf");
                Pump();
                vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
                PumpUntil(() => run.IsCompleted && vm.Exchanges.LastOrDefault() is { HasEvidenceRows: true }, "the source lines");
                Pump();
                var row = vm.Exchanges.Last().EvidenceRows.First(r => r.IsFound);
                var marks = Find<Canvas>(window, "SourceMarks");
                var image = Find<Image>(window, "PageImage");
                Check(marks.Children.Count == 0, "a mark before the press");
                row.JumpCommand.Execute(null);
                Pump();
                Check(asked.SequenceEqual([row.Quote]), $"asked for '{string.Join("|", asked)}'");
                Check(marks.Children.Count == 2 && vm.Notice.Length == 0, $"{marks.Children.Count} mark(s), notice '{vm.Notice}'");
                var page = new Rect(image.TranslatePoint(new Point(0, 0), marks)!.Value, image.Bounds.Size);
                var first = marks.Children[0];
                Check(Math.Abs(Canvas.GetLeft(first) + 2 - (page.X + 0.2 * page.Width)) < 1 && Math.Abs(first.Width - 4 - 0.6 * page.Width) < 1
                      && Math.Abs(Canvas.GetTop(first) + 1 - (page.Y + 0.3 * page.Height)) < 1, "the mark is not over the sentence");
                Check(marks.Opacity is > 0.2 and < 0.8 && ((Avalonia.Controls.Shapes.Shape)first).Fill is not null, "the mark is not see-through, or has no colour");

                // zoomed: the mark follows the page
                vm.PageZoomInCommand.Execute(null);
                Pump();
                Pump();
                Check(first.Width - 4 > 0.6 * page.Width + 1, "zoomed in, the mark keeps its old size");

                vm.GoToPage(vm.CurrentPage + 1);
                Pump();
                Check(marks.Children.Count == 0, "the mark is still there on the next page");
                row.JumpCommand.Execute(null);
                Pump();
                Check(marks.Children.Count == 2 && vm.CurrentPage == vm.Exchanges.Last().Page, "back at the sentence there is no mark");
                vm.SelectRectangle(0.3, 0.3, 0.6, 0.6);
                Pump();
                Check(marks.Children.Count == 0, "the mark stays under a new box");

                stub.Places = null;
                row.JumpCommand.Execute(null);
                Pump();
                Check(marks.Children.Count == 0 && vm.Notice == string.Format(Localizer.Get("Reader.Evidence.NoPlace"), vm.CurrentPage), $"no place: '{vm.Notice}'");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("reader_typed_answer_in_the_wrong_language_offers_a_translation", (_, _) =>
        {
            var stub = new QuickReader { Answered = new ReaderAnswer("A stack keeps the newest item on top.", "模型这次没有用中文回答。", "zh", "local:x") };
            var vm = QuickReaderVm(stub);
            string? asked = null;
            vm.TranslateAnswer = (answer, to, model) =>
            {
                asked = answer + "|" + to + "|" + model;
                return Task.FromResult<AnswerTranslation?>(new AnswerTranslation("栈把最新的元素放在最上面。", "以上是模型翻译的。"));
            };
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.Question = "栈是什么？";
            vm.AskAsync().GetAwaiter().GetResult();
            var ex = vm.Exchanges.Single();
            Check(ex.ShowTranslate && ex.CanTranslate && ex.TranslateCommand is not null && ex.TranslateText == Localizer.Get("Assistant.Translate.ToChinese")
                  && ex.Notes.Contains("模型这次没有用中文回答。"), $"button {ex.ShowTranslate}, notes {string.Join("/", ex.Notes)}");
            Check(ex.Typed && ex.HasEvidenceLabel && ex.CanCompare && stub.EvidenceCalls == 0, "the label or 对照原文 is gone, or it was looked up by itself");
            ex.TranslateCommand!.Execute(null);
            PumpUntil(() => ex.Answer == "栈把最新的元素放在最上面。", "the translation");
            Pump();
            Check(asked == "A stack keeps the newest item on top.|zh|local:x" && ex.Notes.SequenceEqual(["以上是模型翻译的。"]), $"asked {asked}, notes {string.Join("/", ex.Notes)}");
            // S11: the same button goes back to the answer as it came, with its note, and to the translation again; one call
            asked = null;
            Check(ex.ShowTranslate && ex.TranslateText == Localizer.Get("Assistant.Translate.Original") && ex.TranslateTip == Localizer.Get("Reader.Translate.OriginalTip"),
                $"after the translation the button reads '{ex.TranslateText}'");
            ex.TranslateCommand!.Execute(null);
            Pump();
            Check(ex.Answer == "A stack keeps the newest item on top." && ex.Notes.Contains("模型这次没有用中文回答。") && ex.TranslateTip is null
                  && ex.TranslateText == Localizer.Get("Assistant.Translate.ToChinese"), $"看原文 gives '{ex.Answer}', notes {string.Join("/", ex.Notes)}");
            ex.TranslateCommand!.Execute(null);
            Pump();
            Check(ex.Answer == "栈把最新的元素放在最上面。" && ex.Notes.SequenceEqual(["以上是模型翻译的。"]) && asked is null, $"again: '{ex.Answer}', asked {asked}");
            stub.Answered = new ReaderAnswer("栈是后进先出的。");
            vm.Question = "再说一遍";
            vm.AskAsync().GetAwaiter().GetResult();
            Check(vm.Exchanges.Last() is { ShowTranslate: false, HasNotes: false }, "an answer in the right language offers a translation");
            vm.Close();
        });

        Test("reader_result_in_the_wrong_language_offers_a_translation", (_, _) =>
        {
            var stub = new QuickReader();
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "A stack keeps the newest item on top.", "",
                "The model did not answer in Chinese this time.", 60, 60, TranslateTo: "zh"));
            var vm = QuickReaderVm(stub);
            string? asked = null;
            vm.TranslateAnswer = (answer, to, _) =>
            {
                asked = answer + "|" + to;
                return Task.FromResult<AnswerTranslation?>(new AnswerTranslation("栈把最新的元素放在最上面。", "This is the model's translation."));
            };
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
            PumpUntil(() => run.IsCompleted);
            Pump();
            var ex = vm.Exchanges.Last();
            Check(ex.ShowTranslate && ex.CanTranslate && ex.TranslateText == Localizer.Get("Assistant.Translate.ToChinese")
                  && ex.Notes.Contains("The model did not answer in Chinese this time."), $"button {ex.ShowTranslate}, '{ex.TranslateText}'");
            var t = vm.TranslateAsync(ex);
            PumpUntil(() => t.IsCompleted);
            Pump();
            Check(asked == "A stack keeps the newest item on top.|zh" && ex.Answer == "栈把最新的元素放在最上面。" && ex.ShowTranslate && ex.ShowsTranslation
                  && ex.Notes.SequenceEqual(["This is the model's translation."]), $"after: '{ex.Answer}', notes {string.Join("/", ex.Notes)}");
            var plain = new QuickReader();
            var vm2 = QuickReaderVm(plain);
            vm2.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            var run2 = vm2.RunQuickAsync(vm2.QuickButtons.First(b => b.Id == ReaderActionIds.Explain));
            PumpUntil(() => run2.IsCompleted);
            Check(!vm2.Exchanges.Last().ShowTranslate, "a result in the right language offers a translation");
            vm.Close();
            vm2.Close();
        });
    }
}
