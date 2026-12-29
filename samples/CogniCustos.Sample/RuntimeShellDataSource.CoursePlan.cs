using System.IO;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 48, 4-1 through the data source the window uses: the file is read once, the student's answers and the button work on that reading.</summary>
public sealed partial class RuntimeShellDataSource
{
    private CoursePlanText? _planText;
    private IReadOnlyList<PlanEntry> _planEntries = [];

    public Task<CoursePlanRead?> ReadCoursePlanAsync(string path, int? year, DateTime? weekOne, IProgress<(int Done, int Total)>? progress, CancellationToken ct) =>
        // the pages are read and drawn away from the window's thread
        Task.Run<CoursePlanRead?>(async () =>
        {
            // an answer goes on with the reading that asked; the menu item reads the file afresh
            if ((year is null && weekOne is null) || _planText is not { } text || !string.Equals(text.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                if (await _rt.ReadCoursePlanAsync(path, progress, ct).ConfigureAwait(false) is not { } read) return new CoursePlanRead([], Failure: "CoursePlan.CannotOpen");
                _planText = text = read;
            }

            var list = await _rt.ListCoursePlanAsync(text, DateTime.Today, year, weekOne, progress, ct).ConfigureAwait(false);
            var plan = list.Plan;
            if (plan.NeedsYear) return new CoursePlanRead([], "year", plan.YearGuess, text.Pages, text.Read, text.Unread);
            if (plan.NeedsWeekOne) return new CoursePlanRead([], "week", 0, text.Pages, text.Read, text.Unread);
            _planEntries = list.Entries;
            return new CoursePlanRead(list.Entries.Select(LineOf).ToList(), null, 0, text.Pages, text.Read, text.Unread, plan.Cut, list.Model is null || list.ModelLeftOut,
                plan.Rows.Any(r => r.ByWeek) ? weekOne : null);
        }, ct);

    private static CoursePlanLine LineOf(PlanEntry e) => new(e.Id, e.Group switch { PlanGroup.Due => "due", PlanGroup.Holiday => "holiday", _ => "weekly" }, e.Row.Kind, e.Date,
        e.Row.Start.Length == 0 ? string.Empty : e.Row.End.Length == 0 || e.IsTask ? e.Row.Start : e.Row.Start + "–" + e.Row.End, e.Title, e.Row.Page, e.Ticked, e.Already, e.Was?.Day);

    public (int Entries, int Tasks, string? Failure) WriteCoursePlan(string path, IReadOnlyList<(int Id, string Title, DateTime Day)> lines)
    {
        var chosen = lines.Select(l => (Entry: _planEntries.FirstOrDefault(e => e.Id == l.Id), l.Title, l.Day)).Where(c => c.Entry is not null).Select(c => (c.Entry!, c.Title, c.Day)).ToList();
        if (chosen.Count != lines.Count || _planText?.Path is not { } read || !string.Equals(read, path, StringComparison.OrdinalIgnoreCase)) return (0, 0, "CoursePlan.WriteFailed");
        var result = _rt.WriteCoursePlan(Path.GetFileName(path), chosen);
        if (!result.Ok)
        {
            Note("course plan", result.Content);
            return (0, 0, "CoursePlan.WriteFailed");
        }

        return (chosen.Count(c => !c.Item1.IsTask), chosen.Count(c => c.Item1.IsTask), null);
    }
}
