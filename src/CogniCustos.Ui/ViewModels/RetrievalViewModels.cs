using System.Collections.ObjectModel;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One mailbox folder found in Thunderbird, with its read switch.</summary>
public sealed class MailFolderRow : ObservableObject
{
    private bool _enabled;

    public MailFolderRow(string account, string folder, string mailbox, string server,
        double megabytes, bool enabled, string newest = "")
    {
        Account = account;
        Folder = folder;
        Mailbox = mailbox.Length > 0 ? mailbox : account;
        Server = server;
        Megabytes = megabytes;
        Newest = newest;
        _enabled = enabled;
    }

    public string Account { get; }
    public string Folder { get; }

    /// <summary>The real mailbox address (falls back to the directory name).</summary>
    public string Mailbox { get; }

    public string Server { get; }

    /// <summary>The folder's size, for the size text and the largest one in the status line.</summary>
    public double Megabytes { get; }

    /// <summary>"282.3 MB" or "under 1 MB" in the interface language (design 08, 5.3).</summary>
    public string SizeText => SizeOf(Megabytes);

    public static string SizeOf(double megabytes) =>
        megabytes >= 1 ? $"{megabytes:0.#} MB" : Localizer.Get("Settings.Email.UnderOneMb");

    public void RefreshText() => OnPropertyChanged(nameof(SizeText));

    /// <summary>When this folder last changed ("2026-12-04"), empty when unknown.</summary>
    public string Newest { get; }

    /// <summary>Mailbox + folder: what the person recognises.</summary>
    public string Display => $"{Mailbox} / {Folder}";

    /// <summary>The server directory, only when it says something the address does not.</summary>
    public string DirectoryNote => Server == Mailbox || Server.Length == 0 ? string.Empty : Server;

    public bool HasDirectoryNote => DirectoryNote.Length > 0;

    /// <summary>Flipping this reads or ignores the folder from the next fetch on.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (!Set(ref _enabled, value)) return;
            Toggled?.Invoke(this, value);
        }
    }

    public event Action<MailFolderRow, bool>? Toggled;
}

/// <summary>
/// One mailbox card (design 08, U3): its tick means "at least one of its folders is read" (G6): ticking reads all of
/// them, clearing it reads none. The second line, the folder list and "only this one" are worked out from
/// <see cref="Folders"/> every time they are shown.
/// </summary>
public sealed class MailboxRow : ObservableObject
{
    private bool _othersRead;

    public MailboxRow(string mailbox, string server, string newest = "")
    {
        Mailbox = mailbox;
        Server = server;
        Newest = newest;

        OnlyCommand = new RelayCommand(() => OnlyRequested?.Invoke(Mailbox));
        Folders.CollectionChanged += (_, e) =>
        {
            foreach (var row in e.NewItems?.OfType<MailFolderRow>() ?? [])
                row.PropertyChanged += (_, p) => { if (p.PropertyName == nameof(MailFolderRow.Enabled)) Changed(); };
            Changed();
        };
    }

    public string Mailbox { get; }
    public string Server { get; }
    public string Newest { get; }

    public int FolderCount => Folders.Count;

    public int ReadCount => Folders.Count(f => f.Enabled);

    /// <summary>Under the address: what is read, how much, on which server, and when it last changed.</summary>
    public string SummaryLine
    {
        get
        {
            var server = Server.Length > 0 ? Server : Mailbox;
            string text;
            if (Folders.Count == 1)
            {
                var only = Folders[0];
                var parts = new List<string>();
                if (!only.Enabled) parts.Add(Localizer.Get("Settings.Email.NotRead"));
                parts.Add(only.Folder);
                parts.Add(only.SizeText);
                parts.Add(server);
                text = string.Join(" · ", parts);
            }
            else if (ReadCount == FolderCount) text = string.Format(Localizer.Get("Settings.Email.Line.All"), FolderCount, server);
            else if (ReadCount == 0) text = string.Format(Localizer.Get("Settings.Email.Line.None"), FolderCount, server);
            else text = string.Format(Localizer.Get("Settings.Email.Line.Some"), ReadCount, FolderCount, server);
            return Newest.Length > 0 ? text + " · " + string.Format(Localizer.Get("Settings.Email.Changed"), Newest) : text;
        }
    }

    /// <summary>One folder is governed by the mailbox's own tick, so it is not listed again.</summary>
    public bool ShowFolders => Folders.Count > 1;

    /// <summary>"Only this one" helps only when another mailbox is read too.</summary>
    public bool ShowOnly => _othersRead;

    /// <summary>Set by the list: whether any other mailbox reads a folder.</summary>
    public void SetOthersRead(bool othersRead)
    {
        _othersRead = othersRead;
        OnPropertyChanged(nameof(ShowOnly));
    }

    public void RefreshText()
    {
        foreach (var folder in Folders) folder.RefreshText();
        OnPropertyChanged(nameof(SummaryLine));
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(SummaryLine));
        OnPropertyChanged(nameof(ShowFolders));
        OnPropertyChanged(nameof(FolderCount));
        OnPropertyChanged(nameof(ReadCount));
    }

    /// <summary>At least one folder is read (G6). Ticking asks for all of them, clearing it for none.</summary>
    public bool Enabled
    {
        get => Folders.Any(f => f.Enabled);
        set
        {
            if (value == Enabled && (value ? ReadCount == FolderCount : ReadCount == 0)) return;
            Toggled?.Invoke(this, value);
            OnPropertyChanged();
        }
    }

    /// <summary>The folders this mailbox contributes (so the page can nest them).</summary>
    public ObservableCollection<MailFolderRow> Folders { get; } = [];

    public RelayCommand OnlyCommand { get; }

    public event Action<MailboxRow, bool>? Toggled;
    public event Action<string>? OnlyRequested;
}

/// <summary>One account of 「不用 Thunderbird，直接连邮箱」.</summary>
public sealed class EmailAccountRow : ObservableObject
{
    private Func<string>? _said;
    private bool _testing;
    private readonly bool _unreadOnly;
    private readonly int _lookbackDays;

    public EmailAccountRow(EmailAccountInfo account)
    {
        Account = account;
        Address = account.Address;
        Host = account.Host;
        Port = account.Port;
        _lookbackDays = account.LookbackDays;
        _unreadOnly = account.UnreadOnly;
        DeleteCommand = new RelayCommand(() => DeleteRequested?.Invoke(this));
        TestCommand = new RelayCommand(() => TestRequested?.Invoke(this), () => CanTest);
    }

    public EmailAccountInfo Account { get; }
    public string Address { get; }
    public string Host { get; }
    public int Port { get; }
    public string Server => $"{Host}:{Port}";

    /// <summary>Built from resources, so it re-renders when the language changes.</summary>
    public string Scope => string.Format(Localizer.Get("Settings.Email.ScopeFormat"), _lookbackDays,
        Localizer.Get(_unreadOnly ? "Settings.Email.UnreadOnly" : "Settings.Email.All"));

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Scope));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(HasStatus));
    }

    /// <summary>
    /// What a test just came to, else what is known to be wrong: a Microsoft account (design 44, R10), a password this computer cannot
    /// open (design 39, Z2), one the server refused today (R3). Nothing wrong: no line.
    /// </summary>
    public string Status => _said is { } said ? said()
        : Account.Microsoft ? Localizer.Get("Settings.Email.Microsoft")
        : Account.SecretUnreadable ? Localizer.Get("Settings.Email.Secret.Unreadable")
        : Account.SignInFailed ? MailText.Problem(MailProblem.SignInFailed, Address) + " " + Localizer.Get("Settings.Email.NotToday")
        : string.Empty;

    public bool HasStatus => Status.Length > 0;

    public void Say(Func<string> text)
    {
        _said = text;
        RefreshText();
    }

    /// <summary>One sign-in at a time; a Microsoft account is not tried.</summary>
    public bool CanTest => !_testing && !Account.Microsoft;

    public bool Testing
    {
        get => _testing;
        set
        {
            if (!Set(ref _testing, value)) return;
            OnPropertyChanged(nameof(CanTest));
            TestCommand.RaiseCanExecuteChanged();
        }
    }

    public RelayCommand DeleteCommand { get; }
    public RelayCommand TestCommand { get; }

    public event Action<EmailAccountRow>? DeleteRequested;
    public event Action<EmailAccountRow>? TestRequested;
}

/// <summary>
/// 邮件读取: the mail folder, Thunderbird, and the accounts read without it (design 44): the list, an add form and a
/// test. An address, a server and a secret that is never shown again, with a status that comes from really signing in.
/// </summary>
public sealed class EmailRetrievalViewModel : ObservableObject
{
    /// <summary>Design 28: the important-senders card.</summary>
    public ImportantSendersViewModel Important { get; } = new();

    /// <summary>Design 48, 4-6: what to leave out of mail.</summary>
    public MailRulesViewModel Rules { get; } = new();

    // ---------- the mail folder, "read now" and what the page promises (design 11, 5.4, R34–R36) ----------

    private string _folderPath = string.Empty;
    private string _savedFolder = string.Empty;
    private MailStatusInfo _mail = MailStatusInfo.NotWired;
    private bool _reading;
    private string _folderNote = string.Empty;
    private bool _folderNoteIsWarn;

    /// <summary>The folder box; saving it does not read (R36).</summary>
    public string FolderPath
    {
        get => _folderPath;
        set
        {
            if (!Set(ref _folderPath, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(CanSaveFolder));
        }
    }

    public bool FolderIsSet => _mail.FolderSet;

    public bool CanSaveFolder => _folderPath.Trim().Length > 0 && !string.Equals(_folderPath.Trim(), _savedFolder, StringComparison.OrdinalIgnoreCase);

    public string FolderStateText => !_mail.FolderSet ? Localizer.Get("Mail.Folder.State.None")
        : _mail.FolderProblem == MailProblem.FolderMissing ? Localizer.Get("Mail.Folder.State.Missing")
        : _mail.FolderFiles == 0 ? Localizer.Get("Mail.Folder.State.Empty")
        : string.Format(Localizer.Get("Mail.Folder.State.Ok"), _mail.FolderFiles);

    public bool FolderStateIsWarn => _mail.FolderSet && _mail.FolderProblem == MailProblem.FolderMissing;

    /// <summary>The line after a save or a refusal.</summary>
    public string FolderNoteText => _folderNote;

    public bool HasFolderNote => _folderNote.Length > 0;

    public bool FolderNoteIsWarn => _folderNoteIsWarn;

    public void ShowFolderNote(string text, bool warn)
    {
        _folderNote = text;
        _folderNoteIsWarn = warn;
        OnPropertyChanged(nameof(FolderNoteText));
        OnPropertyChanged(nameof(HasFolderNote));
        OnPropertyChanged(nameof(FolderNoteIsWarn));
    }

    public bool CanReadNow => _mail.Available && _mail.IsSetUp && !_reading;

    public string ReadNowLabel => Localizer.Get(_reading ? "Mail.Status.ReadingShort" : "Mail.ReadNow");

    public string LastReadText => _reading && _readAt is { Total: > 0 } at ? string.Format(Localizer.Get("Mail.ReadingAt"), at.Done, at.Total)
        : _mail.LastRead is not { } read ? Localizer.Get("Mail.NeverRead")
        : read.Problem != MailProblem.None
            ? string.Format(Localizer.Get("Mail.LastRead.Failed"), MailText.When(read.At, DateTime.Now), MailText.Problems(read))
            : string.Format(Localizer.Get("Mail.LastRead"), MailText.When(read.At, DateTime.Now), read.NewMails, read.Cards);

    private (int Done, int Total)? _readAt;

    /// <summary>Design 48, 4-6 e: which mail the running read is at, on the line of the last read.</summary>
    public void ShowProgress((int Done, int Total) at)
    {
        _readAt = at;
        OnPropertyChanged(nameof(LastReadText));
    }

    public bool HasSeeInbox => _mail.WaitingFromLastRead > 0;

    public string SeeInboxText => string.Format(Localizer.Get("Mail.SeeInbox"), _mail.WaitingFromLastRead);

    /// <summary>Six sentences, each true and each guarded by a test (R34).</summary>
    public IReadOnlyList<string> Claims => Enumerable.Range(1, 6).Select(i => Localizer.Get($"Mail.Can.{i}")).ToList();

    /// <summary>Design 44, R9: the accounts are read now, so their block is shown again (design 11, R35 had hidden it), folded.</summary>
    public bool ShowManualAccounts => true;

    public event Action<string>? SaveFolderRequested;
    public event Action? ClearFolderRequested;
    public event Action? ReadNowRequested;
    public event Action? SeeInboxRequested;

    private RelayCommand? _saveFolder, _clearFolder, _readNow, _seeInbox;

    public RelayCommand SaveFolderCommand => _saveFolder ??= new RelayCommand(() => { if (CanSaveFolder) SaveFolderRequested?.Invoke(_folderPath.Trim()); });

    public RelayCommand ClearFolderCommand => _clearFolder ??= new RelayCommand(() => ClearFolderRequested?.Invoke());

    public RelayCommand ReadNowCommand => _readNow ??= new RelayCommand(() => { if (CanReadNow) ReadNowRequested?.Invoke(); });

    public RelayCommand SeeInboxCommand => _seeInbox ??= new RelayCommand(() => SeeInboxRequested?.Invoke());

    /// <summary>The page shows what the data source says now; the folder box keeps a path being typed.</summary>
    public void ShowMail(MailStatusInfo status, bool reading)
    {
        var changed = !string.Equals(_savedFolder, status.FolderPath, StringComparison.OrdinalIgnoreCase);
        _mail = status;
        if (!reading) _readAt = null;
        _reading = reading;
        _savedFolder = status.FolderPath;
        if (changed) FolderPath = status.FolderPath;
        foreach (var name in new[] { nameof(FolderIsSet), nameof(CanSaveFolder), nameof(FolderStateText), nameof(FolderStateIsWarn), nameof(CanReadNow),
                     nameof(ReadNowLabel), nameof(LastReadText), nameof(HasSeeInbox), nameof(SeeInboxText), nameof(Claims) })
            OnPropertyChanged(name);
    }

    private string _address = string.Empty;
    private string _host = string.Empty;
    private string _port = "993";
    private string _secret = string.Empty;
    private string _days = "7";
    private bool _unreadOnly; // design 44, R5
    private string _addStatus = string.Empty;

    public EmailRetrievalViewModel()
    {
        AddCommand = new RelayCommand(() =>
        {
            if (!int.TryParse(Port, out var port)) port = 993;
            if (!int.TryParse(Days, out var days)) days = 7;
            AddRequested?.Invoke(Address.Trim(), Host.Trim(), port, Secret, days, UnreadOnly);
        });
        ImportCommand = new RelayCommand(() => ImportRequested?.Invoke());
        RescanCommand = new RelayCommand(() => RescanRequested?.Invoke());
        ToggleAdvancedCommand = new RelayCommand(() => AdvancedOpen = !AdvancedOpen);
        AccountsNoteCloseCommand = new RelayCommand(() => AccountsNoteCloseRequested?.Invoke());
    }

    public RelayCommand RescanCommand { get; }
    public RelayCommand ToggleAdvancedCommand { get; }

    public event Action? RescanRequested;
    public event Action<bool>? UseThunderbirdRequested;

    private bool _useThunderbird = true;
    private string _thunderbirdStatus = string.Empty;
    private bool _advancedOpen;
    private bool _thunderbirdAvailable;

    /// <summary>Read mail from Thunderbird's store: the default, because it always works.</summary>
    public bool UseThunderbird
    {
        get => _useThunderbird;
        private set
        {
            if (!Set(ref _useThunderbird, value)) return;
            OnPropertyChanged(nameof(ThunderbirdOn));
            OnListChanged();
        }
    }

    /// <summary>The check box at the top of the card (design 08, U13): ticking asks the data source; the box shows what it says.</summary>
    public bool ThunderbirdOn
    {
        get => _useThunderbird;
        set
        {
            if (value == _useThunderbird) return;
            UseThunderbirdRequested?.Invoke(value);
            OnPropertyChanged();
        }
    }

    // design 48, 4-6 a: read when mail arrives
    private bool _watchOn;

    public event Action<bool>? WatchRequested;

    public bool WatchOn
    {
        get => _watchOn;
        set
        {
            if (value == _watchOn) return;
            WatchRequested?.Invoke(value);
            OnPropertyChanged();
        }
    }

    public void ShowWatch(bool on) => Set(ref _watchOn, on, nameof(WatchOn));

    /// <summary>
    /// The line under the switch: off, the data source's sentence when nothing was found, else the counts worked out
    /// from the list (design 08, 5.3), so they always agree with what is shown.
    /// </summary>
    public string StatusLine => !_useThunderbird ? Localizer.Get("Settings.Email.Off")
        : !HasMailFolders ? _thunderbirdStatus
        : string.Format(Localizer.Get("Settings.Email.Totals"), Mailboxes.Count, MailFolders.Count,
            MailFolderRow.SizeOf(MailFolders.Max(f => f.Megabytes)));

    /// <summary>The mailboxes are listed only while reading from Thunderbird is on.</summary>
    public bool ShowMailboxList => _useThunderbird && HasMailboxes;

    private void OnListChanged()
    {
        OnPropertyChanged(nameof(StatusLine));
        OnPropertyChanged(nameof(ShowMailboxList));
    }

    public RelayCommand ToggleThunderbirdCommand => _toggleThunderbird ??= new RelayCommand(() =>
        UseThunderbirdRequested?.Invoke(!UseThunderbird));

    private RelayCommand? _toggleThunderbird;

    /// <summary>"3 个文件夹 · 最大 943 MB" or "没有找到 Thunderbird 配置".</summary>
    public string ThunderbirdStatus
    {
        get => _thunderbirdStatus;
        private set
        {
            if (Set(ref _thunderbirdStatus, value)) OnPropertyChanged(nameof(StatusLine));
        }
    }

    public bool ThunderbirdAvailable
    {
        get => _thunderbirdAvailable;
        private set => Set(ref _thunderbirdAvailable, value);
    }

    /// <summary>The accounts and their form are for students without Thunderbird; they stay folded until opened.</summary>
    public bool AdvancedOpen
    {
        get => _advancedOpen;
        private set => Set(ref _advancedOpen, value);
    }

    public string AdvancedLabel => Localizer.Get("Settings.Email.Advanced");

    /// <summary>Opens the block (离线与网络's link, R14).</summary>
    public void ShowAccounts()
    {
        AdvancedOpen = true;
        AccountsScrollRequested?.Invoke();
    }

    /// <summary>The page brings the block into view: with many mail folders it is far down.</summary>
    public event Action? AccountsScrollRequested;

    private bool _accountsNote;

    /// <summary>R5: once, for accounts from before the app read mail with them.</summary>
    public bool ShowAccountsNote
    {
        get => _accountsNote;
        set => Set(ref _accountsNote, value);
    }

    public RelayCommand AccountsNoteCloseCommand { get; }

    public event Action? AccountsNoteCloseRequested;

    // ---------- the provider (design 44, R10) ----------

    private IReadOnlyList<MailProviderInfo> _providers = [];
    private MailProviderInfo? _provider;
    private bool _providerByAddress;

    /// <summary>The providers, then 自填服务器, which is an empty one.</summary>
    public IReadOnlyList<MailProviderInfo> Providers => _providers;

    public void SetProviders(IReadOnlyList<MailProviderInfo> providers)
    {
        var picked = _provider is { Host.Length: > 0 } was ? was.Host : null;
        _providers = [.. providers, new MailProviderInfo(Localizer.Get("Settings.Email.Provider.Own"), string.Empty, 993, string.Empty)];
        _provider = _providers.FirstOrDefault(p => p.Host == picked) ?? _providers[^1];
        OnPropertyChanged(nameof(Providers));
        OnPropertyChanged(nameof(Provider));
        OnPropertyChanged(nameof(OwnServer));
    }

    /// <summary>Picking one fills in its server; an address of a known provider picks it by itself, so its password never goes to another's server.</summary>
    public MailProviderInfo? Provider
    {
        get => _provider;
        set
        {
            if (value is null || !Set(ref _provider, value)) return;
            _providerByAddress = false;
            Host = value.Host;
            Port = value.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(OwnServer));
        }
    }

    /// <summary>The server is typed only for one that is not in the list.</summary>
    public bool OwnServer => _provider is not { Host.Length: > 0 };
    public string ThunderbirdHeader => Localizer.Get("Settings.Email.Thunderbird");
    public string ThunderbirdNote => Localizer.Get("Settings.Email.ThunderbirdNote");
    public string RescanLabel => Localizer.Get("Settings.Email.Rescan");

    public void SetThunderbirdStatus(string status, bool available, bool enabled)
    {
        ThunderbirdStatus = status;
        ThunderbirdAvailable = available;
        UseThunderbird = enabled;
    }

    public ObservableCollection<EmailAccountRow> Accounts { get; } = [];

    /// <summary>Mailbox folders discovered in Thunderbird, each with a switch.</summary>
    public ObservableCollection<MailFolderRow> MailFolders { get; } = [];

    /// <summary>Mailboxes (not servers): one switch that drives every folder of that mailbox.</summary>
    public ObservableCollection<MailboxRow> Mailboxes { get; } = [];

    public event Action<string, bool>? MailboxToggleRequested;

    public event Action<string, string, bool>? MailFolderToggleRequested;

    public void SetMailFolders(IEnumerable<MailFolderInfo> folders)
    {
        MailFolders.Clear();
        foreach (var folder in folders)
        {
            var row = new MailFolderRow(folder.Account, folder.Folder, folder.Mailbox, folder.Server,
                folder.Megabytes, folder.Enabled, folder.Newest);
            row.Toggled += (r, enabled) => MailFolderToggleRequested?.Invoke(r.Account, r.Folder, enabled);
            MailFolders.Add(row);
        }

        OnPropertyChanged(nameof(HasMailFolders));
        OnListChanged();
    }

    public bool HasMailFolders => MailFolders.Count > 0;

    public string OnlyOneHint => Localizer.Get("Settings.Email.OnlyOneHint");

    /// <summary>"只读 student@student.example.edu"：one click keeps that mailbox and drops the rest.</summary>
    public event Action<string>? OnlyMailboxRequested;

    public void BuildMailboxes()
    {
        Mailboxes.Clear();

        foreach (var group in MailFolders.GroupBy(f => f.Mailbox))
        {
            var newest = group.Select(f => f.Newest).Where(n => n.Length > 0).DefaultIfEmpty("").Max() ?? "";
            var row = new MailboxRow(group.Key,
                group.Select(f => f.Server).Distinct().FirstOrDefault() ?? "",
                newest);

            row.Toggled += (_, enabled) => MailboxToggleRequested?.Invoke(row.Mailbox, enabled);
            row.OnlyRequested += mailbox => OnlyMailboxRequested?.Invoke(mailbox);
            foreach (var folder in group)
            {
                row.Folders.Add(folder);
                folder.PropertyChanged += (_, p) => { if (p.PropertyName == nameof(MailFolderRow.Enabled)) UpdateOthersRead(); };
            }

            Mailboxes.Add(row);
        }

        UpdateOthersRead();
        OnPropertyChanged(nameof(HasMailboxes));
        OnListChanged();
    }

    public bool HasMailboxes => Mailboxes.Count > 0;

    private void UpdateOthersRead()
    {
        foreach (var box in Mailboxes) box.SetOthersRead(Mailboxes.Any(other => other != box && other.Enabled));
        OnPropertyChanged(nameof(JunkWarnText));
        OnPropertyChanged(nameof(HasJunkWarn));
    }

    // ---------- design 28, R27, R28 ----------

    private static readonly string[] JunkWords = ["junk", "spam", "bulk", "垃圾"];

    /// <summary>R27: a ticked folder that sounds like junk mail is named; nothing is blocked or unticked.</summary>
    public string JunkWarnText
    {
        get
        {
            var junk = MailFolders.Where(f => f.Enabled && JunkWords.Any(w => f.Folder.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Select(f => f.Folder).Distinct().ToList();
            return junk.Count == 0 ? string.Empty : string.Format(Localizer.Get("Mail.Junk.Warn"), string.Join("、", junk));
        }
    }

    public bool HasJunkWarn => JunkWarnText.Length > 0;

    /// <summary>R28: the view sets the system folder picker; the chosen folder goes into the box and still waits for 保存.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    private RelayCommand? _pickFolder;

    public RelayCommand PickFolderCommand => _pickFolder ??= new RelayCommand(() => _ = PickFolderAsync());

    public async Task PickFolderAsync()
    {
        if (PickFolder is null) return;
        var path = await PickFolder();
        if (!string.IsNullOrWhiteSpace(path)) FolderPath = path;
    }

    public RelayCommand AddCommand { get; }
    public RelayCommand ImportCommand { get; }

    public event Action<string, string, int, string, int, bool>? AddRequested;
    public event Action? ImportRequested;
    public event Action<string>? RemoveRequested;
    public event Action<string>? TestRequested;

    public string Address
    {
        get => _address;
        set
        {
            if (!Set(ref _address, value ?? string.Empty)) return;
            var domain = _address[(_address.LastIndexOf('@') + 1)..].Trim();
            if (_providers.FirstOrDefault(p => p.Domain.Length > 0 && p.Domain.Equals(domain, StringComparison.OrdinalIgnoreCase)) is { } known)
            {
                Provider = known;
                _providerByAddress = true;
            }
            else if (_providerByAddress) Provider = _providers[^1]; // picked for the address before, not by the student
        }
    }

    public string Host
    {
        get => _host;
        set => Set(ref _host, value);
    }

    public string Port
    {
        get => _port;
        set => Set(ref _port, value);
    }

    private string? _secretNote;

    /// <summary>Design 39, Z2: how the app password is kept, under its box; the data source sets it (12-14: "not kept" when it cannot seal).</summary>
    public string SecretNote
    {
        get => _secretNote ?? Localizer.Get("Settings.Email.Secret.Note");
        set => Set(ref _secretNote, value);
    }

    /// <summary>An app password: the box hides it and it is never read back.</summary>
    public string Secret
    {
        get => _secret;
        set => Set(ref _secret, value);
    }

    public string Days
    {
        get => _days;
        set => Set(ref _days, value);
    }

    public bool UnreadOnly
    {
        get => _unreadOnly;
        set => Set(ref _unreadOnly, value);
    }

    public string AddStatus
    {
        get => _addStatus;
        private set
        {
            if (!Set(ref _addStatus, value)) return;
            OnPropertyChanged(nameof(HasAddStatus));
        }
    }

    public bool HasAddStatus => _addStatus.Length > 0;

    public void ShowStatus(string text) => AddStatus = text;

    public void SetAccounts(IEnumerable<EmailAccountInfo> accounts)
    {
        var now = accounts.ToList();
        if (now.SequenceEqual(Accounts.Select(r => r.Account))) return; // nothing changed: what a test just said stays
        Accounts.Clear();
        foreach (var account in now)
        {
            var row = new EmailAccountRow(account);

            // the row's buttons speak for the whole list, so the shell only subscribes once
            row.DeleteRequested += r => RemoveRequested?.Invoke(r.Address);
            row.TestRequested += r => TestRequested?.Invoke(r.Address);
            Accounts.Add(row);
        }

        OnPropertyChanged(nameof(HasAccounts));
        OnPropertyChanged(nameof(EmptyNote));
    }

    public bool HasAccounts => Accounts.Count > 0;

    /// <summary>Re-render every resource-derived string after a language switch.</summary>
    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        AddStatus = string.Empty;
        ShowFolderNote(string.Empty, false);
        Important.ShowProgress(string.Empty);
    }

    public void RefreshText()
    {
        Important.RefreshText();
        Rules.RefreshText();
        OnPropertyChanged(nameof(JunkWarnText));
        OnPropertyChanged(nameof(AdvancedLabel));
        OnPropertyChanged(nameof(ThunderbirdHeader));
        OnPropertyChanged(nameof(ThunderbirdNote));
        foreach (var box in Mailboxes) box.RefreshText();
        foreach (var folder in MailFolders) folder.RefreshText();
        OnPropertyChanged(nameof(StatusLine));
        OnPropertyChanged(nameof(RescanLabel));
        OnPropertyChanged(nameof(OnlyOneHint));
        OnPropertyChanged(nameof(EmptyNote));
        OnPropertyChanged(nameof(SecretHint));

        foreach (var row in Accounts) row.RefreshText();
        foreach (var mailbox in Mailboxes) mailbox.RefreshText();
    }

    public string EmptyNote => Localizer.Get("Settings.Email.EmptyNote");

    /// <summary>R11: which password, and where it is made; the links differ by provider and change, so none is given.</summary>
    public string SecretHint => Localizer.Get("Settings.Email.Secret.Hint");

    public void ClearForm()
    {
        Secret = string.Empty;
    }
}

/// <summary>One row in 网页浏览配置: a page, its domain's approval, and a read-once check.</summary>
public sealed class WebSourceRow : ObservableObject
{
    private bool _approved;
    private string _verdict = string.Empty;

    public WebSourceRow(string url, bool approved = false)
    {
        Url = url;
        Host = HostOf(url);
        _approved = approved;

        DeleteCommand = new RelayCommand(() => DeleteRequested?.Invoke(this));
        AllowCommand = new RelayCommand(() => AllowRequested?.Invoke(this));
        RevokeCommand = new RelayCommand(() => RevokeRequested?.Invoke(this), () => Approved);
        ReadOnceCommand = new RelayCommand(() => ReadOnceRequested?.Invoke(this));
        SaveCookieCommand = new RelayCommand(() => CookieSaveRequested?.Invoke(this),
            () => CookieText.Trim().Length > 0);
        ClearCookieCommand = new RelayCommand(() => CookieClearRequested?.Invoke(this));
    }

    public string Url { get; }
    public string Host { get; }

    /// <summary>The host of a URL; what an approval names.</summary>
    public static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
    public string Access => Localizer.Get("Settings.Web.Access");

    /// <summary>Whether this page's domain may be fetched at all.</summary>
    public bool Approved
    {
        get => _approved;
        private set
        {
            if (!Set(ref _approved, value)) return;
            OnPropertyChanged(nameof(NotApproved));
            OnPropertyChanged(nameof(ApprovedLabel));
            OnPropertyChanged(nameof(ApprovedBrush));
            RevokeCommand.RaiseCanExecuteChanged();
        }
    }

    public bool NotApproved => !_approved;

    public string ApprovedLabel => Localizer.Get(Approved ? "Settings.Web.Allowed" : "Settings.Web.NotAllowed");

    public string ApprovedBrush => Approved ? "DoneInk" : "WarnInk";

    /// <summary>What the last read returned: read / needs login / not allowed / failed.</summary>
    public string Verdict
    {
        get => _verdict;
        private set
        {
            if (!Set(ref _verdict, value)) return;
            OnPropertyChanged(nameof(HasVerdict));
        }
    }

    public bool HasVerdict => _verdict.Length > 0;

    public void SetApproved(bool approved) => Approved = approved;

    // ---------- session cookie ----------

    private string _cookieText = string.Empty;
    private bool _hasCookie;

    /// <summary>Typed here, held in memory by the host, and never read back to the UI.</summary>
    public string CookieText
    {
        get => _cookieText;
        set
        {
            if (!Set(ref _cookieText, value)) return;
            SaveCookieCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasCookie
    {
        get => _hasCookie;
        private set
        {
            if (!Set(ref _hasCookie, value)) return;
            OnPropertyChanged(nameof(CookieLabel));
            OnPropertyChanged(nameof(CookieBrush));
        }
    }

    public string CookieLabel => Localizer.Get(HasCookie ? "Settings.Web.CookieSet" : "Settings.Web.CookieUnset");

    public string CookieBrush => HasCookie ? "DoneInk" : "QuietInk";

    public void SetCookieState(bool hasCookie) => HasCookie = hasCookie;

    public RelayCommand SaveCookieCommand { get; private set; } = null!;
    public RelayCommand ClearCookieCommand { get; private set; } = null!;

    public void ShowVerdict(string verdict) => Verdict = verdict;

    public RelayCommand DeleteCommand { get; }
    public RelayCommand AllowCommand { get; }
    public RelayCommand RevokeCommand { get; }
    public RelayCommand ReadOnceCommand { get; }

    public event Action<WebSourceRow>? DeleteRequested;
    public event Action<WebSourceRow>? AllowRequested;
    public event Action<WebSourceRow>? RevokeRequested;
    public event Action<WebSourceRow>? ReadOnceRequested;
    public event Action<WebSourceRow>? CookieSaveRequested;
    public event Action<WebSourceRow>? CookieClearRequested;

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Access));
        OnPropertyChanged(nameof(ApprovedLabel));
    }
}

/// <summary>
/// 网页浏览配置: the pages the daily fetch reads. Mirrors the cookie plugin's vocabulary
/// (per-site entries, read-only access); cookies come from the browser plugin, so this
/// page only lists what to read and says so.
/// </summary>
public sealed class WebBrowsingViewModel : ObservableObject
{
    private string _newUrl = string.Empty;
    private string _status = string.Empty;

    public WebBrowsingViewModel()
    {
        AddCommand = new RelayCommand(() => AddRequested?.Invoke(NewUrl.Trim()));
    }

    public ObservableCollection<WebSourceRow> Sources { get; } = [];

    public RelayCommand AddCommand { get; }

    public event Action<string>? AddRequested;
    public event Action<string>? RemoveRequested;
    public event Action<WebSourceRow>? AllowRequested;
    public event Action<WebSourceRow>? RevokeRequested;
    public event Action<WebSourceRow>? ReadOnceRequested;
    public event Action<WebSourceRow>? CookieSaveRequested;
    public event Action<WebSourceRow>? CookieClearRequested;

    public string NewUrl
    {
        get => _newUrl;
        set => Set(ref _newUrl, value);
    }

    /// <summary>The allow-list, so the rows can show which domain is approved.</summary>
    public IReadOnlyList<string> AllowedDomains { get; private set; } = [];

    public void SetAllowedDomains(IEnumerable<string> domains) => AllowedDomains = domains.ToList();

    public bool IsDomainAllowed(string host) =>
        AllowedDomains.Any(d => DomainCovers(d, host));

    /// <summary>An approved parent domain covers its subdomains; a subdomain does not cover its parent.</summary>
    private static bool DomainCovers(string allowed, string host)
    {
        var a = (allowed ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
        var h = (host ?? string.Empty).ToLowerInvariant();
        return a.Length > 0 && (h == a || h.EndsWith("." + a, StringComparison.Ordinal));
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (!Set(ref _status, value)) return;
            OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => _status.Length > 0;

    public void ShowStatus(string text) => Status = text;

    public void SetSources(IEnumerable<string> urls)
    {
        Sources.Clear();
        foreach (var url in urls)
        {
            var row = new WebSourceRow(url, IsDomainAllowed(WebSourceRow.HostOf(url)));
            row.DeleteRequested += r => RemoveRequested?.Invoke(r.Url);
            row.AllowRequested += r => AllowRequested?.Invoke(r);
            row.RevokeRequested += r => RevokeRequested?.Invoke(r);
            row.ReadOnceRequested += r => ReadOnceRequested?.Invoke(r);
            row.CookieSaveRequested += r => CookieSaveRequested?.Invoke(r);
            row.CookieClearRequested += r => CookieClearRequested?.Invoke(r);
            Sources.Add(row);
        }

        OnPropertyChanged(nameof(HasSources));
        OnPropertyChanged(nameof(EmptyNote));
    }

    public bool HasSources => Sources.Count > 0;

    public string EmptyNote => Localizer.Get("Settings.Web.EmptyNote");

    /// <summary>Re-render resource-derived strings after a language switch.</summary>

    public void RefreshText()
    {
        OnPropertyChanged(nameof(EmptyNote));
        Status = string.Empty; // a sentence about the last press, in the language before
    }
}
