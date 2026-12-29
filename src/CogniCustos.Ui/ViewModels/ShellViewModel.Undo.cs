using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 48, 4-3 R7: where a confirmed group can be taken back: the line on the page where it was confirmed, until the student leaves
/// that page; the card in the conversation; and the list of the last confirmed groups under To confirm.
/// </summary>
public sealed partial class ShellViewModel
{
    private UndoGroupViewModel? _justConfirmed;
    private NavPage _justConfirmedOn;
    private bool _confirmedOpen;
    private RelayCommand? _toggleConfirmed;

    /// <summary>What was confirmed last on this page; null once the student leaves it.</summary>
    public UndoGroupViewModel? JustConfirmed
    {
        get => _justConfirmed;
        private set
        {
            if (Set(ref _justConfirmed, value)) OnPropertyChanged(nameof(HasJustConfirmed));
        }
    }

    public bool HasJustConfirmed => _justConfirmed is not null;

    /// <summary>The last groups confirmed, folded under To confirm.</summary>
    public ObservableCollection<UndoGroupViewModel> ConfirmedGroups { get; } = [];

    public bool HasConfirmedGroups => ConfirmedGroups.Count > 0;

    public string ConfirmedHeader => string.Format(Localizer.Get("Undo.List"), ConfirmedGroups.Count);

    public bool ConfirmedOpen
    {
        get => _confirmedOpen;
        set => Set(ref _confirmedOpen, value);
    }

    public RelayCommand ToggleConfirmedCommand => _toggleConfirmed ??= new RelayCommand(() => ConfirmedOpen = !ConfirmedOpen);

    private UndoGroupViewModel UndoOf(ConfirmedGroup group) => new(group, _source.UndoFactsOf, UndoAsync);

    /// <summary>A card was confirmed on this page: 「已确认：…」 with 「撤销」, when it can be taken back.</summary>
    private void OfferUndo(string? reference)
    {
        if (string.IsNullOrEmpty(reference) || GroupNow(reference) is not { CanUndo: true } group) return;
        _justConfirmedOn = _page;
        JustConfirmed = UndoOf(group);
    }

    /// <summary>R7: the line goes when the student leaves the page (another page, the settings, the reader).</summary>
    private void LeaveJustConfirmed()
    {
        if (_justConfirmed is not null && (_page != _justConfirmedOn || _settingsOpen || Reader is { IsOpen: true })) JustConfirmed = null;
    }

    private IReadOnlyList<ConfirmedGroup> GroupsNow()
    {
        try
        {
            return _source.ConfirmedGroups();
        }
        catch (Exception)
        {
            return []; // a list that cannot be read is not shown
        }
    }

    private ConfirmedGroup? GroupNow(string reference)
    {
        try
        {
            return _source.ConfirmedGroupOf(reference);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The list read again; a row the student is answering keeps its question.</summary>
    private void RefreshConfirmed()
    {
        var groups = GroupsNow();
        var shown = ConfirmedGroups.ToDictionary(g => g.Reference, StringComparer.Ordinal);
        var next = groups.Select(g =>
        {
            if (!shown.TryGetValue(g.Reference, out var row)) return UndoOf(g);
            row.Show(g);
            return row;
        }).ToList();
        if (!next.SequenceEqual(ConfirmedGroups))
        {
            ConfirmedGroups.Clear();
            foreach (var row in next) ConfirmedGroups.Add(row);
        }

        if (_justConfirmed is { } line && groups.FirstOrDefault(g => g.Reference == line.Reference) is { } now) line.Show(now);
        OnPropertyChanged(nameof(HasConfirmedGroups));
        OnPropertyChanged(nameof(ConfirmedHeader));
    }

    /// <summary>Off the UI thread: a portal card waits for a read that is comparing. Then every place shows what is there now.</summary>
    private async Task UndoAsync(UndoGroupViewModel from, IReadOnlyCollection<int> also)
    {
        var page = _page;
        UndoEnded ended;
        try
        {
            ended = await Task.Run(() => _source.UndoGroup(from.Reference, also));
        }
        catch (Exception)
        {
            ended = new UndoEnded(false, 0, 0);
        }

        from.End(ended);
        if (ended.Ok && _justConfirmedOn == NavPage.Calendar && _justConfirmed?.Reference == from.Reference) Calendar.ClearNotice(); // 「已写进日历」 is not so any more
        if (ended.Ok && _toldWritten.Length > 0 && Toast == _toldWritten) SetToast(string.Empty);
        ReloadBoards();
        if (_page != page || _settingsOpen) SetToast(from.Outcome); // the student went elsewhere while it ran: told there
    }

    /// <summary>
    /// 「撤销」 on every card in the conversation with this id, while the entry can be taken back. A card taken back in part still
    /// says that it is written, so how the undo ended stays under it.
    /// </summary>
    private void OfferUndoOnCards(string reference, IReadOnlyList<ChatCardViewModel> cards)
    {
        var group = cards.Any(c => c.State == ChatCardState.Written) ? GroupNow(reference) : null;
        foreach (var card in cards)
        {
            if (group is null || group is { CanUndo: false, SomeLeft: false }) card.Undo = null;
            else if (card.Undo is { } there) there.Show(group);
            else if (group.CanUndo) card.Undo = UndoOf(group);
        }
    }

    private void RewordUndo()
    {
        _justConfirmed?.Reword();
        foreach (var group in ConfirmedGroups) group.Reword();
        foreach (var card in Chat.SelectMany(m => m.Cards)) card.Undo?.Reword();
        OnPropertyChanged(nameof(ConfirmedHeader));
    }
}
