using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One button of the quick bar (design 14, 5.1).</summary>
public sealed class ReaderQuickButton : ObservableObject
{
    private bool _isRunning;

    public ReaderQuickButton(ReaderQuickAction action, int number, Func<bool> canRun, Func<ReaderQuickButton, Task> run)
    {
        Id = action.Id;
        // 12-10 ruling: a built-in shows its short name on the button and its full name in the tip; the student's own name as written
        Name = action.Name.Length > 0 ? action.Name : Localizer.Get("Reader.Quick.Short." + action.Id);
        FullName = action.ShownName;
        Form = action.Form;
        Number = number;
        var instruction = action.Instruction.Trim();
        if (instruction.Length == 0) instruction = Localizer.Get("Reader.Quick.Name." + action.Id);
        Tip = string.Format(Localizer.Get("Reader.Quick.Tip"), FullName, instruction.Length > 80 ? instruction[..80] + "…" : instruction);
        if (number > 0) Tip = string.Format(Localizer.Get("Reader.Quick.Tip.Key"), Tip, number); // design 14, R6
        RunCommand = new RelayCommand(() => _ = run(this), canRun);
    }

    public string Id { get; }
    public string Name { get; }
    public string FullName { get; }
    public string Form { get; }

    /// <summary>1 to 9 for the first nine buttons (P3 keys); 0 for the rest.</summary>
    public int Number { get; }

    public string Tip { get; }

    public bool IsRunning
    {
        get => _isRunning;
        set => Set(ref _isRunning, value);
    }

    private bool _showNumber;

    /// <summary>User test 12-06 (#16): the small number shows while a box is drawn and the page (not a text box) has the keys.</summary>
    public bool ShowNumber
    {
        get => _showNumber;
        set
        {
            if (Set(ref _showNumber, value && Number > 0)) OnPropertyChanged(nameof(NumberOpacity));
        }
    }

    public bool HasNumber => Number > 0;

    public double NumberOpacity => _showNumber ? 0.75 : 0;

    public RelayCommand RunCommand { get; }
}

/// <summary>One line of a mind-map outline in the reader's log (design 14, 5.3).</summary>
public sealed class MindMapRow
{
    public MindMapRow(MindMapNode node, int level, bool expanded, Action<MindMapNode> toggle, string here = "")
    {
        Here = here.Length > 0 ? string.Format(Localizer.Get("Reader.Evidence.TermHere"), here) : string.Empty;
        Node = node;
        Text = node.Text;
        Level = level;
        IsExpanded = expanded;
        ToggleCommand = new RelayCommand(() => toggle(node));
    }

    public MindMapNode Node { get; }
    public string Text { get; }

    /// <summary>Design 43, R14: "在这一页上：use case" under a short node that is on the page; empty otherwise.</summary>
    public string Here { get; }
    public bool HasHere => Here.Length > 0;
    public int Level { get; }
    public double Indent => (Level - 1) * 14;
    public Avalonia.Thickness IndentMargin => new(Indent, 0, 0, 0);
    public bool HasChildren => Node.Children.Count > 0;
    public bool IsLeaf => !HasChildren;
    public bool IsRoot => Level == 1;
    public bool IsExpanded { get; }

    /// <summary>The topic line is semi-bold.</summary>
    public Avalonia.Media.FontWeight Weight => IsRoot ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal;

    /// <summary>Chevron down when open, right when folded (Segoe Fluent Icons).</summary>
    public string Glyph => IsExpanded ? "\uE70D" : "\uE76C";

    public RelayCommand ToggleCommand { get; }
}

/// <summary>Design 14: what a quick action's result adds to an exchange (text, or an outline with folding, copy and export).</summary>
public sealed partial class ReaderExchange
{
    private readonly HashSet<MindMapNode> _folded = [];

    /// <summary>Design 33, R12: the node cards made for this map, by node object; memory only, never saved.</summary>
    internal Dictionary<MindMapNode, ReaderNodeResult> NodePoints { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>12-24, F26: the maps drawn of this box so far, by the language each is really in; shared by all of them, memory only.</summary>
    internal Dictionary<string, ReaderExchange> MapVersions { get; private set; } = new(StringComparer.Ordinal);

    internal void ShareMapsWith(ReaderExchange drawn) => drawn.MapVersions = MapVersions;
    private MindMapParse? _map;

    /// <summary>Empty for a typed question.</summary>
    public string ActionId { get; init; } = string.Empty;

    public string DocumentTitle { get; init; } = string.Empty;

    /// <summary>Not null: this result is a mind map.</summary>
    public MindMapParse? Map
    {
        get => _map;
        init
        {
            _map = value;
            RebuildRows();
        }
    }

    public IReadOnlyList<string> Notes { get; private set; } = [];

    /// <summary>The notes as built (init).</summary>
    public IReadOnlyList<string> InitialNotes
    {
        init => Notes = value;
    }
    public bool HasNotes => Notes.Count > 0;
    public bool IsMap => _map is not null;
    public bool IsText => _map is null;

    /// <summary>Design 33, R56: the map holds an answer approach (root Q1, the steps on the second level).</summary>
    public bool IsFlow { get; init; }

    /// <summary>Design 33, R54: how many numbers were hidden as ＿＿ (0 for anything but an answer approach).</summary>
    public int HiddenNumbers { get; init; }

    /// <summary>
    /// Q7, for every way the text leaves the reader (copy, export, a note): a sheet with ＿＿ in it says what they are.
    /// Empty when none was hidden.
    /// </summary>
    public string HiddenNote => HiddenNumbers > 0 ? string.Format(Localizer.Get("Reader.Flow.Hidden"), HiddenNumbers) : string.Empty;

    /// <summary>"看导图", or Q9's "看流程图" under an answer approach.</summary>
    public string OpenText => Localizer.Get(IsFlow ? "Reader.Flow.Open" : "Reader.Map.Open");
    // design 27, R27: the look-up label takes the place of the map's own label
    public string MapLabel => HasEvidenceLabel ? EvidenceLabel : string.Format(Localizer.Get("Reader.Map.Label"), Page);

    /// <summary>The rows on screen: children of a folded node are left out.</summary>
    public ObservableCollection<MindMapRow> OutlineRows { get; } = [];

    /// <summary>No second-level node is folded.</summary>
    public bool AllExpanded => _map is null || _map.Root.Children.All(c => !_folded.Contains(c));

    public string ToggleAllText => Localizer.Get(AllExpanded ? "Reader.Map.CollapseAll" : "Reader.Map.ExpandAll");

    private RelayCommand? _toggleAll;

    public RelayCommand ToggleAllCommand => _toggleAll ??= new RelayCommand(() =>
    {
        if (_map is null) return;
        if (AllExpanded)
            foreach (var c in _map.Root.Children.Where(c => c.Children.Count > 0)) _folded.Add(c);
        else _folded.Clear();
        RebuildRows();
    });

    // design 27, R47: what is copied ends with the R27 label (a typed question keeps its answer as it was)
    public string CopyText => _map is null
            ? HasEvidenceLabel ? Mvvm.MathText.Plain(AnswerForCopy) + "\n\n" + (HiddenNote.Length > 0 ? HiddenNote + "\n" : "") + EvidenceLabel : Mvvm.MathText.Plain(AnswerForCopy)
        : IsFlow ? AnswerFlow.ToList(_map) + "\n" + (HiddenNote.Length > 0 ? HiddenNote + "\n" : "") + EvidenceLabel // design 33, R56: a numbered list
        : MindMapOutline.ToMarkdown(_map.Root) + "\n" + EvidenceLabel;

    private void Toggle(MindMapNode node)
    {
        if (!_folded.Remove(node)) _folded.Add(node);
        RebuildRows();
    }

    private void RebuildRows()
    {
        OutlineRows.Clear();
        if (_map is null) return;
        void Add(MindMapNode n, int level)
        {
            var open = !_folded.Contains(n);
            OutlineRows.Add(new MindMapRow(n, level, open, Toggle, TermHere(n)));
            if (!open) return;
            foreach (var c in n.Children) Add(c, level + 1);
        }

        Add(_map.Root, 1);
        OnPropertyChanged(nameof(AllExpanded));
        OnPropertyChanged(nameof(ToggleAllText));
    }

    /// <summary>After a language switch: the label and the button words.</summary>
    public void RefreshText()
    {
        OnPropertyChanged(nameof(PageTag));
        OnPropertyChanged(nameof(MapLabel));
        OnPropertyChanged(nameof(OpenText));
        OnPropertyChanged(nameof(ToggleAllText));
        OnPropertyChanged(nameof(ReviewButtonText));
        OnPropertyChanged(nameof(InReviewText));
        OnPropertyChanged(nameof(TranslateText));
        OnPropertyChanged(nameof(TranslateTip));
        ShowHints();
        OnPropertyChanged(nameof(MoreText));
        RefreshEvidenceText();
        _quiz?.Changed();
    }
}
