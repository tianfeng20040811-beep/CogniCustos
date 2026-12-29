namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-7 C: made-up facts for 离线与网络 (made-up hosts under example.edu); nothing here connects.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>What 离线与网络 shows; a test sets other facts.</summary>
    public IReadOnlyList<NetworkPlaceFacts> NetworkPlacesShown { get; set; } =
    [
        new(NetworkPlace.Cloud, NetworkState.On, "api.example.edu", Last: new DateTime(2026, 12, 18, 9, 41, 0)),
        new(NetworkPlace.Portal, NetworkState.Off, "portal.example.edu", Last: new DateTime(2026, 12, 17, 20, 5, 0)),
        new(NetworkPlace.Web, NetworkState.On, Count: 2, Last: new DateTime(2026, 12, 18, 8, 2, 0)),
        new(NetworkPlace.Update, NetworkState.OnlyWhenClicked),
        new(NetworkPlace.Download, NetworkState.OnlyWhenClicked, "huggingface.co", Last: new DateTime(2026, 12, 2, 14, 30, 0)),
        new(NetworkPlace.Mail, NetworkState.On, "imap.example.edu", Count: 1),
        new(NetworkPlace.SignIn, NetworkState.OnlyWhenClicked, "portal.example.edu", Last: new DateTime(2026, 12, 17, 20, 4, 0)),
        new(NetworkPlace.Ollama, NetworkState.Off, "127.0.0.1:11434"),
    ];

    /// <summary>The connections 离线与网络 lists; made up.</summary>
    public IReadOnlyList<ConnectionFacts> ConnectionsShown { get; set; } =
    [
        new(new DateTime(2026, 12, 18, 9, 41, 0), NetworkPlace.Cloud, "api.example.edu", Bytes: 2_310),
        new(new DateTime(2026, 12, 18, 8, 2, 0), NetworkPlace.Web, "news.example.edu", 2, 84_500, 1),
        new(new DateTime(2026, 12, 17, 20, 5, 0), NetworkPlace.Portal, "portal.example.edu", 14, 3_460_000),
        new(new DateTime(2026, 12, 17, 20, 4, 0), NetworkPlace.SignIn, "portal.example.edu"),
    ];

    public IReadOnlyList<ConnectionFacts> Connections(int count) => ConnectionsShown.Take(count).ToList();

    /// <summary>How many times 离线与网络 read its facts (tests read it).</summary>
    public int NetworkPlacesRead { get; private set; }

    public IReadOnlyList<NetworkPlaceFacts> NetworkPlaces()
    {
        NetworkPlacesRead++;
        return NetworkPlacesShown;
    }
}
