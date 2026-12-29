using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One labelled value row of the model configuration: read-only until the user
/// double-clicks it (the pencil is the affordance, the double-click is the gesture).
/// Enter or losing focus commits, Escape cancels.
/// </summary>
public sealed class ModelField : ObservableObject
{
    private readonly string _labelKey;
    private string _value;
    private string _editText;
    private bool _editing;

    public ModelField(string labelKey, string value, bool secret = false)
    {
        _labelKey = labelKey;
        _value = value;
        _editText = value;
        _secret = secret;
        BeginEditCommand = new RelayCommand(BeginEdit);
    }

    public string Label => Localizer.Get(_labelKey);

    /// <summary>What a screen reader says for the pencil.</summary>
    public string EditName => Localizer.Get("Sandbox.Edit") + " " + Label;

    private readonly bool _secret;

    public string Value => _value;

    /// <summary>What the read-only row shows; a secret is always the same run of dots, none when empty.</summary>
    public string DisplayValue => _secret ? (IsBlank ? string.Empty : new string('\u2022', 22)) : _value;

    /// <summary>Nothing saved or typed: the row says so instead of looking filled in.</summary>
    public bool IsBlank => _value.Length == 0;

    public string BlankText => Localizer.Get("Settings.Model.NotSet");

    private string _note = string.Empty;

    /// <summary>Design 39, Z2: a line under the row (how the key is kept, or that it cannot be read here); empty for none.</summary>
    public string Note
    {
        get => _note;
        set
        {
            if (Set(ref _note, value ?? string.Empty)) OnPropertyChanged(nameof(HasNote));
        }
    }

    public bool HasNote => _note.Length > 0;

    public bool IsEditing
    {
        get => _editing;
        private set
        {
            if (!Set(ref _editing, value)) return;
            OnPropertyChanged(nameof(IsReadOnly));
        }
    }

    public bool IsReadOnly => !_editing;

    public string EditText
    {
        get => _editText;
        set => Set(ref _editText, value);
    }

    public RelayCommand BeginEditCommand { get; }

    public void BeginEdit()
    {
        if (IsEditing) return;
        // pre-push review 12-07: a saved key shows as a run of dots; editing it starts empty, so a pasted key is not
        // saved behind the dots (committing nothing keeps the saved key)
        EditText = _secret ? string.Empty : _value;
        IsEditing = true;
    }

    /// <summary>Raised after a value was committed (Enter or losing focus).</summary>
    public event Action? Committed;

    public void Commit()
    {
        if (!IsEditing) return;

        var text = (EditText ?? string.Empty).Trim();
        if (_secret) text = text.TrimStart('•').Trim();
        if (text.Length > 0) _value = text;

        IsEditing = false;
        Committed?.Invoke();
        NotifyValue();
    }

    /// <summary>Set the value without touching the editing state (used when seeding).</summary>
    public void SetValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        _value = value.Trim();
        _editText = _value;
        NotifyValue();
    }

    /// <summary>Empty the row: nothing is saved for it.</summary>
    public void Clear()
    {
        _value = string.Empty;
        _editText = string.Empty;
        IsEditing = false;
        NotifyValue();
    }

    private void NotifyValue()
    {
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(DisplayValue));
        OnPropertyChanged(nameof(IsBlank));
    }

    public void Cancel()
    {
        if (!IsEditing) return;
        EditText = _value;
        IsEditing = false;
    }

    public void RefreshLabel()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(BlankText));
    }
}
