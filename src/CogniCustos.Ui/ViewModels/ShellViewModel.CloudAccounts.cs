using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-4, in the shell: the account list on Settings, the drop-down above the input box and the tick 先问云端 in the roles table
/// all come from one reading of the data source (R4: 不许两处不一致), whichever of them was used, and whenever the roles table is read.
/// Also the old files with a plain key on the privacy page (R7).
/// </summary>
public sealed partial class ShellViewModel
{
    public CloudAccountsViewModel CloudAccounts { get; } = new();

    public OldKeyFilesViewModel OldKeyFiles { get; } = new();

    private void WireCloudAccounts()
    {
        CloudAccounts.Attach(_source);
        CloudAccounts.Changed += FollowCloudAccounts;
        CloudAccounts.ChoiceRefused += SetToast;
        CloudAccounts.ModelsRequested += () => Settings.Model.RequestScrollToRoles();
        OldKeyFiles.Attach(_source);

        var (model, privacy) = (Settings.ShowModelConfiguration, Settings.ShowPrivacy);
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.ShowModelConfiguration) && model != Settings.ShowModelConfiguration)
            {
                model = !model;
                if (model) RefreshCloudAccounts();
                else CloudAccounts.Left();
            }
            else if (e.PropertyName == nameof(SettingsViewModel.ShowPrivacy) && privacy != Settings.ShowPrivacy)
            {
                privacy = !privacy;
                if (privacy) _ = OldKeyFiles.ReadAsync();
                else OldKeyFiles.Left();
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SettingsOpen)) return;
            if (!SettingsOpen)
            {
                CloudAccounts.Left();
                OldKeyFiles.Left();
            }
            else if (Settings.ShowPrivacy) _ = OldKeyFiles.ReadAsync();
        };
        RefreshCloudAccounts();
    }

    /// <summary>The list and the drop-down again from the data source; the roles table says when accounts are kept but none is chosen.</summary>
    private void RefreshCloudAccounts()
    {
        CloudAccounts.Refresh();
        Settings.Model.Roles.NoAccountChosen = CloudAccounts.NoneChosen;
    }

    /// <summary>The list, the drop-down or the tick changed something: the tick, the three fields and the badge at once, then the table's own states.</summary>
    private void FollowCloudAccounts() => FollowCloudAccounts(null);

    /// <param name="refusal">The tick was refused, with this reason (a key this computer cannot open).</param>
    private void FollowCloudAccounts(string? refusal)
    {
        RefreshCloudAccounts();
        if (CloudAccounts.IsSupported)
        {
            var cloud = _source.CloudSettings();
            Settings.Model.SetCloudValues(cloud.Model, cloud.Url, cloud.Configured);
        }

        if (_roles is not null && !Settings.Model.Roles.IsChecking)
        {
            _roles = WithCloudNow(_roles);
            Settings.Model.Roles.Apply(_roles);
        }

        UpdateModelBadge();
        _ = refusal is null ? RefreshRolesAsync(false) : RefuseCloudAsync(refusal);
    }

    /// <summary>
    /// The roles table with the cloud line as it is now. A table read before a change can arrive after it (looking for Ollama takes
    /// seconds), and its tick would then say something else than the drop-down.
    /// </summary>
    private IReadOnlyList<ModelRoleRow> WithCloudNow(IReadOnlyList<ModelRoleRow> rows)
    {
        if (_source.CloudAccounts() is not { } now) return rows;
        var current = now.Accounts.FirstOrDefault(a => a.Current);
        return rows.Select(row => row.Cloud is not { } line ? row : row with
        {
            Cloud = current is not null && line.Configured && line.Model == current.Model && line.Host == current.Host
                ? line with { Enabled = now.On }
                : new ModelCloudLine(current is not null, now.On, current?.Model ?? string.Empty, current?.Host ?? string.Empty,
                    current is null ? "not-configured" : "untested", "none", null, string.Empty, 0),
        }).ToList();
    }

    /// <summary>The table is read again first: that would take the reason away.</summary>
    private async Task RefuseCloudAsync(string reason)
    {
        await RefreshRolesAsync(false).ConfigureAwait(false);
        OnUi(() => Settings.Model.Roles.ShowRefusal("reasoning", reason));
    }
}
