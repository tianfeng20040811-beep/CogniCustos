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
public sealed class OnnxOcrReader : IVisionModel, IDisposable
{
    public const string ModelName = "PP-OCRv3";
    public const string DetFile = "ch_PP-OCRv3_det_infer.onnx";
    public const string RecFile = "ch_PP-OCRv3_rec_infer.onnx";

    private const int Canvas = 960;
    private const int LineHeight = 48;
    private const float MapThreshold = 0.3f;
    private const float BoxThreshold = 0.5f;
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
    public string Read(byte[] picture, CancellationToken ct = default)
    {
        Load();
        using var original = SKBitmap.Decode(picture) ?? throw new InvalidOperationException("the picture could not be opened");
        using var canvas = OnCanvas(original);
        ct.ThrowIfCancellationRequested();
        var boxes = Detect(canvas);
        ct.ThrowIfCancellationRequested();
        var read = new List<(SKRectI Box, string Text)>();
        foreach (var group in boxes.GroupBy(b => WidthFor(b)))
        {
            ct.ThrowIfCancellationRequested();
            var list = group.ToList();
            var texts = Recognize(canvas, list, group.Key);
            for (var i = 0; i < list.Count; i++)
                if (texts[i] is { } t && t.Text.Trim().Length > 0 && t.Score >= TextScore) read.Add((list[i], t.Text.Trim()));
        }

        return string.Join("\n", Rows(read).Select(Tidy));
    }

    /// <summary>The picture scaled down to fit (never up) on a white 960×960 canvas, top left.</summary>
    private static SKBitmap OnCanvas(SKBitmap original)
    {
        var scale = Math.Min(1f, Math.Min((float)Canvas / original.Width, (float)Canvas / original.Height));
        var w = Math.Max(1, (int)Math.Round(original.Width * scale));
        var h = Math.Max(1, (int)Math.Round(original.Height * scale));
        var canvas = new SKBitmap(new SKImageInfo(Canvas, Canvas, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var draw = new SKCanvas(canvas);
        draw.Clear(SKColors.White);
        using var image = SKImage.FromBitmap(original);
        draw.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        draw.Flush();
        return canvas;
    }

    private static readonly float[] Mean = [0.485f, 0.456f, 0.406f];
    private static readonly float[] Std = [0.229f, 0.224f, 0.225f];

    /// <summary>The text boxes of the canvas: the detection map above 0.3, one box per connected region, kept when its mean is 0.5 or more, widened as PP-OCR does.</summary>
    private List<SKRectI> Detect(SKBitmap canvas)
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
        var boxes = new List<SKRectI>();
        var stack = new Stack<int>();
        for (var start = 0; start < on.Length; start++)
        {
            if (!on[start] || seen[start]) continue;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                int x = i % w, y = i / w;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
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
            double sum = 0;
            for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
                sum += prob[y * w + x];
            if (sum / (bw * bh) < BoxThreshold) continue;
            // the unclip of DB: grow by area × ratio ÷ perimeter on every side
            var d = (int)Math.Round(bw * bh * Unclip / (2.0 * (bw + bh)));
            var box = new SKRectI(Math.Max(0, x0 - d), Math.Max(0, y0 - d), Math.Min(w, x1 + 1 + d), Math.Min(h, y1 + 1 + d));
            if (Math.Min(box.Width, box.Height) < 5) continue;
            boxes.Add(box);
        }

        return boxes;
    }

    /// <summary>The width a box is read at: its width at 48 high, rounded up to 320, 480, 640, 960 or 1280 (few shapes, one batch each).</summary>
    private static int WidthFor(SKRectI box)
    {
        var at48 = (int)Math.Ceiling(LineHeight * (double)box.Width / Math.Max(1, box.Height));
        foreach (var width in (ReadOnlySpan<int>)[320, 480, 640, 960, 1280])
            if (at48 <= width) return width;
        return 1600;
    }

    private (string Text, float Score)?[] Recognize(SKBitmap canvas, List<SKRectI> boxes, int width)
    {
        var input = new DenseTensor<float>([boxes.Count, 3, LineHeight, width]);
        for (var b = 0; b < boxes.Count; b++)
        {
            var box = boxes[b];
            var at48 = Math.Min(width, (int)Math.Ceiling(LineHeight * (double)box.Width / Math.Max(1, box.Height)));
            using var line = new SKBitmap(new SKImageInfo(at48, LineHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var draw = new SKCanvas(line))
            {
                using var image = SKImage.FromBitmap(canvas);
                draw.DrawImage(image, new SKRect(box.Left, box.Top, box.Right, box.Bottom), new SKRect(0, 0, at48, LineHeight),
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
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

    /// <summary>Boxes whose vertical middles are within half a line of each other make a row, read left to right.</summary>
    private static IEnumerable<string> Rows(List<(SKRectI Box, string Text)> read)
    {
        var rows = new List<List<(SKRectI Box, string Text)>>();
        foreach (var item in read.OrderBy(r => r.Box.MidY).ThenBy(r => r.Box.Left))
        {
            var row = rows.LastOrDefault();
            if (row is not null && Math.Abs(item.Box.MidY - row.Average(r => r.Box.MidY)) < Math.Max(item.Box.Height, row.Max(r => r.Box.Height)) * 0.5)
                row.Add(item);
            else rows.Add([item]);
        }

        return rows.Select(r => string.Join(" ", r.OrderBy(x => x.Box.Left).Select(x => x.Text)));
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
