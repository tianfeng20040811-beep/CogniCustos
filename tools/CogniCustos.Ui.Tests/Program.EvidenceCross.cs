using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 43, section 7 item 4: the third kind of source line, the count in three parts, and a map's short nodes.</summary>
internal static partial class Program
{
    private const string PageSentence = "Questionnaires reach many users at low cost, but the response rate is often below 40 percent.";

    /// <summary>Four points in Chinese over a page in another language: a source, a possible sentence, none, and one more possible.</summary>
    private static ReaderEvidenceResult Crossed(IReadOnlyList<string> points) => new(
        points.Select((p, i) => new ReaderEvidencePoint(i + 1, p, (i % 4) switch
        {
            0 => ReaderEvidenceStates.Found,
            2 => ReaderEvidenceStates.NotFound,
            _ => ReaderEvidenceStates.Possible,
        }, i % 4 == 2 ? "" : i % 4 == 1 ? PageSentence : "Interviews work best with open questions.")).ToList(),
        ReaderEvidenceOutcomes.Checked, 0, false);

    private const string CrossAnswer = "- 问卷的回收率常常不到 40%。\n- 问卷能用很低的成本问到很多人。\n- 观察法是看用户平时怎么干活。\n- 访谈前要先准备好开放的问题。";

    private static ReaderExchange RunReader(ReaderViewModel vm, string actionId)
    {
        vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
        var run = vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == actionId));
        PumpUntil(() => run.IsCompleted);
        var ex = vm.Exchanges.Last();
        PumpUntil(() => !ex.IsLooking);
        Pump();
        return ex;
    }

    private static void EvidenceCrossTests()
    {
        Test("evidence_cross_draws_a_source_a_possible_sentence_and_none_in_their_own_colours", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var stub = new QuickReader { Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(Crossed(points)) };
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, CrossAnswer, "", "", 60, 60));
                var shell = new ShellViewModel(new RecordingSource { ReaderOverride = stub });
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                try
                {
                    shell.Reader.OpenPreview("stub.pdf");
                    Pump();
                    var ex = RunReader(shell.Reader, ReaderActionIds.Explain);
                    var rows = ex.EvidenceRows.ToList();
                    // the third point is in the other language with no sentence: no row says so (12-24), the label counts it
                    Check(rows.Count == 3 && rows[0].IsFound && rows[1].IsPossible && !rows[1].IsMissing && rows[2] is { IsPossible: true, Index: 4 }, $"{lang}: {rows.Count} rows");
                    var possible = string.Format(Localizer.Get("Reader.Evidence.Possible"), PageSentence[..80] + "…");
                    Check(rows[1].Line == possible && ex.EvidenceLabel.Contains(string.Format(Localizer.Get("Reader.Evidence.CrossCount"), 1), StringComparison.Ordinal), $"{lang}: '{rows[1].Line}' / '{ex.EvidenceLabel}'");
                    // the sentence is cut in the line, so the hover has it whole, then says why it is only possible
                    Check(rows[1].Tip == PageSentence + "\n" + Localizer.Get("Reader.Evidence.PossibleTip") && rows[2].Tip == Localizer.Get("Reader.Evidence.PossibleTip")
                          && rows[0].Tip == "Interviews work best with open questions.", $"{lang}: hover '{rows[1].Tip}'");

                    var list = window.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "ReaderEvidenceRows" && c.IsEffectivelyVisible);
                    var links = list.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ReaderEvidenceJump" && b.IsEffectivelyVisible).ToList();
                    Check(links.Count == 3, $"{lang}: {links.Count} lines can be clicked, not the source and the two possible ones");
                    Color Colour(Button b) => ((ISolidColorBrush)b.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.Length > 0).Foreground!).Color;
                    Color Theme(string key) => ((ISolidColorBrush)window.FindResource(window.ActualThemeVariant, key)!).Color;
                    Check(Colour(links[0]) == Theme("Accent") && Colour(links[1]) == Theme("Text3") && Colour(links[2]) == Theme("Text3") && Theme("Accent") != Theme("Text3"),
                        $"{lang}: colours {Colour(links[0])} / {Colour(links[1])}");
                    links[1].Command!.Execute(null);
                    Check(shell.Reader.Notice == string.Format(Localizer.Get("Reader.Evidence.NoPlace"), ex.Page), $"{lang}: a possible line does not go to the page: '{shell.Reader.Notice}'");
                }
                finally { window.Close(); Pump(); }
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("evidence_cross_counts_in_three_parts_in_order_and_leaves_zeros_out", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                string Part(string key, params object[] with) => string.Format(Localizer.Get("Reader.Evidence." + key), with);
                Check(EvidenceLanguage.CountNote(2, 3) == " " + Part("PossibleCount", 3) + " " + Part("CrossCount", 2), $"{lang}: '{EvidenceLanguage.CountNote(2, 3)}'");
                Check(EvidenceLanguage.CountNote(0, 3) == " " + Part("PossibleCount", 3) && EvidenceLanguage.CountNote(2) == " " + Part("CrossCount", 2)
                      && EvidenceLanguage.CountNote(0).Length == 0, $"{lang}: a zero is written out");
                var stub = new QuickReader { Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(Crossed(points)) };
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, CrossAnswer, "", "", 60, 60));
                var vm = QuickReaderVm(stub);
                var ex = RunReader(vm, ReaderActionIds.Explain);
                // one source of one that could be counted; two possible; one not compared
                Check(ex.EvidenceLabel == Part("Checked", 1, 1, ex.Page) + " " + Part("PossibleCount", 2) + " " + Part("CrossCount", 1), $"{lang}: '{ex.EvidenceLabel}'");
                // copied out: the possible sentence goes too, in full and called possible
                var text = ReaderExport.Txt(ex, new DateTime(2026, 12, 23));
                Check(text.Contains(Part("Possible", PageSentence), StringComparison.Ordinal), $"{lang}: not in the text copy");
                var word = ReaderDocx.Blocks(ex, true, new DateTime(2026, 12, 23)).Where(b => b.Kind == DocxKind.Evidence).Select(b => b.Text).ToList();
                Check(word.SequenceEqual(ex.EvidenceRows.Where(r => r.HasSentence).Select(r => r.Line)) && word.Count == 3, $"{lang}: in Word {string.Join(" | ", word)}");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("evidence_cross_with_nothing_to_count_says_so_and_never_zero_of_zero_on_the_answer_a_flow_and_a_node_card", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                string Part(string key, params object[] with) => string.Format(Localizer.Get("Reader." + key), with);
                Check(EvidenceLanguage.Counted(0, 2, 1, 3, 4) == Part("Evidence.NoneCounted", 4, 2, 3), $"{lang}: '{EvidenceLanguage.Counted(0, 2, 1, 3, 4)}'");
                Check(EvidenceLanguage.Counted(1, 2, 1, 4, 4) == Part("Evidence.Checked", 1, 1, 4) + EvidenceLanguage.CountNote(1, 2), $"{lang}: one that counts '{EvidenceLanguage.Counted(1, 2, 1, 4, 4)}'");
                Check(EvidenceLanguage.Counted(0, 0, 0, 3, 4) == Part("Evidence.Checked", 0, 3, 4), $"{lang}: none found in the page's own language '{EvidenceLanguage.Counted(0, 0, 0, 3, 4)}'");
                Check(EvidenceLanguage.Counted(0, 2, 1, 3, 4, flow: true) == Part("Flow.NoneCounted", Localizer.Get("Reader.Flow.NotChecked"), 4, 2, 3)
                      && EvidenceLanguage.Counted(2, 0, 1, 3, 4, flow: true) == Part("Flow.Checked", Localizer.Get("Reader.Flow.NotChecked"), 2, 2, 4) + EvidenceLanguage.CountNote(1), $"{lang}: a flow");
                // no possible sentence either: one line for the lot, on the answer and on a flow, and no row under the points
                Check(EvidenceLanguage.Counted(0, 0, 3, 3, 4) == Part("Evidence.Cross", 4)
                      && EvidenceLanguage.Counted(0, 0, 3, 3, 4, flow: true) == Part("Flow.Cross", Localizer.Get("Reader.Flow.NotChecked"), 4), $"{lang}: none '{EvidenceLanguage.Counted(0, 0, 3, 3, 4)}'");
                var none = new QuickReader
                {
                    Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(new ReaderEvidenceResult(
                        points.Select((p, i) => new ReaderEvidencePoint(i + 1, p, ReaderEvidenceStates.NotFound, "")).ToList(), ReaderEvidenceOutcomes.Checked, 0, false)),
                };
                none.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, CrossAnswer, "", "", 60, 60));
                var quiet = QuickReaderVm(none);
                var bare = RunReader(quiet, ReaderActionIds.Explain);
                Check(bare.EvidenceLabel == Part("Evidence.Cross", bare.Page) && !bare.HasEvidenceRows, $"{lang}: '{bare.EvidenceLabel}', {bare.EvidenceRows.Count} rows");
                quiet.Close();
                var stub = new QuickReader
                {
                    Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(new ReaderEvidenceResult(
                        points.Select((p, i) => new ReaderEvidencePoint(i + 1, p, i == 0 ? ReaderEvidenceStates.Possible : ReaderEvidenceStates.NotFound, i == 0 ? PageSentence : "")).ToList(),
                        ReaderEvidenceOutcomes.Checked, 0, false)),
                };
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, CrossAnswer, "", "", 60, 60));
                var vm = QuickReaderVm(stub);
                var ex = RunReader(vm, ReaderActionIds.Explain);
                Check(ex.EvidenceLabel == Part("Evidence.NoneCounted", ex.Page, 1, ex.Evidence!.Points.Count) && !ex.EvidenceLabel.Contains("0/0"), $"{lang}: label '{ex.EvidenceLabel}'");
                vm.Close();
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("evidence_cross_names_no_language_so_a_malay_page_is_not_called_english", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader
            {
                Selected = "Soal selidik boleh sampai kepada ramai pengguna dengan kos yang rendah.",
                Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(Crossed(points)),
            };
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, CrossAnswer, "", "", 60, 60));
            var vm = QuickReaderVm(stub);
            var ex = RunReader(vm, ReaderActionIds.Explain);
            var said = string.Join("\n", ex.EvidenceRows.Select(r => r.Line + r.Tip).Append(ex.EvidenceLabel).Append(ex.EvidenceTip));
            Check(!said.Contains("英文", StringComparison.Ordinal) && !said.Contains("中文", StringComparison.Ordinal), $"names a language: {said}");
            vm.Close();
            Localizer.SetLanguage(Localizer.English);
        });

        Test("evidence_cross_marks_a_maps_short_nodes_only_when_they_are_on_the_page", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var asked = new List<string>();
                var stub = new QuickReader
                {
                    // on the page; not on it; cannot be looked for
                    Terms = nodes => { asked.AddRange(nodes); return nodes.Select(n => n.Contains("use case", StringComparison.Ordinal) ? "use cases" : n == "参与者" ? "" : null).ToList(); },
                };
                stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "- 需求\n  - 用例（use case）\n    - 参与者\n    - 图\n  - 原型法", "", "", 60, 60));
                var shell = new ShellViewModel(new RecordingSource { ReaderOverride = stub });
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                try
                {
                    shell.Reader.OpenPreview("stub.pdf");
                    Pump();
                    var ex = RunReader(shell.Reader, ReaderActionIds.MindMap);
                    Check(asked.SequenceEqual(["用例（use case）", "原型法", "参与者"]), $"{lang}: looked for {string.Join(" | ", asked)}"); // the second level first; one character is not looked for
                    Check(stub.EvidenceCalls == 0, $"{lang}: the model was asked about short terms");
                    var marked = ex.OutlineRows.Where(r => r.HasHere).ToList();
                    Check(marked.Count == 1 && marked[0].Text == "用例（use case）" && marked[0].Here == string.Format(Localizer.Get("Reader.Evidence.TermHere"), "use cases"),
                        $"{lang}: marked {string.Join(" | ", marked.Select(r => r.Text + " " + r.Here))}");
                    Check(ex.EvidenceLabel == string.Format(Localizer.Get("Reader.Evidence.TermsOnly"), 1, 2) && !ex.CanCompare, $"{lang}: '{ex.EvidenceLabel}', compare {ex.CanCompare}");
                    var drawn = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name is "ReaderTermHere" or "ReaderTermHereLeaf" && t.IsEffectivelyVisible).ToList();
                    Check(drawn.Count == 1 && drawn[0].Text == marked[0].Here, $"{lang}: {drawn.Count} lines drawn");

                    // the other language: the lines and the label follow
                    var other = lang == Localizer.Chinese ? Localizer.English : Localizer.Chinese;
                    shell.SetLanguageCommand.Execute(other);
                    Pump();
                    Check(ex.OutlineRows.Single(r => r.HasHere).Here == string.Format(Localizer.Get("Reader.Evidence.TermHere"), "use cases")
                          && ex.EvidenceLabel == string.Format(Localizer.Get("Reader.Evidence.TermsOnly"), 1, 2), $"to {other}: '{ex.EvidenceLabel}'");
                }
                finally { window.Close(); Pump(); }
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("evidence_cross_a_map_on_a_page_without_text_keeps_the_usual_label", (_, _) =>
        {
            var stub = new QuickReader(); // TermsOnPage gives nothing for any node, as on a page with no text
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, "- 需求\n  - 访谈\n  - 问卷", "", "", 60, 60));
            var vm = QuickReaderVm(stub);
            var ex = RunReader(vm, ReaderActionIds.MindMap);
            Check(!ex.TermsOnly && ex.EvidenceLabel == Localizer.Get("Reader.Evidence.NotChecked") && ex.OutlineRows.All(r => !r.HasHere), $"'{ex.EvidenceLabel}'");
            vm.Close();
        });

        Test("evidence_cross_follows_the_language_of_the_interface", (_, _) =>
        {
            var stub = new QuickReader { Evidence = (points, _) => Task.FromResult<ReaderEvidenceResult?>(Crossed(points)) };
            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Ok, CrossAnswer, "", "", 60, 60));
            var shell = new ShellViewModel(new RecordingSource { ReaderOverride = stub });
            shell.SetLanguageCommand.Execute(Localizer.Chinese);
            shell.Reader.OpenPreview("stub.pdf");
            var ex = RunReader(shell.Reader, ReaderActionIds.Explain);
            Check(ex.EvidenceRows[1].Line.StartsWith("可能是这一句", StringComparison.Ordinal), $"'{ex.EvidenceRows[1].Line}'");
            shell.SetLanguageCommand.Execute(Localizer.English);
            Pump();
            Check(ex.EvidenceRows[1].Line.StartsWith("Possibly this sentence", StringComparison.Ordinal) && ex.EvidenceRows[1].JumpCommand.CanExecute(null)
                  && ex.EvidenceLabel.Contains("only a possible sentence was found", StringComparison.Ordinal), $"after the switch '{ex.EvidenceRows[1].Line}', '{ex.EvidenceLabel}'");
        });
    }
}
