using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 45, 1-4, step 3: the account list on Settings › 模型配置 (R3), the drop-down above the input box and the tick as one value
/// (R4), and the old files with a plain key on the privacy page (R7). Made-up accounts and paths only.
/// </summary>
internal static partial class Program
{
    /// <summary>Closes a window a test opened itself.</summary>
    private sealed class Closing(Window window) : IDisposable
    {
        public void Dispose()
        {
            window.Close();
            Pump();
        }
    }

    private static CloudAccountInfo Account(string id, string model, CloudAccountKey key = CloudAccountKey.Saved, bool current = false, string own = "") =>
        new(id, own.Length > 0 ? own : $"api{id}.example.edu", own, model, $"api{id}.example.edu", $"https://api{id}.example.edu/v1", key, current);

    private static (RecordingSource Source, ShellViewModel Shell, ShellWindow Window) WithAccounts(params CloudAccountInfo[] accounts)
    {
        var source = new RecordingSource { AccountList = [.. accounts], AccountsOn = accounts.Any(a => a.Current) };
        source.RolesAnswer.Add(Reasoning("ready", cloudOn: source.AccountsOn));
        var shell = new ShellViewModel(source);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        PumpUntil(() => shell.Settings.Model.Roles.HasRows && !shell.Settings.Model.Roles.IsChecking);
        return (source, shell, window);
    }

    private static T Named<T>(Visual root, string name, object? data = null) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.Name == name && (data is null || ReferenceEquals(c.DataContext, data)));

    private static Point s_pressedAt;

    private static void PressOn(TopLevel top, Control control, int times = 1)
    {
        control.BringIntoView();
        Pump();
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top) ?? default;
        // two buttons scrolled to the same place are pressed one after the other, not in one double click (which SecondPress would drop)
        if (Math.Abs(at.X - s_pressedAt.X) < 8 && Math.Abs(at.Y - s_pressedAt.Y) < 8) Thread.Sleep(700);
        s_pressedAt = at;
        for (var i = 0; i < times; i++)
        {
            top.MouseDown(at, MouseButton.Left);
            top.MouseUp(at, MouseButton.Left);
        }

        Pump();
    }

    /// <summary>R4: the store, the list, the drop-down, the tick and the badge say the same account (null: the model on this computer).</summary>
    private static void OneValue(ShellViewModel shell, string? id, string when)
    {
        var roles = shell.Settings.Model.Roles;
        PumpUntil(() => !roles.IsChecking);
        var accounts = shell.CloudAccounts;
        var row = roles.Rows.First(r => r.Role == "reasoning");
        Check(accounts.SelectedChoice?.Id == id, $"{when}: the drop-down says {accounts.SelectedChoice?.Text}");
        Check(row.CloudEnabled == id is not null, $"{when}: the tick says {row.CloudEnabled}");
        Check(accounts.Rows.All(r => r.InUse == (r.Id == id)), $"{when}: the list marks {string.Join(", ", accounts.Rows.Where(r => r.InUse).Select(r => r.Id))}");
        if (id is not null)
        {
            var model = accounts.Rows.Single(r => r.Id == id).Detail.Split(" · ")[0];
            Check(row.CloudDetail.Contains(model, StringComparison.Ordinal) && shell.ModelBadge.Contains(model, StringComparison.Ordinal) && shell.ModelIsCloud,
                $"{when}: the table reads '{row.CloudDetail}', the badge '{shell.ModelBadge}', not {model}");
        }
        else Check(!shell.ModelIsCloud, $"{when}: the badge still says '{shell.ModelBadge}'");

        // last, because this reads the store again: what is shown must not have needed it
        accounts.Refresh();
        Check(accounts.InUseId == id, $"{when}: the store asks {accounts.InUseId ?? "local"} first, not {id ?? "local"}");
    }

    private static void CloudAccountTests()
    {
        Test("cloud_accounts_list_shows_name_model_host_and_key_in_place_of_the_three_fields", (_, _) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(language);
                var longName = new string('W', CloudAccountsViewModel.NameLength);
                var (_, shell, window) = WithAccounts(Account("1", "made-up-1", current: true), Account("2", "made-up-2", CloudAccountKey.Unreadable),
                    Account("3", "made-up-3", CloudAccountKey.None, own: longName));
                using var closing = new Closing(window);
                shell.ApplyLanguage(language);
                window.Width = 884;
                shell.OpenSettingsSection("Section.Model");
                Pump();
                Check(!Named<StackPanel>(window, "ModelCloudFields").IsVisible, "the three fields are still there beside the list");
                var rows = shell.CloudAccounts.Rows;
                Check(rows[0].Name == "api1.example.edu" && rows[0].Detail == "made-up-1" && rows[2].Detail == "made-up-3 · api3.example.edu",
                    $"the rows read {rows[0].Name} / {rows[0].Detail} / {rows[2].Detail}");
                foreach (var (row, key) in rows.Zip(new[] { "Saved", "Unreadable", "None" }))
                    Check(row.KeyText.Contains(Localizer.Get("CloudAccounts.Key." + key), StringComparison.Ordinal), $"{language}: the key state reads '{row.KeyText}'");
                foreach (var row in rows)
                {
                    var use = Named<Button>(window, "AccountUse", row);
                    var edit = Named<Button>(window, "AccountEdit", row);
                    var remove = Named<Button>(window, "AccountRemove", row);
                    Check(use.IsVisible == !row.InUse && Named<Border>(window, "AccountInUse", row).IsVisible == row.InUse, "用这个 and 正在用 are not one or the other");
                    foreach (var button in new[] { use, edit, remove })
                        Check(AutomationProperties.GetName(button)?.Contains(row.Name, StringComparison.Ordinal) == true, $"{button.Name} does not say whose it is");
                    var card = window.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "CloudAccountRows");
                    var right = remove.TranslatePoint(new Point(remove.Bounds.Width, 0), card)!.Value.X;
                    Check(right <= card.Bounds.Width + 0.5, $"{language}: a row is wider than the page ({right:0} of {card.Bounds.Width:0})");
                }
            }
        });

        Test("cloud_accounts_tick_drop_down_and_list_are_one_value", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Model");
            var accounts = vm.CloudAccounts;
            var tick = vm.Settings.Model.Roles.Rows;
            PumpUntil(() => tick.Count > 0 && !vm.Settings.Model.Roles.IsChecking);
            OneValue(vm, "1", "at the start");
            accounts.SelectedChoice = accounts.Choices[0];
            OneValue(vm, null, "the model on this computer chosen in the panel");
            tick[0].CloudEnabled = true;
            OneValue(vm, "1", "the tick set");
            accounts.SelectedChoice = accounts.Choices[2];
            OneValue(vm, "2", "the second account chosen in the panel");
            tick[0].CloudEnabled = false;
            OneValue(vm, null, "the tick taken off");
            PressOn(w, Named<Button>(w, "AccountUse", accounts.Rows[0]));
            OneValue(vm, "1", "用这个 on the first");
            PressOn(w, Named<Button>(w, "AccountUse", accounts.Rows[1]));
            OneValue(vm, "2", "用这个 on the second");
            accounts.SelectedChoice = null;
            OneValue(vm, "2", "the box emptied while its list changes");
        });

        Test("cloud_accounts_a_late_answer_of_the_roles_table_does_not_undo_a_choice", (_, _) =>
        {
            var (source, shell, window) = WithAccounts(Account("1", "made-up-1", current: true), Account("2", "made-up-2"));
            using var closing = new Closing(window);
            var before = (IReadOnlyList<ModelRoleRow>)source.RolesAnswer.ToList();
            source.RolesGate = new TaskCompletionSource<IReadOnlyList<ModelRoleRow>>();
            var reading = shell.RefreshRolesAsync(false);
            shell.CloudAccounts.SelectedChoice = shell.CloudAccounts.Choices[0];
            Pump();
            OneValue(shell, null, "chosen while the table is being read");
            source.RolesGate.SetResult(before); // read before the choice: the tick on, another model
            PumpUntil(() => reading.IsCompleted);
            OneValue(shell, null, "after the late answer");
        });

        Test("cloud_accounts_an_account_that_cannot_be_opened_is_refused_in_all_three_places", (_, _) =>
        {
            var (_, shell, window) = WithAccounts(Account("1", "made-up-1", CloudAccountKey.Unreadable, current: true), Account("2", "made-up-2", CloudAccountKey.Unreadable));
            using var closing = new Closing(window);
            shell.OpenSettingsSection("Section.Model");
            var accounts = shell.CloudAccounts;
            Pump();
            OneValue(shell, null, "a key this computer cannot open");
            var notified = 0;
            accounts.PropertyChanged += (_, e) => notified += e.PropertyName == nameof(accounts.SelectedChoice) ? 1 : 0;
            accounts.SelectedChoice = accounts.Choices[2];
            Pump();
            Check(shell.Toast == RecordingSource.CannotOpen && notified > 0, $"the refused choice said '{shell.Toast}', told the box {notified} times");
            OneValue(shell, null, "after the refused choice");

            var row = shell.Settings.Model.Roles.Rows[0];
            row.CloudEnabled = true;
            PumpUntil(() => row.Detail.Contains(RecordingSource.CannotOpen, StringComparison.Ordinal));
            System.Threading.Thread.Sleep(50);
            Pump();
            Check(row.Detail.Contains(RecordingSource.CannotOpen, StringComparison.Ordinal), $"the refused tick says '{row.Detail}'");
            OneValue(shell, null, "after the refused tick");

            PressOn(window, Named<Button>(window, "AccountUse", accounts.Rows[1]));
            Check(accounts.IsFormOpen && accounts.FormMessage == RecordingSource.CannotOpen && Named<TextBox>(window, "AccountFormKey").IsFocused,
                "用这个 on it did not open its form at the key with the reason");
        });

        Test("cloud_accounts_remove_asks_once_and_a_double_click_removes_nothing", (_, _) =>
        {
            var (source, shell, window) = WithAccounts(Account("1", "made-up-1", current: true), Account("2", "made-up-2"));
            using var closing = new Closing(window);
            shell.OpenSettingsSection("Section.Model");
            Pump();
            var accounts = shell.CloudAccounts;
            var first = accounts.Rows[0];
            var button = Named<Button>(window, "AccountRemove", first);
            PressOn(window, button, times: 2);
            Check(first.Armed && source.AccountList!.Count == 2, "a double click must only ask");
            Check(Named<TextBlock>(window, "AccountRemoveWarn", first).IsEffectivelyVisible && button.Classes.Contains("danger"), "it does not say what is lost");
            button.Focus();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!first.Armed && shell.SettingsOpen, "Esc did not take the first press back");

            first.RemoveCommand.Execute(null);
            accounts.Rows[1].RemoveCommand.Execute(null);
            Check(!first.Armed && accounts.Rows[1].Armed, "two accounts wait for a second press at once");
            shell.OpenSettingsSection("Section.Privacy");
            shell.OpenSettingsSection("Section.Model");
            Pump();
            Check(!accounts.Rows[1].Armed && source.AccountList!.Count == 2, "leaving the page kept the first press");

            first.RemoveCommand.Execute(null);
            first.RemoveCommand.Execute(null);
            Pump();
            Check(source.AccountList!.Count == 1 && accounts.Message == "removed 1" && !accounts.OffersModels, $"the second press: '{accounts.Message}'");
            OneValue(shell, null, "the account in use removed");
            var line = shell.Settings.Model.Roles.Rows[0];
            Check(line.CloudDetail == Localizer.Get("CloudAccounts.NoneChosen") && !line.CloudConfigured, $"the table reads '{line.CloudDetail}'");

            source.NothingAnswers = true;
            accounts.Rows[0].RemoveCommand.Execute(null);
            accounts.Rows[0].RemoveCommand.Execute(null);
            Pump();
            Check(accounts.IsEmpty && Named<Button>(window, "CloudAccountsOpenModels").IsEffectivelyVisible, "with no model left there is no way to the settings");
            Check(line.CloudDetail == Localizer.Get("Settings.Roles.Cloud.None"), $"with no account the table reads '{line.CloudDetail}'");
            Check(Named<Button>(window, "CloudAccountAdd").Classes.Contains("filled"), "the empty list's one next step does not stand out");
        });

        Test("cloud_accounts_form_adds_with_enter_and_gives_up_with_esc", (_, _) =>
        {
            var (source, shell, window) = WithAccounts();
            using var closing = new Closing(window);
            shell.OpenSettingsSection("Section.Model");
            Pump();
            var accounts = shell.CloudAccounts;
            var add = Named<Button>(window, "CloudAccountAdd");
            PressOn(window, add);
            var name = Named<TextBox>(window, "AccountFormName");
            Check(accounts.IsFormOpen && name.IsFocused && !add.IsVisible, "添加账户 did not open the form with the caret in it");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Pump();
            Check(!accounts.IsFormOpen && shell.SettingsOpen && add.IsFocused, "Esc did not close the form and go back to the button");

            PressOn(window, add);
            accounts.FormUrl = "https://one.example.edu/v1";
            accounts.FormKey = "made-up-key-90";
            source.AccountRefusal = "refused for the test";
            name.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(accounts.IsFormOpen && accounts.FormMessage == "refused for the test" && accounts.FormKey == "made-up-key-90", "a refused save lost what was typed");
            Check(Named<TextBox>(window, "AccountFormKey").PasswordChar != default, "the key is readable while it is typed");

            // the other language: what was typed stays, the words change
            var before = accounts.FormTitle;
            shell.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(accounts.FormUrl == "https://one.example.edu/v1" && accounts.FormKey == "made-up-key-90" && accounts.FormTitle != before
                  && accounts.Choices[0].Text == "本机模型", $"after the language change: '{accounts.FormUrl}', '{accounts.FormTitle}', '{accounts.Choices[0].Text}'");

            source.AccountRefusal = null;
            accounts.FormModel = "made-up-1";
            name.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(!accounts.IsFormOpen && accounts.FormKey.Length == 0 && source.KeysSent.SequenceEqual(new[] { "made-up-key-90", "made-up-key-90" }),
                "Enter did not save, or the key stayed in the form");
            OneValue(shell, source.AccountList![0].Id, "the first account added");
        });

        Test("cloud_accounts_a_saved_key_is_never_shown_and_is_asked_for_again_at_a_new_address", (_, _) =>
        {
            var (source, shell, window) = WithAccounts(Account("1", "made-up-1", current: true), Account("2", "made-up-2", CloudAccountKey.None));
            using var closing = new Closing(window);
            shell.OpenSettingsSection("Section.Model");
            Pump();
            var accounts = shell.CloudAccounts;
            PressOn(window, Named<Button>(window, "AccountEdit", accounts.Rows[0]));
            Check(accounts.FormKey.Length == 0 && accounts.KeyHint == Localizer.Get("CloudAccounts.Form.KeyKept") && !accounts.KeyNoteWarn, "a saved key: " + accounts.KeyHint);
            accounts.FormUrl = "https://api1.example.edu/v2";
            Check(!accounts.KeyNoteWarn, "another path on the same server asked for the key");
            accounts.FormUrl = "https://other.example.edu/v1";
            Check(accounts.KeyNoteWarn && accounts.KeyNote == Localizer.Get("CloudAccounts.Form.KeyMoved"), "a new address did not say the key is needed again");
            accounts.SaveCommand.Execute(null);
            Check(source.KeysSent.Single() is { Length: > 0 } dots && dots.All(c => c == '•'), "the untouched key was not sent as 'the saved one'");
            accounts.Rows[1].EditCommand.Execute(null);
            accounts.SaveCommand.Execute(null);
            Check(source.KeysSent[^1].Length == 0, "an account without a key was sent as having one");
            Pump();
            Check(Named<Button>(window, "AccountEdit", accounts.Rows[1]).IsFocused, "after saving, focus is not back on the account's button");
        });

        Test("cloud_accounts_a_test_of_a_closed_form_is_dropped", (_, _) =>
        {
            var (source, shell, window) = WithAccounts(Account("1", "made-up-1", current: true), Account("2", "made-up-2"));
            using var closing = new Closing(window);
            var accounts = shell.CloudAccounts;
            source.AccountTest = new TaskCompletionSource<CloudTestResult>();
            accounts.Rows[1].EditCommand.Execute(null);
            accounts.TestCommand.Execute(null);
            PumpUntil(() => source.TestedAccounts.Count == 1);
            Check(source.TestedAccounts[0] == "2" && !accounts.TestCommand.CanExecute(null), "the test is not the edited account's, or can be pressed twice");
            accounts.CloseFormCommand.Execute(null);
            accounts.Rows[0].EditCommand.Execute(null);
            source.AccountTest.SetResult(new CloudTestResult(true, "ok", 12));
            System.Threading.Thread.Sleep(50);
            Pump();
            Check(!accounts.HasTestStatus && accounts.TestCommand.CanExecute(null), $"the other account's form shows '{accounts.TestStatus}'");
            accounts.TestCommand.Execute(null);
            PumpUntil(() => accounts.HasTestStatus);
            Check(accounts.TestStatus.Contains("12 ms", StringComparison.Ordinal), $"the test reads '{accounts.TestStatus}'");
        });

        Test("cloud_accounts_ten_are_the_most", (_, _) =>
        {
            var (_, shell, window) = WithAccounts([.. Enumerable.Range(1, 10).Select(n => Account(n.ToString(System.Globalization.CultureInfo.InvariantCulture), "made-up-" + n, current: n == 1))]);
            using var closing = new Closing(window);
            shell.OpenSettingsSection("Section.Model");
            Pump();
            Check(!Named<Button>(window, "CloudAccountAdd").IsVisible && Named<TextBlock>(window, "CloudAccountsFull").IsEffectivelyVisible
                  && shell.CloudAccounts.FullText.Contains("10", StringComparison.Ordinal), "a full list does not say so");
        });

        Test("cloud_accounts_drop_down_is_above_the_input_and_only_with_accounts", (_, _) =>
        {
            var (_, empty, none) = WithAccounts();
            using (new Closing(none))
            {
                empty.ToggleAssistantCommand.Execute(null);
                Pump();
                Check(!none.GetVisualDescendants().OfType<CloudAccountPicker>().Single().IsVisible, "the drop-down shows without an account");
            }

            var longName = new string('W', CloudAccountsViewModel.NameLength);
            var (source, shell, window) = WithAccounts(Account("1", "made-up-1", current: true, own: longName), Account("2", "made-up-2"));
            using var closing = new Closing(window);
            shell.ToggleAssistantCommand.Execute(null);
            Pump();
            var box = Named<ComboBox>(window, "CloudAccountPickerBox");
            var panel = Named<Border>(window, "AssistantPanel");
            var at = box.TranslatePoint(default, panel)!.Value;
            Check(box.IsEffectivelyVisible && at.X >= 0 && at.X + box.Bounds.Width <= panel.Bounds.Width, $"the box does not fit the panel: {at.X:0}+{box.Bounds.Width:0} of {panel.Bounds.Width:0}");
            Check(ToolTip.GetTip(box) is string { Length: > 0 } && AutomationProperties.GetName(box) == Localizer.Get("CloudAccounts.Picker"), "the box has no tooltip or name");

            // a scroll that ends on the closed box changes nothing; the keyboard does
            box.Focus();
            var middle = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), window)!.Value;
            window.MouseMove(middle);
            window.MouseWheel(middle, new Vector(0, -1));
            Pump();
            OneValue(shell, "1", "the wheel over the box");
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Pump();
            OneValue(shell, "2", "the arrow key in the box");
            Check(ReferenceEquals(box.SelectedItem, shell.CloudAccounts.SelectedChoice), "the box shows another line than the value");

            // removed while it is shown
            source.AccountList!.RemoveAt(1);
            shell.CloudAccounts.Refresh();
            Pump();
            Check((box.SelectedItem as CloudAccountChoice)?.Id is null && source.UsedAccounts.Count == 1, "a list that changed chose something by itself");
        });

        Test("old_key_files_are_listed_and_deleted_with_the_second_press", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            using var closing = new Closing(window);
            shell.OpenSettingsSection("Section.Privacy");
            Pump();
            var old = shell.OldKeyFiles;
            Check(!Named<Border>(window, "OldKeyFiles").IsVisible, "the notice shows with nothing to delete");
            shell.OpenSettingsSection("Section.Model");
            source.OldKeys.AddRange([@"C:\Example\state\secrets.json", @"D:\Example\state\settings.broken-20261201-101010.json"]);
            shell.OpenSettingsSection("Section.Privacy");
            PumpUntil(() => old.HasFiles);
            Check(old.Text == "2 old files contain keys that are not encrypted." && old.Files[0] is { Name: "secrets.json", Folder: @"C:\Example\state" }, old.Text);
            shell.SetLanguageCommand.Execute(Localizer.Chinese);
            Check(old.Text == "这 2 个旧文件里有没加密的密钥。", old.Text);

            var button = Named<Button>(window, "OldKeyDelete");
            PressOn(window, button, times: 2);
            Check(old.Armed && source.OldKeys.Count == 2 && button.Classes.Contains("danger"), "a double click must only ask");
            button.Focus();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!old.Armed && shell.SettingsOpen, "Esc did not take the first press back");
            old.DeleteCommand.Execute(null);
            shell.OpenSettingsSection("Section.Model");
            shell.OpenSettingsSection("Section.Privacy");
            Check(!old.Armed, "leaving the page kept the first press");

            // the list changed between the presses: ask again
            old.DeleteCommand.Execute(null);
            source.OldKeys.Add(@"E:\Example\state\secrets.json");
            var reading = old.ReadAsync();
            PumpUntil(() => reading.IsCompleted && old.Files.Count == 3);
            Check(!old.Armed && source.OldKeys.Count == 3, "the first press was for another list");

            source.OldKeysHeld.Add(@"E:\Example\state\secrets.json");
            old.DeleteCommand.Execute(null);
            old.DeleteCommand.Execute(null);
            PumpUntil(() => old.HasMessage);
            Check(source.OldKeys.Count == 1 && old.Files.Count == 1 && old.Message.Contains("已删掉 2 个", StringComparison.Ordinal) && old.Message.Contains("还有 1 个", StringComparison.Ordinal),
                $"one file held: '{old.Message}', {old.Files.Count} left");
            source.OldKeysHeld.Clear();
            old.DeleteCommand.Execute(null);
            old.DeleteCommand.Execute(null);
            PumpUntil(() => old.HasMessage && !old.HasFiles);
            Check(old.Message == "已删掉 1 个文件。" && !Named<Button>(window, "OldKeyDelete").IsEffectivelyVisible, $"all gone: '{old.Message}'");
            shell.OpenSettingsSection("Section.Model");
            Check(!old.IsShown, "the notice stayed after the last file");
        });
    }
}

internal sealed partial class RecordingSource
{
    public const string CannotOpen = "this computer cannot open the key";

    /// <summary>Design 45, 1-4: the accounts this source keeps; null: none, as before (the three fields).</summary>
    public List<CloudAccountInfo>? AccountList { get; set; }

    public bool AccountsOn { get; set; }

    public string? AccountRefusal { get; set; }

    public bool NothingAnswers { get; set; }

    public List<string> KeysSent { get; } = [];

    public List<string?> UsedAccounts { get; } = [];

    public List<string?> TestedAccounts { get; } = [];

    public TaskCompletionSource<CloudTestResult>? AccountTest { get; set; }

    /// <summary>When set, a read of the roles table waits on it.</summary>
    public TaskCompletionSource<IReadOnlyList<ModelRoleRow>>? RolesGate { get; set; }

    public List<string> OldKeys { get; } = [];

    public List<string> OldKeysHeld { get; } = [];

    private CloudAccountInfo? CurrentAccount => AccountList?.FirstOrDefault(a => a.Current);

    public CloudAccountsInfo? CloudAccounts() =>
        AccountList is null ? null : new CloudAccountsInfo(AccountList.ToList(), AccountsOn && CurrentAccount is { Key: not CloudAccountKey.Unreadable }, 10);

    public string? SetCloudEnabled(bool enabled)
    {
        if (enabled && CurrentAccount is { Key: CloudAccountKey.Unreadable }) return CannotOpen;
        AccountsOn = enabled;
        return null;
    }

    public CloudAccountResult UseCloudAccount(string? id)
    {
        UsedAccounts.Add(id);
        if (id is not null && AccountList!.Single(a => a.Id == id).Key == CloudAccountKey.Unreadable) return new CloudAccountResult(false, CannotOpen);
        AccountsOn = id is not null;
        if (id is not null) AccountList = AccountList!.Select(a => a with { Current = a.Id == id }).ToList();
        return new CloudAccountResult(true, string.Empty);
    }

    public CloudAccountResult AddCloudAccount(string name, string model, string url, string apiKey)
    {
        KeysSent.Add(apiKey);
        if (AccountRefusal is not null) return new CloudAccountResult(false, AccountRefusal);
        var host = new Uri(url).Host;
        AccountList!.Add(new CloudAccountInfo("new", name.Length > 0 ? name : host, name, model, host, url, CloudAccountKey.Saved, AccountList.Count == 0));
        if (AccountList.Count == 1) AccountsOn = true;
        return new CloudAccountResult(true, "added");
    }

    public CloudAccountResult ChangeCloudAccount(string id, string name, string model, string url, string apiKey)
    {
        KeysSent.Add(apiKey);
        return new CloudAccountResult(true, "changed");
    }

    public CloudAccountResult RemoveCloudAccount(string id)
    {
        AccountList!.RemoveAll(a => a.Id == id);
        return new CloudAccountResult(true, "removed " + id, NothingAnswers);
    }

    public Task<CloudTestResult> TestCloudAccountAsync(string? id, string model, string url, string apiKey)
    {
        TestedAccounts.Add(id);
        return AccountTest!.Task;
    }

    public Task<IReadOnlyList<string>> OldKeyFilesAsync() => Task.FromResult<IReadOnlyList<string>>(OldKeys.ToList());

    public Task<(int Deleted, int Left)> DeleteOldKeyFilesAsync(IReadOnlyList<string> listed) =>
        Task.FromResult((OldKeys.RemoveAll(f => listed.Contains(f) && !OldKeysHeld.Contains(f)), OldKeysHeld.Count));
}
