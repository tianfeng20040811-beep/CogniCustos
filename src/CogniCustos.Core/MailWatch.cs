namespace CogniCustos.Core;

/// <summary>Design 48, 4-6 a: one mail file on this computer as it was when looked at.</summary>
public readonly record struct WatchedFile(string Path, long Bytes, DateTime WrittenUtc);

/// <summary>
/// Design 48, 4-6 a: when mail that arrived is read. The ticked mail files are looked at once a minute; a file that changed is read
/// only after two looks in a row found all of them the same, so a mail program still writing is left alone; at most 12 reads an hour.
/// </summary>
public sealed class MailWatch
{
    public const int PerHour = 12;
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(60);

    private readonly object _lock = new();
    private readonly List<DateTime> _reads = [];
    private HashSet<WatchedFile>? _known;
    private HashSet<WatchedFile> _last = [];
    private DateTime? _lookedAt;

    /// <summary>A minute has gone by since the last look; five seconds are allowed for a timer that comes early.</summary>
    public bool IsTime(DateTime now)
    {
        lock (_lock) return _lookedAt is not { } at || now < at || now - at >= Every - TimeSpan.FromSeconds(5);
    }

    /// <summary>
    /// True when mail should be read now. On the first look of a run a file written before <paramref name="lastReadUtc"/> counts as read,
    /// and one written later as changed: mail that came in while the program was closed is not missed.
    /// </summary>
    public bool Look(DateTime now, IReadOnlyCollection<WatchedFile> files, DateTime? lastReadUtc)
    {
        lock (_lock)
        {
            var seen = files.ToHashSet();
            var still = seen.SetEquals(_last);
            (_last, _lookedAt) = (seen, now);
            _known ??= seen.Where(f => f.WrittenUtc <= lastReadUtc).ToHashSet();
            // a file that went away, or was unticked, is nothing to read
            if (!still || seen.All(_known.Contains)) return false;
            _reads.RemoveAll(t => t > now || now - t >= TimeSpan.FromHours(1));
            return _reads.Count < PerHour;
        }
    }

    /// <summary>A read went through the files as they were when it began; <paramref name="counts"/>: it was one of the 12 an hour.</summary>
    public void Taken(DateTime now, IReadOnlyCollection<WatchedFile> files, bool counts)
    {
        lock (_lock)
        {
            _known = files.ToHashSet();
            if (counts) _reads.Add(now);
        }
    }
}
