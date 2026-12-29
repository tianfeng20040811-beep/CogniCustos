using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One recording above the knowledge base: how far it is, and what can be done with it (design 47, 3-7).</summary>
public sealed class LectureRow : ObservableObject
{
    private LectureInfo _info;
    private bool _armed;

    internal LectureRow(LectureInfo info, IShellDataSource source, Action<LectureRow> open, Action refresh)
    {
        _info = info;
        StopCommand = new RelayCommand(() => { source.LectureStop(Info.Id); refresh(); });
        ResumeCommand = new RelayCommand(() => { source.LectureResume(Info.Id); refresh(); });
        OpenCommand = new RelayCommand(() => open(this));
        DiscardCommand = new RelayCommand(() =>
        {
            // an hour of work is behind it: the first press only asks
            if (!_armed) { Armed = true; return; }
            source.LectureDiscard(Info.Id);
            refresh();
        });
    }

    public LectureInfo Info
    {
        get => _info;
        internal set
        {
            if (_info == value) return;
            if (_info.State != value.State) _armed = false;
            _info = value;
            RefreshText();
        }
    }

    public string Name => Info.Name;

    public string State => Info.State switch
    {
        LectureState.Running => string.Format(Localizer.Get("Lecture.Row.Running"), Info.DoneMinutes, Info.Minutes),
        LectureState.Waiting => Localizer.Get("Lecture.Row.Waiting"),
        LectureState.Stopped => string.Format(Localizer.Get("Lecture.Row.Stopped"), Info.DoneMinutes, Info.Minutes),
        _ => Localizer.Get(Info.Empty ? "Lecture.Row.Nothing" : "Lecture.Row.Ready"),
    };

    public string Failure => Info.Failure;
    public bool HasFailure => Info.Failure.Length > 0;

    public bool ShowsProgress => Info.State is LectureState.Running or LectureState.Stopped;
    public double Progress => Info.Minutes > 0 ? Math.Min(100, 100.0 * Info.DoneMinutes / Info.Minutes) : 0;

    public bool CanStop => Info.State is LectureState.Running or LectureState.Waiting;
    public bool CanResume => Info.State == LectureState.Stopped;
    public bool CanOpen => Info is { State: LectureState.Ready, Empty: false };

    public bool Armed
    {
        get => _armed;
        private set
        {
            if (Set(ref _armed, value)) OnPropertyChanged(nameof(DiscardText));
        }
    }

    public string DiscardText => Localizer.Get(_armed ? "Lecture.Discard.Confirm" : "Lecture.Discard");

    public RelayCommand StopCommand { get; }
    public RelayCommand ResumeCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand DiscardCommand { get; }

    internal void RefreshText()
    {
        foreach (var name in new[]
                 {
                     nameof(Info), nameof(Name), nameof(State), nameof(Failure), nameof(HasFailure), nameof(ShowsProgress), nameof(Progress), nameof(CanStop),
                     nameof(CanResume), nameof(CanOpen), nameof(Armed), nameof(DiscardText),
                 })
            OnPropertyChanged(name);
    }
}

/// <summary>A recording in the question before the start (R1).</summary>
public sealed class LectureOfferRow(LectureOffer offer)
{
    public LectureOffer Offer { get; } = offer;
    public string Name => Offer.Name;
    public bool Failed => Offer.Problem.Length > 0;
    public string Problem => Offer.Problem;
    public string Time => Failed ? string.Empty : string.Format(Localizer.Get("Lecture.Start.Time"), Offer.Minutes, Offer.EstimateMinutes);
}

/// <summary>One minute of the text being read (R7).</summary>
public sealed class LectureMinuteRow : ObservableObject
{
    private bool _dropped;

    internal LectureMinuteRow(LectureMinute minute, Action changed)
    {
        Minute = minute;
        ToggleCommand = new RelayCommand(() =>
        {
            _dropped = !_dropped;
            OnPropertyChanged(nameof(Dropped));
            OnPropertyChanged(nameof(Kept));
            OnPropertyChanged(nameof(ToggleText));
            changed();
        });
    }

    public LectureMinute Minute { get; }
    public string Heading => string.Format(Localizer.Get("Lecture.Minute"), Minute.Minute);
    public string Text => Minute.Text;
    public bool Dropped => _dropped;
    public bool Kept => !_dropped;
    public string ToggleText => Localizer.Get(_dropped ? "Lecture.Minute.Back" : "Lecture.Minute.Drop");
    public RelayCommand ToggleCommand { get; }
}

/// <summary>
/// Design 47, 3-7: recordings turned into text. The question before the start, the rows above the knowledge base while it goes on,
/// and the reading of the finished text, which is what puts it into the knowledge base.
/// </summary>
public sealed class LecturesViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Action<KnowledgeImported> _kept;
    private readonly Action<LectureRow> _over;
    private LectureRow? _reading;
    private string _name = string.Empty;
    private string _failure = string.Empty;
    private bool _busy;
    private SpeechLanguageItem? _language;

    /// <param name="over">A recording that was worked on is through, or broke off; not called when the student stopped it.</param>
    public LecturesViewModel(IShellDataSource source, Action<KnowledgeImported> kept, Action<LectureRow> over)
    {
        _source = source;
        _kept = kept;
        _over = over;
        StartCommand = new RelayCommand(Start, () => CanStart);
        CancelCommand = new RelayCommand(() => { Offers.Clear(); NotifyOffers(); });
        KeepCommand = new RelayCommand(() => _ = KeepAsync(), () => CanKeep);
        LaterCommand = new RelayCommand(() => Close(), () => !_busy);
        source.LecturesChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    // ---------- before the start ----------

    public ObservableCollection<LectureOfferRow> Offers { get; } = [];

    public bool IsAsking => Offers.Count > 0;

    public bool CanStart => Offers.Any(o => !o.Failed);

    /// <summary>What is spoken: a lecture need not be in the language the student speaks to the program.</summary>
    public IReadOnlyList<SpeechLanguageItem> Languages { get; private set; } = [];

    public SpeechLanguageItem? Language
    {
        get => _language;
        set
        {
            if (value is not null) Set(ref _language, value); // the list being replaced clears it
        }
    }

    public RelayCommand StartCommand { get; }
    public RelayCommand CancelCommand { get; }

    internal async Task AskAsync(IReadOnlyList<string> paths)
    {
        // opening a long mp3 to learn its length takes a moment
        var offers = await Task.Run(() => paths.Select(_source.OfferLecture).ToList()).ConfigureAwait(true);
        Offers.Clear();
        foreach (var offer in offers) Offers.Add(new LectureOfferRow(offer));
        Languages = IShellDataSource.SpeechLanguageKeys.Select(k => new SpeechLanguageItem(k, Localizer.Get("Settings.Speech.Language." + k))).ToList();
        _language = Languages[0];
        OnPropertyChanged(nameof(Languages));
        OnPropertyChanged(nameof(Language));
        NotifyOffers();
    }

    private void Start()
    {
        foreach (var offer in Offers.Where(o => !o.Failed)) _source.LectureStart(offer.Offer.Path, Language?.Key ?? "auto");
        Offers.Clear();
        NotifyOffers();
        Refresh();
    }

    private void NotifyOffers()
    {
        OnPropertyChanged(nameof(IsAsking));
        OnPropertyChanged(nameof(CanStart));
        StartCommand.RaiseCanExecuteChanged();
    }

    // ---------- while it goes on ----------

    public ObservableCollection<LectureRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool IsRunning => Rows.Any(r => r.Info.State == LectureState.Running);

    public void Refresh()
    {
        IReadOnlyList<LectureInfo> now;
        try { now = _source.Lectures(); }
        catch (Exception) { return; } // the rows stay as they were
        for (var i = Rows.Count - 1; i >= 0; i--)
            if (now.All(l => l.Id != Rows[i].Info.Id)) Rows.RemoveAt(i);
        foreach (var info in now)
        {
            if (Rows.FirstOrDefault(r => r.Info.Id == info.Id) is not { } row)
            {
                Rows.Add(new LectureRow(info, _source, Open, Refresh));
                continue;
            }

            var worked = row.Info.State is LectureState.Running or LectureState.Waiting;
            row.Info = info;
            if (worked && (info.State == LectureState.Ready || info is { State: LectureState.Stopped, Failure.Length: > 0 })) _over(row);
        }

        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsRunning));
    }

    // ---------- reading the text ----------

    public ObservableCollection<LectureMinuteRow> Minutes { get; } = [];

    public bool IsReading => _reading is not null;

    public string Name
    {
        get => _name;
        set
        {
            if (!Set(ref _name, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(CanKeep));
            KeepCommand.RaiseCanExecuteChanged();
        }
    }

    public string Failure
    {
        get => _failure;
        private set
        {
            if (Set(ref _failure, value)) OnPropertyChanged(nameof(HasFailure));
        }
    }

    public bool HasFailure => _failure.Length > 0;

    public bool CanKeep => !_busy && _name.Trim().Length > 0 && Minutes.Any(m => m.Kept);

    public RelayCommand KeepCommand { get; }
    public RelayCommand LaterCommand { get; }

    private void Open(LectureRow row)
    {
        Minutes.Clear();
        foreach (var minute in _source.LectureMinutes(row.Info.Id)) Minutes.Add(new LectureMinuteRow(minute, NotifyKeep));
        _reading = row;
        Failure = string.Empty;
        Name = System.IO.Path.GetFileNameWithoutExtension(row.Name);
        OnPropertyChanged(nameof(IsReading));
        NotifyKeep();
    }

    private async Task KeepAsync()
    {
        if (!CanKeep || _reading is not { } row) return;
        SetBusy(true);
        KnowledgeImportResult result;
        try
        {
            result = await _source.LectureKeepAsync(row.Info.Id, Name.Trim(), Minutes.Where(m => m.Kept).Select(m => m.Minute.Minute).ToList()).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new KnowledgeImportResult([], [], Localizer.Reason(ex));
        }

        SetBusy(false);
        if (result.Imported.FirstOrDefault() is not { } stored)
        {
            Failure = string.Format(Localizer.Get("Import.Failed"), result.Failure ?? "?"); // the text stays where it was
            return;
        }

        Close();
        Refresh();
        _kept(stored);
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        LaterCommand.RaiseCanExecuteChanged();
        NotifyKeep();
    }

    private void Close()
    {
        _reading = null;
        Minutes.Clear();
        OnPropertyChanged(nameof(IsReading));
    }

    private void NotifyKeep()
    {
        OnPropertyChanged(nameof(CanKeep));
        KeepCommand.RaiseCanExecuteChanged();
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => Failure = string.Empty;

    internal void RefreshText()
    {
        Refresh();
        foreach (var row in Rows) row.RefreshText();
    }
}
