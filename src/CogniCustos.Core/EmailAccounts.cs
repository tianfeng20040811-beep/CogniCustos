namespace CogniCustos.Core;

/// <summary>One email account mail is read from (IMAP, design 44).</summary>
/// <param name="UnreadOnly">Off by default (R5): a mail opened on the phone may still be about homework to hand in.</param>
public sealed record EmailAccount(string Address, string ImapHost, int ImapPort, int LookbackDays = 7,
    bool UnreadOnly = false)
{
    /// <summary>R3: the day (yyyy-MM-dd) the server last refused the password; null after it was accepted, and for a new password.</summary>
    public string? SignInFailedOn { get; init; }
}

/// <summary>
/// Email accounts for the fetch. Mirrors the mail plugin's shape: an account has an
/// address, a host/port, and a secret that is never echoed back; "test" really signs in
/// (design 44, R12), so the status on the page means something.
/// </summary>
public sealed class EmailAccountsService
{
    /// <summary>
    /// Common providers, so the student only types an address and an app password (design 44, R10: none of Microsoft's). Domain: the
    /// addresses that belong to it.
    /// </summary>
    public static IReadOnlyList<(string Name, string Host, int Port, string Domain)> Presets =>
    [
        ("Gmail", "imap.gmail.com", 993, "gmail.com"),
        (PromptLanguage.L("QQ 邮箱", "QQ Mail"), "imap.qq.com", 993, "qq.com"),
        (PromptLanguage.L("网易 163", "NetEase 163"), "imap.163.com", 993, "163.com"),
    ];

    private readonly string _settingsPath;

    public EmailAccountsService(string settingsPath) => _settingsPath = settingsPath;

    public IReadOnlyList<EmailAccount> Accounts =>
        SettingsStore.Load(_settingsPath).EmailAccounts ?? [];

    public (bool Ok, string Message) Add(string address, string host, int port, string secret,
        int lookbackDays, bool unreadOnly)
    {
        var (ok, message, note) = AddAccount(address, host, port, secret, lookbackDays, unreadOnly);
        return (ok, note is null ? message : message + PromptLanguage.L("。", ". ") + note);
    }

    /// <summary>
    /// 12-14 review of the post-push fixes: as <see cref="Add"/>, with what happened to the password as its own sentence
    /// (null when it was sealed and saved), so the settings page can show it under "Added".
    /// </summary>
    public (bool Ok, string Message, string? Note) AddAccount(string address, string host, int port, string secret,
        int lookbackDays, bool unreadOnly)
    {
        address = (address ?? "").Trim();
        host = (host ?? "").Trim();
        secret = (secret ?? "").Trim(); // pasted with a space or a line end around it
        // the same mailbox typed with other capitals is the account that is there, not a second one
        if (Accounts.FirstOrDefault(a => a.Address.Equals(address, StringComparison.OrdinalIgnoreCase)) is { } there) address = there.Address;

        if (address.Length == 0 || !address.Contains('@')) return (false, PromptLanguage.L("请填写邮箱地址。", "Enter the email address."), null);
        if (host.Length == 0) return (false, PromptLanguage.L("请填写 IMAP 服务器。", "Enter the IMAP server."), null);
        if (port is <= 0 or > 65535) return (false, PromptLanguage.L("端口应该在 1-65535 之间。", "The port must be in the range 1-65535."), null);
        if (ImapRules.IsMicrosoft(address, host)) return (false, MicrosoftNote(), null);
        if (string.IsNullOrWhiteSpace(secret)) return (false, PromptLanguage.L("请填写应用专用密码（不是登录密码）。",
            "Enter the app password (not the sign-in password)."), null);

        var kept = SaveSecret(address, secret);

        SettingsStore.Update(_settingsPath, settings =>
        {
            var accounts = (settings.EmailAccounts ?? []).Where(a => a.Address != address).ToList();
            accounts.Add(new EmailAccount(address, host, port, Math.Clamp(lookbackDays, 1, 90), unreadOnly));
            // R13: its password is in use again, so it is no longer one to delete at the next start
            var still = (settings.MailSecretsToDelete ?? []).Where(a => a != address).ToList();
            return settings with { EmailAccounts = accounts, MailAccountsRead = true, MailSecretsToDelete = still.Count > 0 ? still : null };
        });
        Changed?.Invoke();
        var added = PromptLanguage.L($"已添加 {address}（{host}:{port}）", $"Added {address} ({host}:{port})", $"{address} ditambah ({host}:{port})");
        return (true, added, NoteFor(kept));
    }

    /// <summary>R10: Exchange Online takes no app password over IMAP any more, and an outlook.com one is not counted on.</summary>
    public static string MicrosoftNote() => PromptLanguage.L(
        "微软的邮箱不再收应用专用密码。请用 Thunderbird 登录，这里会自动读到。",
        "Microsoft mailboxes no longer accept app passwords. Sign in with Thunderbird instead; the app reads it from there.");

    /// <summary>12-14 reviews: what the student is told about the password just added; null when it was sealed and saved.</summary>
    public static string? NoteFor(SecretSave kept) => kept switch
    {
        SecretSave.FileBusy => PromptLanguage.L(
            "保存应用专用密码的文件正被别的程序占用，这次的密码没有存下，只用到关闭程序为止；稍后再添加一次就能存上。",
            "The file that keeps app passwords is in use by another program, so this password was not saved and is used only until the app closes; add the account again later to save it."),
        SecretSave.FileBrokenReplaced => PromptLanguage.L(
            "原来保存应用专用密码的文件读不出来，已在同一文件夹留了副本；这次的密码已经存好，别的邮箱要重新输入密码。",
            "The old file that kept app passwords could not be read; a copy of it was kept in the same folder. This password is saved; enter the passwords of the other accounts again."),
        SecretSave.FileBrokenNotSaved => PromptLanguage.L(
            "保存应用专用密码的文件读不出来，也没能挪开，这次的密码没有存下，只用到关闭程序为止。",
            "The file that keeps app passwords cannot be read and could not be moved aside, so this password was not saved and is used only until the app closes."),
        SecretSave.NotSealed => PromptLanguage.L(
            "这个版本不能加密保存应用专用密码，这次填的只用到关闭程序为止。",
            "This version cannot store the app password encrypted; the one you entered is used only until the app closes."),
        _ => null,
    };

    /// <summary>
    /// Where the app passwords are: a local file, each one sealed with the Windows account
    /// (design 39, Z2); the reader and the test open one only to sign in.
    /// </summary>
    public string SecretsPath => Path.Combine(Path.GetDirectoryName(_settingsPath) ?? ".", "secrets.json");

    /// <summary>Design 39, Z2 (R3): one gate for reading and writing secrets.json.</summary>
    private static readonly object SecretsGate = new();

    /// <summary>Design 39, Z2 (R6): passwords that could not be sealed, kept only until the app closes.</summary>
    private static readonly Dictionary<string, string> Unsaved = new(StringComparer.Ordinal);

    /// <summary>
    /// Design 39, Z2 (R3, R6): only the value written now is sealed; the others stay exactly as the file has them. With no way to
    /// seal, the new password is not written and lives only until the app closes; the file keeps what it had.
    /// </summary>
    public SecretSave SaveSecret(string address, string secret)
    {
        lock (SecretsGate)
        {
            // 12-14 reviews: a busy file is not taken for an empty one (that write would wipe the other passwords): nothing is
            // written and the password lives until the app closes
            var (secrets, state) = ReadSecrets();
            if (state == SecretsFile.Busy)
            {
                Unsaved[address] = secret;
                return SecretSave.FileBusy;
            }

            if (SecretBox.Seal(secret) is not { } sealedSecret)
            {
                Unsaved[address] = secret;
                return SecretSave.NotSealed;
            }

            // a broken file (read, but not the expected JSON) is moved aside under its own name, then saving starts from an
            // empty file; if it cannot be moved, nothing is written, as for a busy file
            var replaced = false;
            if (state == SecretsFile.Broken)
            {
                if (!MoveBrokenAside())
                {
                    Unsaved[address] = secret;
                    return SecretSave.FileBrokenNotSaved;
                }

                secrets = [];
                replaced = true;
            }

            Unsaved.Remove(address);
            secrets![address] = sealedSecret;
            SealPlain(secrets);
            WriteSecrets(secrets);
            return replaced ? SecretSave.FileBrokenReplaced : SecretSave.Sealed;
        }
    }

    /// <summary>
    /// Design 39, Z2 (R4), fixed after the 12-11 review: an older version left the app passwords in secrets.json in plain text,
    /// and only <see cref="SecretFor"/> sealed one, which the app never calls. The runtime calls this once when it loads the data
    /// folder: every plain value is sealed in one write (a temporary file, then a replace). Without a way to seal nothing is
    /// written and the next start tries again. Returns how many were sealed; a failed write is not an error.
    /// </summary>
    public int SealPlainSecrets()
    {
        lock (SecretsGate)
        {
            if (LoadSecrets() is not { } secrets) return 0;
            var count = SealPlain(secrets);
            if (count == 0) return 0;
            try
            {
                WriteSecrets(secrets);
                return count;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }

    /// <summary>Seal every plain value in place; returns how many changed.</summary>
    private static int SealPlain(Dictionary<string, string> secrets)
    {
        var count = 0;
        foreach (var (address, stored) in secrets.ToList())
        {
            if (string.IsNullOrEmpty(stored) || SecretBox.IsSealed(stored) || SecretBox.Seal(stored) is not { } sealedNow) continue;
            secrets[address] = sealedNow;
            count++;
        }

        return count;
    }

    /// <summary>Design 39, Z2 (R3–R5): the password opened; null when there is none or this computer cannot open it.</summary>
    public string? SecretFor(string address)
    {
        lock (SecretsGate)
        {
            if (Unsaved.TryGetValue(address, out var unsaved)) return unsaved;
            if (LoadSecrets() is not { } secrets || !secrets.TryGetValue(address, out var stored)) return null;
            if (!SecretBox.IsSealed(stored) && SecretBox.Seal(stored) is { } sealedNow)
            {
                // R4: a plain password from an older file is sealed at once; a failed write is not an error
                secrets[address] = sealedNow;
                try
                {
                    WriteSecrets(secrets);
                }
                catch (Exception)
                {
                }
            }

            return SecretBox.Open(stored);
        }
    }

    /// <summary>Design 39, Z2 (R5): a password is saved for this address but cannot be opened here; enter it again.</summary>
    public bool SecretUnreadable(string address)
    {
        lock (SecretsGate)
        {
            if (Unsaved.ContainsKey(address)) return false;
            var (secrets, state) = ReadSecrets();
            // 12-14 review: a broken file holds no password this computer can read, so every account needs its password again
            if (state == SecretsFile.Broken) return true;
            return secrets is not null && secrets.TryGetValue(address, out var stored)
                   && SecretBox.IsSealed(stored) && SecretBox.Open(stored) is null;
        }
    }

    /// <summary>Design 39, Z2 (R7): removing an account removes its password too; false when the file could not be read or written now.</summary>
    private bool RemoveSecret(string address)
    {
        lock (SecretsGate)
        {
            Unsaved.Remove(address);
            if (LoadSecrets() is not { } secrets) return false;
            if (!secrets.Remove(address)) return true;
            try
            {
                WriteSecrets(secrets);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>12-11 review: written to a temporary file first, then moved over the old one, so no half-written or extra copy stays.</summary>
    private void WriteSecrets(Dictionary<string, string> secrets)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SecretsPath)!);
        var temporary = SecretsPath + ".tmp";
        try
        {
            File.WriteAllText(temporary, System.Text.Json.JsonSerializer.Serialize(secrets,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, SecretsPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>Never returns values, only which addresses have a secret.</summary>
    public IReadOnlyCollection<string> AddressesWithSecrets() => LoadSecrets()?.Keys ?? (IReadOnlyCollection<string>)[];

    /// <summary>Null when the file is there but busy or broken; no caller writes the file after a null.</summary>
    private Dictionary<string, string>? LoadSecrets() => ReadSecrets().Secrets;

    private enum SecretsFile
    {
        Read,
        Busy,
        Broken,
    }

    /// <summary>
    /// 12-14 reviews: a busy file is read again with <see cref="SettingsStore"/>'s retries; still busy, it is Busy (not broken).
    /// Text that is not the expected JSON is Broken. Reading never copies or moves the file: only <see cref="SaveSecret"/> moves a
    /// broken one aside, so starting the app again and again leaves no extra copies.
    /// </summary>
    private (Dictionary<string, string>? Secrets, SecretsFile State) ReadSecrets()
    {
        if (!File.Exists(SecretsPath)) return ([], SecretsFile.Read);
        string text;
        try
        {
            text = SettingsStore.ReadWhenFree(SecretsPath);
        }
        catch (FileNotFoundException)
        {
            return ([], SecretsFile.Read);
        }
        catch (Exception)
        {
            return (null, SecretsFile.Busy);
        }

        if (text.Trim().Length == 0) return ([], SecretsFile.Read);
        try
        {
            return (System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? [], SecretsFile.Read);
        }
        catch (Exception)
        {
            return (null, SecretsFile.Broken);
        }
    }

    /// <summary>Rename the broken file to secrets.broken-&lt;time&gt;[-n].json, never over another one; false when it cannot be moved.</summary>
    private bool MoveBrokenAside()
    {
        var folder = Path.GetDirectoryName(SecretsPath)!;
        var stamp = $"secrets.broken-{DateTime.Now:yyyyMMdd-HHmmss}";
        for (var n = 1; n <= 50; n++)
        {
            var target = Path.Combine(folder, n == 1 ? stamp + ".json" : $"{stamp}-{n}.json");
            if (File.Exists(target)) continue;
            try
            {
                File.Move(SecretsPath, target, overwrite: false);
                return true;
            }
            catch (IOException) when (File.Exists(target) && File.Exists(SecretsPath))
            {
                // taken in between: try the next name
            }
            catch (Exception)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Import the accounts Thunderbird already knows: each one's own address and server (<see cref="ThunderbirdMail.ParseAccounts"/>
    /// goes by the account, so an address never gets another account's server and its password never goes there). An account that is
    /// here already stays as it is; a Microsoft one takes no app password (design 44, R10). Passwords cannot be read (Thunderbird
    /// encrypts them), so the import reports that each account still needs its app password.
    /// </summary>
    public (int Imported, string Message) ImportFromThunderbird(string? profilesRoot = null)
    {
        var profiles = ThunderbirdMail.DiscoverProfiles(profilesRoot);
        if (profiles.Count == 0) return (0, PromptLanguage.L("没有找到 Thunderbird 的配置目录",
            "Thunderbird's profile folder was not found"));

        var found = profiles.SelectMany(ThunderbirdMail.ParseAccounts)
            .Where(a => a.Email.Contains('@') && a.Hostname.Contains('.') && a.Type is "" or "imap")
            .DistinctBy(a => a.Email, StringComparer.OrdinalIgnoreCase).ToList();
        var microsoft = found.Count(a => ImapRules.IsMicrosoft(a.Email, a.Hostname));
        var added = 0;
        var known = 0;
        SettingsStore.Update(_settingsPath, settings =>
        {
            var accounts = (settings.EmailAccounts ?? []).ToList();
            foreach (var account in found.Where(a => !ImapRules.IsMicrosoft(a.Email, a.Hostname)))
            {
                if (accounts.Any(a => string.Equals(a.Address, account.Email, StringComparison.OrdinalIgnoreCase)))
                {
                    known++;
                    continue;
                }

                accounts.Add(new EmailAccount(account.Email, account.Hostname, 993));
                added++;
            }

            return added == 0 ? null : settings with { EmailAccounts = accounts, MailAccountsRead = true };
        });
        if (added > 0) Changed?.Invoke();

        var message = added > 0
            ? PromptLanguage.L($"从 Thunderbird 导入 {added} 个账号；密码读不出来，逐个填写应用专用密码",
                $"Accounts imported from Thunderbird: {added}. Passwords cannot be read, so enter each app password",
                $"Akaun yang diimport daripada Thunderbird: {added}. Kata laluan tidak dapat dibaca, jadi masukkan kata laluan aplikasi bagi setiap akaun")
            : known > 0 ? PromptLanguage.L("Thunderbird 里的账号这里都已经有了", "The accounts in Thunderbird are all here already")
            : microsoft > 0 ? string.Empty
            : PromptLanguage.L("Thunderbird 里没有找到邮箱账号", "No mail account found in Thunderbird");
        if (microsoft > 0) message += (message.Length == 0 ? string.Empty : PromptLanguage.L("。", ". ")) + MicrosoftNote();
        return (added, message);
    }

    /// <summary>
    /// Design 44, R13: the account and its password go together. When the file with the passwords is busy or cannot be read, the
    /// password is written down as still to be deleted, and the next start deletes it (<see cref="DeleteLeftSecrets"/>).
    /// </summary>
    public bool Remove(string address)
    {
        SettingsStore.Update(_settingsPath, settings => settings with
        {
            EmailAccounts = (settings.EmailAccounts ?? []).Where(a => a.Address != address).ToList(),
        });
        if (!RemoveSecret(address))   // design 39, Z2 (R7)
            SettingsStore.Update(_settingsPath, settings => (settings.MailSecretsToDelete ?? []).Contains(address) ? null
                : settings with { MailSecretsToDelete = [.. settings.MailSecretsToDelete ?? [], address] });
        Changed?.Invoke();
        return true;
    }

    /// <summary>R13: at start, the passwords that could not be deleted with their account; only those written down, never by guessing. Returns how many went.</summary>
    public int DeleteLeftSecrets()
    {
        var left = SettingsStore.Load(_settingsPath).MailSecretsToDelete;
        if (left is not { Count: > 0 }) return 0;
        // an account added again since then keeps its new password
        var gone = left.Where(a => Accounts.Any(b => b.Address == a) || RemoveSecret(a)).ToList();
        if (gone.Count > 0)
            SettingsStore.Update(_settingsPath, settings => settings with
            {
                MailSecretsToDelete = (settings.MailSecretsToDelete ?? []).Except(gone).ToList() is { Count: > 0 } still ? still : null,
            });
        return gone.Count;
    }

    // ---------- signing in (design 44, step A) ----------

    /// <summary>How an account is reached; the host sets it (the mail library is not in this project). Null: nothing connects.</summary>
    public IImapConnector? Connector { get; set; }

    /// <summary>An account was added or removed: the sources of the next read are made again.</summary>
    public event Action? Changed;

    /// <summary>
    /// R12: signs in and out again with the saved password; no mail is read. None with the number of mails in the inbox, or why it did
    /// not work (4.3).
    /// </summary>
    public async Task<(MailTrouble Trouble, int Count)> TestAsync(EmailAccount account, CancellationToken ct = default)
    {
        if (Connector is not { } connector) return (MailTrouble.Failed, 0);
        if (SecretFor(account.Address) is not { Length: > 0 } password) return (MailTrouble.PasswordMissing, 0);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ImapBudget.AccountLimit);
        try
        {
            await using var session = await connector.OpenAsync(account, password, limit.Token).ConfigureAwait(false);
            SignedIn(account.Address);
            return (MailTrouble.None, session.Count);
        }
        catch (ImapException e)
        {
            if (e.Trouble == MailTrouble.SignInFailed) SignInFailed(account.Address);
            return (e.Trouble, 0);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (MailTrouble.ServerUnreachable, 0);
        }
    }

    /// <summary>The clock of R3's "today"; the checks move it.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    private string Today => Clock().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>R3: the server refused this account's password today: no automatic read tries again before tomorrow.</summary>
    public bool SignInFailedToday(string address) => Accounts.FirstOrDefault(a => a.Address == address)?.SignInFailedOn == Today;

    internal void SignInFailed(string address) => MarkSignIn(address, Today);

    internal void SignedIn(string address) => MarkSignIn(address, null);

    private void MarkSignIn(string address, string? day)
    {
        try
        {
            SettingsStore.Update(_settingsPath, settings =>
            {
                var accounts = (settings.EmailAccounts ?? []).ToList();
                var at = accounts.FindIndex(a => a.Address == address);
                if (at < 0 || accounts[at].SignInFailedOn == day) return null;
                accounts[at] = accounts[at] with { SignInFailedOn = day };
                return settings with { EmailAccounts = accounts };
            });
        }
        catch (Exception)
        {
            // the settings file is held elsewhere: the read goes on, and the mark is set or cleared at the next sign-in
        }
    }

    /// <summary>
    /// R5: accounts saved before the app read mail with them (it only tested the server then) had "unread only" ticked by default: it is
    /// turned off once, so a mail opened on the phone is read too, and the mail card says so (<see cref="AppSettings.MailAccountsNote"/>).
    /// </summary>
    public void BeginReading() => SettingsStore.Update(_settingsPath, settings =>
        settings.MailAccountsRead || settings.EmailAccounts is not { Count: > 0 } accounts ? null
            : settings with
            {
                EmailAccounts = accounts.Select(a => a with { UnreadOnly = false }).ToList(),
                MailAccountsRead = true,
                MailAccountsNote = accounts.Any(a => !ImapRules.IsMicrosoft(a.Address, a.ImapHost)),
            });
}

/// <summary>12-14 review, after the push: what happened to an app password when it was saved.</summary>
public enum SecretSave
{
    /// <summary>Sealed and written.</summary>
    Sealed,

    /// <summary>No way to seal on this computer: kept only until the app closes.</summary>
    NotSealed,

    /// <summary>secrets.json is held by another program: nothing written (the other passwords stay), kept only until the app closes.</summary>
    FileBusy,

    /// <summary>secrets.json could not be read as passwords: moved aside as secrets.broken-&lt;time&gt;.json, this password saved in a new file.</summary>
    FileBrokenReplaced,

    /// <summary>secrets.json could not be read and could not be moved aside: nothing written, kept only until the app closes.</summary>
    FileBrokenNotSaved,
}
