namespace CogniCustos.Core;

/// <summary>
/// Design 22a, S4 (design 22, R25): the student's words of this turn and "today", carried with the async call, so that a tool the
/// model calls can hold the date and time it wrote to the one date and time the student said. The corrections made are read back
/// by the turn and said in the answer (T23).
/// </summary>
public static class TurnWords
{
    private sealed class Slot
    {
        public required string Words;
        public required DateTime Today;
        public readonly List<string> Notes = [];
        public readonly HashSet<string> Added = new(StringComparer.OrdinalIgnoreCase);
        public string? Refused;
    }

    /// <summary>
    /// 22a C1 (line F 12-10 18:20): this turn changes one calendar entry (its title given); no schedule.add of the tool loop is taken,
    /// so changing a thing never becomes a new card with a time the model made up.
    /// </summary>
    public static void RefuseAdds(string title)
    {
        if (Current.Value is { } slot) slot.Refused = title ?? string.Empty;
    }

    /// <summary>C1: the title of the entry this turn changes, when adds are refused; null otherwise.</summary>
    public static string? AddsRefusedFor => Current.Value?.Refused;

    private static readonly AsyncLocal<Slot?> Current = new();

    public static IDisposable Enter(string words, DateTime today)
    {
        var before = Current.Value;
        Current.Value = new Slot { Words = words ?? string.Empty, Today = today.Date };
        return new Restore(() => Current.Value = before);
    }

    /// <summary>Design 22a, section 9 (S01, line F 12-10): true for the second add of the same title on the same day in one turn.</summary>
    public static bool AddedBefore(string title, string? day)
    {
        if (Current.Value is not { } slot) return false;
        var key = System.Text.RegularExpressions.Regex.Replace(title ?? string.Empty, @"\s+", string.Empty)
                  + "|" + (day is { Length: >= 10 } d ? d[..10] : day ?? string.Empty);
        return !slot.Added.Add(key);
    }

    /// <summary>The notes the tools wrote this turn (T23), taken once.</summary>
    public static IReadOnlyList<string> TakeNotes()
    {
        if (Current.Value is not { } slot || slot.Notes.Count == 0) return [];
        var notes = slot.Notes.ToList();
        slot.Notes.Clear();
        return notes;
    }

    /// <summary>
    /// R25: the date, start and end a model wrote, against the student's sentence: exactly one date read there wins over the model's,
    /// and exactly one clock time (or one range) wins over its start and end. Two or more, or none: left as the model wrote them.
    /// </summary>
    public static (string Date, string Start, string End) Hold(string date, string start, string end)
    {
        if (Current.Value is not { } slot || slot.Words.Trim().Length == 0) return (date, start, end);
        var dates = ImageEvents.DatesIn(slot.Words, slot.Today).GroupBy(d => d.Date.Date).ToList();
        // 12-24 ruling: "今晚12点" is 00:00 of the day after the one said
        if (dates.Count == 1 && SpokenTimes.NightTwelve(slot.Words) is { Before: false } night)
        {
            var next = SpokenTimes.OnNight(night, dates[0].Key);
            slot.Notes.Add(FrameMessages.T101(night.Text, next.Day, next.Time));
            return (next.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), next.Time, IntentFrame.HourOn(next.Time));
        }

        if (dates.Count == 1)
        {
            var said = dates[0].First();
            var shown = said.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (shown != date)
            {
                date = shown;
                slot.Notes.Add(FrameMessages.T23(said.Text, said.Date));
            }
        }

        if (ImageEvents.TimeOf(slot.Words) is { } t && t.Text.Length > 0 && !t.AmPmUnclear
            && ImageEvents.TimeOf(slot.Words.Replace(t.Text, " ")) is null && (t.Start != start || t.End != end))
        {
            // K3: an end the student did not say is the start plus one hour, whatever the model wrote
            if (t.Start != start)
                slot.Notes.Add(FrameMessages.T36(t.Text, t.Start, t.End));
            if (t.EndAssumed && t.End != end)
                slot.Notes.Add(FrameMessages.T37());
            (start, end) = (t.Start, t.End);
        }

        return (date, start, end);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}

/// <summary>
/// Design 22a, G9 (line F's ruling 12-10): "today" for the helpers that have no runtime (the staged sentence, the frame's date words,
/// the weekday check): the runtime's clock of this turn, carried with the async call; outside a turn, the computer's date.
/// </summary>
public static class TurnClock
{
    private static readonly AsyncLocal<DateTime?> Current = new();

    public static DateTime Today => Current.Value ?? DateTime.Today;

    public static IDisposable Use(DateTime now)
    {
        var before = Current.Value;
        Current.Value = now.Date;
        return new ClockRestore(() => Current.Value = before);
    }

    private sealed class ClockRestore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
