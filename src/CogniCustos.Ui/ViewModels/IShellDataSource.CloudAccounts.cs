namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-4 (R3): what the list says about an account's key.</summary>
public enum CloudAccountKey
{
    None,
    Saved,
    Unreadable,
}

/// <summary>Design 45, 1-4 (R3): one cloud account as the interface sees it; the key itself never comes this far.</summary>
/// <param name="Name">What to show: the student's name for it, or the host of the address.</param>
/// <param name="OwnName">What the student typed as its name; empty when the host is shown.</param>
/// <param name="Current">The account 先问云端 asks when it is on.</param>
public sealed record CloudAccountInfo(string Id, string Name, string OwnName, string Model, string Host, string Url, CloudAccountKey Key, bool Current);

/// <summary>Every account, and whether the cloud is asked first (R4: the tick on Settings and the drop-down are this one value).</summary>
/// <param name="KeysAreKept">False: a key cannot be stored encrypted here, so a typed one lasts until the app closes (design 39, Z2 R6).</param>
public sealed record CloudAccountsInfo(IReadOnlyList<CloudAccountInfo> Accounts, bool On, int Max, bool KeysAreKept = true)
{
    /// <summary>The account asked first; null: the model on this computer.</summary>
    public string? InUseId => On ? Accounts.FirstOrDefault(a => a.Current)?.Id : null;
}

/// <summary>What a change to the accounts came to; the message is a sentence for the student either way.</summary>
/// <param name="NothingAnswers">After a removal: no model is left that can answer.</param>
public sealed record CloudAccountResult(bool Ok, string Message, bool NothingAnswers = false);

public partial interface IShellDataSource
{
    /// <summary>Design 45, 1-4: the cloud accounts; null: this source has none and keeps the three fields.</summary>
    CloudAccountsInfo? CloudAccounts() => null;

    /// <summary>R4: ask this account first (turns 先问云端 on); null: the model on this computer (turns it off).</summary>
    CloudAccountResult UseCloudAccount(string? id) => NoCloudAccounts();

    /// <summary>添加账户: the first one is used at once.</summary>
    CloudAccountResult AddCloudAccount(string name, string model, string url, string apiKey) => NoCloudAccounts();

    /// <summary>改: a key of only dots means the saved one, which stays with its own address.</summary>
    CloudAccountResult ChangeCloudAccount(string id, string name, string model, string url, string apiKey) => NoCloudAccounts();

    /// <summary>删, after the second press.</summary>
    CloudAccountResult RemoveCloudAccount(string id) => NoCloudAccounts();

    /// <summary>One fixed sentence to what the form holds; <paramref name="id"/>: whose saved key the dots stand for (null: a new account).</summary>
    Task<CloudTestResult> TestCloudAccountAsync(string? id, string model, string url, string apiKey) => TestCloudAsync(model, url, apiKey);

    /// <summary>R7: files left by an earlier version or a broken save with a key or password that is not encrypted, as full paths.</summary>
    Task<IReadOnlyList<string>> OldKeyFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>R7, the second press: deletes the listed files; how many went and how many stayed.</summary>
    Task<(int Deleted, int Left)> DeleteOldKeyFilesAsync(IReadOnlyList<string> listed) => Task.FromResult((0, listed.Count));

    private static CloudAccountResult NoCloudAccounts() => new(false, CogniCustos.Ui.Localization.Localizer.Get("Settings.Model.RemoveUnsupported"));
}
