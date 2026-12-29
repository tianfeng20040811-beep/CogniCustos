using System;
using System.Collections.Specialized;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R60–R62: after a box with words, the row above the buttons says what to do next (F1, in the accent colour)
/// and the ask row's border is the accent until that box has a result; a result opens a folded right column.
/// </summary>
public sealed partial class ReaderViewModel
{
    private bool _selectionAnswered;

    /// <summary>R60: F1 shows (a box with words and at least one quick action on the bar).</summary>
    public bool SelectionIsHint => _hasSelection && SelectionHasText && QuickButtons.Count > 0;

    /// <summary>R60: F1 with the number of characters and of keys.</summary>
    private string SelectionHintText => string.Format(Localizer.Get("Reader.Selection.Hint"),
        _selectionText.Trim().Length, Math.Min(9, QuickButtons.Count));

    /// <summary>R60: the old "框选内容：…" line, now the tip.</summary>
    public string? SelectionTip => _hasSelection && SelectionHasText ? SelectionWords : null;

    private string SelectionWords =>
        Localizer.Get("Reader.Selection") + (Localizer.Current == Localizer.Chinese ? "：" : ": ") + Clip(_selectionText, 90);

    /// <summary>R61: this box has had no result yet.</summary>
    public bool AskRowArmed => _hasSelection && (SelectionHasText || CanReadBoxPicture) && !_selectionAnswered;

    /// <summary>A new box, or none: the hint and the border start again.</summary>
    private void SelectionHintChanged()
    {
        _selectionAnswered = false;
        OnPropertyChanged(nameof(SelectionIsHint));
        OnPropertyChanged(nameof(SelectionTip));
        OnPropertyChanged(nameof(AskRowArmed));
    }

    /// <summary>R61, R62: a result came: the border goes back, and a folded right column opens.</summary>
    private void OnExchangesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add) return;
        _selectionAnswered = true;
        OnPropertyChanged(nameof(AskRowArmed));
        if (RightCollapsed) ToggleColumnCommand.Execute("right");
    }
}
