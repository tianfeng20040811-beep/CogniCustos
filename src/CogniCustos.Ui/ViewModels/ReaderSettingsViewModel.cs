using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One action in Settings › Point read (design 14, 5.6).</summary>
public sealed class ReaderActionRow : ObservableObject
{
    private readonly ReaderSettingsViewModel _owner;
    private bool _deleteArmed;

    public ReaderActionRow(ReaderSettingsViewModel owner, ReaderQuickAction action, int index, int count)
    {
        _owner = owner;
        Action = action;
        Index = index;
        Count = count;
        MoveUpCommand = new RelayCommand(() => _owner.Move(this, -1), () => CanMoveUp);
        MoveDownCommand = new RelayCommand(() => _owner.Move(this, 1), () => CanMoveDown);
        EditCommand = new RelayCommand(() => _owner.BeginEdit(this), () => !_owner.IsEditing);
        DeleteCommand = new RelayCommand(() =>
        {
            if (!CanDelete) return;
            if (!_deleteArmed)
            {
                _owner.DisarmAll();
                DeleteArmed = true;
                return;
            }

            _owner.Delete(this);
        }, () => CanDelete);
    }

    public ReaderQuickAction Action { get; }
    public int Index { get; }
    public int Count { get; }
    public string Id => Action.Id;
    public string Name => Action.ShownName;
    public string Preview => Action.Instruction.Replace("\n", " ").Trim();
    public string FormLabel => Localizer.Get(Action.Form switch
    {
        ReaderActionForms.Map => "Settings.Reader.Form.Map",
        ReaderActionForms.Flow => "Settings.Reader.Form.Flow", // design 33, Q10
        _ => "Settings.Reader.Form.Text",
    });
    public bool BuiltIn => Action.BuiltIn;
    public bool Edited => Action.BuiltIn && (Action.Name.Length > 0 || Action.InstructionEdited);
    public string BuiltInText => Localizer.Get("Settings.Reader.BuiltIn");
    public string EditedText => Localizer.Get("Settings.Reader.Edited");

    /// <summary>Ticked: shown in the reader. A write saves at once.</summary>
    public bool IsShown
    {
        get => !Action.Hidden;
        set
        {
            if (value == !Action.Hidden) return;
            _owner.SetShown(this, value);
        }
    }

    public bool CanMoveUp => Index > 0 && !_owner.IsEditing;
    public bool CanMoveDown => Index < Count - 1 && !_owner.IsEditing;
    public bool CanDelete => !Action.BuiltIn && !_owner.IsEditing;
    public bool CanToggle => !_owner.IsEditing;

    public bool DeleteArmed
    {
        get => _deleteArmed;
        set
        {
            if (!Set(ref _deleteArmed, value)) return;
            OnPropertyChanged(nameof(DeleteNotArmed));
        }
    }

    public bool DeleteNotArmed => !_deleteArmed;

    public string ShownTip => Localizer.Get("Settings.Reader.Shown");
    public string MoveUpTip => Localizer.Get("Settings.Reader.MoveUp");
    public string MoveDownTip => Localizer.Get("Settings.Reader.MoveDown");
    public string EditTip => Localizer.Get("Settings.Reader.Edit");
    public string DeleteTip => Localizer.Get("Settings.Reader.Delete");
    public string DeleteConfirmText => Localizer.Get("Settings.Reader.Delete.Confirm");

    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }

    /// <summary>The page flips the checkbox back after a failed save.</summary>
    public void Reannounce() => OnPropertyChanged(nameof(IsShown));
}

/// <summary>
/// Design 14, 6.3: Settings › Point read. Every change saves at once through the data source; a refusal puts the
/// page back and says why. The reader's bar is rebuilt after each successful save.
/// </summary>
public sealed class ReaderSettingsViewModel : ObservableObject
{
    private IShellDataSource? _source;
    private Action? _changed;
    private List<ReaderQuickAction> _actions = ReaderActionDefaults.Set().Actions.ToList();
    private ReadingPreferences _prefs = ReadingPreferences.Default;
    private bool _isEditing;
    private bool _isNew;
    private ReaderQuickAction? _editing;
    private string _editName = string.Empty;
    private string _editInstruction = string.Empty;
    private string _editForm = ReaderActionForms.Text;
    private string _error = string.Empty;
    private string _message = string.Empty;
    private bool _resetArmed;
    private string _defaultInstructionShown = string.Empty;

    public ReaderSettingsViewModel()
    {
        AddCommand = new RelayCommand(() => BeginNew(), () => CanAdd);
        ResetCommand = new RelayCommand(Reset, () => !_isEditing);
        SaveEditCommand = new RelayCommand(SaveEdit, () => _isEditing);
        CancelEditCommand = new RelayCommand(CancelEdit, () => _isEditing);
        RestoreBuiltInCommand = new RelayCommand(RestoreBuiltIn, () => CanRestoreBuiltIn);
        SetFormCommand = new RelayCommand(p =>
        {
            if (!CanChangeForm || p is not string form) return;
            EditForm = form == ReaderActionForms.Map ? ReaderActionForms.Map : ReaderActionForms.Text;
        });
        SetLanguageCommand = new RelayCommand(p => { if (p is string v) SavePrefs(_prefs with { Language = v }); });
        SetDepthCommand = new RelayCommand(p => { if (p is string v) SavePrefs(_prefs with { Depth = v }); });
    }

    public void Attach(IShellDataSource source, Action changed)
    {
        _source = source;
        _changed = changed;
        Refresh();
    }

    /// <summary>Read the list and preferences again (when the section is selected).</summary>
    public void Refresh()
    {
        if (_source is null) return;
        try
        {
            var set = _source.ReaderActions();
            _actions = set.Actions.ToList();
            _prefs = set.Preferences;
        }
        catch (Exception ex)
        {
            Message = Localizer.Get("Settings.Reader.SaveFailed") + " " + Localizer.Reason(ex);
        }

        Rebuild();
    }

    public ObservableCollection<ReaderActionRow> Rows { get; } = [];

    public string Header => Localizer.Get("Settings.Reader.Actions.Header");
    public string Note => Localizer.Get("Settings.Reader.Actions.Note");
    public string CountText => string.Format(Localizer.Get("Settings.Reader.Count"), _actions.Count, ReaderActionLimits.MaxActions);
    public bool CanAdd => _actions.Count < ReaderActionLimits.MaxActions && !_isEditing;
    public bool IsFull => _actions.Count >= ReaderActionLimits.MaxActions;
    public string AddFullText => string.Format(Localizer.Get("Settings.Reader.Add.Full"), ReaderActionLimits.MaxActions);
    public string AddText => Localizer.Get("Settings.Reader.Add");
    public RelayCommand AddCommand { get; }

    public bool ResetArmed
    {
        get => _resetArmed;
        private set
        {
            if (!Set(ref _resetArmed, value)) return;
            OnPropertyChanged(nameof(ResetNotArmed));
        }
    }

    public bool ResetNotArmed => !_resetArmed;
    public string ResetText => Localizer.Get("Settings.Reader.Reset");
    public string ResetConfirmText => Localizer.Get("Settings.Reader.Reset.Confirm");
    public string ResetWarn => Localizer.Get("Settings.Reader.Reset.Warn");
    public RelayCommand ResetCommand { get; }

    // ---------- the form ----------

    public bool IsEditing
    {
        get => _isEditing;
        private set
        {
            if (!Set(ref _isEditing, value)) return;
            RaiseCommands();
            foreach (var row in Rows) { row.MoveUpCommand.RaiseCanExecuteChanged(); row.MoveDownCommand.RaiseCanExecuteChanged(); row.EditCommand.RaiseCanExecuteChanged(); row.DeleteCommand.RaiseCanExecuteChanged(); }
            Rebuild();
        }
    }

    public bool IsNew => _isNew;
    public string FormTitle => _isNew ? Localizer.Get("Settings.Reader.Form.Title.New")
        : string.Format(Localizer.Get("Settings.Reader.Form.Title.Edit"), _editing?.ShownName ?? string.Empty);

    public string NameLabel => Localizer.Get("Settings.Reader.Field.Name");
    public string NameHint => Localizer.Get("Settings.Reader.Field.Name.Hint");
    public string InstructionLabel => Localizer.Get("Settings.Reader.Field.Instruction");
    public string InstructionHint => Localizer.Get("Settings.Reader.Field.Instruction.Hint");
    public string FormLabel => Localizer.Get("Settings.Reader.Field.Form");
    public string FormFixedText => Localizer.Get("Settings.Reader.Field.Form.Fixed");
    public string MapNoteText => Localizer.Get("Settings.Reader.Field.Form.MapNote");
    public string TextFormText => Localizer.Get("Settings.Reader.Form.Text");
    public string MapFormText => Localizer.Get("Settings.Reader.Form.Map");
    public string SaveText => Localizer.Get("Settings.Reader.Save");
    public string CancelText => Localizer.Get("Settings.Reader.Cancel");
    public string RestoreText => Localizer.Get("Settings.Reader.Restore");

    public string EditName
    {
        get => _editName;
        set
        {
            if (!Set(ref _editName, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(NameCounter));
            OnPropertyChanged(nameof(NameOver));
        }
    }

    public string NameCounter => string.Format(Localizer.Get("Settings.Reader.Counter"), ReaderActionLimits.NameUnits(_editName), ReaderActionLimits.MaxNameUnits);
    public bool NameOver => ReaderActionLimits.NameUnits(_editName) > ReaderActionLimits.MaxNameUnits;

    public string EditInstruction
    {
        get => _editInstruction;
        set
        {
            if (!Set(ref _editInstruction, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(InstructionCounter));
            OnPropertyChanged(nameof(InstructionOver));
        }
    }

    public string InstructionCounter => string.Format(Localizer.Get("Settings.Reader.Counter"), _editInstruction.Trim().Length, ReaderActionLimits.MaxInstructionChars);
    public bool InstructionOver => _editInstruction.Trim().Length > ReaderActionLimits.MaxInstructionChars;

    public string EditForm
    {
        get => _editForm;
        private set
        {
            if (!Set(ref _editForm, value)) return;
            OnPropertyChanged(nameof(EditFormIsText));
            OnPropertyChanged(nameof(EditFormIsMap));
        }
    }

    public bool EditFormIsText => _editForm == ReaderActionForms.Text;
    public bool EditFormIsMap => _editForm == ReaderActionForms.Map;
    public bool CanChangeForm => _isEditing && (_isNew || _editing is { BuiltIn: false });
    public bool FormFixed => _isEditing && _editing is { BuiltIn: true };
    public bool CanRestoreBuiltIn => _isEditing && _editing is { BuiltIn: true } e && (e.Name.Length > 0 || e.InstructionEdited);

    public RelayCommand SetFormCommand { get; }
    public RelayCommand SaveEditCommand { get; }
    public RelayCommand CancelEditCommand { get; }
    public RelayCommand RestoreBuiltInCommand { get; }

    public string Error
    {
        get => _error;
        private set
        {
            if (!Set(ref _error, value)) return;
            OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _error.Length > 0;

    // ---------- reading preferences ----------

    public string PrefsHeader => Localizer.Get("Settings.Reader.Prefs.Header");
    public string PrefsNote => Localizer.Get("Settings.Reader.Prefs.Note");
    public string LanguageLabel => Localizer.Get("Settings.Reader.Prefs.Language");
    public string LanguageAutoText => Localizer.Get("Settings.Reader.Prefs.Language.Auto");
    public string LanguageChineseText => Localizer.Get("Lang.Chinese");
    public string LanguageEnglishText => Localizer.Get("Lang.English");
    public string LanguageHint => Localizer.Get("Settings.Reader.Prefs.Language.Hint");
    public string DepthLabel => Localizer.Get("Settings.Reader.Prefs.Depth");
    public string DepthBriefText => Localizer.Get("Settings.Reader.Prefs.Depth.Brief");
    public string DepthStandardText => Localizer.Get("Settings.Reader.Prefs.Depth.Standard");
    public string DepthDetailedText => Localizer.Get("Settings.Reader.Prefs.Depth.Detailed");
    public string DepthHint => Localizer.Get("Settings.Reader.Prefs.Depth.Hint");
    public string KeepTermsText => Localizer.Get("Settings.Reader.Prefs.KeepTerms");

    public string Language => _prefs.Language;
    public string Depth => _prefs.Depth;
    public bool LanguageIsAuto => _prefs.Language == ReadingPreferences.Auto;
    public bool LanguageIsChinese => _prefs.Language == ReadingPreferences.Chinese;
    public bool LanguageIsEnglish => _prefs.Language == ReadingPreferences.English;
    public bool DepthIsBrief => _prefs.Depth == ReadingPreferences.Brief;
    public bool DepthIsStandard => _prefs.Depth == ReadingPreferences.Standard;
    public bool DepthIsDetailed => _prefs.Depth == ReadingPreferences.Detailed;

    public bool KeepTerms
    {
        get => _prefs.KeepTerms;
        set
        {
            if (value == _prefs.KeepTerms) return;
            SavePrefs(_prefs with { KeepTerms = value });
        }
    }

    /// <summary>Design 27, R31: E12.</summary>
    public bool AutoEvidence
    {
        get => _prefs.AutoEvidence;
        set
        {
            if (value == _prefs.AutoEvidence) return;
            SavePrefs(_prefs with { AutoEvidence = value });
        }
    }

    public string AutoEvidenceText => Localizer.Get("Settings.Reader.Prefs.AutoEvidence");

    /// <summary>Design 27, R73: the reader opens with highlights shown.</summary>
    public bool ShowHighlights
    {
        get => _prefs.ShowHighlights;
        set
        {
            if (value == _prefs.ShowHighlights) return;
            SavePrefs(_prefs with { ShowHighlights = value });
        }
    }

    public string ShowHighlightsText => Localizer.Get("Settings.Reader.Prefs.ShowHighlights");
    public string HighlightColourLabel => Localizer.Get("Settings.Reader.Prefs.HighlightColour");
    public string HighlightColour => ReaderHighlights.ColourOf(_prefs.HighlightColour);
    public bool ColourIsYellow => HighlightColour == "yellow";
    public bool ColourIsGreen => HighlightColour == "green";
    public bool ColourIsBlue => HighlightColour == "blue";
    public bool ColourIsPink => HighlightColour == "pink";
    public bool ColourIsOrange => HighlightColour == "orange";

    private RelayCommand? _setHighlightColour;

    public RelayCommand SetHighlightColourCommand => _setHighlightColour ??= new RelayCommand(p =>
    {
        if (p is string colour && ReaderHighlights.Colours.Any(c => c.Name == colour) && colour != HighlightColour)
            SavePrefs(_prefs with { HighlightColour = colour });
    });

    public RelayCommand SetLanguageCommand { get; }
    public RelayCommand SetDepthCommand { get; }

    /// <summary>The line shown when a save could not be written.</summary>
    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    // ---------- actions ----------

    internal void DisarmAll()
    {
        foreach (var row in Rows) row.DeleteArmed = false;
        ResetArmed = false;
    }

    /// <summary>Saves a new list; on a refusal the page goes back to what is stored and says why.</summary>
    private bool Save(List<ReaderQuickAction> next)
    {
        if (_source is null) return false;
        string? refused;
        try
        {
            refused = _source.SaveReaderActions(next);
        }
        catch (Exception ex)
        {
            refused = Localizer.Reason(ex);
        }

        if (refused is not null)
        {
            Message = Localizer.Get("Settings.Reader.SaveFailed") + " " + refused;
            Refresh();
            return false;
        }

        Message = string.Empty;
        _actions = next;
        Refresh();
        _changed?.Invoke();
        return true;
    }

    internal void SetShown(ReaderActionRow row, bool shown)
    {
        DisarmAll();
        var next = _actions.Select(a => a.Id == row.Id ? a with { Hidden = !shown } : a).ToList();
        if (!Save(next)) row.Reannounce();
    }

    internal void Move(ReaderActionRow row, int by)
    {
        DisarmAll();
        var next = _actions.ToList();
        var i = next.FindIndex(a => a.Id == row.Id);
        var j = i + by;
        if (i < 0 || j < 0 || j >= next.Count) return;
        (next[i], next[j]) = (next[j], next[i]);
        Save(next);
    }

    internal void Delete(ReaderActionRow row)
    {
        var next = _actions.Where(a => a.Id != row.Id).ToList();
        Save(next);
    }

    private void Reset()
    {
        if (!_resetArmed)
        {
            DisarmAll();
            ResetArmed = true;
            return;
        }

        ResetArmed = false;
        if (_source is null) return;
        string? refused;
        try
        {
            refused = _source.ResetReaderActions();
        }
        catch (Exception ex)
        {
            refused = Localizer.Reason(ex);
        }

        Message = refused is null ? string.Empty : Localizer.Get("Settings.Reader.SaveFailed") + " " + refused;
        Refresh();
        if (refused is null) _changed?.Invoke();
    }

    private void BeginNew()
    {
        if (!CanAdd) return;
        DisarmAll();
        _isNew = true;
        _editing = null;
        _defaultInstructionShown = string.Empty;
        EditName = string.Empty;
        EditInstruction = string.Empty;
        EditForm = ReaderActionForms.Text;
        Error = string.Empty;
        IsEditing = true;
        RaiseForm();
    }

    internal void BeginEdit(ReaderActionRow row)
    {
        if (_isEditing) return;
        DisarmAll();
        _isNew = false;
        _editing = row.Action;
        EditName = row.Action.ShownName;
        EditInstruction = row.Action.Instruction;
        _defaultInstructionShown = row.Action.BuiltIn && !row.Action.InstructionEdited ? row.Action.Instruction.Trim() : string.Empty;
        EditForm = row.Action.Form;
        Error = string.Empty;
        IsEditing = true;
        RaiseForm();
    }

    private void CancelEdit()
    {
        _editing = null;
        _isNew = false;
        Error = string.Empty;
        IsEditing = false;
        RaiseForm();
    }

    private void SaveEdit()
    {
        var name = _editName.Trim();
        var instruction = _editInstruction.Trim();
        ReaderQuickAction changed;
        if (_isNew)
        {
            changed = new ReaderQuickAction(ReaderActionIds.NewCustom(), name, instruction, _editForm, false, false, false);
        }
        else if (_editing is { BuiltIn: true } b)
        {
            // the default name in this language is stored as empty; the default instruction likewise
            var defaultName = Localizer.Get("Reader.Quick.Name." + b.Id);
            // an instruction edited before stays edited until "back to the original"; the default is not known here then
            var edited = b.InstructionEdited || instruction != _defaultInstructionShown;
            changed = b with
            {
                Name = name.Length == 0 || name == defaultName ? string.Empty : name,
                Instruction = edited ? instruction : b.Instruction,
                InstructionEdited = edited,
            };
        }
        else if (_editing is { } c)
        {
            changed = c with { Name = name, Instruction = instruction, Form = _editForm };
        }
        else return;

        // a built-in with an empty name keeps its own name, so an empty name is refused only for custom ones
        if (!changed.BuiltIn && name.Length == 0)
        {
            Error = Localizer.Get("Settings.Reader.Error.NameEmpty");
            return;
        }

        var next = _isNew ? _actions.Append(changed).ToList() : _actions.Select(a => a.Id == changed.Id ? changed : a).ToList();
        if (ReaderActionValidation.Check(next, a => a.ShownName) is { } reason)
        {
            Error = reason;
            return;
        }

        if (Save(next))
        {
            Error = string.Empty;
            _editing = null;
            _isNew = false;
            IsEditing = false;
            RaiseForm();
        }
        else
        {
            Error = Message;
        }
    }

    private void RestoreBuiltIn()
    {
        if (_editing is not { BuiltIn: true } b) return;
        var restored = b with { Name = string.Empty, InstructionEdited = false, Instruction = string.Empty };
        var next = _actions.Select(a => a.Id == b.Id ? restored : a).ToList();
        if (Save(next))
        {
            _editing = null;
            IsEditing = false;
            RaiseForm();
        }
    }

    private void SavePrefs(ReadingPreferences next)
    {
        if (_source is null) return;
        string? refused;
        try
        {
            refused = _source.SaveReadingPreferences(next);
        }
        catch (Exception ex)
        {
            refused = Localizer.Reason(ex);
        }

        if (refused is null) _prefs = next;
        Message = refused is null ? string.Empty : Localizer.Get("Settings.Reader.SaveFailed") + " " + refused;
        RaisePrefs();
        if (refused is null) _changed?.Invoke();
    }

    private void Rebuild()
    {
        Rows.Clear();
        for (var i = 0; i < _actions.Count; i++) Rows.Add(new ReaderActionRow(this, _actions[i], i, _actions.Count));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(IsFull));
        RaiseCommands();
        RaisePrefs();
    }

    private void RaiseCommands()
    {
        AddCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
        SaveEditCommand.RaiseCanExecuteChanged();
        CancelEditCommand.RaiseCanExecuteChanged();
        RestoreBuiltInCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanAdd));
    }

    private void RaiseForm()
    {
        foreach (var name in new[] { nameof(IsNew), nameof(FormTitle), nameof(CanChangeForm), nameof(FormFixed), nameof(CanRestoreBuiltIn) })
            OnPropertyChanged(name);
        RaiseCommands();
    }

    private void RaisePrefs()
    {
        foreach (var name in new[] { nameof(Language), nameof(Depth), nameof(LanguageIsAuto), nameof(LanguageIsChinese), nameof(LanguageIsEnglish),
                     nameof(DepthIsBrief), nameof(DepthIsStandard), nameof(DepthIsDetailed), nameof(KeepTerms), nameof(AutoEvidence),
                     nameof(ShowHighlights), nameof(HighlightColour), nameof(ColourIsYellow), nameof(ColourIsGreen), nameof(ColourIsBlue),
                     nameof(ColourIsPink), nameof(ColourIsOrange) })
            OnPropertyChanged(name);
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        Message = string.Empty;
        Error = string.Empty;
    }

    public void RefreshText()
    {
        Rebuild();
        OnAllPropertiesChanged();
    }
}
