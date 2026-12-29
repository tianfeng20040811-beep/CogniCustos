namespace CogniCustos.Core;

/// <summary>Design 48, 4-6 b and c: the student's two lists of what to leave out of mail, kept only in the settings file; they take effect at the next read.</summary>
public sealed partial class CogniCustosRuntime
{
    public IReadOnlyList<string> NotReadSenderList => SettingsStore.Load(SettingsPath).NotReadSenders ?? [];

    public NotReadAdd AddNotReadSender(string? raw)
    {
        var settings = SettingsStore.Load(SettingsPath);
        var (result, list) = NotReadSenders.Add(settings.NotReadSenders, settings.ImportantSenders, raw);
        if (result == NotReadAdd.Added) SettingsStore.Save(SettingsPath, settings with { NotReadSenders = list });
        return result;
    }

    /// <summary>The mails passed over while the entry was on the list are new to the next read: they were never marked as read.</summary>
    public bool RemoveNotReadSender(string entry)
    {
        var settings = SettingsStore.Load(SettingsPath);
        var list = (settings.NotReadSenders ?? []).ToList();
        if (list.RemoveAll(e => string.Equals(e, entry?.Trim(), StringComparison.OrdinalIgnoreCase)) == 0) return false;
        SettingsStore.Save(SettingsPath, settings with { NotReadSenders = list });
        return true;
    }

    // ---------- 4-6 c: the student's own words for advertising ----------

    public IReadOnlyList<string> AdWordList => SettingsStore.Load(SettingsPath).AdWords ?? [];

    public AdWordAdd AddAdWord(string? raw)
    {
        var settings = SettingsStore.Load(SettingsPath);
        var (result, list) = AdWords.Add(settings.AdWords, raw);
        if (result == AdWordAdd.Added) SettingsStore.Save(SettingsPath, settings with { AdWords = list });
        return result;
    }

    public bool RemoveAdWord(string word)
    {
        var settings = SettingsStore.Load(SettingsPath);
        var list = (settings.AdWords ?? []).ToList();
        if (list.RemoveAll(w => string.Equals(w, word?.Trim(), StringComparison.OrdinalIgnoreCase)) == 0) return false;
        SettingsStore.Save(SettingsPath, settings with { AdWords = list });
        return true;
    }
}
