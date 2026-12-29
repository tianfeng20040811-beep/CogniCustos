namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 48, 4-2: one class of the week as it was read from the picture, or as the student changed it.</summary>
/// <param name="Weeks">The weeks it is held in, as written ("1-8周"); empty is every week.</param>
/// <param name="Unsure">Its hour, or whether it is held at all, was not clear in the picture.</param>
public sealed record TimetableLine(DayOfWeek Day, string Start, string End, string Title, string Place, string Weeks, bool Unsure = false);

/// <summary>What came out of a picture. <paramref name="Problem"/>: "reader" (no built-in reader here), "header", "times", "none", or empty.</summary>
public sealed record TimetableRead(IReadOnlyList<TimetableLine> Lines, string Problem = "");

/// <summary>One class over the weeks: how often, how many of those the calendar has already, how many overlap something and what the first of them is.</summary>
public sealed record TimetableCount(int Times, int Already, int Clashes, DateTime? FirstClash, string ClashTitle);

public partial interface IShellDataSource
{
    /// <summary>Design 48, 4-2 (R1 to R3): the classes of the week in a picture of a timetable; nothing leaves this computer. Null when this source cannot do it.</summary>
    Task<TimetableRead?> ReadTimetableAsync(byte[] picture, IProgress<(int Done, int Total)>? progress, CancellationToken ct) => Task.FromResult<TimetableRead?>(null);

    /// <summary>R4: the words for the weeks can be read ("1-8", "单周"); empty is every week.</summary>
    bool WeeksReadable(string weeks) => weeks.Length == 0;

    /// <summary>R5: what these classes come to from the first to the last day without the days off; <c>Cut</c>: more than fit in one go. Null when it cannot be told.</summary>
    (IReadOnlyList<TimetableCount> Counts, bool Cut)? CountTimetable(IReadOnlyList<TimetableLine> lines, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off) => null;

    /// <summary>R5: writes them into the calendar, all or none; how many were written, how many were there already, or the language key of why not.</summary>
    (int Written, int Already, string? Failure) WriteTimetable(IReadOnlyList<TimetableLine> lines, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off) => (0, 0, null);
}
