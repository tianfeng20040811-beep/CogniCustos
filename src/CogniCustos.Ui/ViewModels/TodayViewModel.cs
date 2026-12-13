using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The reminder line at the top of the window: today's entries, played as a
/// marquee, expandable into a list. This — not the first card — is "today".
/// Each entry knows whether it is urgent (needs attention today) so the line can
/// draw it in dark red.
/// </summary>
public sealed class TodayViewModel : ObservableObject
{
    private bool _listOpen;

    public TodayViewModel()
    {
        ToggleListCommand = new RelayCommand(ToggleList);
    }

    public ObservableCollection<ReminderItem> Items { get; } = [];

    public RelayCommand ToggleListCommand { get; }

    public bool IsEmpty => Items.Count == 0;

    public bool IsListOpen
    {
        get => _listOpen;
        private set
        {
            if (!Set(ref _listOpen, value)) return;
            OnPropertyChanged(nameof(ListChevron));
        }
    }

    /// <summary>Chevron in the reminder pill: down when closed, up when the list is open.</summary>
    public string ListChevron => _listOpen ? "\uE70E" : "\uE70D";

    public string Title => Localizer.Get("Today.Title");

    public void ToggleList() => IsListOpen = !_listOpen;

    public void CloseList() => IsListOpen = false;

    public void OpenList() => IsListOpen = true;

    /// <summary>
    /// The list is the data source's Today list (design 12, R10): nothing is added by hand. Rows whose key and
    /// two sentences did not change are left alone, so an open list does not jump every half minute.
    /// </summary>
    public void SetRows(IReadOnlyList<ReminderItem> rows)
    {
        var same = rows.Count == Items.Count
                   && rows.Zip(Items).All(p => p.First.Notice?.Key == p.Second.Notice?.Key && p.First.Text == p.Second.Text
                                               && p.First.When == p.Second.When && p.First.Urgent == p.Second.Urgent
                                               && p.First.Notice?.Link == p.Second.Notice?.Link);
        if (!same)
        {
            Items.Clear();
            foreach (var row in rows) Items.Add(row);
        }
        NotifyContent();
        OnPropertyChanged(nameof(Title));
    }

    private void NotifyContent()
    {
        OnPropertyChanged(nameof(IsEmpty));
    }
}
