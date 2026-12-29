using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-4, for the interface: the account list, the drop-down's choice and the old files with a plain key (R7). Translation only:
/// the rules are in Core's CloudModelService and OldKeyFiles; no key goes up to the interface.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public CloudAccountsInfo? CloudAccounts()
    {
        var cloud = _rt.CloudModels;
        var accounts = cloud.Settings.CloudAccounts ?? [];
        return new CloudAccountsInfo(
            cloud.Accounts.Select(view =>
            {
                var account = accounts.First(a => a.Id == view.Id);
                return new CloudAccountInfo(view.Id, view.Name, account.Name ?? string.Empty, view.Model, view.Host, account.BaseUrl, view.Key switch
                {
                    CloudKeyState.Saved => CloudAccountKey.Saved,
                    CloudKeyState.Unreadable => CloudAccountKey.Unreadable,
                    _ => CloudAccountKey.None,
                }, view.Current);
            }).ToList(),
            cloud.On, CloudModelService.MaxAccounts, SecretBox.Seal("probe") is not null);
    }

    public CloudAccountResult UseCloudAccount(string? id) => Result(_rt.CloudModels.Choose(id));

    public CloudAccountResult AddCloudAccount(string name, string model, string url, string apiKey)
    {
        var (ok, message, _) = _rt.CloudModels.AddAccount(name, model, url, apiKey);
        return new CloudAccountResult(ok, message);
    }

    public CloudAccountResult ChangeCloudAccount(string id, string name, string model, string url, string apiKey) =>
        Result(_rt.CloudModels.ChangeAccount(id, name, model, url, apiKey));

    public CloudAccountResult RemoveCloudAccount(string id)
    {
        var (ok, message, nothingAnswers) = _rt.CloudModels.RemoveAccount(id);
        return new CloudAccountResult(ok, message, nothingAnswers);
    }

    /// <summary>The key is the edited account's own, whichever account is in use (定下的事 2); then the same test as the three fields'.</summary>
    public Task<CloudTestResult> TestCloudAccountAsync(string? id, string model, string url, string apiKey) =>
        TestCloudAsync(model, url, apiKey, (address, key) => _rt.CloudModels.ResolveKeyFor(id, address, key));

    public Task<IReadOnlyList<string>> OldKeyFilesAsync() =>
        Task.FromResult(OldKeyFiles.Find(_rt.ConfigRoot, _rt.Root, SettingsStore.Load(_rt.SettingsPath)));

    public Task<(int Deleted, int Left)> DeleteOldKeyFilesAsync(IReadOnlyList<string> listed)
    {
        var (deleted, left) = OldKeyFiles.Delete(_rt.ConfigRoot, _rt.Root, SettingsStore.Load(_rt.SettingsPath), listed);
        return Task.FromResult((deleted, left.Count));
    }

    private static CloudAccountResult Result((bool Ok, string Message) done) => new(done.Ok, done.Message);
}
