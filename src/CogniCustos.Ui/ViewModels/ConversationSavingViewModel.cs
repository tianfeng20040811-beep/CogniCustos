using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 32, R31: the block in the privacy settings: whether conversations are saved, how many there are, and clearing them.</summary>
public sealed class ConversationSavingViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Action _changed;
    private ConversationCounts _counts = new(0, 0, 0, 0);
    private bool _on;
    private string _message = string.Empty;

    public ConversationSavingViewModel(IShellDataSource source, Action changed, Action askClear)
    {
        _source = source;
        _changed = changed;
        Show = source.ConversationsSupported;
        ClearCommand = new RelayCommand(askClear, () => _counts.Conversations > 0);
        _on = source.SaveConversations;
    }

    public bool Show { get; }

    public ConversationCounts Counts => _counts;

    /// <summary>The tick: a click saves at once. R22: turning it off deletes nothing.</summary>
    public bool On
    {
        get => _on;
        set
        {
            if (value == _on) return;
            if (_source.SetSaveConversations(value) is { } failure)
            {
                Message = string.Format(Localizer.Get("Chat.Hist.Save.Failed"), failure);
                OnPropertyChanged(); // back to what it was
                return;
            }

            Message = string.Empty;
            _on = value;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>T29.</summary>
    public string Stats => string.Format(Localizer.Get("Chat.Hist.Stats"), _counts.Conversations, _counts.Messages, _counts.Starred, _counts.Noted);

    public string Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value)) OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    /// <summary>「清空对话记录」: the shell asks once more, with the numbers.</summary>
    public RelayCommand ClearCommand { get; }

    /// <summary>Counted again when the section opens and after something was saved or cleared.</summary>
    public void Refresh()
    {
        if (!Show) return;
        _counts = _source.ConversationCounts();
        Set(ref _on, _source.SaveConversations, nameof(On));
        OnPropertyChanged(nameof(Counts));
        OnPropertyChanged(nameof(Stats));
        ClearCommand.RaiseCanExecuteChanged();
    }

    public void RefreshText()
    {
        Message = string.Empty;
        OnAllPropertiesChanged();
    }
}
