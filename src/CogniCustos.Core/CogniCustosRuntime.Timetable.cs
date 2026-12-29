using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What laying one class out over the weeks gives: how often it is held, how many of those the calendar has already, how many overlap something else.</summary>
public sealed record TimetableCount(int Times, int Already, int Clashes, DateTime? FirstClash, string ClashTitle);

/// <summary>Design 48, 4-2: a picture of a weekly timetable becomes dated classes. No model is asked: the built-in reader gives the words and their places, the program the rest.</summary>
public sealed partial class CogniCustosRuntime
{
    public const string TimetableTag = "timetable";

    /// <summary>R1 to R3. Null: no reader is there that says where the words stand. A <see cref="Timetable.Problem"/> says what was not found.</summary>
    public async Task<Timetable?> ReadTimetableAsync(byte[] picture, CancellationToken ct = default, IProgress<(int Done, int Total)>? progress = null)
    {
        if (Ocr is not IPlacedTextReader reader || Ocr.Probe() != VisionAvailability.Ready) return null;
        await _oneImage.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var words = await reader.ReadPlacedAsync(picture, ct, progress).ConfigureAwait(false);
            return TimetableReader.Read(words.Select(w => new PlacedText(w.Text, w.X0, w.Y0, w.X1, w.Y1) { Left = w.Left, Right = w.Right, Top = w.Top, Bottom = w.Bottom }).ToList());
        }
        finally
        {
            _oneImage.Release();
        }
    }

    private static string DayKey(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<(List<(TimetableDay Of, bool Already, ScheduleBlock? Over)> Days, bool Cut)> LayOutAsync(IReadOnlyList<TimetableClass> classes, DateTime from, DateTime to,
        IReadOnlyList<(DateTime From, DateTime To)> off, CancellationToken ct)
    {
        var days = TimetableReader.Days(classes, from, to, off);
        var there = (await Schedule.ListRangeAsync(DayKey(from), DayKey(to), ct).ConfigureAwait(false)).ToLookup(b => b.Date);
        var made = new List<(TimetableDay, bool, ScheduleBlock?)>();
        foreach (var d in days)
        {
            var on = there[DayKey(d.Date)].ToList();
            var same = on.Any(b => b.Start == d.Class.Start && CalendarItems.Key(b.Title) == CalendarItems.Key(d.Class.Title));
            var over = same ? null : on.FirstOrDefault(b => CalendarItems.ReadClock(b.Start) is { } s && CalendarItems.ReadClock(d.Class.Start) is { } a
                && s < (CalendarItems.ReadClock(d.Class.End) ?? a.AddMinutes(1)) && a < (CalendarItems.ReadClock(b.End) ?? s.AddMinutes(1)));
            made.Add((d, same, over));
        }

        return (made.Take(TimetableReader.MaxDays).ToList(), days.Count > TimetableReader.MaxDays);
    }

    /// <summary>R5: for each class how often it would be written, what is there already and what it overlaps; it only says so.</summary>
    public async Task<(IReadOnlyList<TimetableCount> Counts, bool Cut)> CountTimetableAsync(IReadOnlyList<TimetableClass> classes, DateTime from, DateTime to,
        IReadOnlyList<(DateTime From, DateTime To)> off, CancellationToken ct = default)
    {
        var (days, cut) = await LayOutAsync(classes, from, to, off, ct).ConfigureAwait(false);
        return (classes.Select(c =>
        {
            var mine = days.Where(d => ReferenceEquals(d.Of.Class, c)).ToList();
            var clash = mine.FirstOrDefault(d => d.Over is not null);
            return new TimetableCount(mine.Count, mine.Count(d => d.Already), mine.Count(d => d.Over is not null), clash.Over is null ? null : clash.Of.Date, clash.Over?.Title ?? string.Empty);
        }).ToList(), cut);
    }

    /// <summary>R5: the student pressed the button: one proposal with a change for each day, taken at once, all or nothing. A class the calendar has already is not written twice.</summary>
    public async Task<(ToolResult Result, int Written, int Already)> WriteTimetableAsync(IReadOnlyList<TimetableClass> classes, DateTime from, DateTime to,
        IReadOnlyList<(DateTime From, DateTime To)> off, CancellationToken ct = default)
    {
        var (days, _) = await LayOutAsync(classes, from, to, off, ct).ConfigureAwait(false);
        var fresh = days.Where(d => !d.Already).Select(d => d.Of).ToList();
        if (fresh.Count == 0) return (days.Count == 0 ? ToolResult.Fail("no class on these days") : ToolResult.Ok0("all there"), 0, days.Count);
        var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var proposal = Gate.ProposeSet(PromptLanguage.L($"课表：{fresh.Count} 次课", $"Timetable: {fresh.Count} class{(fresh.Count == 1 ? "" : "es")}", $"Jadual waktu: {fresh.Count} kelas"),
            PromptLanguage.L($"从 {AnswerDates.Date(from, DateTime.Today)} 到 {AnswerDates.Date(to, DateTime.Today)}", $"From {AnswerDates.Date(from, DateTime.Today)} to {AnswerDates.Date(to, DateTime.Today)}", $"Dari {AnswerDates.Date(from, DateTime.Today)} hingga {AnswerDates.Date(to, DateTime.Today)}"),
            fresh.Select(d => new Change(PlannerTools.TargetScheduleAdd, JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["date"] = DayKey(d.Date), ["start"] = d.Class.Start, ["end"] = d.Class.End.Length > 0 ? d.Class.End : IntentFrame.HourOn(d.Class.Start), ["title"] = d.Class.Title, ["place"] = d.Class.Place, ["taskId"] = null, ["category"] = ScheduleCategory.Class,
            }, options))).ToList(), TimetableTag);
        var written = Gate.Approve(proposal.Id);
        if (!written.Ok) Gate.Reject(proposal.Id);
        return (written, written.Ok ? fresh.Count : 0, days.Count - fresh.Count);
    }
}
