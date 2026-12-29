using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R26: one point and its source line (E7, E8 or E13); E7 jumps to the page. Design 43, R11: so does a sentence
/// that may be the one, in grey.</summary>
public sealed class ReaderEvidenceRow
{
    internal ReaderEvidenceRow(ReaderEvidencePoint point, int page, Action<int, string> jump, string source = "")
    {
        IsCrossLanguage = point.State is not (ReaderEvidenceStates.Found or ReaderEvidenceStates.Repeated or ReaderEvidenceStates.Possible)
                          && EvidenceLanguage.Crosses(point.Text, source);
        Index = point.Index;
        Point = Clip(Bare(point.Text), 60);
        State = point.State;
        Quote = point.Quote;
        Line = point.State switch
        {
            ReaderEvidenceStates.Found => string.Format(Localizer.Get("Reader.Evidence.Source"), Clip(point.Quote, 80)),
            ReaderEvidenceStates.Possible => string.Format(Localizer.Get("Reader.Evidence.Possible"), Clip(point.Quote, 80)),
            ReaderEvidenceStates.Repeated => Localizer.Get("Reader.Evidence.Repeated"),
            _ => Localizer.Get("Reader.Evidence.NotFound"),
        };
        Tip = IsFound ? point.Quote
            : !IsPossible ? null
            : Clip(point.Quote, 80).EndsWith('…') ? point.Quote + "\n" + Localizer.Get("Reader.Evidence.PossibleTip")
            : Localizer.Get("Reader.Evidence.PossibleTip");
        JumpCommand = new RelayCommand(() => jump(page, Quote), () => HasSentence);
    }

    public int Index { get; }
    public string Point { get; }
    public string State { get; }
    public string Quote { get; }
    public string Line { get; }
    public bool IsFound => State == ReaderEvidenceStates.Found;

    /// <summary>Design 43, R10: "可能是这一句".</summary>
    public bool IsPossible => State == ReaderEvidenceStates.Possible;

    /// <summary>A sentence of the page is shown, and a click goes to it.</summary>
    public bool HasSentence => IsFound || IsPossible;
    public bool IsMissing => !HasSentence;

    /// <summary>The line in what is copied out (.txt, .md, a knowledge note), the sentence in full; null when there is none.</summary>
    public string? SentenceLine => HasSentence
        ? string.Format(Localizer.Get(IsFound ? "Reader.Evidence.Source" : "Reader.Evidence.Possible"), Quote)
        : null;

    /// <summary>12-10 walk-through ruling: not found because it is written in the other language. Such a point gets no row (12-24:
    /// the same line under every point says nothing new); the label counts it.</summary>
    public bool IsCrossLanguage { get; }
    public string? Tip { get; }
    public RelayCommand JumpCommand { get; }

    /// <summary>Walk of 12-29: words a model writes in bold are bold in the answer above; in the list of points they stood between stars.</summary>
    private static string Bare(string text) => BoldMarks.Replace(HeadingMark.Replace(text, string.Empty), "$1");
    private static readonly Regex BoldMarks = new(@"(?<![A-Za-z0-9)*])\*\*(?=\S)(.+?)(?<=\S)\*\*(?![A-Za-z0-9(*])", RegexOptions.CultureInvariant);
    private static readonly Regex HeadingMark = new(@"^\s*#{1,6}\s+", RegexOptions.CultureInvariant);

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
    private Action<int, string> _jump = (_, _) => { };
    private readonly Dictionary<MindMapNode, string> _termsHere = new(ReferenceEqualityComparer.Instance);
    private int _termsLooked;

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
                    : EvidenceLanguage.Counted(f.Found, f.Possible, Crossed(f), f.Points.Count(p => p.State != ReaderEvidenceStates.Repeated), Page, flow: true);
            // design 43, R15: a map of short names has no point to look up; what was looked for is said instead
            if (TermsOnly) return string.Format(Localizer.Get("Reader.Evidence.TermsOnly"), _termsHere.Count, _termsLooked);
            if (_evidence is not { } e || e.Outcome == ReaderEvidenceOutcomes.NotChecked)
                return Localizer.Get("Reader.Evidence.NotChecked");
            // 12-10 walk-through ruling: points in the other language are counted apart
            var text = EvidenceLanguage.Counted(e.Found, e.Possible, Crossed(e), e.Points.Count(p => p.State != ReaderEvidenceStates.Repeated), Page);
            if (e.TimedOut && e.NotLookedUp > 0) text += " " + string.Format(Localizer.Get("Reader.Evidence.TimeOut"), e.NotLookedUp);
            if (e.Extra > 0) text += " " + string.Format(Localizer.Get("Reader.Evidence.More"), e.Extra);
            return text;

            int Crossed(ReaderEvidenceResult r) => r.Points.Count(p => p.State is not (ReaderEvidenceStates.Repeated or ReaderEvidenceStates.Found
                                                      or ReaderEvidenceStates.NotAsked or ReaderEvidenceStates.Possible) && EvidenceLanguage.Crosses(p.Text, Excerpt));
        }
    }

    /// <summary>R27: E10, and E11 when the page's words were read from a picture.</summary>
    public string? EvidenceTip => IsTranslation || TermsOnly ? null
        : Localizer.Get("Reader.Evidence.Tip") + (_evidence?.PictureText == true ? " " + Localizer.Get("Reader.Evidence.Picture") : string.Empty);

    /// <summary>R27: 对照原文 with E5, unless there is nothing to look up or no local model.</summary>
    public bool CanCompare => !IsTranslation && !_looking && !_noModel && Points.Count > 0
                              && (_evidence is null || _evidence.Outcome == ReaderEvidenceOutcomes.NotChecked);

    public RelayCommand? SkipCommand { get; internal set; }
    public RelayCommand? CompareCommand { get; internal set; }

    /// <summary>Design 43, R15: a map with nothing to look up whose short nodes were looked for on the page.</summary>
    public bool TermsOnly => IsMap && !IsFlow && Points.Count == 0 && _termsLooked > 0;

    /// <summary>Design 43, R14: what the page has for a short node of the map; empty when nothing is to be said.</summary>
    internal string TermHere(MindMapNode node) => _termsHere.GetValueOrDefault(node, string.Empty);

    /// <summary>Design 43, R13: the short nodes and what <see cref="IReaderService.TermsOnPage"/> gave for each.</summary>
    internal void SetTerms(IReadOnlyList<MindMapNode> nodes, IReadOnlyList<string?> here)
    {
        _termsHere.Clear();
        _termsLooked = here.Count(h => h is not null);
        foreach (var (node, words) in nodes.Zip(here))
            if (!string.IsNullOrEmpty(words)) _termsHere[node] = words;
        RebuildRows();
    }

    /// <summary>After a language switch: the source lines and the label say the same in the other language.</summary>
    private void RefreshEvidenceText()
    {
        if (_evidence is not null) SetEvidence(_evidence, _noModel, _jump);
        else EvidenceChanged();
        OnPropertyChanged(nameof(LookingText));
        OnPropertyChanged(nameof(SkipText));
        OnPropertyChanged(nameof(CompareText));
        if (_termsHere.Count > 0) RebuildRows();
    }

    internal void SetEvidence(ReaderEvidenceResult? result, bool noModel, Action<int, string> jump)
    {
        _evidence = result;
        _noModel = noModel;
        _jump = jump;
        EvidenceRows.Clear();
        if (result is not null)
            foreach (var point in result.Points.Where(p => p.State != ReaderEvidenceStates.NotAsked))
                if (new ReaderEvidenceRow(point, Page, jump, Excerpt) is { IsCrossLanguage: false } row) EvidenceRows.Add(row);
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
        RefreshQuiz(); // design 47, 3-2 R5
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

    private Task WireEvidence(ReaderExchange exchange)
    {
        exchange.SkipCommand = new RelayCommand(() =>
        {
            if (_evidenceFor == exchange) _evidenceCts?.Cancel();
        });
        exchange.CompareCommand = new RelayCommand(() => _ = LookUpAsync(exchange));
        // design 43, R13 and R16: the map's short names, looked for by the program at once
        if (exchange is { IsFlow: false, Map: { } map } && _service is { } service && ReaderItems.ShortNodes(map.Root) is { Count: > 0 } nodes)
            exchange.SetTerms(nodes, service.TermsOnPage(exchange.Page, nodes.Select(n => n.Text).ToList()));
        exchange.SetEvidence(null, false, JumpToSource);
        if (exchange.IsTranslation || exchange.Points.Count == 0) return Task.CompletedTask;
        return RunsByItself(exchange.ActionId) && (LoadAutoEvidence?.Invoke() ?? true) ? LookUpAsync(exchange) : Task.CompletedTask;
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
            if (session == _session) Status = Localizer.Reason(ex);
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

    private IReadOnlyList<PageArea> _sourceAreas = [];

    /// <summary>R26: where the source sentence last jumped to stands on the page shown; gone with the next page or box.</summary>
    public IReadOnlyList<PageArea> SourceAreas
    {
        get => _sourceAreas;
        private set
        {
            if (_sourceAreas.Count == 0 && value.Count == 0) return;
            _sourceAreas = value;
            OnPropertyChanged(nameof(SourceAreas));
        }
    }

    /// <summary>R26: a source line jumps to its page and marks the sentence there; a place that is not known is said (E9).</summary>
    private void JumpToSource(int page, string quote)
    {
        if (MapView.IsOpen) MapView.Close();
        GoToPage(page);
        IReadOnlyList<PageArea> areas;
        try
        {
            areas = _service?.PlaceOf(page, quote) ?? [];
        }
        catch (Exception)
        {
            areas = [];
        }

        SourceAreas = areas;
        Notice = areas.Count > 0 ? string.Empty : string.Format(Localizer.Get("Reader.Evidence.NoPlace"), page);
    }

    /// <summary>Closing, or another file: a look-up in progress is given up.</summary>
    private void StopEvidence()
    {
        _evidenceCts?.Cancel();
        StopMarking();
        StopHints(); // design 47, 3-2
        _evidenceFor = null;
    }
}
