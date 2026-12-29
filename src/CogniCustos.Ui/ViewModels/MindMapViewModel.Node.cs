using System.Collections.ObjectModel;
using System.Text;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 33, R15 and 4.1: one point on a node card, its source line (E7 or E8) and 「看原文」.</summary>
public sealed class MindMapNodeRow
{
    internal MindMapNodeRow(ReaderNodePoint point, Action? show, string source = "", int page = 0)
    {
        Text = point.Text;
        Quote = point.Quote;
        IsFromPage = point.FromPage;
        IsFound = point.Found && !IsFromPage;
        IsPossible = point.Possible && !point.Found && !IsFromPage;
        IsCrossLanguage = !HasSentence && EvidenceLanguage.Crosses(point.Text, source); // 12-10 walk-through ruling
        Line = IsFromPage ? string.Format(Localizer.Get("Reader.Node.FromPage"), page)
            : IsFound ? string.Format(Localizer.Get("Reader.Evidence.Source"), Clip(point.Quote, 80))
            : IsPossible ? string.Format(Localizer.Get("Reader.Evidence.Possible"), Clip(point.Quote, 80))
            : IsCrossLanguage ? string.Empty : Localizer.Get("Reader.Evidence.NotFound"); // 12-24: said once, in the label under the points
        ShowCommand = new RelayCommand(() => show?.Invoke(), () => HasSentence && show is not null);
    }

    public string Text { get; }
    public string Quote { get; }
    public bool IsFound { get; }
    public bool IsMissing => !IsFound;

    /// <summary>The line in grey: a possible sentence, or that none was found; nothing for a point in another language.</summary>
    public bool HasGreyLine => !IsFound && Line.Length > 0;

    /// <summary>Design 43: "可能是这一句", in grey; the button goes to the page as for a source.</summary>
    public bool IsPossible { get; }
    public bool HasSentence => IsFound || IsPossible || IsFromPage;

    /// <summary>12-24, F25: the page's own sentence, not a point of the model's.</summary>
    public bool IsFromPage { get; }
    public bool IsCrossLanguage { get; }
    public string Line { get; }
    public string? Tip => IsFound ? Quote : IsPossible ? Quote + "\n" + Localizer.Get("Reader.Evidence.PossibleTip") : null;
    public string ShowText => Localizer.Get("Reader.Node.Show");
    public RelayCommand ShowCommand { get; }

    private static string Clip(string text, int max)
    {
        var t = text.Replace("\r", "").Replace('\n', ' ').Trim();
        return t.Length <= max ? t : t[..max] + "…";
    }
}

/// <summary>Design 33, N1 (R10–R19): click a node of the map, a card lists what to remember about it.</summary>
public sealed partial class MindMapViewModel
{
    /// <summary>R17: 15 seconds, the language retry included.</summary>
    public static readonly TimeSpan NodeLimit = TimeSpan.FromSeconds(15);

    private MindMapNode? _selected;
    private CancellationTokenSource? _nodeCts;
    private bool _nodeBusy;
    private ReaderNodeResult? _nodeResult;
    private string _nodeMessage = string.Empty;
    private int _nodeRun;

    /// <summary>Set by the reader: the service call (null: no file open, nothing is asked).</summary>
    public Func<ReaderNodeRequest, TimeSpan, CancellationToken, Task<ReaderNodeResult?>>? NodeRunner { get; set; }

    /// <summary>Set by the reader: the language chosen for maps, which the card is written in as well.</summary>
    public Func<string>? NodeLanguage { get; set; }

    /// <summary>Set by the reader: 「看原文」 closes the panel and goes to the page (27 R26; the place is marked once 27 step 8 is in).</summary>
    public Action<int, string>? ShowSource { get; set; }

    /// <summary>Calls made, for the tests (7.2 item 1).</summary>
    public int NodeCalls { get; private set; }

    public MindMapNode? SelectedNode
    {
        get => _selected;
        private set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardOpen));
            OnPropertyChanged(nameof(CardTitle));
            OnPropertyChanged(nameof(CardPath));
        }
    }

    public bool CardOpen => _selected is not null;

    public string CardTitle => _selected?.Text ?? string.Empty;

    public string CardPath => _selected is null ? string.Empty : string.Format(Localizer.Get("Reader.Node.Path"), PathOf(_selected));

    public bool CardBusy
    {
        get => _nodeBusy;
        private set
        {
            if (!Set(ref _nodeBusy, value)) return;
            OnPropertyChanged(nameof(CardIdle));
            RegenerateNodeCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(CanCopyNode));
        }
    }

    public bool CardIdle => !_nodeBusy;

    public string CardBusyText => string.Format(Localizer.Get("Reader.Node.Busy"), _exchange?.Page ?? 0);

    public ObservableCollection<MindMapNodeRow> CardRows { get; } = [];

    public bool HasCardRows => CardRows.Count > 0;

    /// <summary>K4–K7: why there are no points, or that they are not in the interface language.</summary>
    public string CardMessage
    {
        get => _nodeMessage;
        private set
        {
            if (!Set(ref _nodeMessage, value)) return;
            OnPropertyChanged(nameof(HasCardMessage));
        }
    }

    public bool HasCardMessage => _nodeMessage.Length > 0;

    /// <summary>R19: 27's E3 counted on this card (K found of N points); empty while running or with no points.</summary>
    public string CardLabel => _nodeBusy || _nodeResult is not { Points.Count: > 0, IsFromPage: false } r
        ? string.Empty
        : EvidenceLanguage.Counted(r.Found, CardRows.Count(c => c.IsPossible), CardRows.Count(c => c.IsCrossLanguage), r.Points.Count, _exchange?.Page ?? 0);

    public string CardTip => Localizer.Get("Reader.Evidence.Tip");
    public string CancelText => Localizer.Get("Dialog.Cancel");
    public string CopyText => Localizer.Get("Reader.Result.Copy");
    public string RegenerateText => Localizer.Get("Reader.Node.Regenerate");

    public RelayCommand CancelNodeCommand => _cancelNode ??= new RelayCommand(CancelNode);
    public RelayCommand RegenerateNodeCommand => _regenerate ??= new RelayCommand(RegenerateNode, () => !_nodeBusy && _selected is not null);
    public RelayCommand CloseCardCommand => _closeCard ??= new RelayCommand(CloseCard);

    /// <summary>「复制」 (the view puts <see cref="CardCopyText"/> on the clipboard).</summary>
    public bool CanCopyNode => !_nodeBusy && _nodeResult is { Points.Count: > 0 };

    private RelayCommand? _cancelNode, _regenerate, _closeCard;

    /// <summary>R10: a mind map's second and third levels; its root only when the model wrote it (not added by the program).</summary>
    public bool CanSelect(MindMapNode node, int level) =>
        _exchange is { IsMap: true, Map: { } map } && !IsFlowExchange && (level >= 2 || (level == 1 && !map.RootAdded && ReferenceEquals(node, map.Root)));

    /// <summary>Design 33, N2 sets this for a flow (its boxes are not clickable).</summary>
    private bool IsFlowExchange => _exchange?.IsFlow == true; // design 33, R57: the boxes of a flow cannot be clicked

    /// <summary>R11–R12: select this node; its card comes from the cache or one call. Another node's run is cancelled first.</summary>
    public void SelectNode(MindMapNode node, int level)
    {
        if (!CanSelect(node, level)) return;
        if (ReferenceEquals(node, _selected) && (_nodeBusy || _nodeResult is not null)) return;
        StopNode();
        SelectedNode = node;
        if (_exchange!.NodePoints.TryGetValue(node, out var cached)) Show(cached);
        else _ = RunNodeAsync(node);
    }

    /// <summary>R12: 「重新生成」 asks again and replaces the cached card.</summary>
    public void RegenerateNode()
    {
        if (_selected is not { } node || _nodeBusy) return;
        _ = RunNodeAsync(node);
    }

    /// <summary>K5: the running card stops and says so; nothing is cached.</summary>
    public void CancelNode()
    {
        if (!_nodeBusy) return;
        StopNode();
        if (_selected is { } node && ShowEarlier(node, Localizer.Get("Reader.Node.Cancelled"))) return;
        CardMessage = Localizer.Get("Reader.Node.Cancelled");
    }

    /// <summary>Esc and the card's close: the card goes, a run in progress is cancelled.</summary>
    public void CloseCard()
    {
        StopNode();
        SelectedNode = null;
        ClearCard();
    }

    /// <summary>The text 「复制」 puts on the clipboard: node, points with their source lines, label.</summary>
    public string CardCopyText
    {
        get
        {
            if (_selected is null || _nodeResult is not { Points.Count: > 0 } r) return string.Empty;
            var text = new StringBuilder().AppendLine(_selected.Text);
            foreach (var row in CardRows)
            {
                text.AppendLine("- " + row.Text);
                if (row.Line.Length > 0) text.AppendLine("  " + row.Line);
            }

            if (CardLabel.Length > 0) text.AppendLine(CardLabel);
            if (r.LanguageOff) text.AppendLine(Localizer.Get("Reader.Node.LanguageOff"));
            if (r.IsFromPage) text.AppendLine(CardMessage);
            return text.ToString().TrimEnd();
        }
    }

    private async Task RunNodeAsync(MindMapNode node)
    {
        if (_exchange is not { } exchange || NodeRunner is not { } run) return;
        StopNode();
        ClearCard();
        var cts = new CancellationTokenSource();
        _nodeCts = cts;
        var mine = ++_nodeRun;
        CardBusy = true;
        OnPropertyChanged(nameof(CardBusyText));
        NodeCalls++;
        ReaderNodeResult? result = null;
        var cancelled = false;
        try
        {
            var request = new ReaderNodeRequest(exchange.Page, exchange.Excerpt, PathOf(node), exchange.Cloud, exchange.ModelId, exchange.Box, NodeLanguage?.Invoke() ?? string.Empty);
            result = await Task.Run(() => run(request, NodeLimit, cts.Token), cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            result = new ReaderNodeResult(ReaderNodeStatuses.Failed, [], Localizer.Reason(ex), false);
        }

        // another node, a cancel or a close came in the meantime: that one owns the card now
        if (mine != _nodeRun || !ReferenceEquals(_exchange, exchange)) return;
        _nodeCts = null;
        cts.Dispose();
        CardBusy = false;
        // the run stopped by itself: the card says so instead of turning for ever
        if (cancelled && !ShowEarlier(node, Localizer.Get("Reader.Node.Cancelled"))) CardMessage = Localizer.Get("Reader.Node.Cancelled");
        if (result is null) return;
        // asked again and nothing came: the points the student already had stay on the card
        if (result.Points.Count == 0 && ShowEarlier(node, WhyNone(result))) return;
        // 12-24, F25: the page's sentences do not take the place of points the model did write before
        if (result.IsFromPage && exchange.NodePoints.TryGetValue(node, out var had) && !had.IsFromPage && ShowEarlier(node, Localizer.Get("Reader.Node.NoSentence"))) return;
        // R12: finished runs (K4 included) are kept; a time-out or a failure is not
        if (result.Status is ReaderNodeStatuses.Ok or ReaderNodeStatuses.Empty) exchange.NodePoints[node] = result;
        Show(result);
    }

    /// <summary>
    /// 「重新生成」 that ends with no points (cancelled, out of time, failed, none found) puts the earlier card back and says
    /// why under it. False when this node had no points before.
    /// </summary>
    private bool ShowEarlier(MindMapNode node, string why)
    {
        if (_exchange?.NodePoints.TryGetValue(node, out var earlier) != true || earlier is not { Points.Count: > 0 }) return false;
        Show(earlier);
        CardMessage = string.Format(Localizer.Get("Reader.Node.Earlier"), why);
        return true;
    }

    private string WhyNone(ReaderNodeResult result) => result.Status switch
    {
        ReaderNodeStatuses.Empty => string.Format(Localizer.Get("Reader.Node.Empty"), _exchange?.Page ?? 0, _selected?.Text ?? string.Empty),
        ReaderNodeStatuses.TimedOut => Localizer.Get("Reader.Node.TimedOut"),
        ReaderNodeStatuses.NoSentence => Localizer.Get("Reader.Node.NoSentence"),
        ReaderNodeStatuses.Failed => (Localizer.Get("Reader.Node.Failed") + " " + result.Message).Trim(),
        _ => string.Empty,
    };

    private void Show(ReaderNodeResult result)
    {
        ClearCard();
        _nodeResult = result;
        var page = _exchange?.Page ?? 0;
        foreach (var point in result.Points)
            CardRows.Add(new MindMapNodeRow(point, ShowSource is { } show ? () => show(page, point.Quote) : null, _exchange?.Excerpt ?? string.Empty, page));
        CardMessage = result.Status switch
        {
            // R17: with some points finished in time they are shown, and K5 says there may be more
            ReaderNodeStatuses.TimedOut => WhyNone(result) + (result.LanguageOff ? " " + Localizer.Get("Reader.Node.LanguageOff") : string.Empty),
            ReaderNodeStatuses.Empty or ReaderNodeStatuses.Failed or ReaderNodeStatuses.NoSentence => WhyNone(result),
            _ => result.IsFromPage ? string.Format(Localizer.Get("Reader.Node.FromPageNote"), page)
                : result.LanguageOff ? Localizer.Get("Reader.Node.LanguageOff") : string.Empty,
        };
        CardChanged();
    }

    private void ClearCard()
    {
        _nodeResult = null;
        CardRows.Clear();
        CardMessage = string.Empty;
        CardChanged();
    }

    private void CardChanged()
    {
        OnPropertyChanged(nameof(HasCardRows));
        OnPropertyChanged(nameof(CardLabel));
        RegenerateNodeCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanCopyNode));
    }

    private void StopNode()
    {
        _nodeRun++;
        if (_nodeCts is { } cts)
        {
            _nodeCts = null;
            cts.Cancel();
            cts.Dispose();
        }

        CardBusy = false;
    }

    /// <summary>R13: "root › branch › node"; a root the program added is left out.</summary>
    public string PathOf(MindMapNode node)
    {
        if (_exchange?.Map is not { } map) return node.Text;
        var trail = new List<MindMapNode>();
        bool Find(MindMapNode at)
        {
            trail.Add(at);
            if (ReferenceEquals(at, node)) return true;
            foreach (var child in at.Children)
                if (Find(child)) return true;
            trail.RemoveAt(trail.Count - 1);
            return false;
        }

        if (!Find(map.Root)) return node.Text;
        if (map.RootAdded && trail.Count > 1) trail.RemoveAt(0);
        return string.Join(" › ", trail.Select(n => n.Text));
    }

    private void RefreshNodeText()
    {
        foreach (var name in new[] { nameof(CardPath), nameof(CardBusyText), nameof(CardLabel), nameof(CardTip), nameof(CancelText), nameof(CopyText), nameof(RegenerateText) })
            OnPropertyChanged(name);
        if (_nodeResult is { } shown) Show(shown);
    }
}
