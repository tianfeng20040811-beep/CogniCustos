using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// 12-14 review, after the push: the mail page said "stored encrypted" under the app password box even when this computer could
/// not seal it. Now the line comes from the data source, as the cloud key's does: with no way to seal it says the password is
/// kept only until the app closes, and adding an account says the same.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary>
    /// Design 44: the start-up notice says again that a saved mail app password cannot be read here (12-14 had taken it out while
    /// nothing read mail with it), and stays quiet about an account that is not used (Microsoft's); a cloud key this computer
    /// cannot open is said as before. Made-up data folders.
    /// </summary>
    private static bool StartNoticeChecks()
    {
        var mailHome = Path.Combine(Scratch.Root, "cc-start-mail-" + Guid.NewGuid().ToString("N")[..6]);
        var keyHome = Path.Combine(Scratch.Root, "cc-start-key-" + Guid.NewGuid().ToString("N")[..6]);
        var oldHome = Path.Combine(Scratch.Root, "cc-start-ms-" + Guid.NewGuid().ToString("N")[..6]);
        var before = AppRuntime.StartupNotices.ToList();
        try
        {
            // an older account left in settings.json, and a broken secrets.json (made up)
            var mailState = Path.Combine(mailHome, "state");
            SettingsStore.Save(Path.Combine(mailState, "settings.json"), new AppSettings
            {
                EmailAccounts = [new EmailAccount("old-1214@example.edu", "imap.example.edu", 993)],
            });
            File.WriteAllText(Path.Combine(mailState, "secrets.json"), "{ made-up broken text");
            AppRuntime.StartupNotices.Clear();
            var (mailRuntime, _) = AppRuntime.Build(mailHome, borrowLocalModel: false);
            var mailUnreadable = mailRuntime.EmailAccounts.SecretUnreadable("old-1214@example.edu");
            var mailNotices = string.Join(" | ", AppRuntime.StartupNotices);
            var mailSaid = mailNotices.Contains("邮箱") || mailNotices.Contains("mail app password");

            // the same with a Microsoft account, which the app does not sign in to: nothing to enter again
            SettingsStore.Save(Path.Combine(oldHome, "state", "settings.json"), new AppSettings
            {
                EmailAccounts = [new EmailAccount("old-1214@outlook.com", "outlook.office365.com", 993)],
            });
            File.WriteAllText(Path.Combine(oldHome, "state", "secrets.json"), "{ made-up broken text");
            AppRuntime.StartupNotices.Clear();
            AppRuntime.Build(oldHome, borrowLocalModel: false);
            var oldNotices = string.Join(" | ", AppRuntime.StartupNotices);
            var quiet = !oldNotices.Contains("邮箱") && !oldNotices.Contains("mail app password");

            // a cloud key sealed elsewhere (a damaged sealed value): still said
            var keyState = Path.Combine(keyHome, "state");
            Directory.CreateDirectory(keyState);
            File.WriteAllText(Path.Combine(keyState, "settings.json"), "{ \"CloudApiKey\": \"dpapi1:AAAA\", \"CloudModel\": \"made-up-model\" }");
            AppRuntime.StartupNotices.Clear();
            var (keyRuntime, _) = AppRuntime.Build(keyHome, borrowLocalModel: false);
            var keyNotices = string.Join(" | ", AppRuntime.StartupNotices);
            var keySaid = keyNotices.Contains("云端模型密钥") || keyNotices.Contains("cloud model key");

            var ok = mailUnreadable && mailSaid && quiet && keyRuntime.CloudModels.KeyUnreadable && keySaid;
            Console.WriteLine($"start    : old account with a broken secrets.json unreadable {mailUnreadable}, notice says so {mailSaid}, a Microsoft one not mentioned {quiet}; unreadable cloud key {keyRuntime.CloudModels.KeyUnreadable}, notice says so {keySaid}; ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"start    : FAILED ({ex.GetType().Name})");
            return false;
        }
        finally
        {
            AppRuntime.StartupNotices.Clear();
            AppRuntime.StartupNotices.AddRange(before);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(mailHome, true); } catch { }
            try { Directory.Delete(oldHome, true); } catch { }
            try { Directory.Delete(keyHome, true); } catch { }
        }
    }

    private static bool SecretNoteChecks()
    {
        var home = Path.Combine(Scratch.Root, "cc-secret-note-" + Guid.NewGuid().ToString("N")[..6]);
        var was = SecretBox.Protector;
        try
        {
            var runtime = CogniCustosRuntime.Create(home);
            CogniCustos.Ui.ViewModels.IShellDataSource source = new RuntimeShellDataSource(runtime);   // as the page calls it
            var kept = CogniCustos.Ui.Localization.Localizer.Get("Settings.Email.Secret.Note");
            var notKept = CogniCustos.Ui.Localization.Localizer.Get("Settings.Email.Secret.NotKept");

            // as Program.Main sets it: the Windows protector, so the line says "stored encrypted"
            var withProtector = source.EmailSecretNote();

            // no way to seal: the line and the message after adding say it is kept only until the app closes (address made up)
            SecretBox.Protector = null;
            var without = source.EmailSecretNote();
            // 12-14 review of the post-push fixes: through the data source, as the settings page calls it
            var (failure, note) = source.AddEmailAccountWithNote("note-1214@example.edu", "imap.example.edu", 993, "made-up-pass-note", 7, true);
            var usedThisRun = runtime.EmailAccounts.SecretFor("note-1214@example.edu") == "made-up-pass-note";
            var nothingWritten = !File.Exists(runtime.EmailAccounts.SecretsPath)
                                 || !File.ReadAllText(runtime.EmailAccounts.SecretsPath).Contains("note-1214@example.edu");
            var told = failure is null && note is not null && (note.Contains("不能加密保存") || note.Contains("cannot store the app password encrypted"));

            // a broken password file: the line under the box says the saved password cannot be read; adding says a copy was kept
            SecretBox.Protector = was;
            var unreadableKey = CogniCustos.Ui.Localization.Localizer.Get("Settings.Email.Secret.Unreadable");
            var saved = source.AddEmailAccountWithNote("keep-1214@example.edu", "imap.example.edu", 993, "made-up-pass-keep", 7, true);
            File.WriteAllText(runtime.EmailAccounts.SecretsPath, "{ made-up broken text");
            var brokenLine = source.EmailSecretNote();
            var (failure2, note2) = source.AddEmailAccountWithNote("note2-1214@example.edu", "imap.example.edu", 993, "made-up-pass-note2", 7, true);
            var toldCopy = failure2 is null && note2 is not null && (note2.Contains("留了副本") || note2.Contains("a copy of it was kept"));
            var copies = Directory.GetFiles(Path.GetDirectoryName(runtime.EmailAccounts.SecretsPath)!, "secrets.broken-*.json").Length;
            var plainAgain = source.AddEmailAccountWithNote("note3-1214@example.edu", "imap.example.edu", 993, "made-up-pass-note3", 7, true);
            var lineAfter = source.EmailSecretNote();

            var ok = withProtector == kept && without == notKept && kept != notKept && told && usedThisRun && nothingWritten
                     && saved == (null, null) && brokenLine == unreadableKey && toldCopy && copies == 1 && plainAgain == (null, null) && lineAfter != unreadableKey;
            Console.WriteLine($"secret   : mail page line with a protector {withProtector == kept}, without {without == notKept}; adding says so {told}, used this run {usedThisRun}, not written {nothingWritten}; broken file: line {brokenLine == unreadableKey}, adding says a copy {toldCopy}, copies {copies}, next add plain {plainAgain == (null, null)}; ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"secret   : FAILED ({ex.GetType().Name})");
            return false;
        }
        finally
        {
            SecretBox.Protector = was;
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(home, true); } catch { }
        }
    }
}
