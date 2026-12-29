using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The demo document the sandbox opens. It draws its pages (no PDF library, no file on
/// disk) so the reader can be built, screenshotted and regression-tested on its own; the
/// runnable sample swaps in the real thing through the same <see cref="IReaderService"/>.
/// </summary>
public sealed class DemoReaderService : IReaderService
{
    private const int PageWidth = 900;
    private const int PageHeight = 1273;

    private static readonly uint[] PageAccents =
    [
        0xFF4B6B63, 0xFF5B4B6B, 0xFF6B5B4B, 0xFF4B5B6B, 0xFF695B5B, 0xFF4B6B5B, 0xFF5B6B4B, 0xFF5B4B5B,
    ];

    private readonly Func<string, (string TitleKey, int Pages)?>? _known;
    private string? _titleKey;
    private int _pages = DefaultPages;

    /// <summary>Pages of the drawn document when the path is not one the demo knows.</summary>
    public const int DefaultPages = 8;

    /// <param name="known">
    /// Optional: the demo's own study documents, so "continue" on one of them opens it under
    /// its name and page count. Any other path opens the default drawn document.
    /// </param>
    public DemoReaderService(Func<string, (string TitleKey, int Pages)?>? known = null) => _known = known;

    /// <summary>Design 14: which result form an action id has (set by the demo data source); null: unknown id.</summary>
    public Func<string, string?>? FormOf { get; set; }

    /// <summary>Tests (review B3/B7, 12-07): a slower or failing whole-file pass; null: the demo outline at once.</summary>
    /// <summary>Tests (design 33, N2): the result of a quick action by its id; null answers as usual.</summary>
    public Func<string, ReaderActionResult?>? ActionOverride { get; set; }

    public Func<CancellationToken, Task<ReaderOutline>>? OutlineOverride { get; set; }

    /// <summary>Tests (review B3): a slower answer; null: the demo answer at once.</summary>
    public Func<Task<string>>? AskOverride { get; set; }

    public string Title => Localizer.Get(_titleKey ?? "Demo.Reader.Title");

    public int PageCount => _pages;

    public string? Open(string path)
    {
        var hit = _known?.Invoke(path);
        _titleKey = hit?.TitleKey;
        _pages = hit?.Pages ?? DefaultPages;
        if (path == HintsPath)
            Hints =
            [
                new(1, "You must know how to trace push and pop on paper; this is likely to be tested.", true),
                new(4, "★ 四分位距的算法必须掌握，历年都考。", true),
                new(6, "Students lose marks on the wrap-around in every final, so practise it until you can draw it from memory.", false),
                new(7, "小测里每次都有一道类似的。", false),
            ];
        return null;
    }

    public ReaderPageImage Render(int page, int targetWidth)
    {
        var scale = Math.Max(0.25, (double)targetWidth / PageWidth);
        var w = (int)Math.Round(PageWidth * scale);
        var h = (int)Math.Round(PageHeight * scale);
        var pixels = new byte[w * h * 4];

        var accent = PageAccents[(Math.Max(1, page) - 1) % PageAccents.Length];
        Fill(pixels, w, h, 0xFFFFFFFF);

        // header band
        FillRect(pixels, w, h, Scaled(28, scale), Scaled(30, scale), Scaled(844, scale), Scaled(96, scale), accent);

        // a title bar and two subtitle bars
        FillRect(pixels, w, h, Scaled(60, scale), Scaled(170, scale), Scaled(620, scale), Scaled(26, scale), 0xFF3A3A44);
        FillRect(pixels, w, h, Scaled(60, scale), Scaled(212, scale), Scaled(430, scale), Scaled(16, scale), 0xFF8A8A96);
        FillRect(pixels, w, h, Scaled(60, scale), Scaled(240, scale), Scaled(360, scale), Scaled(16, scale), 0xFFB0B0BA);

        // body lines: deterministic widths so screenshots stay stable
        var seed = Math.Max(1, page) * 7919;
        var y = 320;
        for (var i = 0; i < 22 && y < 1180; i++)
        {
            seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF;
            var width = 240 + seed % 520;
            FillRect(pixels, w, h, Scaled(60, scale), Scaled(y, scale), Scaled(width, scale), Scaled(14, scale), 0xFFC9C9D2);
            y += i % 6 == 5 ? 46 : 30;
        }

        // page number block, bottom right
        FillRect(pixels, w, h, Scaled(760, scale), Scaled(1200, scale), Scaled(80, scale), Scaled(34, scale), accent);

        return new ReaderPageImage(pixels, w, h);
    }

    public string PageText(int page) => Localizer.Get("Demo.Reader.PageText");

    public string TextIn(int page, double x0, double y0, double x1, double y1) =>
        Localizer.Get("Demo.Reader.SelectionText");

    public Task<ReaderOutline> OutlineAsync(CancellationToken ct = default) => OutlineOverride is { } slow ? slow(ct) :
        Task.FromResult(new ReaderOutline(
            Localizer.Get("Demo.Reader.Summary"),
            [
                new ReaderSection(1, Localizer.Get("Demo.Reader.Section1")),
                new ReaderSection(2, Localizer.Get("Demo.Reader.Section2")),
                new ReaderSection(5, Localizer.Get("Demo.Reader.Section3")),
                new ReaderSection(7, Localizer.Get("Demo.Reader.Section4")),
            ]));

    public Task<string> AskAsync(int page, double x0, double y0, double x1, double y1,
        string question, CancellationToken ct = default) => AskOverride is { } slow ? slow() :
        Task.FromResult(Localizer.Get("Demo.Reader.Answer"));

    /// <summary>Design 27, R26: where the made-up source sentence is drawn; empty: its place is not known.</summary>
    public IReadOnlyList<PageArea> Places { get; set; } = [];

    public IReadOnlyList<PageArea> PlaceOf(int page, string quote) => Places;

    /// <summary>The drawn document whose pages say something about the exam, for its screenshots.</summary>
    public const string HintsPath = "demo-exam-hints.pdf";

    /// <summary>The same document has source sentences under an explanation.</summary>
    public Task<ReaderEvidenceResult?> EvidenceAsync(int page, double x0, double y0, double x1, double y1, IReadOnlyList<string> points,
        string modelId, bool cloud, TimeSpan limit, CancellationToken ct = default) => Task.FromResult(Hints.Count == 0 ? null : new ReaderEvidenceResult(
        points.Select((p, i) => new ReaderEvidencePoint(i + 1, p, ReaderEvidenceStates.Found, Localizer.Get(i == 0 ? "Demo.Practice.S1" : i == 1 ? "Demo.Practice.S2" : "Demo.Practice.S3"))).ToList(), ReaderEvidenceOutcomes.Checked, 0, false));

    /// <summary>Design 47, 3-2: the hints of the drawn document, by page; none unless they are set.</summary>
    public IReadOnlyList<ReaderExamHint> Hints { get; set; } = [];

    public Task<ReaderExamHints?> PageHintsAsync(int page, bool askModel, CancellationToken ct = default) =>
        Task.FromResult<ReaderExamHints?>(new ReaderExamHints(Hints.Where(h => h.Page == page).ToList()));

    public Task<ReaderExamHints?> FileHintsAsync(IProgress<int>? progress, CancellationToken ct = default) =>
        Task.FromResult<ReaderExamHints?>(new ReaderExamHints(Hints, _pages));

    /// <summary>Design 23, S10: a set answer (its note and translate button) instead of the plain one.</summary>
    public ReaderAnswer? AnswerOverride { get; set; }

    public async Task<ReaderAnswer> AskCheckedAsync(int page, double x0, double y0, double x1, double y1,
        string question, CancellationToken ct = default) =>
        AnswerOverride ?? new ReaderAnswer(await AskAsync(page, x0, y0, x1, y1, question, ct).ConfigureAwait(false));

    /// <summary>
    /// Design 14, 6.9: an unknown id is "missing"; a mind map is the demo outline built from ten keys (never multi-line
    /// text in a language file); any other action answers the demo explanation.
    /// </summary>
    public Task<ReaderActionResult> RunActionAsync(int page, double x0, double y0, double x1, double y1,
        string actionId, CancellationToken ct = default)
    {
        if (ActionOverride?.Invoke(actionId) is { } given) return Task.FromResult(given);
        var selection = Localizer.Get("Demo.Reader.SelectionText").Length;
        var form = FormOf is null
            ? (ReaderActionIds.IsBuiltIn(actionId) ? ReaderActionForms.Of(actionId) : null)
            : FormOf(actionId);
        if (form is null)
            return Task.FromResult(new ReaderActionResult(ReaderActionStatus.Missing, string.Empty, string.Empty, string.Empty, selection, selection));
        // design 33, step 7: the answer approach answers a made-up four-step flow
        var text = form == ReaderActionForms.Map ? DemoOutline()
            : form == ReaderActionForms.Flow ? string.Join("\n", Enumerable.Range(1, 4).Select(i => $"{i}. " + Localizer.Get($"Demo.Reader.Flow.Step{i}")))
            : Localizer.Get("Demo.Reader.Answer");
        return Task.FromResult(new ReaderActionResult(ReaderActionStatus.Ok, text, string.Empty, string.Empty, selection, selection));
    }

    /// <summary>"- topic", two spaces "- branch", four spaces "- leaf", from the demo keys.</summary>
    public static string DemoOutline()
    {
        string K(string key) => Localizer.Get("Demo.Reader.Map." + key);
        var lines = new List<string> { "- " + K("Root") };
        foreach (var branch in new[] { "A", "B", "C" })
        {
            lines.Add("  - " + K(branch));
            lines.Add("    - " + K(branch + "1"));
            lines.Add("    - " + K(branch + "2"));
        }

        return string.Join("\n", lines);
    }

    /// <summary>Design 33, 7.2: the tests swap the node card's answer (slow, empty, counted).</summary>
    public Func<ReaderNodeRequest, CancellationToken, Task<ReaderNodeResult?>>? NodeOverride { get; set; }

    /// <summary>Design 33, N1: two made-up points, the first one "found" (its sentence is the node itself).</summary>
    public Task<ReaderNodeResult?> NodePointsAsync(ReaderNodeRequest request, TimeSpan limit, CancellationToken ct = default)
    {
        if (NodeOverride is { } swap) return swap(request, ct);
        var node = request.Path.Split(" › ")[^1];
        return Task.FromResult<ReaderNodeResult?>(new ReaderNodeResult(ReaderNodeStatuses.Ok,
        [
            new ReaderNodePoint(string.Format(Localizer.Get("Demo.Reader.Node.Point1"), node), node, true),
            new ReaderNodePoint(Localizer.Get("Demo.Reader.Node.Point2"), string.Empty, false),
        ], string.Empty, false));
    }

    /// <summary>The demo's "model" condenses every explanation into the same short point.</summary>
    public Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default) =>
        Task.FromResult<string?>(Localizer.Get("Demo.Reader.KeyPoint"));

    public void Close()
    {
    }

    private static int Scaled(int value, double scale) => (int)Math.Round(value * scale);

    private static void Fill(byte[] pixels, int w, int h, uint argb)
    {
        var b = (byte)argb;
        var g = (byte)(argb >> 8);
        var r = (byte)(argb >> 16);
        for (var i = 0; i < w * h; i++)
        {
            var o = i * 4;
            pixels[o] = b;
            pixels[o + 1] = g;
            pixels[o + 2] = r;
            pixels[o + 3] = 0xFF;
        }
    }

    private static void FillRect(byte[] pixels, int w, int h, int x, int y, int rw, int rh, uint argb)
    {
        if (rw <= 0 || rh <= 0) return;
        var b = (byte)argb;
        var g = (byte)(argb >> 8);
        var r = (byte)(argb >> 16);

        for (var row = y; row < y + rh && row < h; row++)
        {
            if (row < 0) continue;
            for (var col = x; col < x + rw && col < w; col++)
            {
                if (col < 0) continue;
                var o = (row * w + col) * 4;
                pixels[o] = b;
                pixels[o + 1] = g;
                pixels[o + 2] = r;
                pixels[o + 3] = 0xFF;
            }
        }
    }
}
