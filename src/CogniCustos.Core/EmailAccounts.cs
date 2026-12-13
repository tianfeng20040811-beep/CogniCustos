using System.Net.Sockets;

namespace CogniCustos.Core;

/// <summary>One email account the daily fetch may read (IMAP).</summary>
public sealed record EmailAccount(string Address, string ImapHost, int ImapPort, int LookbackDays = 7,
    bool UnreadOnly = true);

/// <summary>
/// Email accounts for the fetch. Mirrors the mail plugin's shape: an account has an
/// address, a host/port, and a secret that is never echoed back; "test" really opens a
/// TCP connection to the IMAP port, so the status on the page means something.
/// </summary>
public sealed class EmailAccountsService
{
    /// <summary>Common providers, so the user only types an address and an app password.</summary>
    public static readonly (string Name, string Host, int Port)[] Presets =
    [
        ("Outlook / Office 365", "outlook.office365.com", 993),
        ("Gmail", "imap.gmail.com", 993),
        ("QQ 邮箱", "imap.qq.com", 993),
        ("网易 163", "imap.163.com", 993),
        ("自填服务器", "", 993),
    ];

    private readonly string _settingsPath;

    public EmailAccountsService(string settingsPath) => _settingsPath = settingsPath;

    public IReadOnlyList<EmailAccount> Accounts =>
        SettingsStore.Load(_settingsPath).EmailAccounts ?? [];

    public (bool Ok, string Message) Add(string address, string host, int port, string secret,
        int lookbackDays, bool unreadOnly)
    {
        address = (address ?? "").Trim();
        host = (host ?? "").Trim();

        if (address.Length == 0 || !address.Contains('@')) return (false, PromptLanguage.L("请填写邮箱地址。", "Enter the email address."));
        if (host.Length == 0) return (false, PromptLanguage.L("请填写 IMAP 服务器。", "Enter the IMAP server."));
        if (port is <= 0 or > 65535) return (false, PromptLanguage.L("端口应该在 1-65535 之间。", "The port must be in the range 1-65535."));
        if (string.IsNullOrWhiteSpace(secret)) return (false, PromptLanguage.L("请填写应用专用密码（不是登录密码）。",
            "Enter the app password (not the sign-in password)."));

        SaveSecret(address, secret);

        var settings = SettingsStore.Load(_settingsPath);
        var accounts = (settings.EmailAccounts ?? []).Where(a => a.Address != address).ToList();
        accounts.Add(new EmailAccount(address, host, port, Math.Clamp(lookbackDays, 1, 90), unreadOnly));

        SettingsStore.Save(_settingsPath, settings with { EmailAccounts = accounts });
        return (true, PromptLanguage.L($"已添加 {address}（{host}:{port}）", $"Added {address} ({host}:{port})"));
    }

    /// <summary>
    /// Where the app password goes. There is no credential vault yet, so it is a local file
    /// next to the database and the page says so; the IMAP reader is the next step and will
    /// read from here.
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
    public void SaveSecret(string address, string secret)
    {
        lock (SecretsGate)
        {
            var secrets = LoadSecrets();
            if (SecretBox.Seal(secret) is not { } sealedSecret)
            {
                Unsaved[address] = secret;
                return;
            }

            Unsaved.Remove(address);
            secrets[address] = sealedSecret;
            SealPlain(secrets);
            WriteSecrets(secrets);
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
            var secrets = LoadSecrets();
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
            var secrets = LoadSecrets();
            if (!secrets.TryGetValue(address, out var stored)) return null;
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
            return !Unsaved.ContainsKey(address) && LoadSecrets().TryGetValue(address, out var stored)
                   && SecretBox.IsSealed(stored) && SecretBox.Open(stored) is null;
        }
    }

    /// <summary>Design 39, Z2 (R7): removing an account removes its password too.</summary>
    private void RemoveSecret(string address)
    {
        lock (SecretsGate)
        {
            Unsaved.Remove(address);
            var secrets = LoadSecrets();
            if (secrets.Remove(address)) WriteSecrets(secrets);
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
    public IReadOnlyCollection<string> AddressesWithSecrets() => LoadSecrets().Keys;

    private Dictionary<string, string> LoadSecrets()
    {
        try
        {
            return File.Exists(SecretsPath)
                ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(SecretsPath)) ?? []
                : [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>
    /// Import the accounts Thunderbird already knows: read its prefs.js for server hostnames
    /// and identities' addresses. Passwords cannot be read (Thunderbird encrypts them), so the
    /// import reports that each account still needs its app password.
    /// </summary>
    public (int Imported, string Message) ImportFromThunderbird(string? profilesRoot = null)
    {
        profilesRoot ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Thunderbird", "Profiles");

        if (!Directory.Exists(profilesRoot)) return (0, PromptLanguage.L("没有找到 Thunderbird 的配置目录",
            "Thunderbird's profile folder was not found"));

        var hosts = new List<string>();
        var addresses = new List<string>();

        foreach (var prefs in Directory.EnumerateFiles(profilesRoot, "prefs.js", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(prefs))
            {
                var host = System.Text.RegularExpressions.Regex.Match(line,
                    @"mail\.server\.server\d+\.hostname"",\s*""(?<v>[^""]+)""");
                if (host.Success) hosts.Add(host.Groups["v"].Value);

                var address = System.Text.RegularExpressions.Regex.Match(line,
                    @"mail\.identity\.id\d+\.useremail"",\s*""(?<v>[^""]+)""");
                if (address.Success) addresses.Add(address.Groups["v"].Value);
            }
        }

        var added = 0;
        for (var i = 0; i < Math.Min(hosts.Count, addresses.Count); i++)
        {
            var settings = SettingsStore.Load(_settingsPath);
            var accounts = (settings.EmailAccounts ?? []).Where(a => a.Address != addresses[i]).ToList();
            accounts.Add(new EmailAccount(addresses[i], hosts[i], 993));
            SettingsStore.Save(_settingsPath, settings with { EmailAccounts = accounts });
            added++;
        }

        return added == 0
            ? (0, PromptLanguage.L("Thunderbird 里没有找到邮箱账号", "No mail account found in Thunderbird"))
            : (added, PromptLanguage.L($"从 Thunderbird 导入 {added} 个账号；密码读不出来，逐个填写应用密码",
                $"Accounts imported from Thunderbird: {added}. Passwords cannot be read, so enter each app password"));
    }

    public bool Remove(string address)
    {
        var settings = SettingsStore.Load(_settingsPath);
        var accounts = (settings.EmailAccounts ?? []).Where(a => a.Address != address).ToList();
        SettingsStore.Save(_settingsPath, settings with { EmailAccounts = accounts });
        RemoveSecret(address);   // design 39, Z2 (R7)
        return true;
    }

    /// <summary>
    /// A real check without an IMAP library: open the TLS-less TCP port and see whether the
    /// server greets us. Enough to tell "wrong host" from "right host", honest about the rest.
    /// </summary>
    public async Task<(bool Ok, string Message)> TestAsync(EmailAccount account,
        CancellationToken ct = default)
    {
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(account.ImapHost, account.ImapPort, ct).AsTask();
            var finished = await Task.WhenAny(connect, Task.Delay(TimeSpan.FromSeconds(8), ct));
            if (finished != connect) return (false, PromptLanguage.L($"{account.ImapHost}:{account.ImapPort} 8 秒内没有响应",
                $"{account.ImapHost}:{account.ImapPort} did not answer within 8 seconds"));

            await connect;
            using var stream = client.GetStream();
            var buffer = new byte[256];
            var read = await stream.ReadAsync(buffer, ct);
            var greeting = System.Text.Encoding.ASCII.GetString(buffer, 0, Math.Max(0, read)).Trim();

            return greeting.StartsWith("* OK", StringComparison.OrdinalIgnoreCase)
                ? (true, PromptLanguage.L($"已连接 {account.ImapHost}（{greeting}）", $"Connected to {account.ImapHost} ({greeting})"))
                : (false, PromptLanguage.L($"端口有响应但不像 IMAP：{greeting}", $"The port answers but does not look like IMAP: {greeting}"));
        }
        catch (Exception ex)
        {
            return (false, PromptLanguage.L($"连接失败：{ex.Message}", $"Connection failed: {ex.Message}"));
        }
    }
}
