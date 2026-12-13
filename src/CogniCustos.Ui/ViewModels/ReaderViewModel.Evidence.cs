using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R26: one point and its source line (E7, E8 or E13); E7 jumps to the page.</summary>
public sealed class ReaderEvidenceRow
{
    internal ReaderEvidenceRow(ReaderEvidencePoint point, int page, Action<int> jump, string source = "")
    {
        IsCrossLanguage = point.State != ReaderEvidenceStates.Found && point.State != ReaderEvidenceStates.Repeated
                          && EvidenceLanguage.Crosses(point.Text, source);
        Index = point.Index;
        Point = Clip(point.Text, 60);
        State = point.State;
        Quote = point.Quote;
        Line = point.State switch
        {
            ReaderEvidenceStates.Found => string.Format(Localizer.Get("Reader.Evidence.Source"), Clip(point.Quote, 80)),
            ReaderEvidenceStates.Repeated => Localizer.Get("Reader.Evidence.Repeated"),
            _ when IsCrossLanguage => EvidenceLanguage.Line(point.Text),
            _ => Localizer.Get("Reader.Evidence.NotFound"),
        };
        JumpCommand = new RelayCommand(() => jump(page), () => IsFound);
    }

    public int Index { get; }
    public string Point { get; }
    public string State { get; }
    public string Quote { get; }
    public string Line { get; }
    public bool IsFound => State == ReaderEvidenceStates.Found;
    public bool IsMissing => !IsFound;

    /// <summary>12-10 walk-through ruling: not found because it is written in the other language.</summary>
    public bool IsCrossLanguage { get; }
    public string? Tip => IsFound ? Quote : null;
    public RelayCommand JumpCommand { get; }

    private static string Clip(string text, int max)
    {
        var t = text.Replace("\r", "").Replace('\n', ' ').Trim();
        return t.Length <= max ? t : t[..max] + "…";
    }
}

/// <summary>Design 27, R26–R30: what an exchange keeps about its supporting sentences.</summary>
public sealed partial class ReaderExchange
{
    private bool _looking;
    private ReaderEvidenceResult? _evidence;
    private bool _noModel;

    public (double X0, double Y0, double X1, double Y1) Box { get; init; }
    public string ModelId { get; init; } = string.Empty;
    public bool Cloud { get; init; }

    /// <summary>R21: the points cut from the result (empty: nothing to look up).</summary>
    public IReadOnlyList<string> Points { get; init; } = [];

    /// <summary>R20: a translation is not looked up (E6).</summary>
    public bool IsTranslation => ActionId == ReaderActionIds.Translate;

    /// <summary>Design 27, 10.3 (P2): an answer to a typed question; it carries the label and 对照原文 but is not looked up by itself.</summary>
    public bool Typed { get; init; }

    /// <summary>Quick-action results and, since 10.3, typed questions carry the label.</summary>
    public bool HasEvidenceLabel => ActionId.Length > 0 || Typed;

    public ObservableCollection<ReaderEvidenceRow> EvidenceRows { get; } = [];
    public bool HasEvidenceRows => EvidenceRows.Count > 0;
    public ReaderEvidenceResult? Evidence => _evidence;

    public bool IsLooking
    {
        get => _looking;
        internal set
        {
            if (!Set(ref _looking, value)) return;
            EvidenceChanged();
        }
    }

    public string LookingText => string.Format(Localizer.Get("Reader.Evidence.Looking"), Page);
    public string SkipText => Localizer.Get("Reader.Evidence.Skip");
    public string CompareText => Localizer.Get("Reader.Evidence.Compare");

    /// <summary>R27: E6, E3 (with E4), or E5; empty while looking.</summary>
    public string EvidenceLabel
    {
        get
        {
            if (IsTranslation) return Localizer.Get("Reader.Evidence.Translation");
            if (_looking) return string.Empty;
            // design 33, R59: an answer approach says it is a drafted method (Q5), with Q4 once compared
            if (IsFlow)
                return _evidence is not { } f || f.Outcome == ReaderEvidenceOutcomes.NotChecked
                    ? Localizer.Get("Reader.Flow.NotChecked")
                    : string.Format(Localizer.Get("Reader.Flow.Checked"), Localizer.Get("Reader.Flow.NotChecked"), f.Found,
                        f.Points.Count(p => p.State != ReaderEvidenceStates.Repeated), Page);
            if (_evidence is not { } e || e.Outcome == ReaderEvidenceOutcomes.NotChecked)
                return Localizer.Get("Reader.Evidence.NotChecked");
            // 12-10 walk-through ruling: points in the other language are counted apart
            var crossed = e.Points.Count(p => p.State is not (ReaderEvidenceStates.Repeated or ReaderEvidenceStates.Found or ReaderEvidenceStates.NotAsked)
                                              && EvidenceLanguage.Crosses(p.Text, Excerpt));
            var counted = e.Points.Count(p => p.State != ReaderEvidenceStates.Repeated) - crossed;
            var text = string.Format(Localizer.Get("Reader.Evidence.Checked"), e.Found, counted, Page) + EvidenceLanguage.CountNote(crossed);
            if (e.TimedOut && e.NotLookedUp > 0) text += " " + string.Format(Localizer.Get("Reader.Evidence.TimeOut"), e.NotLookedUp);
            if (e.Extra > 0) text += " " + string.Format(Localizer.Get("Reader.Evidence.More"), e.Extra);
            return text;
        }
    }

    /// <summary>R27: E10, and E11 when the page's words were read from a picture.</summary>
    public string? EvidenceTip => IsTranslation ? null
        : Localizer.Get("Reader.Evidence.Tip") + (_evidence?.PictureText == true ? " " + Localizer.Get("Reader.Evidence.Picture") : string.Empty);

    /// <summary>R27: 对照原文 with E5, unless there is nothing to look up or no local model.</summary>
    public bool CanCompare => !IsTranslation && !_looking && !_noModel && Points.Count > 0
                              && (_evidence is null || _evidence.Outcome == ReaderEvidenceOutcomes.NotChecked);

    public RelayCommand? SkipCommand { get; internal set; }
    public RelayCommand? CompareCommand { get; internal set; }

    internal void SetEvidence(ReaderEvidenceResult? result, bool noModel, Action<int> jump)
    {
        _evidence = result;
        _noModel = noModel;
        EvidenceRows.Clear();
        if (result is not null)
            foreach (var point in result.Points.Where(p => p.State != ReaderEvidenceStates.NotAsked))
                EvidenceRows.Add(new ReaderEvidenceRow(point, Page, jump, Excerpt));
        EvidenceChanged();
    }

    private void EvidenceChanged()
    {
        OnPropertyChanged(nameof(IsLooking));
        OnPropertyChanged(nameof(EvidenceLabel));
        OnPropertyChanged(nameof(EvidenceTip));
        OnPropertyChanged(nameof(CanCompare));
        OnPropertyChanged(nameof(HasEvidenceRows));
        OnPropertyChanged(nameof(MapLabel));
        OnPropertyChanged(nameof(Evidence));
    }
}

/// <summary>Design 27, R20 and R28: after a quick-action result, the look-up runs by itself (15 seconds at most, can be skipped).</summary>
public sealed partial class ReaderViewModel
{
    public static readonly TimeSpan EvidenceLimit = TimeSpan.FromSeconds(15);

    private CancellationTokenSource? _evidenceCts;
    private ReaderExchange? _evidenceFor;

    /// <summary>R31: E12, read when a result comes; null: on.</summary>
    public Func<bool>? LoadAutoEvidence { get; set; }

    /// <summary>R20: the built-in text and map actions run it by themselves; translation never; custom ones only by the button.</summary>
    private static bool RunsByItself(string actionId) =>
        actionId != ReaderActionIds.Translate && ReaderActionIds.BuiltIn.Contains(actionId);

    private void WireEvidence(ReaderExchange exchange)
    {
        exchange.SkipCommand = new RelayCommand(() =>
        {
            if (_evidenceFor == exchange) _evidenceCts?.Cancel();
        });
        exchange.CompareCommand = new RelayCommand(() => _ = LookUpAsync(exchange));
        exchange.SetEvidence(null, false, JumpToSource);
        if (exchange.IsTranslation || exchange.Points.Count == 0) return;
        if (RunsByItself(exchange.ActionId) && (LoadAutoEvidence?.Invoke() ?? true)) _ = LookUpAsync(exchange);
    }

    /// <summary>R28: one look-up at a time; a new one gives up the old one (which stays E5).</summary>
    public async Task LookUpAsync(ReaderExchange exchange)
    {
        if (_service is not { } service || exchange.Points.Count == 0 || exchange.IsTranslation) return;
        _evidenceCts?.Cancel();
        _evidenceCts?.Dispose();
        _evidenceCts = new CancellationTokenSource();
        var ct = _evidenceCts.Token;
        var session = _session;
        _evidenceFor = exchange;
        exchange.IsLooking = true;
        ReaderEvidenceResult? result = null;
        try
        {
            var (x0, y0, x1, y1) = exchange.Box;
            result = await Task.Run(() => service.EvidenceAsync(exchange.Page, x0, y0, x1, y1, exchange.Points, exchange.ModelId, exchange.Cloud,
                EvidenceLimit, ct), ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // skipped, closed, or another result came: E5 with the button
        }
        catch (Exception ex)
        {
            if (session == _session) Status = ex.Message;
        }
        finally
        {
            if (session == _session)
            {
                if (_evidenceFor == exchange) _evidenceFor = null;
                exchange.IsLooking = false;
                exchange.SetEvidence(result, result is { NoModel: true, Outcome: ReaderEvidenceOutcomes.NotChecked }, JumpToSource);
            }
        }
    }

    /// <summary>R26: a source line jumps to its page; the place on the page is not marked (E9).</summary>
    private void JumpToSource(int page)
    {
        if (MapView.IsOpen) MapView.Close();
        GoToPage(page);
        Notice = string.Format(Localizer.Get("Reader.Evidence.NoPlace"), page);
    }

    /// <summary>Closing, or another file: a look-up in progress is given up.</summary>
    private void StopEvidence()
    {
        _evidenceCts?.Cancel();
        _evidenceFor = null;
    }
}
