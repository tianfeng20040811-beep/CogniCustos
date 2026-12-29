namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 C: the places that connect out, in the order Settings › 离线与网络 lists them. Ollama comes last, on its own row,
/// because it is normally on this computer. Each one is stamped where its requests start (Core's <c>NetworkContacts</c>), and the
/// UI tests hold the list of source files that use the network, so a new one cannot come in without a row here.
/// </summary>
public enum NetworkPlace
{
    Cloud,
    Portal,
    Web,
    Update,
    Download,
    Mail,
    SignIn,
    Ollama,
}

/// <summary>Whether a place connects on its own now: turned on, turned off, or only ever when the student clicks.</summary>
public enum NetworkState
{
    On,
    Off,
    OnlyWhenClicked,
}

/// <param name="Place">Which place.</param>
/// <param name="State">On, off, or only when clicked.</param>
/// <param name="Address">
/// Where it connects, when that comes from the student's settings: the cloud account's host, the portal's host, the mail servers,
/// the sites models come from, the Ollama address. Null when nothing is set.
/// </param>
/// <param name="Count">Web pages: how many were added. Mail: how many receiving servers.</param>
/// <param name="OnThisComputer">Ollama: its address is this computer.</param>
/// <param name="Last">When it last connected, to the minute; null when it has not.</param>
public sealed record NetworkPlaceFacts(NetworkPlace Place, NetworkState State, string? Address = null, int Count = 0,
    bool OnThisComputer = true, DateTime? Last = null)
{
    /// <summary>The places that only connect when the student clicks something.</summary>
    public static bool OnlyOnClick(NetworkPlace place) =>
        place is NetworkPlace.Update or NetworkPlace.Download or NetworkPlace.SignIn;

    /// <summary>What a source that cannot tell shows: off, or only when clicked; nothing set; never connected.</summary>
    public static NetworkPlaceFacts Unknown(NetworkPlace place) =>
        new(place, OnlyOnClick(place) ? NetworkState.OnlyWhenClicked : NetworkState.Off);
}

/// <summary>Connections to one host that followed each other, for the list under 离线与网络: never what they carried.</summary>
/// <param name="Bytes">What was received in all; null when it cannot be known.</param>
/// <param name="Failed">How many of <paramref name="Times"/> did not end well.</param>
public sealed record ConnectionFacts(DateTime At, NetworkPlace Place, string Host, int Times = 1, long? Bytes = null, int Failed = 0);

public partial interface IShellDataSource
{
    /// <summary>The newest connections out of this computer, the newest first.</summary>
    IReadOnlyList<ConnectionFacts> Connections(int count) => [];

    /// <summary>Design 45, 1-7 C: the facts for 离线与网络, read each time the section opens. Reading them connects to nothing.</summary>
    IReadOnlyList<NetworkPlaceFacts> NetworkPlaces() => [];
}
