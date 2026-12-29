using System;
using System.Linq;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Global search (三层规划 十.2): where a chosen result takes the student.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>The search box at the top right of the main pages.</summary>
    public SearchViewModel Search { get; private set; } = null!;

    /// <summary>Space the page headers leave for the box: 232 wide, or 48 for the magnifier while the assistant is open.</summary>
    // design 24, Y5: 44 more on the right for the pin left of the search box
    public Avalonia.Thickness SearchReserve => new(0, 0, _assistantOpen ? 92 : 276, _foldRow);
    public Avalonia.Thickness SearchReserve20 => new(0, 0, _assistantOpen ? 92 : 276, 20 + _foldRow);
    public Avalonia.Thickness SearchReserve24 => new(0, 0, _assistantOpen ? 92 : 276, 24 + _foldRow);
    public Avalonia.Thickness SearchReserve28 => new(0, 0, _assistantOpen ? 92 : 276, 28 + _foldRow);

    /// <summary>
    /// Where the box sits: the page's top-right corner, on the title line. The today page scrolls its title away in a short window; the pin and the box
    /// go with it (12-24: they lay over the cards and their buttons), and Ctrl+F brings the top back.
    /// </summary>
    public Avalonia.Thickness SearchMargin => new(0, 28 - (OnTodayPage ? _todayScrollY : 0), 40 + RightShift, 0); // R2f2: follows a capped page's right edge

    /// <summary>A row of the panel was clicked.</summary>
    public RelayCommand OpenSearchRowCommand { get; private set; } = null!;

    /// <summary>Ctrl+F.</summary>
    public RelayCommand FocusSearchCommand { get; private set; } = null!;

    private void WireSearch()
    {
        Search = new SearchViewModel(_source, _clock);
        OpenSearchRowCommand = new RelayCommand(p => { if (p is SearchRow row) Search.Open(row); });
        FocusSearchCommand = new RelayCommand(FocusSearch);
        Search.OpenRequested += OpenSearchResult;
        Search.AskRequested += text =>
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Search.PanelOpen = false;
            Ask(text);
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(AssistantOpen)) return;
            Search.Narrow = AssistantOpen;
            RaiseHeadMargins();
        };
    }

    private void RaiseHeadMargins()
    {
        OnPropertyChanged(nameof(SearchReserve));
        OnPropertyChanged(nameof(SearchReserve20));
        OnPropertyChanged(nameof(SearchReserve24));
        OnPropertyChanged(nameof(SearchReserve28));
        OnPropertyChanged(nameof(HeadGap16));
        OnPropertyChanged(nameof(HeadGap20));
        OnPropertyChanged(nameof(TodayRowMargin));
    }

    /// <summary>Ctrl+F: only on a main page (not in settings or the reader).</summary>
    public void FocusSearch()
    {
        if (SettingsOpen || Reader.IsOpen) return;
        Search.RequestFocus();
    }

    /// <summary>Design 46, 2-2 (R1): the To confirm page asks its view to scroll to this card and outline it.</summary>
    public event Action<InboxEntry>? InboxRevealRequested;

    /// <summary>
    /// Design 46, 2-2 (R1): the card of proposal <paramref name="id"/> on the To confirm page, scrolled to and
    /// outlined. The list is read again once when the card is not on it (it may be older than the search); false
    /// when the proposal is no longer waiting (R4).
    /// </summary>
    public bool RevealPending(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        var entry = Inbox.FirstOrDefault(e => e.Rows.Any(r => r.Ref == id));
        if (entry is null)
        {
            Cards[1].Refresh();
            entry = Inbox.FirstOrDefault(e => e.Rows.Any(r => r.Ref == id));
        }

        if (entry is null) return false;
        ShowAllInboxCards();
        InboxRevealRequested?.Invoke(entry);
        return true;
    }

    private void OpenSearchResult(SearchResult result)
    {
        switch (result.Kind)
        {
            case SearchGroupKind.Task:
                Navigate(NavPage.Tasks);
                if (!Tasks.Reveal(result.Ref)) SetToast(Localizer.Get("Search.Gone"));
                break;
            case SearchGroupKind.Calendar:
                Navigate(NavPage.Calendar);
                if (StudyPlan.IsOpen) StudyPlan.BackCommand.Execute(null);
                if (!Calendar.RevealFromSearch(result.Date ?? _clock().Date, "entry:" + result.Ref)) SetToast(Localizer.Get("Search.Gone"));
                break;
            case SearchGroupKind.Pending:
                Navigate(NavPage.Inbox);
                if (!RevealPending(result.Ref)) SetToast(Localizer.Get("Search.Gone"));
                break;
            case SearchGroupKind.Material:
                _ = OpenKnowledgeAsync(result.Ref, result.Page, passageId: result.PassageId);
                break;
            case SearchGroupKind.MailFile:
                // design 55, R24: the list of files from mail, the file marked; one deleted since says so (R28)
                if (!long.TryParse(result.Ref, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fileId)
                    || !OpenMailFiles(highlight: fileId))
                    SetToast(Localizer.Get("Search.Gone"));
                break;
            case SearchGroupKind.Review:
                Navigate(NavPage.Study);
                Study.ShowReviewCommand.Execute(null);
                if (!Study.Review.Reveal(result.Ref)) SetToast(Localizer.Get("Search.Gone"));
                break;
            case SearchGroupKind.Chat:
                // design 32, R34: "conversation:message"; the panel opens at it, and says so itself when it is gone
                if (result.Ref.Split(':') is not [var talk, var said] || !long.TryParse(talk, out var talkId) || !long.TryParse(said, out var saidId))
                    SetToast(Localizer.Get("Search.Gone"));
                else OpenConversation(talkId, saidId);
                break;
            default:
                Navigate(NavPage.Sandbox);
                if (!Sandbox.Reveal(result.Ref)) SetToast(Localizer.Get("Search.Gone"));
                break;
        }
    }
}
