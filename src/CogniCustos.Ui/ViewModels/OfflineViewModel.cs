using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 C: Settings › 离线与网络. One sentence, then one block per place that connects out: whether it is on now, where it
/// connects, what goes out, when it last connected (the time only), and, where there is a switch, a link to it. Ollama comes after
/// them on its own. The shell reads the facts each time the section opens; reading them connects to nothing.
/// </summary>
public sealed class OfflineViewModel : ObservableObject
{
    public OfflineViewModel()
    {
        Rows = Enum.GetValues<NetworkPlace>().Where(p => p != NetworkPlace.Ollama).Select(p => new NetworkPlaceRow(this, p)).ToList();
        Ollama = new NetworkPlaceRow(this, NetworkPlace.Ollama);
    }

    /// <summary>The places that go out to the network, in the design's order.</summary>
    public IReadOnlyList<NetworkPlaceRow> Rows { get; }

    /// <summary>Ollama, on its own row after the others.</summary>
    public NetworkPlaceRow Ollama { get; }

    /// <summary>Every row, Ollama last.</summary>
    public IEnumerable<NetworkPlaceRow> All => Rows.Append(Ollama);

    /// <summary>The shell reads the facts again.</summary>
    public event Action? RefreshRequested;

    /// <summary>The shell opens the section with this place's switch; the page brings the switch into view.</summary>
    public event Action<NetworkPlace>? GoRequested;

    /// <summary>The day 上次 is written against; tests set it.</summary>
    public Func<DateTime> Today { get; set; } = () => DateTime.Today;

    public NetworkPlaceRow Row(NetworkPlace place) => All.First(r => r.Place == place);

    /// <summary>The section was opened: the facts are read again, so a switch changed elsewhere shows here.</summary>
    public void Opened() => RefreshRequested?.Invoke();

    /// <summary>The facts from the data source; a place the source does not tell about shows as off (or only when clicked), never connected.</summary>
    public void Set(IReadOnlyList<NetworkPlaceFacts> facts)
    {
        foreach (var row in All)
            row.Set(facts.LastOrDefault(f => f.Place == row.Place) ?? NetworkPlaceFacts.Unknown(row.Place));
    }

    public void RefreshText()
    {
        foreach (var row in All) row.RefreshText();
        RefreshList();
    }

    internal void Go(NetworkPlace place) => GoRequested?.Invoke(place);

    // ---------- the list of connections (12-24) ----------

    /// <summary>How many rows the list shows.</summary>
    public const int ConnectionsShown = 50;

    private IReadOnlyList<ConnectionFacts> _connections = [];
    private bool _listOpen;
    private RelayCommand? _toggleList;

    public IReadOnlyList<ConnectionLine> Connections { get; private set; } = [];

    public bool NoConnections => _connections.Count == 0;

    /// <summary>Folded away until it is asked for.</summary>
    public bool ListOpen
    {
        get => _listOpen;
        private set
        {
            _listOpen = value;
            OnPropertyChanged(nameof(ListOpen));
            OnPropertyChanged(nameof(ListButtonText));
        }
    }

    public string ListButtonText => ListOpen ? Localizer.Get("Offline.Log.Hide")
        : string.Format(CultureInfo.InvariantCulture, Localizer.Get("Offline.Log.Show"), _connections.Count);

    public RelayCommand ToggleListCommand => _toggleList ??= new RelayCommand(() => ListOpen = !ListOpen);

    public void SetConnections(IReadOnlyList<ConnectionFacts> connections)
    {
        _connections = connections;
        RefreshList();
    }

    private void RefreshList()
    {
        Connections = _connections.Select(c => new ConnectionLine(c, Today())).ToList();
        OnPropertyChanged(nameof(Connections));
        OnPropertyChanged(nameof(NoConnections));
        OnPropertyChanged(nameof(ListButtonText));
    }
}

/// <summary>One row of the list: when, what for, which host; under it how much came back and what did not work.</summary>
public sealed class ConnectionLine(ConnectionFacts facts, DateTime today)
{
    public string Head => $"{WhenText.Stamp(facts.At, today)} · {Localizer.Get("Offline." + facts.Place + ".Name")} · {facts.Host}";

    public string Detail
    {
        get
        {
            var parts = new List<string>();
            if (facts.Times > 1) parts.Add(Format("Offline.Log.Times", facts.Times.ToString(CultureInfo.InvariantCulture)));
            if (facts.Failed >= facts.Times) parts.Add(Localizer.Get("Offline.Log.Failed"));
            else if (facts.Failed > 0) parts.Add(Format("Offline.Log.FailedSome", facts.Failed.ToString(CultureInfo.InvariantCulture)));
            if (facts.Bytes is { } bytes && (bytes > 0 || facts.Failed == 0)) parts.Add(Format("Offline.Log.Got", StorageViewModel.SizeOf(bytes)));
            else if (facts.Bytes is null && facts.Failed == 0) parts.Add(Localizer.Get("Offline.Log.NoSize"));
            return string.Join(" · ", parts);
        }
    }

    private static string Format(string key, string value) => string.Format(CultureInfo.InvariantCulture, Localizer.Get(key), value);
}

/// <summary>One place in 离线与网络: the design's five columns as five lines, so the block fits a narrow window.</summary>
public sealed class NetworkPlaceRow : ObservableObject
{
    private readonly OfflineViewModel _owner;
    private NetworkPlaceFacts _facts;

    internal NetworkPlaceRow(OfflineViewModel owner, NetworkPlace place)
    {
        _owner = owner;
        Place = place;
        _facts = NetworkPlaceFacts.Unknown(place);
        GoCommand = new RelayCommand(() => owner.Go(Place), () => HasLink);
    }

    public NetworkPlace Place { get; }

    public NetworkPlaceFacts Facts => _facts;

    /// <summary>Opens the section with this place's switch.</summary>
    public RelayCommand GoCommand { get; }

    private string Key => "Offline." + Place.ToString();

    public string Name => Localizer.Get(Key + ".Name");

    /// <summary>现在: on, off, or only when clicked; the portal, the web pages and the mail accounts say how often they read when on.</summary>
    public string NowText => _facts.State switch
    {
        NetworkState.OnlyWhenClicked => Localizer.Get("Offline.OnlyWhenClicked"),
        NetworkState.On when Place is NetworkPlace.Portal or NetworkPlace.Web or NetworkPlace.Mail => Localizer.Get("Offline.Daily"),
        NetworkState.On => Localizer.Get("Offline.On"),
        _ when Place == NetworkPlace.Portal => Localizer.Get("Offline.Portal.Off"),
        _ => Localizer.Get("Offline.Off"),
    };

    public bool IsOn => _facts.State == NetworkState.On;

    /// <summary>连到: from the student's settings where it depends on them.</summary>
    public string ToText => Place switch
    {
        NetworkPlace.Cloud => _facts.Address is { } host ? Format("Offline.Cloud.To", host) : Localizer.Get("Offline.Cloud.ToNone"),
        NetworkPlace.Portal => _facts.Address is { } host ? Format("Offline.Portal.To", host) : Localizer.Get("Offline.Portal.ToNone"),
        NetworkPlace.Web => _facts.Count switch
        {
            <= 0 => Localizer.Get("Offline.Web.ToNone"),
            1 => Localizer.Get("Offline.Web.ToOne"),
            var n => Format("Offline.Web.To", n.ToString(CultureInfo.InvariantCulture)),
        },
        NetworkPlace.Update => Localizer.Get("Offline.Update.To"),
        NetworkPlace.Download => _facts.Address is { } hosts ? Format("Offline.Download.To", hosts) : Localizer.Get("Software.Unknown"),
        NetworkPlace.Mail => _facts.Address is { } servers
            ? Format(_facts.Count > 1 ? "Offline.Mail.ToMany" : "Offline.Mail.To", servers)
            : Localizer.Get("Offline.Mail.ToNone"),
        NetworkPlace.SignIn => _facts.Address is { } host ? Format("Offline.SignIn.To", host) : Localizer.Get("Offline.Portal.ToNone"),
        _ => _facts.Address is not { } address ? Localizer.Get("Software.Unknown")
            : Format(_facts.OnThisComputer ? "Offline.Ollama.ToHere" : "Offline.Ollama.ToElsewhere", address),
    };

    /// <summary>发出去: what leaves; an Ollama on another computer is checked first, like the cloud.</summary>
    public string SendsText => Place == NetworkPlace.Ollama
        ? Localizer.Get(_facts.OnThisComputer ? "Offline.Ollama.SendsHere" : "Offline.Ollama.SendsElsewhere")
        : Localizer.Get(Key + ".Sends");

    /// <summary>上次: the one way of writing a time (design 25, R11), or 还没连过.</summary>
    public string LastText => _facts.Last is { } at ? WhenText.Stamp(at, _owner.Today()) : Localizer.Get("Offline.Never");

    /// <summary>Only the places with a switch have a link; the others connect only when clicked, so there is nothing to turn off.</summary>
    public bool HasLink => !NetworkPlaceFacts.OnlyOnClick(Place);

    public string LinkText => HasLink ? Localizer.Get(Key + ".Link") : string.Empty;

    internal void Set(NetworkPlaceFacts facts)
    {
        _facts = facts;
        RefreshText();
    }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(Facts));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(NowText));
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(ToText));
        OnPropertyChanged(nameof(SendsText));
        OnPropertyChanged(nameof(LastText));
        OnPropertyChanged(nameof(LinkText));
    }

    private static string Format(string key, string value) =>
        string.Format(CultureInfo.InvariantCulture, Localizer.Get(key), value);
}
