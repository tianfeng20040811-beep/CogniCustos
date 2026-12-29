using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 28, R1: what an entry of the important-senders list is.</summary>
public enum ImportantSenderKind { Address, Domain, Name }

/// <summary>Design 28: why an entry was not added (R2, R3).</summary>
public enum ImportantSenderAdd { Added, Full, Same, Bad, NotRead }

/// <summary>
/// Design 28, R1–R4: the important-senders list. Entries live only in AppSettings (R5): never in the database, a prompt,
/// the tool layer or MCP.
/// </summary>
public static class ImportantSenders
{
    public const int Max = 20;

    /// <summary>R6: how far back the start date may go.</summary>
    public const int SinceMaxDays = 180;

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex DomainPart = new(@"^[a-z0-9.\-]+$", RegexOptions.Compiled);

    /// <summary>R1, R2: the normalised entry and its kind; null when it is none of the three.</summary>
    public static (ImportantSenderKind Kind, string Entry)? Normalize(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        if (text.StartsWith('@'))
        {
            var domain = text[1..].ToLowerInvariant();
            return domain.Length > 0 && DomainPart.IsMatch(domain) && domain.Contains('.') && !domain.StartsWith('.') && !domain.EndsWith('.')
                ? (ImportantSenderKind.Domain, "@" + domain) : null;
        }

        if (text.Contains('@'))
        {
            var address = text.ToLowerInvariant();
            var at = address.IndexOf('@');
            if (address.Any(char.IsWhiteSpace) || address.IndexOf('@', at + 1) >= 0) return null;
            var (local, host) = (address[..at], address[(at + 1)..]);
            return local.Length > 0 && host.Length > 0 && host.Contains('.') ? (ImportantSenderKind.Address, address) : null;
        }

        var name = Spaces.Replace(text, " ");
        return name.Length is >= 2 and <= 60 ? (ImportantSenderKind.Name, name) : null;
    }

    public static ImportantSenderKind KindOf(string entry) =>
        entry.StartsWith('@') ? ImportantSenderKind.Domain : entry.Contains('@') ? ImportantSenderKind.Address : ImportantSenderKind.Name;

    /// <summary>R3: adds one entry to a copy of the list.</summary>
    public static (ImportantSenderAdd Result, List<string> List) Add(IReadOnlyList<string>? list, string? raw)
    {
        var current = (list ?? []).ToList();
        if (Normalize(raw) is not { } n) return (ImportantSenderAdd.Bad, current);
        if (current.Any(e => string.Equals(e, n.Entry, StringComparison.OrdinalIgnoreCase))) return (ImportantSenderAdd.Same, current);
        if (current.Count >= Max) return (ImportantSenderAdd.Full, current);
        current.Add(n.Entry);
        return (ImportantSenderAdd.Added, current);
    }

    /// <summary>R4: the first entry the sender matches (case ignored), or null.</summary>
    public static string? Match(IReadOnlyList<string>? list, string? senderName, string? senderAddress)
    {
        if (list is null || list.Count == 0) return null;
        var address = (senderAddress ?? string.Empty).Trim().ToLowerInvariant();
        var host = address.Contains('@') ? address[(address.LastIndexOf('@') + 1)..] : string.Empty;
        var name = Spaces.Replace((senderName ?? string.Empty).Trim(), " ");
        foreach (var entry in list)
        {
            switch (KindOf(entry))
            {
                case ImportantSenderKind.Address when address.Length > 0 && string.Equals(address, entry, StringComparison.OrdinalIgnoreCase):
                    return entry;
                case ImportantSenderKind.Domain when host.Length > 0:
                {
                    var domain = entry[1..].ToLowerInvariant();
                    if (host == domain || host.EndsWith("." + domain, StringComparison.Ordinal)) return entry;
                    break;
                }
                case ImportantSenderKind.Name when name.Length > 0 && string.Equals(name, entry, StringComparison.OrdinalIgnoreCase):
                    return entry;
            }
        }

        return null;
    }

    /// <summary>R6: the start date as a date; null when none is set or it does not parse.</summary>
    public static DateTime? Since(string? text) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>R6: a start date the student may set (180 days ago to today).</summary>
    public static bool SinceAllowed(DateTime date, DateTime today) => date.Date <= today.Date && date.Date >= today.Date.AddDays(-SinceMaxDays);
}
