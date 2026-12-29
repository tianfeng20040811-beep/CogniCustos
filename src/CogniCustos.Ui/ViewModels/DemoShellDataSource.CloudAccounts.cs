using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-4 in the sample: two made-up cloud accounts kept in memory, the first in use; no key exists. The three fields and the
/// roles table's cloud line show the account in use, as in the app.
/// </summary>
public sealed partial class DemoShellDataSource
{
    private readonly List<CloudAccountInfo> _demoAccounts =
    [
        new("1", "api.deepseek.com", string.Empty, "deepseek-flash", "api.deepseek.com", "https://api.deepseek.com", CloudAccountKey.Saved, true),
        new("2", "api.example.com", string.Empty, "demo-model", "api.example.com", "https://api.example.com/v1", CloudAccountKey.Saved, false),
    ];

    private int _demoAccountNext = 3;

    /// <summary>Files R7's notice lists in a picture or a test; none by default.</summary>
    public List<string> DemoOldKeyFiles { get; } = [];

    private CloudAccountInfo? DemoAccount => _demoAccounts.FirstOrDefault(a => a.Current);

    public CloudAccountsInfo? CloudAccounts() => new(_demoAccounts.ToList(), _demoCloudOn && DemoAccount is { Key: not CloudAccountKey.Unreadable }, 10);

    public CloudAccountResult UseCloudAccount(string? id)
    {
        if (id is null)
        {
            _demoCloudOn = false;
            return new CloudAccountResult(true, string.Empty);
        }

        if (_demoAccounts.FirstOrDefault(a => a.Id == id) is not { } account) return new CloudAccountResult(false, Localizer.Get("Settings.Model.RemoveUnsupported"));
        if (account.Key == CloudAccountKey.Unreadable) return new CloudAccountResult(false, Localizer.Get("Settings.Model.Api.Unreadable"));
        MakeCurrent(id);
        return new CloudAccountResult(true, string.Format(Localizer.Get("Demo.Account.Using"), account.Name, account.Model));
    }

    public CloudAccountResult AddCloudAccount(string name, string model, string url, string apiKey)
    {
        if (Problem(model, url) is { } problem) return new CloudAccountResult(false, problem);
        var added = Account(_demoAccountNext++.ToString(System.Globalization.CultureInfo.InvariantCulture), name, model, url, apiKey, CloudAccountKey.None);
        _demoAccounts.Add(added);
        if (_demoAccounts.Count == 1) MakeCurrent(added.Id);
        return new CloudAccountResult(true, string.Format(Localizer.Get("Demo.Account.Saved"), added.Name));
    }

    public CloudAccountResult ChangeCloudAccount(string id, string name, string model, string url, string apiKey)
    {
        var at = _demoAccounts.FindIndex(a => a.Id == id);
        if (at < 0) return new CloudAccountResult(false, Localizer.Get("Settings.Model.RemoveUnsupported"));
        if (Problem(model, url) is { } problem) return new CloudAccountResult(false, problem);
        _demoAccounts[at] = Account(id, name, model, url, apiKey, _demoAccounts[at].Key) with { Current = _demoAccounts[at].Current };
        return new CloudAccountResult(true, string.Format(Localizer.Get("Demo.Account.Saved"), _demoAccounts[at].Name));
    }

    public CloudAccountResult RemoveCloudAccount(string id)
    {
        _demoAccounts.RemoveAll(a => a.Id == id);
        return new CloudAccountResult(true, Localizer.Get("Demo.Account.Removed"));
    }

    public Task<IReadOnlyList<string>> OldKeyFilesAsync() => Task.FromResult<IReadOnlyList<string>>(DemoOldKeyFiles.ToList());

    public Task<(int Deleted, int Left)> DeleteOldKeyFilesAsync(IReadOnlyList<string> listed) =>
        Task.FromResult((DemoOldKeyFiles.RemoveAll(listed.Contains), 0));

    /// <summary>For the pictures: a name of 60 characters, and a key this computer cannot open.</summary>
    internal void AddMoreDemoAccounts()
    {
        var name = string.Concat(Enumerable.Repeat(Localizer.Get("Demo.Account.Long"), 60))[..60];
        _demoAccounts.Add(new("3", name, name, "a-made-up-model-with-a-long-name-2026-12", "gateway.long-name.example.com", "https://gateway.long-name.example.com/v1", CloudAccountKey.None, false));
        _demoAccounts.Add(new("4", "192.0.2.20", string.Empty, "demo-model-2", "192.0.2.20", "http://192.0.2.20:8000/v1", CloudAccountKey.Unreadable, false));
    }

    internal void ClearDemoAccounts() => _demoAccounts.Clear();

    private void MakeCurrent(string id)
    {
        for (var i = 0; i < _demoAccounts.Count; i++) _demoAccounts[i] = _demoAccounts[i] with { Current = _demoAccounts[i].Id == id };
        _demoCloudOn = true;
        _demoEvidence.Remove("cloud");
    }

    private static string? Problem(string model, string url) =>
        model.Trim().Length > 0 && Uri.TryCreate(url.Trim(), UriKind.Absolute, out _) ? null : Localizer.Get("Demo.CloudUrlEmpty");

    private static CloudAccountInfo Account(string id, string name, string model, string url, string apiKey, CloudAccountKey was)
    {
        var host = new Uri(url.Trim()).Host;
        return new CloudAccountInfo(id, name.Trim().Length > 0 ? name.Trim() : host, name.Trim(), model.Trim(), host, url.Trim(),
            apiKey.Trim().Length == 0 ? CloudAccountKey.None : apiKey.All(c => c == '•') ? was : CloudAccountKey.Saved, false);
    }
}
