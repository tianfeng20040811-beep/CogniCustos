using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>12-19 (pending line 1565): the copy from before an upgrade on 存储与数据, and in 清除读到的原文. Made-up sizes only.</summary>
internal static partial class Program
{
    /// <summary>With CC_STAGE4_SHOTS set to a folder, what the window shows now is saved there, to be looked at (design 53).</summary>
    private static void Stage4Shot(ShellWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("CC_STAGE4_SHOTS") is not { Length: > 0 } dir) return;
        Pump();
        using var frame = window.CaptureRenderedFrame();
        Directory.CreateDirectory(dir);
        frame?.Save(Path.Combine(dir, name + ".png"));
    }

    private static void UpgradeCopyTests()
    {
        static (ShellViewModel Shell, ShellWindow Window, DemoShellDataSource Source) CopyShell(int daysLeft)
        {
            var source = new DemoShellDataSource { UpgradeCopy = (12_582_912, new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), daysLeft) };
            var shell = new ShellViewModel(source);
            shell.SetLanguageCommand.Execute(Localizer.Chinese);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            return (shell, window, source);
        }

        Test("storage_the_copy_from_before_an_upgrade_is_listed_with_its_days_and_goes_with_two_presses_in_both_languages", (_, _) =>
        {
            var (shell, window, source) = CopyShell(12);
            try
            {
                var storage = shell.Settings.Storage;
                long clock = 1_000_000;
                storage.Ticks = () => clock;
                void Open()
                {
                    shell.OpenSettingsSection("Section.General");
                    Pump();
                    shell.OpenSettingsSection("Section.Storage");
                    PumpUntil(() => !storage.IsCounting, "the count");
                    Pump();
                }

                var day = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                foreach (var (lang, name, days, next, delete) in new[]
                         {
                             (Localizer.English, "Copy from before the upgrade", "in 12 days.", "the next time the program starts.", "Delete now"),
                             (Localizer.Chinese, "升级前的备份", "12 天后自动删除。", "下次打开程序时自动删除。", "现在删除"),
                         })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    source.UpgradeCopy = (12_582_912, day, 12);
                    Open();
                    Check(storage.Kinds.Count == 7 && storage.Kinds[1].Kind == StorageKind.UpgradeCopy, $"{lang}: the rows are {string.Join(", ", storage.Kinds.Select(k => k.Kind))}");
                    var row = storage.Row(StorageKind.UpgradeCopy);
                    Check(row.Name == name && row.SizeText == "12.0 MB" && row.Note.Contains(WhenText.StampDay(day, DateTime.Today)) && row.Note.EndsWith(days, StringComparison.Ordinal)
                          && row.ActionText == delete && row.CanAct, $"{lang}: the row reads {row.Name} | {row.SizeText} | {row.Note} | {row.ActionText}");
                    var drawn = Find<ItemsControl>(window, "StorageKinds").GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                    Check(drawn.Contains(name) && drawn.Contains(row.Note), $"{lang}: the row is not drawn");
                    // it is a whole copy: what was cleared elsewhere since is still in it, and the row says so
                    Check(row.Note.Contains(lang == Localizer.English ? "even if you have cleared it since" : "后来清除了的内容，这里也还有", StringComparison.Ordinal), $"{lang}: the row does not say what is still in it: {row.Note}");
                    Stage4Shot(window, "storage-copy-" + lang);
                    source.UpgradeCopy = (12_582_912, day, 0);
                    Open();
                    Check(row.Note.EndsWith(next, StringComparison.Ordinal), $"{lang}: with no day left it reads {row.Note}");
                    source.UpgradeCopy = (12_582_912, day, 1);
                    Open();
                    Check(!row.Note.Contains("1 days", StringComparison.Ordinal), $"{lang}: with one day left it reads {row.Note}");
                }

                // a file in use says so and stays; then two presses delete it and the row is gone
                var copy = storage.Row(StorageKind.UpgradeCopy);
                source.UpgradeCopyInUse = true;
                copy.ActionCommand.Execute(null);
                Check(copy.Armed && copy.WarnText == Localizer.Get("Storage.UpgradeCopy.Warn") && copy.ActionText == Localizer.Get("Storage.Models.Armed"), $"one press: {copy.ActionText} | {copy.WarnText}");
                clock += 1000;
                copy.ActionCommand.Execute(null);
                PumpUntil(() => !storage.IsCounting, "the count after the refusal");
                Check(shell.Toast == Localizer.Get("Storage.Models.Failed") && storage.Kinds.Count == 7, $"a file in use: '{shell.Toast}', {storage.Kinds.Count} rows");
                source.UpgradeCopyInUse = false;
                copy.ActionCommand.Execute(null);
                clock += 1000;
                copy.ActionCommand.Execute(null);
                PumpUntil(() => !storage.IsCounting, "the count after the delete");
                Pump();
                Check(shell.Toast == "已删除升级前的备份。" && source.UpgradeCopy is null && storage.Kinds.Count == 6, $"after two presses: '{shell.Toast}', {storage.Kinds.Count} rows");
                Check(!Find<ItemsControl>(window, "StorageKinds").GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "升级前的备份"), "the row is still drawn");
            }
            finally
            {
                window.Close();
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("privacy_clear_read_text_says_the_copy_from_before_an_upgrade_goes_too_or_could_not", (_, _) =>
        {
            var (shell, window, source) = CopyShell(12);
            try
            {
                void Clear(string body)
                {
                    shell.Settings.Privacy.ReadTextClearCommand.Execute(null);
                    Pump();
                    Check(shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.ReadTextClear && shell.Dialog.Body.Contains(body, StringComparison.Ordinal), $"the dialog reads {shell.Dialog.Body}");
                    Stage4Shot(window, "clear-read-copy-" + Localizer.Current);
                    shell.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
                    Pump();
                }

                shell.OpenSettingsSection("Section.Privacy");
                Pump();
                source.UpgradeCopyInUse = true;
                Clear("将清除 3 封邮件和 1 个网页的原文。升级前的备份里也有当时的原文，一起删掉。「AI 笔记」的请求记录里，从这些原文来的回答也一起清除");
                Check(shell.Toast == "已清除 3 封邮件和 1 个网页的原文。" + Localizer.Get("Privacy.ClearRead.CopyLeft"), $"a copy in use: '{shell.Toast}'");
                Check(shell.Settings.Privacy.HasReadText, "the copy is still there, but the button is off");

                source.UpgradeCopyInUse = false;
                shell.SetLanguageCommand.Execute(Localizer.English);
                Clear("The copy from before the upgrade also holds that text and is deleted with it. Answers in the request records");
                Check(shell.Toast.EndsWith("The copy from before the upgrade was deleted too.", StringComparison.Ordinal) && source.UpgradeCopy is null, $"cleared: '{shell.Toast}'");
                Check(!shell.Settings.Privacy.HasReadText, "nothing is left, but the button is on");
            }
            finally
            {
                window.Close();
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        // pending line 2640: clearing the request records or the portal's text leaves the copy as it is, and says so beside the clear
        Test("upgrade_copy_is_named_beside_a_clear_with_the_day_it_goes_and_can_be_deleted_there_in_two_presses", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
            {
                var (shell, window, source) = CopyShell(12);
                try
                {
                    shell.SetLanguageCommand.Execute(lang);
                    var day = WhenText.StampDay(DateTime.Today.AddDays(12), DateTime.Today);
                    var english = lang == Localizer.English;
                    var still = english ? $"The copy from before the upgrade still has the ones from that time. It is deleted automatically on {day}." : $"升级以前的那些，在升级前的备份里还有，到 {day} 自动删除。";
                    List<string?> Drawn(string line) => Find<CogniCustos.Ui.Views.UpgradeCopyLine>(window, line).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

                    // the privacy page says it for as long as there is a copy
                    shell.OpenSettingsSection("Section.Privacy");
                    Pump();
                    Check(Drawn("PrivacyCopyLine") is [{ } holds, ..] && holds.Contains(day, StringComparison.Ordinal) && holds.Contains(english ? "what you have cleared since" : "之后清除的内容也在里面", StringComparison.Ordinal), $"{lang}: the privacy page draws {string.Join(" | ", Drawn("PrivacyCopyLine"))}");
                    Stage4Shot(window, "copy-privacy-" + lang);

                    // the request records on the notes page: nothing before the clear, the sentence after it, gone when the page is left
                    shell.Navigate(NavPage.Sandbox);
                    Pump();
                    Check(Drawn("SandboxCopyLine").Count == 0, $"{lang}: before the clear the notes page draws {string.Join(" | ", Drawn("SandboxCopyLine"))}");
                    shell.Sandbox.ClearCommand.Execute(null);
                    shell.Sandbox.ClearCommand.Execute(null);
                    Pump();
                    Check(Drawn("SandboxCopyLine") is [{ } said, { } label] && said == still && label == Localizer.Get("UpgradeCopy.DeleteNow"), $"{lang}: after the clear the notes page draws {string.Join(" | ", Drawn("SandboxCopyLine"))}");
                    Stage4Shot(window, "copy-notes-" + lang);

                    // the portal's text: the same sentence there
                    shell.Navigate(NavPage.Calendar);
                    Check(!shell.Sandbox.Copy!.Shows, $"{lang}: the notes page was left and still speaks of the copy");
                    shell.OpenSettingsSection("Section.Portal");
                    Pump();
                    shell.PortalBin.ClearCommand.Execute(null);
                    Pump();
                    shell.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
                    Pump();
                    Check(shell.PortalBin.Copy is { Shows: true, Armed: false } portal && portal.Text == still, $"{lang}: after the portal clear: {shell.PortalBin.Copy?.Text}");

                    // one press only says what goes; a file in use stays and is said to
                    var copy = shell.PortalBin.Copy!;
                    source.UpgradeCopyInUse = true;
                    copy.DeleteCommand.Execute(null);
                    Pump();
                    Check(source.UpgradeCopy is not null && copy.Armed && copy.Label == Localizer.Get("Storage.Models.Armed")
                          && Drawn("PortalCopyLine").Any(t => t?.Contains(english ? "you cannot return to the version from before the upgrade" : "回不到升级前的旧版", StringComparison.Ordinal) == true), $"{lang}: one press draws {string.Join(" | ", Drawn("PortalCopyLine"))}");
                    Stage4Shot(window, "copy-portal-" + lang);
                    copy.CancelCommand.Execute(null);
                    Check(!copy.Armed && copy.Text == still, $"{lang}: cancelled: {copy.Text}");
                    copy.DeleteCommand.Execute(null);
                    copy.DeleteCommand.Execute(null);
                    Check(source.UpgradeCopy is not null && copy.HasCopy && copy.Text == Localizer.Get("Storage.Models.Failed"), $"{lang}: a copy in use: {copy.Text}");
                    source.UpgradeCopyInUse = false;
                    copy.DeleteCommand.Execute(null);
                    copy.DeleteCommand.Execute(null);
                    Pump();
                    Check(source.UpgradeCopy is null && !copy.HasCopy && Drawn("PortalCopyLine") is [{ } gone] && gone == Localizer.Get("Storage.UpgradeCopy.Deleted"), $"{lang}: after two presses: {string.Join(" | ", Drawn("PortalCopyLine"))}");
                    Check(shell.Settings.Privacy.Copy is { Shows: false }, $"{lang}: the privacy page still speaks of it");
                }
                finally
                {
                    window.Close();
                    Localizer.SetLanguage(Localizer.Chinese);
                }
            }

            // the last day, the storage table's own clear, and no copy at all
            var (last, lastWindow, lastSource) = CopyShell(0);
            try
            {
                var storage = last.Settings.Storage;
                long clock = 1_000_000;
                storage.Ticks = () => clock;
                last.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !storage.IsCounting, "the count");
                storage.Row(StorageKind.Process).ActionCommand.Execute(null);
                clock += 1000;
                storage.Row(StorageKind.Process).ActionCommand.Execute(null);
                PumpUntil(() => !storage.IsCounting, "the count after the clear");
                Check(last.Toast == string.Format(Localizer.Get("Sandbox.Cleared"), 2) + "升级以前的那些，在升级前的备份里还有，下次打开程序时自动删除。", $"the storage table's clear says '{last.Toast}'");
                lastSource.UpgradeCopy = null;
                last.Settings.Privacy.RefreshReadText();
                last.Sandbox.Copy!.Look();
                Check(!last.Sandbox.Copy.Shows && last.Settings.Privacy.Copy is { Shows: false }, "no copy, and a page speaks of one");
            }
            finally
            {
                lastWindow.Close();
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });
    }
}
