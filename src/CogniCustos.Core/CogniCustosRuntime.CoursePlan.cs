using System.Globalization;
using System.IO;
using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>A course plan as it was read: its lines, how many of its pages were read, and those of them that are pictures.</summary>
public sealed record CoursePlanText(string Path, IReadOnlyList<PlanLine> Lines, int Pages, int Read, int PicturePages, int Unread);

/// <summary>The list to tick, with what the plan leaves open and how the kinds came about (null: by the program's word list only).</summary>
public sealed record CoursePlanList(CoursePlan Plan, IReadOnlyList<PlanEntry> Entries, string? Model, bool ModelLeftOut);

/// <summary>Design 48, 4-1: a course plan opened in the reader is written into the calendar in one go. The program finds the days, a model on this computer says what a row is.</summary>
public sealed partial class CogniCustosRuntime
{
    public const string CoursePlanTag = "course-plan";

    /// <summary>R1: the lines of the first <see cref="CoursePlanReader.MaxPages"/> pages; a page that is a picture is read by the built-in reader. Null: the file cannot be opened.</summary>
    public async Task<CoursePlanText?> ReadCoursePlanAsync(string path, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var lines = new List<PlanLine>();
        var texts = new List<string>();
        int pages, read;
        var opened = DocumentOpener.TryOpen(path, Root, out _);
        if (opened is null) return null;
        using (var book = opened.Book)
        {
            pages = book.PageCount;
            read = Math.Min(pages, CoursePlanReader.MaxPages);
            for (var page = 1; page <= read; page++)
            {
                ct.ThrowIfCancellationRequested();
                var words = book.Words(page);
                texts.Add(words.Count == 0 ? string.Empty : "x");
                lines.AddRange(CoursePlanReader.Rows(page, words.Select(w => (w.Text, w.X0, w.Y0, w.X1, w.Y1)).ToList(),
                    book.Rules(page).Select(r => (r.Flat, r.At, r.From, r.To)).ToList()));
            }
        }

        var pictures = texts.Count(t => t.Length == 0);
        var unread = 0;
        if (pictures > 0)
        {
            var filled = await ImagePageText.FillAsync(path, Root, texts, (png, c) => ReadPagePictureAsync(png, c), progress, ct).ConfigureAwait(false);
            unread = pictures - filled.ImagePages.Count;
            foreach (var page in filled.ImagePages)
                lines.AddRange(ImagePageText.Unmarked(filled.Pages[page - 1]).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => new PlanLine(page, l)));
        }

        return new CoursePlanText(path, lines.OrderBy(l => l.Page).ToList(), pages, read, pictures, unread);
    }

    /// <summary>R2 to R6: the list for the student. <paramref name="year"/> and <paramref name="weekOne"/> are the answers to R4 and R5, when they were asked.</summary>
    public async Task<CoursePlanList> ListCoursePlanAsync(CoursePlanText text, DateTime today, int? year = null, DateTime? weekOne = null,
        IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        var plan = CoursePlanReader.Read(text.Lines, today, year, weekOne);
        // a question comes first: the model is asked once, when the days are known
        if (plan.NeedsYear || plan.NeedsWeekOne) return new CoursePlanList(plan, [], null, false);
        var (rows, model, left) = await KindsAsync(plan.Rows, text, progress, ct).ConfigureAwait(false);
        plan = plan with { Rows = rows };
        return new CoursePlanList(plan, CoursePlanEntries.Of(plan, today, await KnownAsync(plan, ct).ConfigureAwait(false)), model, left);
    }

    private async Task<(IReadOnlyList<PlanRow> Rows, string? Model, bool LeftOut)> KindsAsync(IReadOnlyList<PlanRow> rows, CoursePlanText text, IProgress<(int, int)>? progress, CancellationToken ct)
    {
        if (!ClassifyByModel || rows.Count == 0 || OnDevice.Reasoning(Models) is not IConstrainedModelProvider model) return (rows, null, false);
        // asked over six plans, the built-in 1.5B missed no exam, called topics such as "Transactions" exams, and took a minute a page: the word list alone is better and at once
        if (OnDevice.IsSmall(model)) return (rows, null, false);
        var chinese = text.Lines.Take(60).Sum(l => l.Text.Count(SearchTerms.IsCjk)) > 40;
        var made = new List<PlanRow>();
        var (left, answered) = (false, 0);
        foreach (var batch in rows.Chunk(CoursePlanAsk.Batch))
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report((made.Count, rows.Count));
            if (left) { made.AddRange(batch); continue; }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(CoursePlanLimit);
            try
            {
                var raw = await model.CompleteConstrainedAsync(CoursePlanAsk.System(chinese), CoursePlanAsk.User(batch), CoursePlanAsk.Output(batch.Length), limit.Token).ConfigureAwait(false);
                made.AddRange(CoursePlanAsk.Take(raw, batch, out var n));
                answered += n;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { made.AddRange(batch); left = true; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log?.Invoke("course plan: the model failed (" + ex.GetType().Name + ")");
                made.AddRange(batch);
                left = true;
            }
        }

        progress?.Report((rows.Count, rows.Count));
        return (made, answered > 0 ? model.Id : null, left || answered < rows.Count);
    }

    /// <summary>How long the model may take over twelve rows.</summary>
    public static TimeSpan CoursePlanLimit { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>R6, R8: what the calendar and the open tasks hold around the plan's days.</summary>
    private async Task<IReadOnlyList<PlanExisting>> KnownAsync(CoursePlan plan, CancellationToken ct)
    {
        var days = plan.Rows.Where(r => r.Date is not null).Select(r => r.Date!.Value).ToList();
        if (days.Count == 0) return [];
        // a version of the plan with other days may lie some weeks beside this one
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var made = new List<PlanExisting>();
        foreach (var b in await Schedule.ListRangeAsync(Iso(days.Min().AddDays(-60)), Iso(days.Max().AddDays(60)), ct).ConfigureAwait(false))
            if (DateTime.TryParseExact(b.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)) made.Add(new PlanExisting(false, b.Id, b.Title, on, b.Start ?? "", b.End ?? "", null, ""));
        foreach (var t in await Tasks.ListAsync(ct).ConfigureAwait(false))
            if (!t.Done && TaskDue.TryParse(t.Due, out var due, out var at))
                made.Add(new PlanExisting(true, t.Id, t.Title, due.ToDateTime(TimeOnly.MinValue), at?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "", "", null, t.Level));
        return made;
    }

    /// <summary>
    /// R7: the student pressed the button under the list: one proposal with a change for each ticked line, taken at once, all of it or nothing. The titles and
    /// the days are those of the list, changed by the student where they were.
    /// </summary>
    public ToolResult WriteCoursePlan(string file, IReadOnlyList<(PlanEntry Entry, string Title, DateTime Day)> chosen)
    {
        var lines = chosen.Where(c => c.Title.Trim().Length > 0).ToList();
        if (lines.Count == 0) return ToolResult.Fail(PromptLanguage.L("一条都没有勾。", "Nothing is ticked."));
        var proposal = Gate.ProposeSet(PromptLanguage.L($"教学计划：{lines.Count} 条", $"Course plan: {lines.Count} item{(lines.Count == 1 ? "" : "s")}", $"Pelan kursus: {lines.Count} item"),
            PromptLanguage.L($"来自「{file}」", $"From \"{file}\"", $"Daripada \"{file}\""), lines.Select(c => CoursePlanEntries.ChangeOf(c.Entry, c.Title.Trim(), c.Day)).ToList(), CoursePlanTag);
        var written = Gate.Approve(proposal.Id);
        // nothing half done is left waiting: the list is still open and can be pressed again
        if (!written.Ok) Gate.Reject(proposal.Id);
        return written;
    }
}
