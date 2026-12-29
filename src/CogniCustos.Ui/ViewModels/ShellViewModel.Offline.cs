namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 C: the shell reads Settings › 离线与网络 from the data source when it opens, and its links open the section with
/// each place's switch: the cloud part and the roles table of 模型配置, 学校门户 (the page brings 每天读一次 into view), 网页读取.
/// </summary>
public sealed partial class ShellViewModel
{
    private void WireOffline()
    {
        var offline = Settings.Offline;
        offline.RefreshRequested += () =>
        {
            offline.Set(_source.NetworkPlaces());
            offline.SetConnections(_source.Connections(OfflineViewModel.ConnectionsShown));
        };
        offline.GoRequested += place =>
        {
            switch (place)
            {
                case NetworkPlace.Cloud:
                    OpenSettingsSection("Section.Model");
                    Settings.Model.RequestScrollToCloud();
                    break;
                case NetworkPlace.Ollama:
                    OpenSettingsSection("Section.Model");
                    Settings.Model.RequestScrollToRoles();
                    break;
                case NetworkPlace.Portal:
                    OpenSettingsSection("Section.Portal");
                    break;
                case NetworkPlace.Mail: // design 44, R14: an account is on while it is there; removing it turns it off
                    OpenSettingsSection("Section.EmailRetrieval");
                    Settings.EmailRetrieval.ShowAccounts();
                    break;
                case NetworkPlace.Web:
                    OpenSettingsSection("Section.WebsiteBrowsing");
                    break;
            }
        };
        offline.Set(_source.NetworkPlaces());
    }
}
