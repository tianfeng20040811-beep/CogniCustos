using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>What the walk through the course version's window found on 12-24 (278fde5) in the pages themselves: W3, W4 and W5.</summary>
internal static partial class Program
{
    private static void WalkTests()
    {
        Test("walk_formulas_are_read_as_characters_and_what_is_no_formula_stays", (_, _) =>
        {
            (string Raw, string Shown)[] cases =
            [
                (@"\[ \begin{pmatrix} 1 & 2 \\ 3 & 4 \end{pmatrix} \]", "(1  2)\n(3  4)"),
                (@"设矩阵 \( A = \begin{bmatrix} 1 & 2 \\ 3 & 4 \end{bmatrix} \)，则", "设矩阵 A =\n[1  2]\n[3  4]，则"),
                (@"\[ \text{det}(A) = 1 \times 4 - 2 \times 3 = -2 \]", "det(A) = 1 × 4 - 2 × 3 = -2"), (@"\text{det}(A) 等于 -2", "det(A) 等于 -2"),
                (@"$\frac{1}{2}$ 和 $\frac{a+b}{c}$", "1/2 和 (a+b)/c"), (@"$$x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}$$", "x = (-b ± √(b² - 4ac))/(2a)"), (@"\(\sqrt{2}\) 和 \(\sqrt[3]{x}\)", "√2 和 ∛x"),
                (@"$x^2 + y_1 \leq 10$", "x² + y₁ ≤ 10"), (@"$a^{-1}$，$A^T$，$2^{n+1}$，$e^{i\pi}$", "a⁻¹，Aᵀ，2ⁿ⁺¹，e^(iπ)"), (@"\[ \begin{vmatrix} a & b \ c & d \end{vmatrix} \]", "|a  b|\n|c  d|"), (@"$x_{max}$", "x_max"), (@"$x_i$ 和 $2$ 个", "xᵢ 和 2 个"), (@"$A \rightarrow B$", "A → B"), (@"$x \in \mathbb{R}, x \neq 0$", "x ∈ ℝ, x ≠ 0"),
                (@"\(\sum_{i=1}^{n} i\)", "∑ᵢ₌₁ⁿ i"), (@"\(\int_0^1 x\,dx\)", "∫₀¹ x dx"), (@"\(\lim_{x \to 0} \frac{\sin x}{x} = 1\)", "lim(x → 0) (sin x)/x = 1"), (@"$\alpha + \beta = \theta$", "α + β = θ"), (@"$90^\circ$", "90°"),
                (@"$\left( \frac{a}{b} \right)^2$", "(a/b)²"), (@"$f(x) = \begin{cases} x & x > 0 \\ 0 & x \le 0 \end{cases}$", "f(x) =\nx, x > 0\n0, x ≤ 0"), (@"面积是 \pi r^2。", "面积是 πr²。"), (@"所以 3 \times 4 = 12", "所以 3 × 4 = 12"),
                (@"$\{1, 2\} \cup \{3\}$", "{1, 2} ∪ {3}"), (@"$50\%$", "50%"),
                // not known: as it was written
                (@"\(\foo{x} + 1\)", @"\foo{x} + 1"),
                // no formula at all
                ("一本 $5，两本 $10", "一本 $5，两本 $10"), ("It costs $5 and $10 more", "It costs $5 and $10 more"), (@"C:\text\frac.txt", @"C:\text\frac.txt"), (@"D:\new\times\a_b.txt", @"D:\new\times\a_b.txt"), ("a_b and 2*3 and x^2", "a_b and 2*3 and x^2"),
                ("```\nprint(\"\\\\frac{1}{2}\")\n$x^2$\n```", "```\nprint(\"\\\\frac{1}{2}\")\n$x^2$\n```"), (@"写成 `\frac{a}{b}`", @"写成 `\frac{a}{b}`"), ("", ""),
            ];
            var wrong = cases.Where(c => MathText.Plain(c.Raw) != c.Shown).Select(c => $"{c.Raw.Replace("\n", "/")} -> '{MathText.Plain(c.Raw).Replace("\n", "/")}', not '{c.Shown.Replace("\n", "/")}'").ToList();
            Check(wrong.Count == 0, string.Join(" || ", wrong));
        });

        Test("walk_a_formula_in_an_answer_is_shown_and_copied_readable_and_kept_as_written", (_, _) =>
        {
            const string answer = "行列式：\n\\[ \\begin{pmatrix} 1 & 2 \\\\ 3 & 4 \\end{pmatrix} \\]\n**结果**：\\( \\text{det}(A) = 1 \\times 4 - 2 \\times 3 = -2 \\)";
            const string shown = "行列式：\n(1  2)\n(3  4)\n结果：det(A) = 1 × 4 - 2 × 3 = -2";
            var (shell, window) = OpenChat(new RecordingSource { NextReply = new AssistantReply(answer, []) });
            try
            {
                AskAndWait(shell, "行列式怎么算");
                Pump();
                var block = window.GetVisualDescendants().OfType<SelectableTextBlock>().Last(t => t.Name == "AnswerText" && t.IsEffectivelyVisible);
                SaveShot(window, "walk_formula");
                Check(Shown(block) == shown, "shown as: " + Shown(block));
                block.SelectAll();
                Check(block.SelectedText.Replace("\r\n", "\n") == shown, "copied as: " + block.SelectedText);
                Check(shell.Chat.Last().Text == answer, "the stored answer was changed");
            }
            finally { window.Close(); }
        });

        Test("walk_a_change_card_does_not_say_that_the_place_is_missing", (_, _) =>
        {
            CardItem Row(string? was) => new("修改日程：组会（地点：图书馆二楼）") { Ref = "p1", Heading = "修改日程：组会（地点：图书馆二楼）", EventTime = "12月27日 周日 15:00–16:00", Was = was };
            Check(!new InboxEntry([Row("12月26日 周六 15:00–16:00")]).PlaceMissing, "the change card says it has no place");
            Check(new InboxEntry([Row(null)]).PlaceMissing, "a new entry without a place no longer says so");
        });

        Test("walk_a_long_place_on_a_card_goes_on_in_the_next_line_and_never_under_the_buttons", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    var english = language == Localizer.English;
                    var source = new RecordingSource();
                    source.ExtraRows.AddRange([
                        ChatRow("w1", english ? "Group discussion" : "小组讨论", english ? "Saturday, 26 December 16:30–18:00" : "12月26日 周六 16:30–18:00", english ? "Library discussion room 2" : "图书馆二楼第二讨论室"),
                        ChatRow("w2", english ? "Project meeting" : "项目会议", english ? "Sunday, 27 December 10:00–11:00" : "12月27日 周日 10:00–11:00",
                            english ? "Seminar room 3 on the third floor of the School of Computer Sciences, behind the main library" : "计算机科学学院三楼第三研讨室，总图书馆后面那栋楼，从侧门进去右手边第二间"),
                    ]);
                    foreach (var (width, open) in new[] { (1280, false), (1280, true), (1040, false), (1040, true), (1600, false) })
                    {
                        var shell = new ShellViewModel(source);
                        shell.SetLanguageCommand.Execute(language);
                        var window = new ShellWindow(shell) { Width = width, Height = 900 };
                        window.Show();
                        Pump();
                        if (shell.AssistantOpen != open) shell.ToggleAssistantCommand.Execute(null);
                        Pump();
                        try
                        {
                            foreach (var page in new[] { NavPage.Today, NavPage.Inbox })
                            {
                                shell.Navigate(page);
                                Pump();
                                var at = $"{language} {page} {width} {(open ? "open" : "closed")}";
                                if (width != 1040) SaveShot(window, $"walk_place_{language}_{page}_{width}_{(open ? "open" : "closed")}");
                                var places = Shown<TextBlock>(window, "CardPlace");
                                Check(places.Count > 0, at + ": no card shows its place");
                                Rect In(Control c) => new(c.TranslatePoint(default, window)!.Value, c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), window)!.Value);   // a wide window draws the page larger
                                // the page's own: in a narrow window the assistant panel lies over the page, its buttons too
                                var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("mini") && b.IsEffectivelyVisible
                                    && !b.GetVisualAncestors().OfType<Border>().Any(p => p.Name == "AssistantPanel")).ToList();
                                foreach (var place in places)
                                {
                                    var card = place.GetVisualAncestors().OfType<ContentPresenter>().First(p => p.DataContext is InboxEntry && p.Parent is Panel or ItemsControl);
                                    var strip = In(place.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("factStrip")));
                                    var hit = buttons.FirstOrDefault(b => In(b).Intersects(strip));
                                    Check(hit is null, $"{at}: '{place.Text}' lies under '{hit?.Content}': {strip} and {(hit is null ? default : In(hit))}");
                                    Check(In(place).Right <= strip.Right + 0.5 && strip.Right <= In(card).Right + 0.5, $"{at}: '{place.Text}' is cut: {In(place).Right:0}, strip {strip.Right:0}, card {In(card).Right:0}");
                                }
                            }
                        }
                        finally { window.Close(); Pump(); }
                    }
                }
            }
            finally { Localizer.SetLanguage(Localizer.Chinese); }
        });

        Test("walk_the_buttons_of_an_allowed_web_page_lie_beside_each_other", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                    foreach (var width in new[] { 1434, 1280, 884 })
                    {
                        var source = new RecordingSource();
                        source.Pages.Add("https://news.example.edu/notices/2026/december/student-affairs");
                        var shell = new ShellViewModel(source);
                        shell.SetLanguageCommand.Execute(language);
                        var window = new ShellWindow(shell) { Width = width, Height = 720 };
                        window.Show();
                        shell.OpenSettingsSection("Section.WebsiteBrowsing");
                        Pump();
                        shell.Settings.WebBrowsing.Sources[0].AllowCommand.Execute(null);
                        Pump();
                        try
                        {
                            SaveShot(window, $"walk_web_{language}_{width}");
                            var row = Shown<WrapPanel>(window, "WebCookieRow").Single();
                            var things = ((Grid)row.Parent!).GetVisualDescendants().OfType<Control>().Where(c => c is Button or TextBox or TextBlock { TemplatedParent: null } && c.IsEffectivelyVisible && !c.GetVisualAncestors().Any(a => a is Button or TextBox)).ToList();
                            Rect In(Control c) => new(c.TranslatePoint(default, window)!.Value, c.TranslatePoint(new Point(c.Bounds.Width, c.Bounds.Height), window)!.Value);
                            Check(things.OfType<Button>().Count() == 5, $"{language} {width}: {things.OfType<Button>().Count()} buttons");
                            for (var i = 0; i < things.Count; i++)
                                for (var j = i + 1; j < things.Count; j++)
                                    Check(In(things[i]).Intersect(In(things[j])) is not { Width: > 1, Height: > 1 }, $"{language} {width}: '{(things[i] as Button)?.Content ?? things[i]}' {In(things[i])} and '{(things[j] as Button)?.Content ?? things[j]}' {In(things[j])} lie on each other");
                            Check(things.All(t => In(t).Right <= In((Control)row.Parent!).Right + 0.5), $"{language} {width}: something runs out of the row");
                        }
                        finally { window.Close(); Pump(); }
                    }
            }
            finally { Localizer.SetLanguage(Localizer.Chinese); }
        });

        Test("walk_a_narrow_month_says_what_waits_to_be_confirmed", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                    foreach (var width in new[] { 1280, 1040 })
                    {
                        var source = new RecordingSource();
                        var day = DateTime.Today.AddDays(DateTime.Today.Day > 20 ? -3 : 3);   // in the month shown, whatever today is
                        CalendarItemView Waits(string id, DateTime on, string title) => new("waiting:" + id, CalendarItemView.Entry, on, TimeSpan.FromHours(15), TimeSpan.FromHours(17), title, Waiting: true, ProposalId: id);
                        source.Items.AddRange([Waits("p1", day, "Group meeting"), Timed(1, day.AddDays(1), 9, 10, "Lab"), Waits("p2", day.AddDays(1), "Yoga"), Timed(2, day.AddDays(2), 9, 10, "Talk"),
                            Timed(3, DateTime.Today.AddDays(2), 15, 16, "Review") with { Clashes = [new ClashInfo("Study group", "15:00–17:00", true)] }, Waits("p3", DateTime.Today.AddDays(2), "Study group"), Waits("p4", DateTime.Today.AddDays(2), "Film night")]);
                        var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
                        shell.SetLanguageCommand.Execute(language);
                        var window = new ShellWindow(shell) { Width = width, Height = 720 };
                        window.Show();
                        shell.Navigate(NavPage.Calendar);
                        Pump();
                        if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
                        Pump();
                        try
                        {
                            SaveShot(window, $"walk_narrow_{language}_{width}");
                            var marks = Shown<TextBlock>(window, "DayWaiting");
                            Check(string.Join("|", marks.Select(m => m.Text).Order()) == "○ 1|○ 1|○ 2", $"{language} {width}: '{string.Join("|", marks.Select(m => m.Text))}'");
                            var words = string.Format(Localizer.Get("Calendar.Day.Waiting"), 1);
                            Check(CellOf(shell, day) is { HasEntries: false, WaitingCount: 1 } only && only.WaitingTip?.StartsWith(words + Environment.NewLine, StringComparison.Ordinal) == true && only.WaitingTip.Contains("Group meeting")
                                  && CellOf(shell, day.AddDays(1)) is { EntryCount: 1, WaitingCount: 1 } && CellOf(shell, day.AddDays(2)) is { EntryCount: 1, HasWaiting: false }, $"{language} {width}: the counts of the days are wrong");
                            var clash = Shown<TextBlock>(window, "DayNarrowMark");
                            Check(clash.Count == 1, $"{language} {width}: {clash.Count} days say that something overlaps");
                            foreach (var text in marks.Concat(clash).Concat(Shown<TextBlock>(window, "DayCount")))
                            {
                                var cell = text.GetVisualAncestors().OfType<Button>().First(b => b.Classes.Contains("dayCell"));
                                var at = text.TranslatePoint(new Point(text.Bounds.Width, text.Bounds.Height), cell)!.Value;
                                Check(text.TextLayout.TextLines.Count == 1 && text.TextLayout.Width <= text.Bounds.Width + 0.5 && text.TextLayout.Height <= text.Bounds.Height + 0.5, $"{language} {width}: '{text.Text}' is not whole on one line in {text.Bounds.Width:0}×{text.Bounds.Height:0}");
                                Check(at.X <= cell.Bounds.Width && at.Y <= cell.Bounds.Height, $"{language} {width}: '{text.Text}' is cut: {at.X:0} of {cell.Bounds.Width:0}, {at.Y:0} of {cell.Bounds.Height:0}");
                            }

                            // the wide month draws the chip and not the words
                            shell.ToggleAssistantCommand.Execute(null);
                            Pump();
                            if (width == 1280) Check(Shown<TextBlock>(window, "DayWaiting").Count == 0 && Shown<Border>(window, null).Count(b => b.Classes.Contains("dayChip") && b.Classes.Contains("waiting")) is 3 or 4, $"{language}: the wide month says it twice");
                        }
                        finally { window.Close(); Pump(); }
                    }
            }
            finally { Localizer.SetLanguage(Localizer.Chinese); }
        });
    }
}
