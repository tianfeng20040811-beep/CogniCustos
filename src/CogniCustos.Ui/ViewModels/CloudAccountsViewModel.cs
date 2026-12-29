using System.Collections.ObjectModel;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One line of the drop-down above the input box: the model on this computer (<see cref="Id"/> null), or an account.</summary>
public sealed class CloudAccountChoice(string? id) : ObservableObject
{
    private string _text = string.Empty;

    public string? Id { get; } = id;

    public string Text
    {
        get => _text;
        internal set => Set(ref _text, value);
    }

    public override string ToString() => Text;
}

/// <summary>Design 45, 1-4 (R3): one row of the list on Settings › 模型配置. The same object stays while the account does, so focus does too.</summary>
public sealed class CloudAccountRow : ObservableObject
{
    private CloudAccountInfo _info;
    private bool _inUse;
    private bool _armed;

    internal CloudAccountRow(CloudAccountInfo info, CloudAccountsViewModel owner)
    {
        _info = info;
        UseCommand = new RelayCommand(() => owner.Use(this));
        EditCommand = new RelayCommand(() => owner.Edit(this));
        RemoveCommand = new RelayCommand(() => owner.Remove(this));
        CancelCommand = new RelayCommand(() => Armed = false);
    }

    internal CloudAccountInfo Info => _info;

    public string Id => _info.Id;

    public string Name => _info.Name;

    /// <summary>"model · host"; the host once only when it is the name too.</summary>
    public string Detail => _info.Name == _info.Host ? _info.Model : _info.Model + " · " + _info.Host;

    public string KeyText => string.Format(Localizer.Get("CloudAccounts.Key"), Localizer.Get("CloudAccounts.Key." + _info.Key));

    public bool KeyWarn => _info.Key == CloudAccountKey.Unreadable;

    /// <summary>This account is asked first.</summary>
    public bool InUse => _inUse;

    public bool CanUse => !_inUse;

    public RelayCommand UseCommand { get; }

    public RelayCommand EditCommand { get; }

    public RelayCommand RemoveCommand { get; }

    public RelayCommand CancelCommand { get; }

    /// <summary>删 was pressed once: the next press removes, 取消 or Esc does not.</summary>
    public bool Armed
    {
        get => _armed;
        internal set
        {
            if (!Set(ref _armed, value)) return;
            OnPropertyChanged(nameof(RemoveText));
            OnPropertyChanged(nameof(RemoveName));
        }
    }

    public string RemoveText => Localizer.Get(_armed ? "CloudAccounts.RemoveConfirm" : "CloudAccounts.Remove");

    // what a screen reader says: the button and whose it is
    public string UseName => Localizer.Get("CloudAccounts.Use") + " " + Name;

    public string EditName => Localizer.Get("CloudAccounts.Edit") + " " + Name;

    public string RemoveName => RemoveText + " " + Name;

    internal void Apply(CloudAccountInfo info, bool inUse)
    {
        _info = info;
        _inUse = inUse;
        OnAllPropertiesChanged();
    }

    internal void Reword() => OnAllPropertiesChanged();
}

/// <summary>
/// Design 45, 1-4: the cloud accounts on Settings › 模型配置 (R3: the list and one form for 添加 and 改) and the drop-down above the
/// assistant's input box (R4). Both read the data source after every change, and so does the tick 先问云端 in the roles table, so the
/// three can only show one value. The form keeps what was typed until it is saved or given up; the key leaves it at once then.
/// </summary>
public sealed class CloudAccountsViewModel : ObservableObject
{
    public const int NameLength = 60;

    /// <summary>What the form sends for "the saved key" (the three-field form's dots).</summary>
    private const string Dots = "••••••";

    private IShellDataSource? _source;
    private CloudAccountsInfo? _info;
    private CloudAccountChoice? _selected;
    private bool _applying;

    public CloudAccountsViewModel()
    {
        AddCommand = new RelayCommand(OpenAdd);
        SaveCommand = new RelayCommand(Save);
        TestCommand = new RelayCommand(() => _ = TestAsync(), () => !_testing);
        CloseFormCommand = new RelayCommand(CloseForm);
        OpenModelsCommand = new RelayCommand(() => ModelsRequested?.Invoke());
    }

    public void Attach(IShellDataSource source)
    {
        _source = source;
        Refresh();
    }

    /// <summary>Something about the accounts changed through this view model: the roles table and the badge follow.</summary>
    public event Action? Changed;

    /// <summary>The drop-down's choice was refused: the reason goes to the panel's own line.</summary>
    public event Action<string>? ChoiceRefused;

    /// <summary>「打开模型配置」 after the last model that could answer was removed.</summary>
    public event Action? ModelsRequested;

    // ---------- the list ----------

    public ObservableCollection<CloudAccountRow> Rows { get; } = [];

    /// <summary>The data source keeps accounts; false: the three fields stay.</summary>
    public bool IsSupported => _info is not null;

    public bool HasAccounts => Rows.Count > 0;

    public bool IsEmpty => IsSupported && Rows.Count == 0;

    public string? InUseId => _info?.InUseId;

    /// <summary>Accounts are kept but none was chosen since the one in use was removed.</summary>
    public bool NoneChosen => _info is { Accounts.Count: > 0 } info && !info.Accounts.Any(a => a.Current);

    public string Caption => Localizer.Get("CloudAccounts.Caption");

    public string EmptyText => Localizer.Get("CloudAccounts.Empty");

    public string InUseText => Localizer.Get("CloudAccounts.InUse");

    public string UseText => Localizer.Get("CloudAccounts.Use");

    public string EditText => Localizer.Get("CloudAccounts.Edit");

    public string CancelText => Localizer.Get("CloudAccounts.Cancel");

    public string RemoveWarn => Localizer.Get("CloudAccounts.RemoveWarn");

    public RelayCommand AddCommand { get; }

    public string AddText => Localizer.Get("CloudAccounts.Add");

    public bool IsFull => _info is { } info && info.Accounts.Count >= info.Max;

    /// <summary>One filled button at a time: with the form open it is 保存.</summary>
    public bool CanAdd => IsSupported && !IsFormOpen && !IsFull;

    public bool ShowsFull => IsFull && !IsFormOpen;

    public string FullText => string.Format(Localizer.Get("CloudAccounts.Full"), _info?.Max ?? 0);

    private string _message = string.Empty;
    private bool _messageWarn;
    private bool _offerModels;

    /// <summary>What the last press came to, under the list.</summary>
    public string Message => _message;

    public bool HasMessage => _message.Length > 0;

    public bool MessageWarn => _messageWarn;

    public bool OffersModels => _offerModels;

    public string OpenModelsText => Localizer.Get("CloudAccounts.OpenModels");

    public RelayCommand OpenModelsCommand { get; }

    private void Say(string message, bool warn = false, bool offerModels = false)
    {
        _message = message;
        _messageWarn = warn;
        _offerModels = offerModels;
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(HasMessage));
        OnPropertyChanged(nameof(MessageWarn));
        OnPropertyChanged(nameof(OffersModels));
    }

    /// <summary>The section was left: a removal asked for once is not half done when the student comes back, and old news is gone.</summary>
    public void Left()
    {
        Disarm();
        Say(string.Empty);
    }

    /// <summary>True when a removal was waiting for its second press.</summary>
    public bool Disarm(CloudAccountRow? but = null)
    {
        var any = false;
        foreach (var row in Rows.Where(r => r.Armed && !ReferenceEquals(r, but)))
        {
            row.Armed = false;
            any = true;
        }

        return any;
    }

    internal void Use(CloudAccountRow row)
    {
        if (_source is null) return;
        Disarm();
        var result = _source.UseCloudAccount(row.Id);
        Refresh();
        if (!result.Ok && row.KeyWarn)
        {
            // the only way on is the key: the form opens on it, with the reason
            Edit(row);
            SayInForm(result.Message, true);
            return;
        }

        Say(result.Message, warn: !result.Ok);
        if (result.Ok) Changed?.Invoke();
    }

    internal void Remove(CloudAccountRow row)
    {
        if (_source is null) return;
        if (!row.Armed)
        {
            Disarm();
            Say(string.Empty);
            row.Armed = true;
            return;
        }

        row.Armed = false;
        var result = _source.RemoveCloudAccount(row.Id);
        if (result.Ok && _editing == row.Id) CloseForm();
        Refresh();
        Say(result.Message, warn: !result.Ok, offerModels: result.NothingAnswers);
        if (result.Ok) Changed?.Invoke();
    }

    // ---------- the drop-down above the input box (R4) ----------

    /// <summary>本机模型, then every account; shown only when there is an account.</summary>
    public ObservableCollection<CloudAccountChoice> Choices { get; } = [];

    public string PickerName => Localizer.Get("CloudAccounts.Picker");

    public string PickerTip => Localizer.Get("CloudAccounts.Picker.Tip");

    public CloudAccountChoice? SelectedChoice
    {
        get => _selected;
        set
        {
            // null: the list was rebuilt under the box; the value then comes from the data source again
            if (_applying || value is null || ReferenceEquals(value, _selected) || _source is null) return;
            var result = _source.UseCloudAccount(value.Id);
            Refresh();
            if (result.Ok)
            {
                Say(string.Empty);
                Changed?.Invoke();
                return;
            }

            ChoiceRefused?.Invoke(result.Message);
            // back to what is true, once the box has finished with its own change
            Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(SelectedChoice)));
        }
    }

    // ---------- the form: 添加账户 and 改 ----------

    private bool _formOpen;
    private string? _editing;
    private string _formName = string.Empty;
    private string _formUrl = string.Empty;
    private string _formModel = string.Empty;
    private string _formKey = string.Empty;
    private string _formMessage = string.Empty;
    private bool _formWarn;
    private bool _testing;
    private CloudTestResult? _test;
    private int _formTurn;

    /// <summary>The form came up: the caret goes to the first box, or to the key when that is what is missing.</summary>
    public event Action<bool>? FormOpened;

    /// <summary>The form closed: focus goes back to where it was opened (an account's 改, or 添加账户 for null).</summary>
    public event Action<string?>? FormClosed;

    public bool IsFormOpen => _formOpen;

    public string FormTitle => EditedRow is { } row
        ? string.Format(Localizer.Get("CloudAccounts.Form.Edit"), row.Name)
        : Localizer.Get("CloudAccounts.Add");

    private CloudAccountRow? EditedRow => _editing is null ? null : Rows.FirstOrDefault(r => r.Id == _editing);

    public string NameLabel => Localizer.Get("CloudAccounts.Form.Name");

    public string NameHint => Localizer.Get("CloudAccounts.Form.NameHint");

    public string UrlLabel => Localizer.Get("Settings.Model.Url");

    public string ModelLabel => Localizer.Get("Settings.Model.Name");

    public string KeyLabel => Localizer.Get("Settings.Model.Api");

    public string DocsNote => Localizer.Get("Settings.Model.DocsNote");

    public string SaveText => Localizer.Get("Settings.Model.Save");

    public string TestText => Localizer.Get(_testing ? "Settings.Model.Testing" : "Settings.Model.Test");

    public string TestNote => Localizer.Get("Settings.Roles.Cloud.TestHint");

    public string FormName
    {
        get => _formName;
        set => Set(ref _formName, value ?? string.Empty);
    }

    public string FormUrl
    {
        get => _formUrl;
        set
        {
            if (!Set(ref _formUrl, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(KeyHint));
            OnPropertyChanged(nameof(KeyNote));
            OnPropertyChanged(nameof(KeyNoteWarn));
        }
    }

    public string FormModel
    {
        get => _formModel;
        set => Set(ref _formModel, value ?? string.Empty);
    }

    /// <summary>What was typed as the key; a saved key is never put here.</summary>
    public string FormKey
    {
        get => _formKey;
        set
        {
            if (!Set(ref _formKey, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(KeyNote));
            OnPropertyChanged(nameof(KeyNoteWarn));
        }
    }

    private bool HasSavedKey => EditedRow?.Info.Key == CloudAccountKey.Saved;

    /// <summary>定下的事 2: a saved key belongs to one address (the same scheme, host and port).</summary>
    private bool AddressMoved => EditedRow is { } row && !SameAddress(_formUrl.Trim(), row.Info.Url);

    private static bool SameAddress(string one, string other) =>
        Uri.TryCreate(one, UriKind.Absolute, out var a) && Uri.TryCreate(other, UriKind.Absolute, out var b)
        && a.Scheme == b.Scheme && a.Port == b.Port && a.Host.Equals(b.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>Inside the empty key box.</summary>
    public string KeyHint => Localizer.Get(HasSavedKey && !AddressMoved ? "CloudAccounts.Form.KeyKept"
        : EditedRow is { KeyWarn: true } || HasSavedKey ? "CloudAccounts.Form.KeyAgain"
        : "CloudAccounts.Form.KeyNone");

    /// <summary>Under the key box: why it is asked for again, or how it is kept.</summary>
    public string KeyNote => EditedRow is { KeyWarn: true } && _formKey.Length == 0 ? Localizer.Get("Settings.Model.Api.Unreadable")
        : KeyNoteWarn ? Localizer.Get("CloudAccounts.Form.KeyMoved")
        : Localizer.Get(_info is { KeysAreKept: false } ? "Settings.Model.Api.NotKept" : "Settings.Model.Api.Note");

    public bool KeyNoteWarn => _formKey.Length == 0 && (EditedRow is { KeyWarn: true } || (HasSavedKey && AddressMoved));

    public string FormMessage => _formMessage;

    public bool HasFormMessage => _formMessage.Length > 0;

    public bool FormMessageWarn => _formWarn;

    public string TestStatus => _test is not { } t ? string.Empty
        : Localizer.Get(t.Ok ? "Settings.Model.TestOk" : "Settings.Model.TestFail") + " · " + t.ElapsedMs + " ms · " + t.Message;

    public bool HasTestStatus => _test is not null;

    public bool TestFailed => _test is { Ok: false };

    public RelayCommand SaveCommand { get; }

    public RelayCommand TestCommand { get; }

    public RelayCommand CloseFormCommand { get; }

    private void OpenAdd() => OpenForm(null);

    internal void Edit(CloudAccountRow row)
    {
        Disarm();
        OpenForm(row);
    }

    private void OpenForm(CloudAccountRow? row)
    {
        Say(string.Empty);
        // the same form again (改 pressed twice): what was typed stays
        if (!_formOpen || _editing != row?.Id)
        {
            _editing = row?.Id;
            _formOpen = true;
            _formTurn++;
            _formName = row?.Info.OwnName ?? string.Empty;
            _formUrl = row?.Info.Url ?? string.Empty;
            _formModel = row?.Info.Model ?? string.Empty;
            _formKey = string.Empty;
            _formMessage = string.Empty;
            _test = null;
            _testing = false;
            OnAllPropertiesChanged();
            TestCommand.RaiseCanExecuteChanged();
        }

        FormOpened?.Invoke(row?.KeyWarn == true);
    }

    private void CloseForm()
    {
        if (!_formOpen) return;
        var from = _editing;
        _formOpen = false;
        _editing = null;
        _formTurn++;
        _formName = _formUrl = _formModel = _formKey = _formMessage = string.Empty;
        _test = null;
        _testing = false;
        OnAllPropertiesChanged();
        TestCommand.RaiseCanExecuteChanged();
        FormClosed?.Invoke(from);
    }

    private void SayInForm(string message, bool warn)
    {
        _formMessage = message;
        _formWarn = warn;
        OnPropertyChanged(nameof(FormMessage));
        OnPropertyChanged(nameof(HasFormMessage));
        OnPropertyChanged(nameof(FormMessageWarn));
    }

    /// <summary>
    /// An empty key box means "the saved one" for an account that has one: the dots say so, and the store then asks for the key again
    /// when the address changed. For an account without a saved key it means no key.
    /// </summary>
    private string KeyToSend => _formKey.Trim().Length > 0 ? _formKey.Trim()
        : HasSavedKey || EditedRow is { KeyWarn: true } ? Dots
        : string.Empty;

    private void Save()
    {
        if (_source is null || !_formOpen) return;
        var result = _editing is { } id
            ? _source.ChangeCloudAccount(id, _formName, _formModel, _formUrl, KeyToSend)
            : _source.AddCloudAccount(_formName, _formModel, _formUrl, KeyToSend);
        if (!result.Ok)
        {
            // the form stays as it is, the reason beside it
            SayInForm(result.Message, true);
            return;
        }

        CloseForm();
        Refresh();
        Say(result.Message);
        Changed?.Invoke();
    }

    /// <summary>What is in the form now, saved or not; the answer of a form that was closed meanwhile is dropped.</summary>
    private async Task TestAsync()
    {
        if (_source is not { } source || _testing || !_formOpen) return;
        var turn = _formTurn;
        var (id, model, url, key) = (_editing, _formModel, _formUrl, KeyToSend);
        SetTest(true, null);
        CloudTestResult result;
        try
        {
            result = await Task.Run(() => source.TestCloudAccountAsync(id, model, url, key)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            result = new CloudTestResult(false, Localizer.Reason(ex), 0);
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (turn == _formTurn) SetTest(false, result);
        });
    }

    private void SetTest(bool testing, CloudTestResult? result)
    {
        _testing = testing;
        _test = result;
        TestCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(TestText));
        OnPropertyChanged(nameof(TestStatus));
        OnPropertyChanged(nameof(HasTestStatus));
        OnPropertyChanged(nameof(TestFailed));
    }

    // ---------- from the data source ----------

    /// <summary>Read the accounts again: the rows, the drop-down and what is in use, all from one answer.</summary>
    public void Refresh()
    {
        _info = _source?.CloudAccounts();
        var accounts = _info?.Accounts ?? [];
        var inUse = _info?.InUseId;
        _applying = true;
        try
        {
            for (var i = Rows.Count - 1; i >= 0; i--)
                if (accounts.All(a => a.Id != Rows[i].Id)) Rows.RemoveAt(i);
            for (var i = 0; i < accounts.Count; i++)
            {
                var at = IndexOf(Rows, r => r.Id == accounts[i].Id);
                if (at < 0) Rows.Insert(i, new CloudAccountRow(accounts[i], this));
                else if (at != i) Rows.Move(at, i);
                Rows[i].Apply(accounts[i], accounts[i].Id == inUse);
            }

            if (Choices.Count == 0) Choices.Add(new CloudAccountChoice(null));
            for (var i = Choices.Count - 1; i > 0; i--)
                if (accounts.All(a => a.Id != Choices[i].Id)) Choices.RemoveAt(i);
            for (var i = 0; i < accounts.Count; i++)
            {
                var at = IndexOf(Choices, c => c.Id == accounts[i].Id);
                if (at < 0) Choices.Insert(i + 1, new CloudAccountChoice(accounts[i].Id));
                else if (at != i + 1) Choices.Move(at, i + 1);
            }

            WordChoices();
            _selected = Choices.FirstOrDefault(c => c.Id == inUse) ?? Choices[0];
        }
        finally
        {
            _applying = false;
        }

        OnAllPropertiesChanged();
    }

    private static int IndexOf<T>(ObservableCollection<T> list, Func<T, bool> match)
    {
        for (var i = 0; i < list.Count; i++)
            if (match(list[i])) return i;
        return -1;
    }

    private void WordChoices()
    {
        foreach (var choice in Choices)
        {
            choice.Text = _info?.Accounts.FirstOrDefault(a => a.Id == choice.Id) is { } account
                ? account.Name + " · " + account.Model
                : Localizer.Get("CloudAccounts.Local");
        }
    }

    /// <summary>The interface language changed: every sentence again; a report of the last press is in the other language and goes.</summary>
    public void RefreshText()
    {
        WordChoices();
        foreach (var row in Rows) row.Reword();
        _formMessage = string.Empty;
        Say(string.Empty);
        OnAllPropertiesChanged();
    }
}
