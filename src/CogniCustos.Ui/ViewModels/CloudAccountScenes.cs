using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-4: the states the picture tool draws ("accounts-…-zh" and "-en"), all with the sample's made-up accounts and files.</summary>
internal static class CloudAccountScenes
{
    public static void Show(ShellViewModel vm, string state)
    {
        if (state.EndsWith("-zh", StringComparison.Ordinal)) vm.SetLanguageCommand.Execute(Localizer.Chinese);
        if (vm.Source is not DemoShellDataSource demo) return;
        var accounts = vm.CloudAccounts;
        bool Is(string what) => state.StartsWith("accounts-" + what + "-", StringComparison.Ordinal);

        // a name of 60 characters, the longest the form takes, and an account whose key another computer sealed
        if (Is("list") || Is("panel") || Is("armed")) demo.AddMoreDemoAccounts();
        if (Is("none")) demo.ClearDemoAccounts();
        if (Is("oldkeys"))
        {
            demo.DemoOldKeyFiles.Add(@"C:\Example\CogniCustos\state\settings.broken-20261201-101010.json");
            demo.DemoOldKeyFiles.Add(@"D:\Example data of last term\CogniCustos\state\secrets.json");
            vm.OpenSettingsSection("Section.Privacy");
            return;
        }

        accounts.Refresh();
        if (Is("panel"))
        {
            accounts.SelectedChoice = accounts.Choices[3];
            vm.ToggleAssistantCommand.Execute(null);
            return;
        }

        vm.OpenSettingsSection("Section.Model");
        if (Is("armed")) accounts.Rows[1].RemoveCommand.Execute(null);
        if (Is("form")) accounts.Rows[0].EditCommand.Execute(null);
        if (Is("form")) accounts.FormUrl = "https://api.example.org/v1";
        vm.Settings.Model.RequestScrollToCloud();
    }
}
