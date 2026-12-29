using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-7 C: Settings › 离线与网络, read from the settings file and the runtime without connecting anywhere. The times come
/// from <see cref="NetworkContacts"/>, stamped where each kind of request starts.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public IReadOnlyList<NetworkPlaceFacts> NetworkPlaces()
    {
        var settings = SettingsStore.Load(_rt.SettingsPath);
        var cloud = _rt.CloudModels; // design 45, 1-4: with accounts but none in use, the three fields are empty and it reads Off
        var local = _rt.LocalModels;
        // answers come from Ollama when 启用 Ollama is on, and when a model was borrowed at start because there was no built-in one;
        // the router knows without asking anything (IsAvailable would connect)
        var ollamaAnswers = local.Source == LocalModelSource.Ollama
                            || _rt.Models.All.Any(p => p.Role == ModelRole.Reasoning && p.Id.StartsWith("ollama:", StringComparison.Ordinal));
        var portal = HostOf(settings.PortalSeedUrl);
        var pages = (settings.WebSources ?? []).Count(p => !string.IsNullOrWhiteSpace(p));
        var servers = _rt.MailAccounts.Readable().Select(a => a.ImapHost.Trim()).Where(h => h.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // the sites the app's own downloads come from, as the catalogs name them
        var sites = LocalModelCatalog.All.Append(SpeechModelCatalog.Small).Append(SpeechModelCatalog.Turbo)
            .Select(c => HostOf(c.Url)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // data from a version that kept no last contacts: the list of requests in Privacy has the portal's and the web pages' (real window, 12-24)
        IReadOnlyList<PortalRequestRow> requests = [];
        try { requests = _rt.Portal.Log?.Recent(500) ?? []; }
        catch (Exception ex) { Console.Error.WriteLine("[network] the request list was not read: " + ex.GetType().Name); }

        DateTime? Later(DateTime? kept, Func<PortalRequestRow, bool> of) =>
            requests.FirstOrDefault(r => r.Status > 0 && of(r))?.At.LocalDateTime is { } logged && (kept is null || logged > kept) ? logged : kept;

        return
        [
            new(NetworkPlace.Cloud, cloud.IsConfigured && cloud.Enabled && !cloud.KeyUnreadable ? NetworkState.On : NetworkState.Off,
                cloud.IsConfigured ? HostOf(settings.CloudBaseUrl) : null, Last: NetworkContacts.Last(NetworkContacts.Cloud)),
            new(NetworkPlace.Portal, settings.PortalDailyRead && portal is not null ? NetworkState.On : NetworkState.Off, portal,
                Last: Later(NetworkContacts.Last(NetworkContacts.Portal), r => r.Action != "web-read")),
            new(NetworkPlace.Web, pages > 0 ? NetworkState.On : NetworkState.Off, Count: pages, Last: Later(NetworkContacts.Last(NetworkContacts.Web), r => r.Action == "web-read")),
            new(NetworkPlace.Update, NetworkState.OnlyWhenClicked, Last: NetworkContacts.Last(NetworkContacts.Update)),
            new(NetworkPlace.Download, NetworkState.OnlyWhenClicked, sites.Count > 0 ? string.Join(", ", sites) : null,
                Last: NetworkContacts.Last(NetworkContacts.Download)),
            // design 44, R14: an account is read once a day while it is there
            new(NetworkPlace.Mail, servers.Count > 0 ? NetworkState.On : NetworkState.Off, servers.Count > 0 ? string.Join(", ", servers) : null,
                Count: servers.Count, Last: NetworkContacts.Last(NetworkContacts.Mail)),
            new(NetworkPlace.SignIn, NetworkState.OnlyWhenClicked, portal, Last: NetworkContacts.Last(NetworkContacts.SignIn)),
            // its address is this computer unless the settings name another (design 04, G15)
            new(NetworkPlace.Ollama, ollamaAnswers ? NetworkState.On : NetworkState.Off,
                AuthorityOf(local.OllamaBaseUrl), OnThisComputer: local.OllamaIsLocal, Last: NetworkContacts.Last(NetworkContacts.Ollama)),
        ];
    }

    public IReadOnlyList<ConnectionFacts> Connections(int count) => ConnectionLog.Recent(count)
        .Select(c => new ConnectionFacts(c.At.LocalDateTime, PlaceOf(c.Place), c.Host, c.Times, c.Bytes, c.Failed)).ToList();

    private static NetworkPlace PlaceOf(string place) => place switch
    {
        NetworkContacts.Cloud => NetworkPlace.Cloud,
        NetworkContacts.Portal => NetworkPlace.Portal,
        NetworkContacts.Update => NetworkPlace.Update,
        NetworkContacts.Download => NetworkPlace.Download,
        NetworkContacts.Mail => NetworkPlace.Mail,
        NetworkContacts.SignIn => NetworkPlace.SignIn,
        NetworkContacts.Ollama => NetworkPlace.Ollama,
        _ => NetworkPlace.Web,
    };

    private static string? HostOf(string? address) =>
        Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host : null;

    private static string? AuthorityOf(string? address) =>
        Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Authority : null;
}
