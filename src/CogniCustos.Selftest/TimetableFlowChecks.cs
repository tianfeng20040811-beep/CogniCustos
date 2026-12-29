using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-2: the weeks a class is held in, and what is written into the calendar.</summary>
internal static partial class Program
{
    /// <summary>A reader that says where the words of a made-up timetable stand.</summary>
    private sealed class PlacedReader(params (string Text, double X, double Y)[] words) : IVisionModel, IPlacedTextReader
    {
        public string Id => "builtin:ocr";
        public bool IsAvailable => true;
        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default) => Task.FromResult(string.Join('\n', words.Select(w => w.Text)));
        public Task<IReadOnlyList<PlacedWords>> ReadPlacedAsync(byte[] picture, CancellationToken ct = default, IProgress<(int Done, int Total)>? progress = null) =>
            Task.FromResult<IReadOnlyList<PlacedWords>>(words.Select(w => new PlacedWords(w.Text, w.X, w.Y, w.X + w.Text.Length * 9, w.Y + 20)).ToList());
    }

    private static async Task TimetableFlowChecksAsync()
    {
        await Check("timetable: the weeks as a timetable writes them", () =>
        {
            string On(string? text) => TimetableReader.WeeksOn(text) is { } on ? string.Join(',', Enumerable.Range(1, 16).Where(on)) : "?";
            (string? Said, string Want)[] cases = [(null, "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16"), ("1-3周", "1,2,3"), ("(1-2,5-6周)", "1,2,5,6"), ("单周", "1,3,5,7,9,11,13,15"), ("2-7周(双)", "2,4,6"), ("week 2 to 4", "2,3,4"), ("odd", "1,3,5,7,9,11,13,15"), ("第3周", "3"),
                ("8-2", "?"), ("whenever", "?"), ("看通知", "?")];
            var wrong = cases.Where(c => On(c.Said) != c.Want).Select(c => $"{c.Said}: {On(c.Said)}").ToList();
            if (wrong.Count > 0) Console.WriteLine("      " + string.Join(" | ", wrong));
            return Task.FromResult(wrong.Count == 0);
        });

        var folder = Path.Combine(AppContext.BaseDirectory, "week-" + Guid.NewGuid().ToString("N")[..6]);
        var rt = CogniCustosRuntime.Create(folder);
        try
        {
            await Check("timetable: from a picture to dated classes, none in the break, a class of week 1 to 2 twice, what is there is not written again", async () =>
            {
                rt.Ocr = new PlacedReader(("Time", 20, 10), ("Mon", 140, 10), ("Tue", 340, 10), ("Wed", 540, 10), ("Thu", 740, 10), ("Fri", 940, 10),
                    ("09:00-10:00", 5, 60), ("10:00-11:00", 5, 140), ("11:00-12:00", 5, 220), ("ABC123 Databases", 130, 62), ("DK1", 130, 84), ("CMT221 Networks", 530, 142), ("week 1-2", 530, 164));
                var table = await rt.ReadTimetableAsync(TinyPng);
                foreach (var c in table!.Classes) Console.WriteLine($"      {c.Day} {c.Start}-{c.End} {c.Title} @{c.Place} [{c.Weeks}]");
                var (from, to) = (new DateTime(2026, 10, 5), new DateTime(2026, 11, 8));   // five weeks
                List<(DateTime, DateTime)> off = [(new DateTime(2026, 10, 26), new DateTime(2026, 11, 1))];
                // something else on one of the Mondays, and one class that is there already
                await rt.Schedule.AddAsync("2026-10-12", "09:30", "10:30", "Dentist", null);
                await rt.Schedule.AddAsync("2026-10-05", "09:00", "10:00", "ABC123 Databases", null);
                var (counts, cut) = await rt.CountTimetableAsync(table.Classes, from, to, off);
                foreach (var c in counts) Console.WriteLine($"      {c.Times} times, {c.Already} there, {c.Clashes} over {c.ClashTitle} {c.FirstClash:MM-dd}");
                var (result, written, already) = await rt.WriteTimetableAsync(table.Classes, from, to, off);
                var there = (await rt.Schedule.ListRangeAsync("2026-10-01", "2026-12-01")).Where(b => b.Title != "Dentist").Select(b => $"{b.Date[5..]} {b.Start}-{b.End} {b.Title}{(b.Place is { } p ? " @" + p : "")}").Order().ToList();
                Console.WriteLine("      " + string.Join("; ", there));
                var classes = (await rt.Schedule.ListRangeAsync("2026-10-01", "2026-12-01")).Count(b => b.Category == ScheduleCategory.Class);
                Console.WriteLine($"      {classes} are kept as classes");
                var again = await rt.WriteTimetableAsync(table.Classes, from, to, off);
                return table.Problem == "" && !cut && counts is [{ Times: 4, Already: 1, Clashes: 1, ClashTitle: "Dentist" }, { Times: 2, Already: 0, Clashes: 0 }] && result.Ok && written == 5 && classes == 5 && already == 1
                    && there.Count == 6 && there.Contains("10-19 09:00-10:00 ABC123 Databases @DK1") && there.Contains("10-14 10:00-11:00 CMT221 Networks") && !there.Any(t => t.StartsWith("10-26", StringComparison.Ordinal))
                    && again.Written == 0 && again.Result.Ok && rt.Gate.Pending().Count == 0;
            });
            await Check("timetable: taken back as a whole, every class it wrote is gone and what was there before stays; it can be written again (design 48, 4-2 R5 with 4-3)", async () =>
            {
                async Task<List<string>> There() => (await rt.Schedule.ListRangeAsync("2026-10-01", "2026-12-01")).Select(b => $"{b.Date[5..]} {b.Start} {b.Title}").Order().ToList();
                var before = await There();
                var group = rt.Gate.Confirmed(1).Single();
                var preview = rt.Gate.PreviewUndo(group.Id);
                var undone = rt.Gate.Undo(group.Id);
                var left = await There();
                Console.WriteLine($"      {before.Count} entries, {preview.Undoes} of the group, undone {undone.Undone}; left: {string.Join("; ", left)}");
                var table = await rt.ReadTimetableAsync(TinyPng);
                var (result, written, already) = await rt.WriteTimetableAsync(table!.Classes, new DateTime(2026, 10, 5), new DateTime(2026, 11, 8), [(new DateTime(2026, 10, 26), new DateTime(2026, 11, 1))]);
                return before.Count == 7 && preview is { CanUndo: true, Undoes: 5, ChangedLater.Count: 0 } && undone is { Ok: true, Undone: 5, Left: 0 } && left.SequenceEqual(["10-05 09:00 ABC123 Databases", "10-12 09:30 Dentist"])
                    && result.Ok && written == 5 && already == 1 && (await There()).SequenceEqual(before);
            });
            await Check("timetable: no built-in reader here is said, not guessed around", async () =>
            {
                rt.Ocr = null;
                return await rt.ReadTimetableAsync(TinyPng) is null;
            });
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
