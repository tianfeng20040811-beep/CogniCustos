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
        Name = action.ShownName;
        Form = action.Form;
        Number = number;
        var instruction = action.Instruction.Trim();
        if (instruction.Length == 0) instruction = Localizer.Get("Reader.Quick.Name." + action.Id);
        Tip = string.Format(Localizer.Get("Reader.Quick.Tip"), Name, instruction.Length > 80 ? instruction[..80] + "…" : instruction);
        if (number > 0) Tip = string.Format(Localizer.Get("Reader.Quick.Tip.Key"), Tip, number); // design 14, R6
        RunCommand = new RelayCommand(() => _ = run(this), canRun);
    }

    public string Id { get; }
    public string Name { get; }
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
    public MindMapRow(MindMapNode node, int level, bool expanded, Action<MindMapNode> toggle)
    {
        Node = node;
        Text = node.Text;
        Level = level;
        IsExpanded = expanded;
        ToggleCommand = new RelayCommand(() => toggle(node));
    }

    public MindMapNode Node { get; }
    public string Text { get; }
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

    public IReadOnlyList<string> Notes { get; init; } = [];
    public bool HasNotes => Notes.Count > 0;
    public bool IsMap => _map is not null;
    public bool IsText => _map is null;
    public string MapLabel => string.Format(Localizer.Get("Reader.Map.Label"), Page);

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

    public string CopyText => _map is null
        ? Answer
        : MindMapOutline.ToMarkdown(_map.Root) + "\n"
          + string.Format(Localizer.Get("Reader.Map.Export.Label"), DocumentTitle, Page, DateTime.Today.ToString("yyyy-MM-dd"));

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
            OutlineRows.Add(new MindMapRow(n, level, open, Toggle));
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
        OnPropertyChanged(nameof(MapLabel));
        OnPropertyChanged(nameof(ToggleAllText));
        OnPropertyChanged(nameof(ReviewButtonText));
        OnPropertyChanged(nameof(InReviewText));
    }
}
