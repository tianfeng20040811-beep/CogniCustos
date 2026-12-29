namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 48, 4-1: one line of the list under 「把这份计划写进日历」.</summary>
/// <param name="Group">"due" (to hand in, examined), "holiday" or "weekly".</param>
/// <param name="Kind">"exam", "deadline", "holiday", "class" or "other".</param>
/// <param name="Time">"09:00–11:00", "09:00" or empty (all day).</param>
/// <param name="Already">The calendar or the task list has it on that day.</param>
/// <param name="Was">The day the thing of this name stands on now: the line moves it, and adds none.</param>
public sealed record CoursePlanLine(int Id, string Group, string Kind, DateTime? Day, string Time, string Title, int Page, bool Ticked, bool Already, DateTime? Was);

/// <summary>What was read from a course plan, or what has to be answered first, or why nothing was read.</summary>
/// <param name="Ask">"year" or "week" when days cannot be given before the student says it; else null.</param>
/// <param name="YearGuess">The year offered with that question.</param>
/// <param name="Read">Pages read, of <paramref name="Pages"/>.</param>
/// <param name="Unread">Pages that are pictures and gave no words.</param>
/// <param name="Cut">There were more lines than are listed.</param>
/// <param name="ByProgram">The kinds are the program's own word list, for some lines at least.</param>
/// <param name="WeekOne">The first week the days were counted from, when they were.</param>
/// <param name="Failure">The language key of the sentence that says why: the file could not be opened, or nothing could be read.</param>
public sealed record CoursePlanRead(IReadOnlyList<CoursePlanLine> Lines, string? Ask = null, int YearGuess = 0, int Pages = 0, int Read = 0, int Unread = 0,
    bool Cut = false, bool ByProgram = false, DateTime? WeekOne = null, string? Failure = null);

public partial interface IShellDataSource
{
    /// <summary>
    /// Design 48, 4-1 (R1 to R6): the lines of the open course plan. <paramref name="year"/> and <paramref name="weekOne"/> are the student's answers to
    /// <see cref="CoursePlanRead.Ask"/>. Null when this source cannot do it.
    /// </summary>
    Task<CoursePlanRead?> ReadCoursePlanAsync(string path, int? year, DateTime? weekOne, IProgress<(int Done, int Total)>? progress, CancellationToken ct) =>
        Task.FromResult<CoursePlanRead?>(null);

    /// <summary>R7: writes these lines of the last reading, all or none; the number of calendar entries and of tasks written, or the language key of why not.</summary>
    (int Entries, int Tasks, string? Failure) WriteCoursePlan(string path, IReadOnlyList<(int Id, string Title, DateTime Day)> lines) => (0, 0, null);
}
