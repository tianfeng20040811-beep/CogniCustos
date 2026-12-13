using System;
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
    public Avalonia.Thickness SearchReserve => new(0, 0, _assistantOpen ? 92 : 276, 0);
    public Avalonia.Thickness SearchReserve20 => new(0, 0, _assistantOpen ? 92 : 276, 20);
    public Avalonia.Thickness SearchReserve24 => new(0, 0, _assistantOpen ? 92 : 276, 24);
    public Avalonia.Thickness SearchReserve28 => new(0, 0, _assistantOpen ? 92 : 276, 28);

    /// <summary>Where the box sits: the page's top-right corner, on the title line.</summary>
    public Avalonia.Thickness SearchMargin => new(0, 28, 40 + RightShift, 0); // R2f2: follows a capped page's right edge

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
            OnPropertyChanged(nameof(SearchReserve));
            OnPropertyChanged(nameof(SearchReserve20));
            OnPropertyChanged(nameof(SearchReserve24));
            OnPropertyChanged(nameof(SearchReserve28));
        };
    }

    /// <summary>Ctrl+F: only on a main page (not in settings or the reader).</summary>
    public void FocusSearch()
    {
        if (SettingsOpen || Reader.IsOpen) return;
        Search.RequestFocus();
    }

    private void OpenSearchResult(SearchResult result)
    {
        switch (result.Kind)
        {
            case SearchGroupKind.Task:
                Navigate(NavPage.Tasks);
                Tasks.Reveal(result.Ref);
                break;
            case SearchGroupKind.Calendar:
                Navigate(NavPage.Calendar);
                if (StudyPlan.IsOpen) StudyPlan.BackCommand.Execute(null);
                Calendar.Reveal(result.Date ?? _clock().Date, "entry:" + result.Ref);
                break;
            case SearchGroupKind.Pending:
                Navigate(NavPage.Inbox);
                break;
            case SearchGroupKind.Material:
                _ = OpenKnowledgeAsync(result.Ref, result.Page);
                break;
            case SearchGroupKind.Review:
                Navigate(NavPage.Study);
                Study.ShowReviewCommand.Execute(null);
                break;
            default:
                Navigate(NavPage.Sandbox);
                break;
        }
    }
}
