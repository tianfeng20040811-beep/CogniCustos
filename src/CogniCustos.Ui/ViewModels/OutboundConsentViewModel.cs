using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>What the user answered when asked before flagged text went to the cloud.</summary>
public enum OutboundAnswer
{
    Cancel,
    SendRedacted,
    SendOriginal,
}

/// <summary>One place the local check found: the kind, and a stretch of text before and after redaction.</summary>
public sealed record OutboundSpot(string Kind, string Before, string After);

/// <summary>The question the data source asks before flagged text leaves the device.</summary>
/// <param name="Endpoint">Where it would go (a URL or a provider name).</param>
/// <param name="Original">What would be sent as written (may be long).</param>
/// <param name="Redacted">What "send redacted" sends.</param>
public sealed record OutboundPrompt(string Endpoint, IReadOnlyList<OutboundSpot> Spots, string Original, string Redacted);

/// <summary>One row of the dialog's list: the kind in the user's language, then before and after.</summary>
public sealed class OutboundSpotRow
{
    public OutboundSpotRow(OutboundSpot spot)
    {
        Spot = spot;
        // a kind the interface has no words for (a new rule in the core) shows its own name
        var key = "Privacy.Kind." + spot.Kind;
        KindLabel = Localizer.HasKey(key) ? Localizer.Get(key) : spot.Kind;
    }

    public OutboundSpot Spot { get; }

    public string KindLabel { get; }

    public string Before => Spot.Before;

    public string After => Spot.After;
}

/// <summary>
/// The dialog that stands between flagged text and the cloud (plan C2/C3/C10). It is the only
/// way such text is released, and the release is the user's: send the redacted version (the
/// default), send it as written, or do not send. The core waits on <see cref="AskAsync"/>.
/// </summary>
public sealed class OutboundConsentViewModel : ObservableObject
{
    /// <summary>The list shows this many places; the full text is behind "show everything".</summary>
    public const int MaxSpotsShown = 6;

    private TaskCompletionSource<OutboundAnswer>? _pending;
    private OutboundPrompt? _prompt;
    private bool _isOpen;
    private bool _showFull;
    private string _summary = string.Empty;
    private string _original = string.Empty;
    private string _redacted = string.Empty;
    private int _hiddenSpots;

    public OutboundConsentViewModel()
    {
        SendRedactedCommand = new RelayCommand(() => Answer(OutboundAnswer.SendRedacted));
        SendOriginalCommand = new RelayCommand(() => Answer(OutboundAnswer.SendOriginal));
        CancelCommand = new RelayCommand(() => Answer(OutboundAnswer.Cancel));
        ToggleFullCommand = new RelayCommand(() => ShowFull = !ShowFull);
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>"The local check found 2 … in what is about to go to api.example.com."</summary>
    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public ObservableCollection<OutboundSpotRow> Spots { get; } = [];

    /// <summary>"and 3 more" when the list is cut short.</summary>
    public string MoreText => string.Format(Localizer.Get("Privacy.More"), _hiddenSpots);

    public bool HasMore => _hiddenSpots > 0;

    public string Original
    {
        get => _original;
        private set => Set(ref _original, value);
    }

    public string Redacted
    {
        get => _redacted;
        private set => Set(ref _redacted, value);
    }

    /// <summary>The two complete texts side by side.</summary>
    public bool ShowFull
    {
        get => _showFull;
        set
        {
            if (!Set(ref _showFull, value)) return;
            OnPropertyChanged(nameof(FullToggleText));
        }
    }

    public string FullToggleText => Localizer.Get(_showFull ? "Privacy.HideAll" : "Privacy.ShowAll");

    public RelayCommand SendRedactedCommand { get; }

    public RelayCommand SendOriginalCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand ToggleFullCommand { get; }

    /// <summary>
    /// Show the question and wait for the answer. A question still open is answered "cancel"
    /// first: the core asks one at a time, so that only happens if something went wrong.
    /// </summary>
    public Task<OutboundAnswer> AskAsync(OutboundPrompt prompt)
    {
        _pending?.TrySetResult(OutboundAnswer.Cancel);
        _pending = new TaskCompletionSource<OutboundAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);

        _prompt = prompt;
        ShowFull = false;
        Fill();
        Original = prompt.Original;
        Redacted = prompt.Redacted;
        IsOpen = true;
        return _pending.Task;
    }

    /// <summary>The language changed while the question is on screen: say it again in the new one.</summary>
    public void RefreshText()
    {
        Fill();
        OnPropertyChanged(nameof(FullToggleText));
    }

    private void Fill()
    {
        Spots.Clear();
        if (_prompt is not { } prompt)
        {
            Summary = string.Empty;
            return;
        }

        foreach (var spot in prompt.Spots.Take(MaxSpotsShown)) Spots.Add(new OutboundSpotRow(spot));
        _hiddenSpots = Math.Max(0, prompt.Spots.Count - MaxSpotsShown);
        Summary = string.Format(Localizer.Get("Privacy.Summary"), HostOf(prompt.Endpoint), prompt.Spots.Count);
        OnPropertyChanged(nameof(MoreText));
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(FullToggleText));
    }

    private void Answer(OutboundAnswer answer)
    {
        var pending = _pending;
        _pending = null;
        IsOpen = false;
        pending?.TrySetResult(answer);
    }

    private static string HostOf(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : endpoint;
}
