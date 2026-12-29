using CogniCustos.Contracts;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 22a, G7.1 and 8.4: the text reader that ships with the program, so pictures are read on any computer without Ollama.
/// PP-OCRv3 mobile (detection and recognition, Apache-2.0) on ONNX Runtime (MIT), CPU only. The picture is drawn on a fixed
/// 960×960 white canvas (one input shape: the 12-10 timing showed a new shape costs a second, and the canvas keeps the spaces in a
/// timetable), the text boxes are found in the detection map, each box is read at one of a few fixed widths, and the boxes are put
/// back into rows by their position (a timetable's cells, a chat's lines). Nothing is kept: the bytes are read and dropped.
/// </summary>
public sealed class OnnxOcrReader : IVisionModel, IPlacedTextReader, IDisposable
{
    public const string ModelName = "PP-OCRv3";
    public const string DetFile = "ch_PP-OCRv3_det_infer.onnx";
    public const string RecFile = "ch_PP-OCRv3_rec_infer.onnx";

    private const int Canvas = 960;
    private const int LineHeight = 48;
    private const float MapThreshold = 0.3f;
    private const float BoxThreshold = 0.5f;

    /// <summary>A box this small (on the canvas) with a mean from 0.3 is tried as well, and kept only when it reads as one digit for certain: a room's last digit alone on its line.</summary>
    private const float FaintSize = 14;
    private const float FaintThreshold = 0.3f;
    private const float FaintScore = 0.9f;
    private const float Unclip = 1.6f;
    private const float TextScore = 0.5f;

    private readonly string _det;
    private readonly string _rec;
    private readonly object _load = new();
    private InferenceSession? _detSession;
    private InferenceSession? _recSession;
    private string[]? _characters;

    public OnnxOcrReader(string folder)
    {
        Folder = folder;
        _det = Path.Combine(folder, DetFile);
        _rec = Path.Combine(folder, RecFile);
    }

    /// <summary>The first folder that holds both model files: COGNICUSTOS_OCR_DIR, then each of <paramref name="folders"/>.</summary>
    public static OnnxOcrReader? Find(params string[] folders)
    {
        var all = new List<string>();
        if (Environment.GetEnvironmentVariable("COGNICUSTOS_OCR_DIR") is { Length: > 0 } env) all.Add(env);
        all.AddRange(folders);
        return all.Where(f => File.Exists(Path.Combine(f, DetFile)) && File.Exists(Path.Combine(f, RecFile)))
            .Select(f => new OnnxOcrReader(f)).FirstOrDefault();
    }

    public string Folder { get; }

    public string Id => "builtin:ocr";

    public string ActiveModel => ModelName;

    public bool IsAvailable => File.Exists(_det) && File.Exists(_rec);

    public VisionAvailability Probe() => IsAvailable ? VisionAvailability.Ready : VisionAvailability.NotInstalled;

    public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default) =>
        Task.Run(() => Read(png, ct), ct);

    public async Task<VisionReading> ReadAsync(string prompt, byte[] png, int maxTokens, CancellationToken ct = default) =>
        new(await DescribeAsync(prompt, png, ct).ConfigureAwait(false), false);

    private void Load()
    {
        lock (_load)
        {
            if (_detSession is not null) return;
            var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
            _detSession = new InferenceSession(_det, options);
            _recSession = new InferenceSession(_rec, options);
            // the recognition model carries its character list (one per line); index 0 is the CTC blank, a space comes last
            var list = _recSession.ModelMetadata.CustomMetadataMap.TryGetValue("character", out var chars)
                ? chars.Split('\n').Select(c => c.TrimEnd('\r')).ToList()
                : throw new InvalidOperationException("the recognition model has no character list");
            _characters = ["", .. list, " "];
        }
    }

    /// <summary>One picture to text: rows top to bottom, the boxes of a row left to right.</summary>
    public string Read(byte[] picture, CancellationToken ct = default) => string.Join("\n", Rows(Boxes(picture, false, out _, ct)).Select(Tidy));

    /// <summary>Design 48, 4-2 R1: the same reading with the place of each block, in points of the picture.</summary>
    public Task<IReadOnlyList<PlacedWords>> ReadPlacedAsync(byte[] picture, CancellationToken ct = default, IProgress<(int Done, int Total)>? progress = null) => Task.Run<IReadOnlyList<PlacedWords>>(() =>
    {
        // a line of a photo askew: its own length and height about its middle, not the box around the slope, so that it stays in its row
        var words = Boxes(picture, true, out var scale, ct, progress).Select(b => (b.Text, b.Box, Wide: (Upright(b.Box) ? b.Box.Width : b.Box.Height) / 2, High: (Upright(b.Box) ? b.Box.Height : b.Box.Width) / 2))
            .Select(b => new PlacedWords(b.Text, (b.Box.X - b.Wide) / scale, (b.Box.Y - b.High) / scale, (b.Box.X + b.Wide) / scale, (b.Box.Y + b.High) / scale)).ToList();
        using var original = SKBitmap.Decode(picture);
        return original is null ? words : CellEdges.Around(original, words);
    }, ct);

    private static bool Upright(Line line) => Math.Abs(Math.Cos(line.Angle)) >= 0.7;

    /// <summary>
    /// The blocks of text with their boxes on the canvas; <paramref name="scale"/>: the canvas's points in one of the picture's. <paramref name="faint"/>:
    /// with the digits at the edge of what is seen as text; only where each block keeps its place, since in a row of text the number of a table's row
    /// slipped into the title ("ABC205 3 Software Engineering").
    /// </summary>
    private List<(Line Box, string Text)> Boxes(byte[] picture, bool faint, out float scale, CancellationToken ct, IProgress<(int Done, int Total)>? progress = null)
    {
        Load();
        using var original = SKBitmap.Decode(picture) ?? throw new InvalidOperationException("the picture could not be opened");
        using var image = SKImage.FromBitmap(original);
        var read = new List<(Line Box, string Text)>();
        var parts = PartsOf(original.Width, original.Height, faint);
        scale = parts[0].Scale;   // one for all pieces of a long picture
        // the lines of every piece are found first, so that who watches sees one total from the start
        var found = new List<(Part Part, List<Line> Boxes)>();
        foreach (var part in parts)
        {
            ct.ThrowIfCancellationRequested();
            using var canvas = OnCanvas(image, part);
            found.Add((part, Detect(canvas).Where(b => part.Holds((int)b.X, (int)b.Y) && (faint || !b.Faint)).ToList()));
        }

        var (done, all) = (0, found.Sum(f => f.Boxes.Count));
        foreach (var (part, boxes) in found)
        {
            // someone watches: a few lines at a time, so that the number moves and stopping takes effect soon
            foreach (var (width, list) in boxes.GroupBy(WidthFor).SelectMany(g => g.Chunk(progress is null ? int.MaxValue : 12).Select(c => (g.Key, c.ToList()))))
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report((done, all));
                done += list.Count;
                var texts = Recognize(image, part, list, width);
                for (var i = 0; i < list.Count; i++)
                    if (texts[i] is { } t && t.Text.Trim().Length > 0 && t.Score >= TextScore && (!list[i].Faint || OneDigit(t.Text, t.Score)))
                        read.Add((list[i] with { X = list[i].X + part.ShiftX, Y = list[i].Y + part.ShiftY }, t.Text.Trim()));
            }
        }

        return read;
    }

    /// <summary>One line of text on the canvas: its middle, its length and height along its own direction, how far that is turned (radians, clockwise), and whether it is small and faint.</summary>
    internal readonly record struct Line(float X, float Y, float Width, float Height, float Angle, bool Faint = false);

    /// <summary>
    /// One piece of the picture for one 960×960 canvas: where it begins in the picture, the scale, where its canvas stands in the whole
    /// picture at that scale, and the stretch whose lines are taken from it (a line in the overlap of two pieces is read once).
    /// </summary>
    internal sealed record Part(int X, int Y, int Width, int Height, float Scale, int ShiftX, int ShiftY, int FromX, int ToX, int FromY, int ToY)
    {
        public bool Holds(int midX, int midY) => midX + ShiftX >= FromX && midX + ShiftX < ToX && midY + ShiftY >= FromY && midY + ShiftY < ToY;
    }

    /// <summary>What two pieces of a long picture share, on the canvas: more than two lines of large text, so no line is cut in both.</summary>
    private const int Overlap = 120;

    /// <summary>
    /// 12-24, realistic pictures: a long screenshot (an article, a chat put together from several screens) was scaled to fit the canvas like any other,
    /// and its text was a few pixels high. From 2.5 times as long as wide it is read in pieces at the scale its short side needs; anything else in one.
    /// </summary>
    /// <param name="fine">
    /// Design 48, 4-2: a week's timetable is small print over a whole page. Fitted to one canvas a page of 1650 points lost a tenth of its cells and read
    /// "8.00 am" as "8.0 am"; so a picture over 1200 points is read in up to two by two pieces, near its own size.
    /// </param>
    internal static List<Part> PartsOf(int width, int height, bool fine = false)
    {
        var (narrow, longer) = (Math.Min(width, height), Math.Max(width, height));
        if (fine && longer > 1.25 * Canvas && longer < 2.5 * narrow)
        {
            // the pieces share at least a quarter of a canvas, more than a cell is wide: a line across the seam is whole in the one that holds its middle
            var near = Math.Min(1f, (2f * Canvas - Canvas / 4f) / longer);
            var (columns, lines) = (Cuts(width, near), Cuts(height, near));
            return [.. lines.SelectMany(l => columns.Select(c => new Part((int)(c.At / near), (int)(l.At / near), Math.Min(width - (int)(c.At / near), (int)Math.Ceiling(Canvas / near)),
                Math.Min(height - (int)(l.At / near), (int)Math.Ceiling(Canvas / near)), near, c.At, l.At, c.From, c.To, l.From, l.To)))];
        }

        if (longer < 2.5 * narrow || longer <= Canvas)
            return [new Part(0, 0, width, height, Math.Min(1f, Math.Min((float)Canvas / width, (float)Canvas / height)), 0, 0, int.MinValue, int.MaxValue, int.MinValue, int.MaxValue)];
        var scale = Math.Min(1f, (float)Canvas / narrow);
        var total = (int)Math.Ceiling(longer * scale);
        var parts = new List<Part>();
        for (var at = 0; ; at += Canvas - Overlap)
        {
            var last = at + Canvas >= total;
            var (from, to) = (at == 0 ? int.MinValue : at + Overlap / 2, last ? int.MaxValue : at + Canvas - Overlap / 2);
            var begin = (int)(at / scale);
            var length = Math.Min(longer - begin, (int)Math.Ceiling(Canvas / scale));
            parts.Add(height > width
                ? new Part(0, begin, width, length, scale, 0, at, int.MinValue, int.MaxValue, from, to)
                : new Part(begin, 0, length, height, scale, at, 0, from, to, int.MinValue, int.MaxValue));
            if (last) return parts;
        }
    }

    /// <summary>One side in one or two stretches of a canvas: where each begins, and the part whose lines are taken from it (they meet in the middle of what they share).</summary>
    private static List<(int At, int From, int To)> Cuts(int side, float scale)
    {
        var total = (int)Math.Ceiling(side * scale);
        if (total <= Canvas) return [(0, int.MinValue, int.MaxValue)];
        var second = total - Canvas;
        var seam = (second + Canvas) / 2;
        return [(0, int.MinValue, seam), (second, seam, int.MaxValue)];
    }

    /// <summary>A piece of the picture scaled down to fit (never up) on a white 960×960 canvas, top left.</summary>
    private static SKBitmap OnCanvas(SKImage image, Part part)
    {
        var w = Math.Clamp((int)Math.Round(part.Width * part.Scale), 1, Canvas);
        var h = Math.Clamp((int)Math.Round(part.Height * part.Scale), 1, Canvas);
        var canvas = new SKBitmap(new SKImageInfo(Canvas, Canvas, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var draw = new SKCanvas(canvas);
        draw.Clear(SKColors.White);
        draw.DrawImage(image, new SKRect(part.X, part.Y, part.X + part.Width, part.Y + part.Height), new SKRect(0, 0, w, h),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        draw.Flush();
        return canvas;
    }

    private static readonly float[] Mean = [0.485f, 0.456f, 0.406f];
    private static readonly float[] Std = [0.229f, 0.224f, 0.225f];

    /// <summary>
    /// The lines of text on the canvas: the detection map above 0.3, one box per connected region, kept when its mean is 0.5 or more, widened as
    /// PP-OCR does. 12-24, realistic pictures: a line of a photo taken a few degrees askew has a box of its own turn. An upright box around it is
    /// mostly paper (its mean falls under 0.5, and the line was lost) and holds parts of the lines above and below.
    /// </summary>
    private List<Line> Detect(SKBitmap canvas)
    {
        var input = new DenseTensor<float>([1, 3, Canvas, Canvas]);
        var pixels = canvas.Pixels;
        for (var y = 0; y < Canvas; y++)
        for (var x = 0; x < Canvas; x++)
        {
            var p = pixels[y * Canvas + x];
            // the models were trained on BGR pictures
            input[0, 0, y, x] = (p.Blue / 255f - Mean[0]) / Std[0];
            input[0, 1, y, x] = (p.Green / 255f - Mean[1]) / Std[1];
            input[0, 2, y, x] = (p.Red / 255f - Mean[2]) / Std[2];
        }

        var name = _detSession!.InputMetadata.Keys.First();
        using var output = _detSession.Run([NamedOnnxValue.CreateFromTensor(name, input)]);
        var map = output.First().AsTensor<float>();
        var h = map.Dimensions[2];
        var w = map.Dimensions[3];
        var prob = new float[h * w];
        var on = new bool[h * w];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            prob[y * w + x] = map[0, 0, y, x];
            if (map[0, 0, y, x] > MapThreshold)
            {
                // a 2×2 dilation, as PP-OCR's use_dilation
                on[y * w + x] = true;
                if (x + 1 < w) on[y * w + x + 1] = true;
                if (y + 1 < h) on[(y + 1) * w + x] = true;
                if (x + 1 < w && y + 1 < h) on[(y + 1) * w + x + 1] = true;
            }
        }

        var seen = new bool[h * w];
        var regions = new List<(Line Tight, SKRectI Box)>();
        var stack = new Stack<int>();
        var (left, right) = (new int[h], new int[h]);
        for (var start = 0; start < on.Length; start++)
        {
            if (!on[start] || seen[start]) continue;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            Array.Fill(left, int.MaxValue);
            Array.Fill(right, -1);
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                int x = i % w, y = i / w;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                left[y] = Math.Min(left[y], x); right[y] = Math.Max(right[y], x);
                foreach (var n in (ReadOnlySpan<int>)[x > 0 ? i - 1 : -1, x + 1 < w ? i + 1 : -1, y > 0 ? i - w : -1, y + 1 < h ? i + w : -1])
                    if (n >= 0 && on[n] && !seen[n])
                    {
                        seen[n] = true;
                        stack.Push(n);
                    }
            }

            var bw = x1 - x0 + 1;
            var bh = y1 - y0 + 1;
            if (Math.Min(bw, bh) < 3) continue;
            var edge = new List<SKPoint>();
            for (var y = y0; y <= y1; y++)
                if (right[y] >= 0) edge.AddRange([new(left[y], y), new(right[y] + 1, y), new(left[y], y + 1), new(right[y] + 1, y + 1)]);
            regions.Add((Tightest(edge), new SKRectI(x0, y0, x1 + 1, y1 + 1)));
        }

        // a short word does not say how it is turned: it takes the turn the long lines of the picture have
        var turns = regions.Select(r => r.Tight).Where(t => t.Width >= 4 * t.Height).OrderBy(t => t.Angle).ToList();
        var common = turns.Count == 0 ? 0 : turns[turns.Count / 2].Angle;
        var boxes = new List<Line>();
        foreach (var (tight, box) in regions)
        {
            var turn = tight.Width >= 4 * tight.Height ? tight.Angle : common;
            var (midX, midY) = MiddleOf(box);
            var upright = new Line(midX, midY, box.Width, box.Height, 0);
            // a turn too small to matter over the length of the line leaves everything as it was for a screenshot
            var line = Math.Abs(turn) < 0.01 || box.Width * Math.Abs(Math.Sin(turn)) < 0.3 * tight.Height
                ? upright
                : tight.Width >= 4 * tight.Height ? tight : Turned(box, tight, turn);
            var mean = MeanIn(prob, w, h, line);
            var faint = mean < BoxThreshold;
            if (faint && (mean < FaintThreshold || Math.Max(line.Width, line.Height) >= FaintSize)) continue;
            // the unclip of DB: grow by area × ratio ÷ perimeter on every side
            var d = MathF.Round(line.Width * line.Height * Unclip / (2f * (line.Width + line.Height)));
            var grown = line with { Width = line.Width + 2 * d, Height = line.Height + 2 * d, Faint = faint };
            if (line.Angle == 0)
            {
                var (l, t, r, b) = (Math.Max(0, line.X - grown.Width / 2), Math.Max(0, line.Y - grown.Height / 2), Math.Min(w, line.X + grown.Width / 2), Math.Min(h, line.Y + grown.Height / 2));
                grown = new Line((l + r) / 2, (t + b) / 2, r - l, b - t, 0, faint);
            }

            if (Math.Min(grown.Width, grown.Height) < 5) continue;
            boxes.Add(grown);
        }

        return boxes;
    }

    /// <summary>What a faint small box must read as: an icon or a speck gives other signs, or a digit with a low score (a padlock: "8", 0.58).</summary>
    private static bool OneDigit(string text, float score) => score >= FaintScore && text.Trim() is [>= '0' and <= '9'];

    /// <summary>A short region at a turn it does not show itself: the box that holds it at that turn, no larger than its own area allows.</summary>
    private static Line Turned(SKRectI box, Line tight, float turn)
    {
        var (c, s) = (MathF.Abs(MathF.Cos(turn)), MathF.Abs(MathF.Sin(turn)));
        // an upright box of a rectangle w × h at this turn is (w·c + h·s) × (w·s + h·c)
        var det = c * c - s * s;
        if (det < 0.2f) return tight;
        var (w, h) = ((box.Width * c - box.Height * s) / det, (box.Height * c - box.Width * s) / det);
        var (x, y) = MiddleOf(box);
        return w < 3 || h < 3 ? tight : new Line(x, y, w, h, turn);
    }

    /// <summary>
    /// The exact middle. <see cref="SKRectI.MidX"/> is a whole number: a box of an odd width stood half a point to the left, and a digit alone on
    /// its line ("1" of 信息楼301, wrapped in a phone's timetable) fell under <see cref="BoxThreshold"/> and was lost (12-24).
    /// </summary>
    internal static (float X, float Y) MiddleOf(SKRectI box) => ((box.Left + box.Right) / 2f, (box.Top + box.Bottom) / 2f);

    private static double MeanIn(float[] prob, int w, int h, Line line)
    {
        var (c, s) = (MathF.Cos(line.Angle), MathF.Sin(line.Angle));
        var (rx, ry) = ((line.Width * MathF.Abs(c) + line.Height * MathF.Abs(s)) / 2, (line.Width * MathF.Abs(s) + line.Height * MathF.Abs(c)) / 2);
        double sum = 0;
        var n = 0;
        for (var y = Math.Max(0, (int)(line.Y - ry)); y < Math.Min(h, line.Y + ry); y++)
        for (var x = Math.Max(0, (int)(line.X - rx)); x < Math.Min(w, line.X + rx); x++)
        {
            var (dx, dy) = (x + 0.5f - line.X, y + 0.5f - line.Y);
            if (MathF.Abs(dx * c + dy * s) > line.Width / 2 || MathF.Abs(-dx * s + dy * c) > line.Height / 2) continue;
            sum += prob[y * w + x];
            n++;
        }

        return n == 0 ? 0 : sum / n;
    }

    /// <summary>The smallest rectangle around the points, at any turn: along one side of their convex hull. Its length is the side nearer to level (text runs level, more or less).</summary>
    internal static Line Tightest(List<SKPoint> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        static float Cross(SKPoint o, SKPoint a, SKPoint b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<SKPoint>();
        foreach (var way in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
        {
            var begin = hull.Count;
            foreach (var p in way)
            {
                while (hull.Count >= begin + 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        var best = default(Line);
        var least = float.MaxValue;
        for (var i = 0; i < hull.Count; i++)
        {
            var (a, b) = (hull[i], hull[(i + 1) % hull.Count]);
            var turn = MathF.Atan2(b.Y - a.Y, b.X - a.X);
            // the same rectangle at a quarter turn: the one nearer to level
            while (turn > MathF.PI / 4) turn -= MathF.PI / 2;
            while (turn <= -MathF.PI / 4) turn += MathF.PI / 2;
            var (c, s) = (MathF.Cos(turn), MathF.Sin(turn));
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (var p in hull)
            {
                var (u, v) = (p.X * c + p.Y * s, -p.X * s + p.Y * c);
                (u0, u1, v0, v1) = (Math.Min(u0, u), Math.Max(u1, u), Math.Min(v0, v), Math.Max(v1, v));
            }

            var area = (u1 - u0) * (v1 - v0);
            if (area >= least) continue;
            least = area;
            var (mu, mv) = ((u0 + u1) / 2, (v0 + v1) / 2);
            best = new Line(mu * c - mv * s, mu * s + mv * c, u1 - u0, v1 - v0, turn);
        }

        return best;
    }

    /// <summary>The width a box is read at: its width at 48 high, rounded up to 320, 480, 640, 960 or 1280 (few shapes, one batch each).</summary>
    private static int WidthFor(Line box)
    {
        var at48 = (int)Math.Ceiling(LineHeight * (double)box.Width / Math.Max(1, box.Height));
        foreach (var width in (ReadOnlySpan<int>)[320, 480, 640, 960, 1280])
            if (at48 <= width) return width;
        return 1600;
    }

    /// <summary>
    /// The text of each line. 12-24: a line is cut out of the picture itself, not out of the canvas it was found on, so small text keeps the detail
    /// the picture has, and at its own turn.
    /// </summary>
    private (string Text, float Score)?[] Recognize(SKImage image, Part part, List<Line> boxes, int width)
    {
        var input = new DenseTensor<float>([boxes.Count, 3, LineHeight, width]);
        for (var b = 0; b < boxes.Count; b++)
        {
            var box = boxes[b];
            var at48 = Math.Min(width, (int)Math.Ceiling(LineHeight * (double)box.Width / Math.Max(1, box.Height)));
            using var line = new SKBitmap(new SKImageInfo(at48, LineHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var draw = new SKCanvas(line))
            {
                draw.Clear(SKColors.White);
                draw.Scale(at48 / box.Width, LineHeight / box.Height);
                draw.Translate(box.Width / 2, box.Height / 2);
                draw.RotateRadians(-box.Angle);
                draw.Translate(-box.X, -box.Y);
                draw.Scale(part.Scale);
                draw.Translate(-part.X, -part.Y);
                draw.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                draw.Flush();
            }

            var pixels = line.Pixels;
            for (var y = 0; y < LineHeight; y++)
            for (var x = 0; x < at48; x++)
            {
                var p = pixels[y * at48 + x];
                input[b, 0, y, x] = p.Blue / 127.5f - 1f;
                input[b, 1, y, x] = p.Green / 127.5f - 1f;
                input[b, 2, y, x] = p.Red / 127.5f - 1f;
            }
            // the rest of the width stays 0, as PP-OCR pads
        }

        var name = _recSession!.InputMetadata.Keys.First();
        using var output = _recSession.Run([NamedOnnxValue.CreateFromTensor(name, input)]);
        var probs = output.First().AsTensor<float>();
        var steps = probs.Dimensions[1];
        var classes = probs.Dimensions[2];
        var result = new (string Text, float Score)?[boxes.Count];
        for (var b = 0; b < boxes.Count; b++)
        {
            var text = new StringBuilder();
            var scores = new List<float>();
            var last = -1;
            for (var t = 0; t < steps; t++)
            {
                var best = 0;
                var bestP = float.MinValue;
                for (var c = 0; c < classes; c++)
                    if (probs[b, t, c] > bestP) (best, bestP) = (c, probs[b, t, c]);
                // CTC: a repeat of the step before and the blank (0) are not characters
                if (best != 0 && best != last && best < _characters!.Length)
                {
                    text.Append(_characters[best]);
                    scores.Add(bestP);
                }

                last = best;
            }

            result[b] = scores.Count == 0 ? null : (text.ToString(), scores.Average());
        }

        return result;
    }

    /// <summary>Boxes whose vertical middles are within half a line of each other make a row, read left to right; on a photo taken askew, along its turn.</summary>
    private static IEnumerable<string> Rows(List<(Line Box, string Text)> read)
    {
        if (read.Count == 0) return [];
        var turns = read.Select(r => r.Box.Angle).Order().ToList();
        var turn = turns[turns.Count / 2];
        var (c, s) = (MathF.Cos(turn), MathF.Sin(turn));
        var rows = new List<List<(float X, float Y, float Height, string Text)>>();
        foreach (var item in read.Select(r => (X: r.Box.X * c + r.Box.Y * s - r.Box.Width / 2, Y: -r.Box.X * s + r.Box.Y * c, r.Box.Height, r.Text)).OrderBy(r => r.Y).ThenBy(r => r.X))
        {
            var row = rows.LastOrDefault();
            if (row is not null && Math.Abs(item.Y - row.Average(r => r.Y)) < Math.Max(item.Height, row.Max(r => r.Height)) * 0.5)
                row.Add(item);
            else rows.Add([item]);
        }

        return rows.Select(r => string.Join(" ", r.OrderBy(x => x.X).Select(x => x.Text)));
    }

    /// <summary>8.4: a space the reader dropped between a lower-case letter and a number ("Room108", "Mon14"), or between a number and a word ("14Dec"); a course code ("ABC123") is not split.</summary>
    internal static string Tidy(string line) =>
        Regex.Replace(Regex.Replace(line, @"(?<=[a-z])(?=\d)", " "), @"(?<=\d)(?=[A-Z][a-z]{2,})", " ");

    public void Dispose()
    {
        _detSession?.Dispose();
        _recSession?.Dispose();
    }
}
