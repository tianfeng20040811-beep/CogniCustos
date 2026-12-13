using Avalonia.Controls;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 24, 3.3: line B's buttons in the role their action has (danger outline, soft main action).</summary>
internal static partial class Program
{
    private static void ButtonRoleTests()
    {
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
    }
}
