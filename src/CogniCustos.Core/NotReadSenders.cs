namespace CogniCustos.Core;

/// <summary>Design 48, 4-6 b: why an entry was not added to the "do not read" list.</summary>
public enum NotReadAdd { Added, Full, Same, Bad, Important }

/// <summary>
/// Design 48, 4-6 b: senders whose mails are not read: an address, or @domain, written as in the important list. A name is not
/// taken: anyone can write any name. The list is only in the settings file.
/// </summary>
public static class NotReadSenders
{
    public const int Max = 20;

    public static (NotReadAdd Result, List<string> List) Add(IReadOnlyList<string>? list, IReadOnlyList<string>? important, string? raw)
    {
        var current = (list ?? []).ToList();
        if (ImportantSenders.Normalize(raw) is not { Kind: not ImportantSenderKind.Name } entry) return (NotReadAdd.Bad, current);
        if (Has(current, entry.Entry)) return (NotReadAdd.Same, current);
        if (Has(important, entry.Entry)) return (NotReadAdd.Important, current);
        if (current.Count >= Max) return (NotReadAdd.Full, current);
        current.Add(entry.Entry);
        return (NotReadAdd.Added, current);
    }

    public static bool Has(IReadOnlyList<string>? list, string entry) =>
        list is not null && list.Any(e => string.Equals(e, entry, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether a mail is left alone. The same entry is never on both lists, but one may be inside the other (@uni.example important,
    /// news@uni.example not read): the more exact one counts, and the important list where neither is.
    /// </summary>
    public static bool Blocks(IReadOnlyList<string>? list, IReadOnlyList<string>? important, string? senderName, string? senderAddress)
    {
        if (Exact(list ?? [], senderAddress) is not { } block) return false;
        var hits = (important ?? []).Where(e => ImportantSenders.Match([e], senderName, senderAddress) is not null).ToList();
        if (ImportantSenders.KindOf(block) == ImportantSenderKind.Address) return !hits.Any(h => ImportantSenders.KindOf(h) == ImportantSenderKind.Address);
        return hits.All(h => ImportantSenders.KindOf(h) == ImportantSenderKind.Domain && h.Length < block.Length);
    }

    /// <summary>The most exact entry the address matches: the address itself, else the longest domain.</summary>
    private static string? Exact(IReadOnlyList<string> list, string? address) => list
        .Where(e => ImportantSenders.Match([e], string.Empty, address) is not null)
        .OrderBy(e => ImportantSenders.KindOf(e) == ImportantSenderKind.Address ? 0 : 1).ThenByDescending(e => e.Length).FirstOrDefault();
}
