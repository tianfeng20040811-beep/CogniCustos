using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 45, 1-4, step 3: what the account list on Settings and the drop-down above the input box ask of the cloud accounts:
/// one value for "who is asked first" (<see cref="InUseId"/>), the first account used as soon as it is added, a removal that says who
/// answers now, a file that cannot be written said in words, and nothing carried over from the account before.
/// </summary>
public sealed partial class CloudModelService
{
    /// <summary>
    /// The cloud model is asked first: 先问云端 is on, an account is in use and its key can be opened. The tick on Settings, the
    /// drop-down in the assistant panel and the router all follow this (R4: one value).
    /// </summary>
    public bool On => Enabled && IsConfigured && !KeyUnreadable;

    /// <summary>The account asked first; null: the model on this computer.</summary>
    public string? InUseId => On ? CurrentAccountId : null;

    /// <summary>R4, the drop-down: an account turns 先问云端 on with it; null (本机模型) turns it off and keeps the accounts.</summary>
    public (bool Ok, string Message) Choose(string? id) => Written(() => id is null ? SetEnabled(false) : Use(id));

    /// <summary>
    /// 添加账户: <see cref="Add"/>, and the very first account is used at once (待定 631 (1)): with nothing to choose from, a second
    /// press on 「用这个」 would only be in the way. A later one leaves the account in use alone.
    /// </summary>
    public (bool Ok, string Message, string? Id) AddAccount(string? name, string model, string baseUrl, string apiKey)
    {
        string? id = null;
        var (ok, message) = Written(() =>
        {
            var added = Add(name, model, baseUrl, apiKey, useWhenFirst: true);
            id = added.Id;
            return (added.Ok, added.Message);
        });
        return (ok, message, id);
    }

    /// <summary>改: <see cref="Change"/>, with a file that cannot be written said in words.</summary>
    public (bool Ok, string Message) ChangeAccount(string id, string? name, string model, string baseUrl, string apiKey) =>
        Written(() => Change(id, name, model, baseUrl, apiKey));

    /// <summary>
    /// 删, after the page asked: when it was the account asked first, the sentence says who answers now (待定 631 (2)); with no model
    /// left that can answer, <c>NothingAnswers</c> is true and the page shows the way to the models.
    /// </summary>
    public (bool Ok, string Message, bool NothingAnswers) RemoveAccount(string id)
    {
        var inUse = InUseId == id;
        var (ok, message) = Written(() => Remove(id));
        if (!ok || !inUse) return (ok, message, false);

        var others = _router.All.Where(p => p.Role == ModelRole.Reasoning && p.IsAvailable).ToList();
        if (others.Any(p => p is not ICloudModelProvider))
            return (true, PromptLanguage.L("删掉了正在用的账户，现在由本机模型回答。",
                "The account in use was removed. The model on this computer answers now."), false);
        return others.Count > 0 ? (true, message, false) : (true, PromptLanguage.L("删掉了正在用的账户，现在没有能回答的模型。",
            "The account in use was removed. No model can answer now."), true);
    }

    /// <summary>
    /// The key a connection test uses for what the form holds: for an account in the list, its own saved key and only for its own
    /// address (定下的事 2), whichever account is in use; for a new one, what was typed.
    /// </summary>
    public (bool Ok, string Key, string Message) ResolveKeyFor(string? id, string baseUrl, string apiKey) =>
        Resolve(id is null ? null : Settings.CloudAccounts?.FirstOrDefault(a => a.Id == id), (baseUrl ?? string.Empty).Trim(), apiKey);

    /// <summary>A settings file that cannot be written changes nothing, and the student reads that instead of an exception.</summary>
    private (bool Ok, string Message) Written(Func<(bool Ok, string Message)> change)
    {
        try
        {
            // a file another program holds would read as an empty one, and the change would then be made to no accounts at all
            if (File.Exists(_settingsPath)) SettingsStore.ReadWhenFree(_settingsPath);
            return change();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, PromptLanguage.L("没能保存，账户没有变：设置文件正被别的程序占用，或者不能写。过一会儿再试。",
                "Not saved, and the accounts did not change: the settings file is in use by another program or cannot be written. Try again in a moment."));
        }
    }

    private (string Model, string BaseUrl, string? Key)? _askedBefore;

    /// <summary>
    /// The router remembers "failed, skip it for a minute" and the last test by the model's name, and the outbound check remembers
    /// what the student agreed to send. All three belong to one account: with another account, address or key behind the same model
    /// name, the new one is asked at once, shows no other account's result, and the check before sending asks again (R5).
    /// </summary>
    private void StartAfresh(string model, string baseUrl, string? apiKey)
    {
        var now = (model, baseUrl, string.IsNullOrEmpty(apiKey) ? null : apiKey);
        if (_askedBefore == now) return;
        _askedBefore = now;
        _router.ClearRest(_registered!.Id);
        _router.Evidence.Forget(_registered.Id);
        (_registered as GuardedModelProvider)?.ForgetDecisions();
    }
}
