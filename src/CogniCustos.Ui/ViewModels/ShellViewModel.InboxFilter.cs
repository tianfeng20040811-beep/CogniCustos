using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One choice above the To confirm list: a source, its words with the number of cards, and whether it is the chosen one.</summary>
public sealed record InboxSourceOption(string Key, string Label, bool IsChosen);

/// <summary>
/// Design 48, 4-6 e: the To confirm page can show the cards of one source: all, mail, portal, chat and pictures (and web pages,
/// which the design did not name, when some of the cards came from one). Only what the page shows changes: <see cref="Inbox"/>
/// keeps every card, so the number in the navigation and everything that looks a card up stay as they are.
/// </summary>
public sealed partial class ShellViewModel
{
    private const string AllSources = "";
    private static readonly string[] InboxSourceOrder = ["mail", "portal", "chat", "web"];
    private string _inboxSource = AllSources;
    private RelayCommand? _chooseInboxSource;

    /// <summary>The cards the page shows.</summary>
    public ObservableCollection<InboxEntry> InboxShown { get; } = [];

    public ObservableCollection<InboxSourceOption> InboxSources { get; } = [];

    /// <summary>With cards of one source only there is nothing to choose, unless a choice hides them.</summary>
    public bool ShowInboxSources => _inboxSource != AllSources || Inbox.Select(e => e.SourceKey).Distinct().Count() > 1;

    /// <summary>The chosen source has no card left, but others have.</summary>
    public bool InboxSourceIsEmpty => Inbox.Count > 0 && InboxShown.Count == 0;

    public RelayCommand ChooseInboxSourceCommand => _chooseInboxSource ??= new RelayCommand(key =>
    {
        _inboxSource = key as string ?? AllSources;
        ShowInboxCards();
    });

    /// <summary>After the list was read again, the choice changed, or the language did.</summary>
    private void ShowInboxCards()
    {
        if (Inbox.Count == 0) _inboxSource = AllSources;
        InboxShown.Clear();
        foreach (var entry in Inbox)
            if (_inboxSource == AllSources || entry.SourceKey == _inboxSource) InboxShown.Add(entry);

        InboxSources.Clear();
        InboxSources.Add(Option(AllSources, "All", Inbox.Count));
        foreach (var key in InboxSourceOrder)
            if (Inbox.Count(e => e.SourceKey == key) is var count && (count > 0 || key == _inboxSource)) InboxSources.Add(Option(key, key, count));
        OnPropertyChanged(nameof(ShowInboxSources));
        OnPropertyChanged(nameof(InboxSourceIsEmpty));
    }

    private InboxSourceOption Option(string key, string name, int count) =>
        new(key, string.Format(Localizer.Get("Inbox.Source." + name), count), key == _inboxSource);

    /// <summary>Coming to the page, or being brought to one card, shows every card: the number beside the page's name counts them all.</summary>
    private void ShowAllInboxCards()
    {
        if (_inboxSource == AllSources) return;
        _inboxSource = AllSources;
        ShowInboxCards();
    }
}
