using System.Text.Json.Serialization;

namespace CogniCustos.Core;

/// <summary>
/// Design 45, 1-4 (R1, R2): one cloud account: an OpenAI-compatible address, a model name and the API key for that address only
/// (定下的事 2). Like the single cloud model before it, <see cref="ApiKey"/> is the plain key in memory and sealed on disk
/// ("dpapi1:…", design 39, Z2 R3); <see cref="ApiKeyStored"/> is the file's own text, so a key this computer cannot open is written
/// back unchanged (Z2 R5, R6).
/// </summary>
public sealed record CloudAccount
{
    /// <summary>A short number ("1", "2", …); a deleted account's number is never given again (<see cref="AppSettings.CloudAccountNextId"/>).</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>R2: the student's own name for it; null when left empty (the host of the address is shown then).</summary>
    public string? Name { get; init; }

    public string BaseUrl { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    /// <summary>The plain key in memory, sealed in the file; null when there is none or the saved one cannot be opened here.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The key exactly as the file had it; never written as its own field.</summary>
    [JsonIgnore]
    public string? ApiKeyStored { get; init; }

    /// <summary>R2: the name to show: the student's, or the host of the address.</summary>
    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? CloudAccountFile.HostOf(BaseUrl) : Name.Trim();
}

/// <summary>Design 45, 1-4 (R3): what the list says about an account's key.</summary>
public enum CloudKeyState
{
    /// <summary>「没有密钥」: none was entered (an endpoint without keys).</summary>
    None,

    /// <summary>「已保存」.</summary>
    Saved,

    /// <summary>「这台电脑解不开，要重填」 (design 39, Z2 R5).</summary>
    Unreadable,
}

/// <summary>Design 45, 1-4 (R3): one row of the account list, never the key itself. <see cref="Current"/>: the account the cloud model is.</summary>
public sealed record CloudAccountView(string Id, string Name, string Model, string Host, CloudKeyState Key, bool Current);

public sealed partial record AppSettings
{
    /// <summary>
    /// Design 45, 1-4 (R1): the cloud accounts, in the order they were added. They replace <see cref="CloudBaseUrl"/>,
    /// <see cref="CloudModel"/> and <see cref="CloudApiKey"/>: an older file's three become the first account (settings version 2),
    /// and the file keeps the three empty. In memory the three still show the account in use, so the code that reads them works as
    /// before; see <see cref="CloudAccountFile"/> for how a change to them is taken.
    /// </summary>
    public System.Collections.Generic.List<CloudAccount>? CloudAccounts { get; init; }

    /// <summary>Design 45, 1-4 (R1): the <see cref="CloudAccount.Id"/> of the account in use; null when none is (the local model answers).</summary>
    public string? CloudAccountId { get; init; }

    /// <summary>
    /// Design 45, 1-4 (待定 631 (3), coordinator 12-17): the number the next new account gets. It only goes up, so a number that
    /// named an account, a deleted one too, is never given again, and anything that keeps an account's number never ends up pointing
    /// at another account. Null until the first account; a file without it carries on after the largest number in its list.
    /// </summary>
    public int? CloudAccountNextId { get; init; }

    /// <summary>
    /// Design 45, 1-4: the account the three fields were last filled from (null: none). Kept only in memory, so that a save can tell a
    /// change made to the three fields from a change made to the list.
    /// </summary>
    [JsonIgnore]
    public CloudAccount? CloudAccountShown { get; init; }
}

/// <summary>
/// Design 45, 1-4: how the account list and the three old fields stay one thing.
/// <list type="bullet">
/// <item>In the file: the list, every key sealed (or as it was, Z2 R5, R6); the address and the key empty, and the model name
/// empty while an account is in use.</item>
/// <item>In memory: the three fields show the account in use. A save compares them with <see cref="AppSettings.CloudAccountShown"/>:
/// unchanged, the list is saved as it is; changed (the three-field form, the old host <c>Desktop\MainWindow.cs</c>, a check), the
/// change goes to the account in use, or makes a new account in use when there is none; changed to no address and no key, the
/// account in use goes, as clearing the cloud model always did.</item>
/// </list>
/// </summary>
public static class CloudAccountFile
{
    /// <summary>
    /// Settings version 2: the three fields of an older file become the account in use (an older build stamps 1 again, so this
    /// also takes what one wrote after this build). The keys are still the file's text here; <see cref="Opened"/> opens them.
    /// </summary>
    public static AppSettings TakeOldFields(AppSettings s)
    {
        var (list, id) = Take(s with { CloudAccountShown = null });
        return Counted(s with { CloudAccounts = list, CloudAccountId = id });
    }

    /// <summary>Every account's key opened: the plain key in memory, the file's text beside it (Z2 R3, R5).</summary>
    public static AppSettings Opened(AppSettings s) => s.CloudAccounts is null
        ? s
        : s with
        {
            CloudAccounts = s.CloudAccounts.Select(a =>
            {
                var stored = string.IsNullOrEmpty(a.ApiKey) ? null : a.ApiKey;
                return a with { ApiKey = SecretBox.Open(stored), ApiKeyStored = stored };
            }).ToList(),
        };

    /// <summary>The three fields show the account in use; with none, the address and the key are empty and the model name stays.</summary>
    public static AppSettings Mirrored(AppSettings s)
    {
        var current = s.CloudAccounts?.FirstOrDefault(a => a.Id == s.CloudAccountId);
        return current is null
            ? s with { CloudAccountId = null, CloudBaseUrl = null, CloudApiKey = null, CloudApiKeyStored = null, CloudAccountShown = null }
            : s with
            {
                CloudBaseUrl = current.BaseUrl, CloudModel = current.Model, CloudApiKey = current.ApiKey,
                CloudApiKeyStored = current.ApiKeyStored, CloudAccountShown = current,
            };
    }

    /// <summary>A change made to the three fields, taken into the list (see the class summary); the three show the account in use again.</summary>
    public static AppSettings Folded(AppSettings s)
    {
        var (list, id) = Take(s);
        return Mirrored(Counted(s with { CloudAccounts = list, CloudAccountId = id }));
    }

    /// <summary>What the file gets from a folded value: the list with every key sealed (or kept as it was), the three fields empty.</summary>
    public static AppSettings ForFile(AppSettings folded)
    {
        var inUse = folded.CloudAccounts?.Any(a => a.Id == folded.CloudAccountId) == true;
        return folded with
        {
            CloudBaseUrl = null,
            CloudApiKey = null,
            CloudApiKeyStored = null,
            // with no account in use the model name is only what the form starts with, as before
            CloudModel = inUse ? null : folded.CloudModel,
            CloudAccountShown = null,
            CloudAccounts = folded.CloudAccounts?.Select(a => a with { ApiKey = KeyForFile(a.ApiKey, a.ApiKeyStored), ApiKeyStored = null }).ToList(),
        };
    }

    /// <summary>Z2 R5: a key was saved but this computer (or account) cannot open it.</summary>
    public static bool Unreadable(string? key, string? stored) =>
        string.IsNullOrEmpty(key) && SecretBox.IsSealed(stored) && SecretBox.Open(stored) is null;

    /// <summary>
    /// Z2 R3, R6: what goes into the file for a key: a new one sealed; an unreadable one as it was; with no way to seal (no protector,
    /// or it failed), the file's own value as it was, so a newly typed key lives only until the app closes.
    /// </summary>
    public static string? KeyForFile(string? key, string? stored)
    {
        if (string.IsNullOrEmpty(key)) return Unreadable(key, stored) ? stored : null;
        if (key == SecretBox.Open(stored) && SecretBox.IsSealed(stored)) return stored;
        return SecretBox.Seal(key) ?? stored;
    }

    /// <summary>Z2 R4: some account's key is in the file in plain text (an older file); it is sealed at once.</summary>
    public static bool HasPlainKey(AppSettings opened) =>
        opened.CloudAccounts?.Any(a => a.ApiKeyStored is not null && !SecretBox.IsSealed(a.ApiKeyStored)) == true;

    /// <summary>The next number: the counter, or one more than the largest in the list if that is more (a file without the counter).</summary>
    public static string NextId(AppSettings s, IEnumerable<CloudAccount> list) =>
        Math.Max(s.CloudAccountNextId ?? 1, Largest(list) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>定下的事 2: one address for the key rule: the same scheme, host and port.</summary>
    public static bool SameAddress(string? one, string? other) =>
        Uri.TryCreate(one, UriKind.Absolute, out var a) && Uri.TryCreate(other, UriKind.Absolute, out var b)
        && a.Scheme == b.Scheme && a.Port == b.Port && a.Host.Equals(b.Host, StringComparison.OrdinalIgnoreCase);

    public static string HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : (url ?? string.Empty).Trim();

    /// <summary>The list after the three fields are taken in, and the account in use.</summary>
    private static (List<CloudAccount> List, string? Id) Take(AppSettings s)
    {
        var list = (s.CloudAccounts ?? []).ToList();
        var current = list.FirstOrDefault(a => a.Id == s.CloudAccountId);
        var address = (s.CloudBaseUrl ?? string.Empty).Trim();
        var model = (s.CloudModel ?? string.Empty).Trim();
        var key = string.IsNullOrEmpty(s.CloudApiKey) ? null : s.CloudApiKey;

        var unchanged = s.CloudAccountShown is { } shown
            ? address == shown.BaseUrl && model == shown.Model && key == (string.IsNullOrEmpty(shown.ApiKey) ? null : shown.ApiKey)
              && s.CloudApiKeyStored == shown.ApiKeyStored
            : address.Length == 0 && key is null;
        if (unchanged) return (list, current?.Id);

        if (address.Length == 0 && key is null)
        {
            if (current is not null) list.Remove(current);
            return (list, null);
        }

        var changed = new CloudAccount
        {
            Id = current?.Id ?? NextId(s, list), Name = current?.Name, BaseUrl = address, Model = model, ApiKey = key,
            // 定下的事 2: the file's old key text belongs to the old address, whoever changed the address (the old host too)
            ApiKeyStored = current is null || SameAddress(address, current.BaseUrl) ? s.CloudApiKeyStored : null,
        };
        if (current is not null) list[list.IndexOf(current)] = changed;
        else list.Add(changed);
        return (list, changed.Id);
    }

    /// <summary>The counter raised past every number in the list; removing an account never lowers it.</summary>
    private static AppSettings Counted(AppSettings s)
    {
        var largest = Largest(s.CloudAccounts ?? []);
        return largest == 0 && s.CloudAccountNextId is null ? s : s with { CloudAccountNextId = Math.Max(s.CloudAccountNextId ?? 1, largest + 1) };
    }

    private static int Largest(IEnumerable<CloudAccount> list) =>
        list.Select(a => int.TryParse(a.Id, out var n) ? n : 0).DefaultIfEmpty(0).Max();
}
