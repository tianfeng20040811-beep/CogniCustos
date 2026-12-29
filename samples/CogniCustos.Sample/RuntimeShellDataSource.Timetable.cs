using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 48, 4-2 through the data source the window uses.</summary>
public sealed partial class RuntimeShellDataSource
{
    public Task<TimetableRead?> ReadTimetableAsync(byte[] picture, IProgress<(int Done, int Total)>? progress, CancellationToken ct) => Task.Run<TimetableRead?>(async () =>
    {
        if (await _rt.ReadTimetableAsync(picture, ct, progress).ConfigureAwait(false) is not { } read) return new TimetableRead([], "reader");
        return new TimetableRead(read.Classes.Select(c => new TimetableLine(c.Day, c.Start, c.End, c.Title, c.Place ?? string.Empty, c.Weeks ?? string.Empty, c.Unsure)).ToList(), read.Problem);
    }, ct);

    public bool WeeksReadable(string weeks) => TimetableReader.WeeksOn(weeks) is not null;

    private static List<TimetableClass> ClassesOf(IReadOnlyList<TimetableLine> lines) =>
        lines.Select(l => new TimetableClass(l.Day, l.Start, l.End, l.Title, l.Place.Length == 0 ? null : l.Place, string.Empty) { Weeks = l.Weeks.Length == 0 ? null : l.Weeks }).ToList();

    public (IReadOnlyList<CogniCustos.Ui.ViewModels.TimetableCount> Counts, bool Cut)? CountTimetable(IReadOnlyList<TimetableLine> lines, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off)
    {
        var (counts, cut) = _rt.CountTimetableAsync(ClassesOf(lines), from, to, off).GetAwaiter().GetResult();
        return (counts.Select(c => new CogniCustos.Ui.ViewModels.TimetableCount(c.Times, c.Already, c.Clashes, c.FirstClash, c.ClashTitle)).ToList(), cut);
    }

    public (int Written, int Already, string? Failure) WriteTimetable(IReadOnlyList<TimetableLine> lines, DateTime from, DateTime to, IReadOnlyList<(DateTime From, DateTime To)> off)
    {
        var (result, written, already) = _rt.WriteTimetableAsync(ClassesOf(lines), from, to, off).GetAwaiter().GetResult();
        if (result.Ok) return (written, already, null);
        Note("timetable", result.Content);
        return (0, 0, "Timetable.WriteFailed");
    }
}
