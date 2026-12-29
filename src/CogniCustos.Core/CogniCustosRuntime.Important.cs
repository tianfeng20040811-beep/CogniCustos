namespace CogniCustos.Core;

/// <summary>Design 28, R5, R6: the important-senders list and its start date, kept only in the settings file.</summary>
public sealed partial class CogniCustosRuntime
{
    public IReadOnlyList<string> ImportantSenderList => SettingsStore.Load(SettingsPath).ImportantSenders ?? [];

    /// <summary>R6: the start date; null while the list has never had an entry.</summary>
    public DateTime? ImportantSince => ImportantSenders.Since(SettingsStore.Load(SettingsPath).ImportantSince);

    /// <summary>R1–R3; the first entry also sets the start date to 30 days ago (R6). Takes effect at the next read.</summary>
    public ImportantSenderAdd AddImportantSender(string? raw)
    {
        var settings = SettingsStore.Load(SettingsPath);
        // design 48, 4-6 b: one entry is on one of the two lists
        if (ImportantSenders.Normalize(raw) is { } entry && NotReadSenders.Has(settings.NotReadSenders, entry.Entry)) return ImportantSenderAdd.NotRead;
        var (result, list) = ImportantSenders.Add(settings.ImportantSenders, raw);
        if (result != ImportantSenderAdd.Added) return result;
        var since = settings.ImportantSince ?? DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        SettingsStore.Save(SettingsPath, settings with { ImportantSenders = list, ImportantSince = since });
        return result;
    }

    /// <summary>Design 28, R26: removing an entry keeps the ledger rows and the cards already made.</summary>
    public bool RemoveImportantSender(string entry)
    {
        var settings = SettingsStore.Load(SettingsPath);
        var list = (settings.ImportantSenders ?? []).ToList();
        if (list.RemoveAll(e => string.Equals(e, entry?.Trim(), StringComparison.OrdinalIgnoreCase)) == 0) return false;
        SettingsStore.Save(SettingsPath, settings with { ImportantSenders = list });
        return true;
    }

    /// <summary>R6: 180 days ago to today; false (and nothing saved) otherwise.</summary>
    public bool SetImportantSince(DateTime date)
    {
        if (!ImportantSenders.SinceAllowed(date, DateTime.Today)) return false;
        var settings = SettingsStore.Load(SettingsPath);
        SettingsStore.Save(SettingsPath, settings with { ImportantSince = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) });
        return true;
    }
}
