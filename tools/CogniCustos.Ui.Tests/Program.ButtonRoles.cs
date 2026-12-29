using System.Xml.Linq;
using Avalonia.Controls;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 24, 3.3: line B's buttons in the role their action has (danger outline, soft main action).</summary>
internal static partial class Program
{
    private static void ButtonRoleTests()
    {
        ThemeTests(); // design 49, 5-1: Program.Themes.cs
        // design 49, 5-5 R2: a picture alone says nothing to a screen reader, nor to someone who does not know it
        Test("button_roles_icon_only_buttons_have_a_tip_and_a_name", (_, _) =>
        {
            var views = Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Ui/Views/ShellView.axaml"))!;
            string[] buttons = ["Button", "ToggleButton", "RepeatButton", "RadioButton"];
            string[] words = ["TextBlock", "SelectableTextBlock", "AccessText", "ContentControl", "ContentPresenter", "ItemsControl"];
            bool IsGlyph(XElement e) => e.Name.LocalName is "Path" or "PathIcon" or "Image"
                || (e.Name.LocalName == "TextBlock" && ((string?)e.Attribute("Classes") ?? "").Split(' ').Contains("glyph"));
            var seen = 0;
            var bare = new List<string>();
            foreach (var file in Directory.EnumerateFiles(views, "*.axaml"))
                foreach (var button in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants().Where(e => buttons.Contains(e.Name.LocalName)))
                {
                    var inside = button.Descendants().ToList();
                    if (button.Attribute("Content") is not null || !inside.Any(IsGlyph)) continue;
                    if (inside.Any(e => words.Contains(e.Name.LocalName) && !IsGlyph(e))) continue;
                    seen++;
                    var missing = new[] { "ToolTip.Tip", "AutomationProperties.Name" }
                        .Where(k => button.Attribute(k) is null && button.Elements().All(e => e.Name.LocalName != k)).ToList();
                    if (missing.Count > 0) bare.Add($"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)button).LineNumber} {string.Join(" and ", missing)}");
                }

            Check(seen > 50, $"only {seen} icon-only buttons were found");
            Check(bare.Count == 0, "without a tip or a name: " + string.Join(", ", bare));
        });

        Test("button_roles_follow_design_24_section_3_3", (_, _) =>
        {
            var views = new Dictionary<string, Control>
            {
                ["Settings"] = new SettingsPage(),
                ["Plan"] = new StudyPlanPage(),
                ["Calendar"] = new CalendarPage(),
                ["Reader"] = new ReaderPage(),
                ["Shell"] = new ShellView(),
            };
            var wanted = new (string View, string Name, string[] Has, string[] Not)[]
            {
                ("Settings", "PortalClear", ["dangerOutline"], ["textLink"]),
                ("Settings", "PortalBinPurgeAll", ["dangerOutline"], ["textLink"]),
                ("Calendar", "CalendarPairedDelete", ["dangerOutline"], ["mini"]),
                ("Calendar", "AskAiEntry", ["mini", "soft"], []),
                ("Shell", "StripAdd", ["mini", "soft"], []),
                ("Shell", "KnowledgeAsk", ["mini", "soft"], ["textLink"]),
                ("Shell", "SearchAsk", ["mini", "soft"], ["link"]),
                ("Reader", "ReaderOpenFile", ["mini", "soft"], ["filled"]),
            };
            foreach (var (view, name, has, not) in wanted)
            {
                var button = views[view].FindControl<Button>(name);
                Check(button is not null, $"{name} not found");
                Check(has.All(button!.Classes.Contains) && !not.Any(button.Classes.Contains), $"{name} has classes '{string.Join(' ', button.Classes)}'");
            }

            // the plan's discard: an outline before the first press, the red second step after it
            var vm = new CogniCustos.Ui.ViewModels.ShellViewModel(new CogniCustos.Ui.ViewModels.DemoShellDataSource());
            var plan = views["Plan"];
            plan.DataContext = vm;
            var discard = plan.FindControl<Button>("PlanDiscard")!;
            Check(discard.Classes.Contains("dangerOutline") && !discard.Classes.Contains("danger"), $"discard before: '{string.Join(' ', discard.Classes)}'");
            if (vm.StudyPlan.DiscardCommand.CanExecute(null))
            {
                vm.StudyPlan.DiscardCommand.Execute(null);
                Pump();
                if (vm.StudyPlan.DiscardArmed)
                    Check(discard.Classes.Contains("mini") && discard.Classes.Contains("danger") && !discard.Classes.Contains("dangerOutline"),
                        $"discard armed: '{string.Join(' ', discard.Classes)}'");
            }
        });
        InterfaceTests(); ReaderInterfaceTests(); // 12-24: Program.Interface.cs
    }
}
