using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 05 (8.2): the line under an answer, the help panel's guide, the guide's names matching the interface,
/// and the AI notes' route lines and two-press clearing.
/// </summary>
internal static partial class Program
{
    private static void RouteTests()
    {
        Test("answer_line_says_kind_who_and_what", (_, _) =>
        {
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("ok", [])
                {
                    Stamp = new AnswerStamp("ollama", "qwen2.5:3b", false),
                    Route = new AnswerRoute("planner", "proposals", 1, Basis: "change-request"),
                },
            };
            var shell = new ShellViewModel(source);
            shell.AskSuggestionCommand.Execute("周五下午三点小组讨论");
            PumpUntil(() => shell.Chat.Any(m => m.IsAssistant && !m.IsPending));
            var answer = shell.Chat.Last(m => m.IsAssistant);
            var expected = Localizer.Get("Assistant.Route.Kind.planner") + " · "
                           + string.Format(Localizer.Get("Settings.Roles.Engine.ollama"), "qwen2.5:3b") + " · "
                           + string.Format(Localizer.Get("Assistant.Route.Did.proposals"), 1);
            Check(answer.Stamp == expected, $"the line reads '{answer.Stamp}'");
            Check(answer.StampTip.Contains(string.Format(Localizer.Get("Assistant.Route.Tip.Rule"), Localizer.Get("Assistant.Route.Basis.change-request"))),
                $"the tip does not say how it was sorted: {answer.StampTip}");

            // without a route the line is the stamp alone; a route without a stamp (no answer) shows nothing
            source.NextReply = new AssistantReply("hi", []) { Stamp = new AnswerStamp("ollama", "qwen2.5:3b", false) };
            shell.AskSuggestionCommand.Execute("hello");
            PumpUntil(() => shell.Chat.Count(m => m.IsAssistant && !m.IsPending) == 2);
            Check(shell.Chat.Last(m => m.IsAssistant).Stamp == string.Format(Localizer.Get("Settings.Roles.Engine.ollama"), "qwen2.5:3b"),
                "an answer without a route lost its stamp");

            // the language switch rewords the line
            Localizer.SetLanguage(Localizer.Chinese);
            shell.RefreshText();
            Check(answer.Stamp.StartsWith("安排与任务 · ", StringComparison.Ordinal), $"the line did not follow the language: {answer.Stamp}");
            Localizer.SetLanguage(Localizer.English);
        });

        // design 41: the program's answer about the student's mail says so under it, with how many were listed, in both languages
        Test("mail_answer_line_says_mail_and_how_many_in_both_languages", (_, _) =>
        {
            var route = new AnswerRoute("mail", "mail", 3, Basis: "mail-rule");
            var stamp = new AnswerStamp("program", string.Empty, false);
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var line = RouteText.Line(route, stamp);
                var expected = Localizer.Get("Assistant.Route.Kind.mail") + " · " + Localizer.Get("Assistant.Stamp.Program") + " · "
                               + string.Format(Localizer.Get("Assistant.Route.Did.mail"), 3);
                Console.WriteLine($"      {language}: {line} | {RouteText.Basis(route)}");
                Check(line == expected && !line.Contains('!'), $"the line reads '{line}'");
                Check(RouteText.Basis(route).Contains(Localizer.Get("Assistant.Route.Basis.mail-rule")), $"the basis reads '{RouteText.Basis(route)}'");
                var one = RouteText.Line(route with { Count = 1 }, stamp);   // 12-24: "1 emails listed"
                Check(one.EndsWith(language == Localizer.English ? " · 1 email listed" : " · 列了 1 封邮件", StringComparison.Ordinal), $"with one mail the line reads '{one}'");
            }

            Localizer.SetLanguage(Localizer.English);
        });

        // 12-17 (line C, design 56's window run): the built-in 1.5B's answer to "提醒怎么关掉" said "!Assistant.Route.Did.guide-page!"
        // under it: the ways the program gives a guide topic as written had no words in the language files (since ba52a90)
        Test("guide_answer_lines_have_words_for_every_way_a_topic_is_given", (_, _) =>
        {
            var stamp = new AnswerStamp("program", string.Empty, false);
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                foreach (var (did, words) in new[] { ("guide-verbatim", "guide-verbatim"), ("guide-page", "guide-page"), ("guide-names", "guide-names"), ("guide-none", "guide-none"), ("guide-line", "guide-page"), ("guide-unsaid", "guide-none") })
                {
                    var line = RouteText.Line(new AnswerRoute("how-to", did, 1), stamp);
                    Console.WriteLine($"      {language} {did}: {line}");
                    Check(!line.Contains('!') && line.EndsWith(" · " + Localizer.Get("Assistant.Route.Did." + words), StringComparison.Ordinal),
                        $"the line reads '{line}'");
                }
            }

            Localizer.SetLanguage(Localizer.English);
        });

        Test("help_panel_lists_the_guide_and_opens_a_topic", (vm, w) =>
        {
            vm.ToggleHelpCommand.Execute(null);
            Pump();
            var panel = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "HelpPanel");
            Check(panel.IsEffectivelyVisible, "the help panel did not open");
            Check(vm.Help.IsList && vm.Help.Topics.Count == 3, $"the demo guide's topics are not listed ({vm.Help.Topics.Count})");
            var buttons = panel.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.CommandParameter is string).ToList();
            Check(buttons.Count == 3 && buttons.All(b => b.Bounds.Height >= 36), "the topic buttons are missing or under 36 high");
            buttons[0].Command!.Execute(buttons[0].CommandParameter);
            Pump();
            Check(vm.Help.IsTopic && vm.Help.TopicTitle == Localizer.Get("Demo.Guide.T1.Title"), "the topic did not open");
            var back = panel.GetVisualDescendants().OfType<Button>().First(b => b.Name == "HelpBack");
            Check(back.IsEffectivelyVisible && back.Bounds.Height >= 36, "the way back to the list is missing");
            back.Command!.Execute(null);
            Pump();
            Check(vm.Help.IsList, "「All topics」 did not go back to the list");
            vm.Help.Open("no-such-topic");
            Pump();
            Check(vm.Help.IsList && vm.Help.ShowGone, "a topic that cannot be opened did not say so on the list");
        });

        Test("help_panel_without_a_guide_shows_the_page_notes", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.ToggleHelpCommand.Execute(null);
                Pump();
                var panel = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "HelpPanel");
                var texts = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty).ToList();
                Check(shell.Help.IsFallback, "a source with no guide did not fall back");
                foreach (var key in new[] { "Help.Guide.Missing", "Help.Today", "Help.Calendar", "Help.Study", "Help.Inbox", "Help.Sandbox", "Help.Privacy", "Help.Keys" })
                    Check(texts.Contains(Localizer.Get(key)), $"the fallback misses {key}");
            }
            finally
            {
                window.Close();
            }
        });

        Test("guide_names_buttons_as_the_interface_does", (_, _) =>
        {
            var root = AppContext.BaseDirectory;
            var dir = new DirectoryInfo(root);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CogniCustos.slnx"))) dir = dir.Parent;
            Check(dir is not null, "the repository root was not found");
            var guide = Path.Combine(dir!.FullName, "docs", "user-guide");
            var resources = Path.Combine(dir.FullName, "src", "CogniCustos.Ui", "Resources");
            HashSet<string> Values(string file) => Regex.Matches(File.ReadAllText(Path.Combine(resources, file)), "<x:String x:Key=\"[^\"]+\">([^<]*)</x:String>")
                .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value))
                .SelectMany(v => Regex.Match(v, "^([^：:{]+)(?:：|: )") is { Success: true } lead ? new[] { v, lead.Groups[1].Value } : [v, v.Replace("{0}", "…")]) // the words a line starts with ("依据：…"), a button with a number in it ("做 … 张卡")
                .ToHashSet(StringComparer.Ordinal);
            var zh = Values("Lang.zh.axaml");
            var en = Values("Lang.en.axaml");
            var zhFiles = Directory.GetFiles(Path.Combine(guide, "zh"), "*.md").Select(Path.GetFileName).Order().ToList();
            var enFiles = Directory.GetFiles(Path.Combine(guide, "en"), "*.md").Select(Path.GetFileName).Order().ToList();
            Check(zhFiles.Count >= 9 && zhFiles.SequenceEqual(enFiles), "the two languages do not hold the same topics");
            var wrong = new List<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(guide, "zh"), "*.md"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "「([^」]+)」"))
                    if (!zh.Contains(m.Groups[1].Value)) wrong.Add($"{Path.GetFileName(file)}: 「{m.Groups[1].Value}」");
            foreach (var file in Directory.GetFiles(Path.Combine(guide, "en"), "*.md"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\*\*([^*]+)\*\*"))
                    if (!en.Contains(m.Groups[1].Value)) wrong.Add($"{Path.GetFileName(file)}: **{m.Groups[1].Value}**");
            // 5-4 R4: the README put beside a copied data folder names the same buttons
            var move = File.ReadAllText(Path.Combine(dir.FullName, "src", "CogniCustos.Core", "DataMove.cs"));
            var readMe = move[move.IndexOf("public static string ReadMe(", StringComparison.Ordinal)..];
            readMe = readMe[..readMe.IndexOf("\"\"\",", StringComparison.Ordinal)];
            var named = Regex.Matches(readMe, "「([^」]+)」").Select(m => m.Groups[1].Value).ToList();
            Check(named.Count >= 5, "the README of a copied folder was not found");
            wrong.AddRange(named.Where(n => !zh.Contains(n)).Select(n => $"DataMove.ReadMe: 「{n}」"));
            Check(wrong.Count == 0, "names not in the language files: " + string.Join(" | ", wrong));
        });

        Test("ai_notes_show_the_route_and_clear_needs_two_presses", (vm, w) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var sandbox = vm.Sandbox;
            Check(sandbox.Requests.Count == 2 && sandbox.Requests.All(r => r.HasRoute), "the demo records do not carry their route");
            Check(sandbox.Requests.Any(r => r.RouteLine.StartsWith(Localizer.Get("Assistant.Route.Kind.planner"), StringComparison.Ordinal)
                                             && r.BasisLine.Contains(Localizer.Get("Assistant.Route.Basis.change-request"))),
                "a record's route or basis line is missing");
            Check(sandbox.CountText == string.Format(Localizer.Get("Sandbox.Requests.Count"), 2, 2), $"the count reads '{sandbox.CountText}'");
            var clear = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SandboxClear");
            Check(clear.IsEffectivelyVisible && clear.IsEnabled, "「Clear records」 is not there");
            sandbox.ClearCommand.Execute(null);
            Pump();
            Check(sandbox.ClearArmed && sandbox.Requests.Count == 2 && sandbox.ClearLabel == Localizer.Get("Sandbox.Clear.Armed"),
                "one press must only arm the button");
            Check(sandbox.ClearWarn == string.Format(Localizer.Get("Sandbox.Clear.Warn"), 2), "the warning does not name how many");
            sandbox.CancelClearCommand.Execute(null);
            Check(!sandbox.ClearArmed, "「Cancel」 did not disarm");
            sandbox.ClearCommand.Execute(null);
            sandbox.ClearCommand.Execute(null);
            Pump();
            Check(sandbox.Requests.Count == 0 && sandbox.NoRequests, "the second press did not clear");
            Check(sandbox.CountText == string.Format(Localizer.Get("Sandbox.Cleared"), 2), $"after clearing: '{sandbox.CountText}'");
            Check(!sandbox.CanClear, "with nothing left the button must not be pressable");
        });
        Test("consent_for_a_model_flag_offers_send_or_not_only", (vm, w) =>
        {
            var prompt = new OutboundPrompt("https://api.example-cloud.com/v1", [], "full text", "full text",
                Kind: "model", Category: "password", Model: "ollama:qwen2.5:3b", Focus: "我的取款密码是六个八");
            var answer = vm.Outbound.AskAsync(prompt);
            Pump();
            var buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name is "OutboundCancel" or "OutboundOriginal" or "OutboundRedacted").ToList();
            var visible = buttons.Where(b => b.IsEffectivelyVisible).ToList();
            Check(vm.Outbound.TitleText == Localizer.Get("Privacy.Model.Title"), "the title is not the local model's");
            Check(vm.Outbound.Summary.Contains("qwen2.5:3b") && vm.Outbound.Summary.Contains(Localizer.Get("Privacy.Cat.password")),
                $"the summary must name the model and the category: {vm.Outbound.Summary}");
            Check(visible.Count == 2 && visible.Count(b => b.Classes.Contains("filled")) == 1
                  && visible.Single(b => b.Classes.Contains("filled")).Name == "OutboundCancel", "a model flag must offer two buttons with 「Don't send」 filled");
            var focus = w.GetVisualDescendants().OfType<StackPanel>().First(s => s.Name == "OutboundFocus");
            Check(focus.IsEffectivelyVisible && vm.Outbound.FocusText == "我的取款密码是六个八", "what was typed is not quoted");
            vm.Outbound.CancelCommand.Execute(null);
            Check(answer.IsCompleted && answer.Result == OutboundAnswer.Cancel, "「Don't send」 did not answer");
        });

        Test("consent_when_the_model_check_did_not_run_says_why", (vm, w) =>
        {
            var answer = vm.Outbound.AskAsync(new OutboundPrompt("https://api.example-cloud.com/v1", [], "t", "t",
                Kind: "unscreened", Model: "ollama:qwen2.5:3b", Why: "timeout", Focus: "解释一下 SDLC", Seconds: 8));
            Pump();
            Check(vm.Outbound.TitleText == Localizer.Get("Privacy.Unscreened.Title"), "the title is not the rules-only one");
            Check(vm.Outbound.Summary == string.Format(Localizer.Get("Privacy.Unscreened.timeout"), "api.example-cloud.com", "qwen2.5:3b", 8, 0),
                $"the reason is not said: {vm.Outbound.Summary}");
            var original = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "OutboundOriginal");
            Check(original.Content as string == Localizer.Get("Privacy.Send") && original.Classes.Contains("filled"), "「Send」 must be the filled button");
            vm.Outbound.SendOriginalCommand.Execute(null);
            Check(answer.Result == OutboundAnswer.SendOriginal, "「Send」 did not answer");
        });

        Test("privacy_switch_shows_its_states_and_reaches_the_store", (_, _) =>
        {
            var written = new List<bool>();
            var privacy = new PrivacyViewModel();
            // the store answers with what was last written, as a real one would after the save
            privacy.AttachModelCheck(() => Task.FromResult(written.Count == 0 ? OutboundCheckInfo.Unsupported
                : new OutboundCheckInfo(true, written[^1], true, "ollama:qwen2.5:3b", true, true, 400)), on => { written.Add(on); return null; });
            Check(!privacy.ShowModelCheck, "an unsupported source must hide the switch");
            privacy.ApplyModelCheck(new OutboundCheckInfo(true, true, false, "ollama:qwen2.5:3b", true, true, 400));
            Check(privacy.ModelCheckOn && privacy.ModelCheckState == string.Format(Localizer.Get("Privacy.ModelCheck.On"), "qwen2.5:3b", 400), privacy.ModelCheckState);
            privacy.ApplyModelCheck(new OutboundCheckInfo(true, true, false, "ollama:qwen2.5:3b", false, false, 400));
            Check(privacy.ModelCheckState == Localizer.Get("Privacy.ModelCheck.OnNoModel") + " " + Localizer.Get("Privacy.ModelCheck.NoCloud"), privacy.ModelCheckState);
            privacy.ApplyModelCheck(new OutboundCheckInfo(true, false, false, null, false, true, 400));
            Check(privacy.ModelCheckState == Localizer.Get("Privacy.ModelCheck.AutoOff"), privacy.ModelCheckState);
            privacy.ModelCheckOn = true;
            Check(written.SequenceEqual(new[] { true }) && privacy.ModelCheckOn, "a click did not reach the store");
            var refusing = new PrivacyViewModel();
            refusing.AttachModelCheck(() => Task.FromResult(OutboundCheckInfo.Unsupported), _ => "disk full");
            refusing.ApplyModelCheck(new OutboundCheckInfo(true, true, true, "ollama:qwen2.5:3b", true, true, 400));
            refusing.ModelCheckOn = false;
            Check(refusing.ModelCheckOn && refusing.Message == "disk full", "a failed save must leave the tick as it was and say why");
        });

        Test("outbound_record_says_what_the_model_check_did", (_, _) =>
        {
            var clean = new OutboundLogItem(new OutboundLogRow(DateTime.Now, "sent", "https://api.example.com", 538, [], "model-clean", 1800));
            Check(clean.Detail == string.Format(Localizer.Get("Privacy.Log.With"), string.Format(Localizer.Get("Privacy.Log.Clean"), 538),
                string.Format(Localizer.Get("Privacy.Log.Check.model-clean"), "1.8")), clean.Detail);
            var flagged = new OutboundLogItem(new OutboundLogRow(DateTime.Now, "refused-by-user", "https://api.example.com", 20, ["local-model: password"], "model-flagged", 900));
            Check(flagged.Detail.Contains(string.Format(Localizer.Get("Privacy.Log.Check.model-flagged"), Localizer.Get("Privacy.Cat.password")))
                  && !flagged.Detail.Contains("local-model"), flagged.Detail);
            var unscreened = new OutboundLogItem(new OutboundLogRow(DateTime.Now, "sent-unscreened", "https://api.example.com", 20, [], "model-timeout", 8000));
            Check(unscreened.Decision == Localizer.Get("Privacy.Decision.sent-unscreened") && unscreened.WasSentAfterCheck
                  && unscreened.Detail.Contains(Localizer.Get("Privacy.Log.Check.model-timeout")), unscreened.Detail);
        });

        // design 22, section 5 (C10): every basis Core can give, frame-* included, has words in both languages (a missing key shows as
        // "!key!" in the answer's tip and on the AI notes page), and an intent the local model read names that model, not "by rule"
        Test("every_route_basis_has_words_and_says_who_sorted_it", (_, _) =>
        {
            var bases = new SortedSet<string>(StringComparer.Ordinal);
            var acts = new List<string>();
            foreach (var path in Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "CogniCustos.Core"), "*.cs", SearchOption.AllDirectories))
            {
                if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                var text = File.ReadAllText(path);
                // new RouteDecision(RequestRoute.Chat, "question", ...), the target-typed new(RequestRoute.HowTo, "guide-pick", ...) and
                // Made(RequestRoute.HowTo, "frame-ask", ...), a ternary giving two
                foreach (Match m in Regex.Matches(text, @"(?:new RouteDecision|new|Made)\(RequestRoute\.\w+,\s*([^,]+),"))
                    foreach (Match lit in Regex.Matches(m.Groups[1].Value, "\"([a-z0-9-]+)\""))
                        bases.Add(lit.Groups[1].Value);
                foreach (Match m in Regex.Matches(text, "new RouteTrace\\(\"[a-z-]+\",\\s*\"([a-z0-9-]+)\""))
                    bases.Add(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(text, "undecided with \\{ Basis = \"([a-z0-9-]+)\""))
                    bases.Add(m.Groups[1].Value);
                // the frame flow's own answers, Program(message, reply, "frame-c1", ...); "frame-" + an act stands for every act of the frame
                foreach (Match m in Regex.Matches(text, "\"(frame-[a-z0-9-]*[a-z0-9])\"(?!\\s*\\+)"))
                    bases.Add(m.Groups[1].Value);
                if (Path.GetFileName(path) == "IntentFrame.cs" && Regex.Match(text, @"Acts = \[([^\]]+)\]") is { Success: true } a)
                    acts.AddRange(Regex.Matches(a.Groups[1].Value, "\"([a-z]+)\"").Select(x => x.Groups[1].Value));
            }
            foreach (var act in acts) bases.Add("frame-" + act);

            string[] known = ["slash", "plan-request", "howto-app", "howto-guide", "change-request", "question", "statement-with-time", "small-talk",
                "model", "undecided", "picture", "picture-only", "frame-ask", "frame-chat", "frame-change", "frame-add", "frame-supply", "frame-pick",
                "frame-cancel", "frame-light", "frame-failed", "frame-c1", "frame-c1-one", "frame-day", "guide-pick", "text-back"];
            Check(acts.Count >= 7 && known.All(bases.Contains), "the scan of Core missed bases: " + string.Join(", ", known.Where(k => !bases.Contains(k))));

            var was = Localizer.Current;
            var failing = new List<string>();
            try
            {
                foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(lang);
                    var rule = Localizer.Get("Assistant.Route.Tip.Rule");
                    var byRule = rule[..rule.IndexOf("{0}", StringComparison.Ordinal)];
                    foreach (var basis in bases)
                    {
                        if (basis is not ("model" or "undecided") && Localizer.Get("Assistant.Route.Basis." + basis).Contains('!'))
                            failing.Add($"{lang}: no words for {basis}");
                        var tip = RouteText.Basis(new AnswerRoute("planner", "", Basis: basis, ClassifierModel: "ollama:qwen2.5:3b"));
                        if (tip.Contains('!')) failing.Add($"{lang}: {basis} -> '{tip}'");
                        var readByModel = basis is "guide-pick" or "text-back" || basis.StartsWith("frame-", StringComparison.Ordinal) && basis is not ("frame-light" or "frame-failed" or "frame-day");
                        if (readByModel && (!tip.Contains("qwen2.5:3b") || tip.StartsWith(byRule, StringComparison.Ordinal)))
                            failing.Add($"{lang}: {basis} must name the model that read it: '{tip}'");
                        if (basis is "frame-light" or "frame-failed" or "frame-day" && !tip.StartsWith(byRule, StringComparison.Ordinal))
                            failing.Add($"{lang}: {basis} was sorted by rule: '{tip}'");
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(was);
            }

            Check(failing.Count == 0, string.Join(" | ", failing));
        });
    }
}
