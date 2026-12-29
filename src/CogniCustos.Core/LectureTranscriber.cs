using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>What was recognised in one piece of a recording; seconds from its beginning.</summary>
public sealed record LecturePiece(double Start, double End, string Text);

/// <summary>
/// Design 47, 3-7: a recording being turned into text, as it is kept on disk after every piece, so the work goes on where it
/// stopped. Only the recording's path is kept (R8): it is neither copied nor deleted.
/// </summary>
public sealed record LectureJob(string Id, string Path, string Name, long Bytes, DateTime ModifiedUtc, double Seconds, DateTimeOffset AddedAt)
{
    /// <summary>What is spoken in it, a key of <see cref="SpeechLanguages"/>.</summary>
    public string Language { get; init; } = SpeechLanguages.Auto;

    /// <summary>Everything before this second is done.</summary>
    public double Position { get; init; }
    public IReadOnlyList<LecturePiece> Pieces { get; init; } = [];
    public bool Done { get; init; }

    /// <summary>The engine's words for the end of a run that broke off; null while nothing went wrong.</summary>
    public string? Failure { get; init; }

    /// <summary>The file is still the one that was started with.</summary>
    public bool SameFile()
    {
        try
        {
            var file = new FileInfo(Path);
            return file.Exists && file.Length == Bytes && file.LastWriteTimeUtc == ModifiedUtc;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

/// <summary>A recording as frames of 20 ms, 16 kHz mono (R2). Read again from the beginning for every run; nothing is written.</summary>
public interface ILectureAudio
{
    double Seconds { get; }
    IEnumerable<float[]> Frames();
}

/// <summary>R4: dictation goes first. While someone holds the turn, the recording waits; the piece being recognised is begun again.</summary>
public sealed class LectureTurn
{
    private readonly object _sync = new();
    private int _held;
    private TaskCompletionSource _free = Completed();
    private CancellationTokenSource _piece = new();

    public IDisposable Hold()
    {
        lock (_sync)
        {
            if (_held++ == 0)
            {
                _free = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _piece.Cancel();
            }
        }

        return new Release(this);
    }

    internal async Task<CancellationToken> TakeAsync(CancellationToken ct)
    {
        while (true)
        {
            Task free;
            lock (_sync)
            {
                if (_held == 0)
                {
                    if (_piece.IsCancellationRequested) _piece = new CancellationTokenSource();
                    return _piece.Token;
                }

                free = _free.Task;
            }

            await free.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    private void End()
    {
        lock (_sync)
            if (--_held == 0) _free.TrySetResult();
    }

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource();
        done.SetResult();
        return done;
    }

    private sealed class Release(LectureTurn turn) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) turn.End(); }
    }
}

/// <summary>The unfinished and unread transcripts, one JSON file each under the data folder's lectures\; gone once kept or thrown away.</summary>
public sealed partial class LectureStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Folder { get; } = folder;

    public void Save(LectureJob job)
    {
        Directory.CreateDirectory(Folder);
        var file = FileOf(job.Id);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(job, Json), new UTF8Encoding(false));
        File.Move(file + ".tmp", file, overwrite: true);
    }

    public LectureJob? Load(string id)
    {
        try
        {
            return JsonSerializer.Deserialize<LectureJob>(File.ReadAllText(FileOf(id)), Json);
        }
        catch (Exception)
        {
            return null; // gone, or half a file: it is not listed
        }
    }

    public IReadOnlyList<LectureJob> List()
    {
        if (!Directory.Exists(Folder)) return [];
        return Directory.EnumerateFiles(Folder, "*.json").Select(f => Load(Path.GetFileNameWithoutExtension(f))).OfType<LectureJob>()
            .OrderBy(j => j.AddedAt).ToList();
    }

    public void Delete(string id)
    {
        foreach (var file in new[] { FileOf(id), FileOf(id) + ".tmp" })
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Seconds of work for one second of recording, as this computer's last recording took with this engine; null before the first.</summary>
    public double? Pace(string engine)
    {
        try
        {
            var line = File.ReadAllLines(PaceFile).FirstOrDefault(l => l.StartsWith(engine + "\t", StringComparison.Ordinal));
            return line is not null && double.TryParse(line[(engine.Length + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var pace) && pace > 0 ? pace : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public void SavePace(string engine, double pace)
    {
        Directory.CreateDirectory(Folder);
        var others = File.Exists(PaceFile) ? File.ReadAllLines(PaceFile).Where(l => !l.StartsWith(engine + "\t", StringComparison.Ordinal)) : [];
        File.WriteAllLines(PaceFile, [.. others, engine + "\t" + pace.ToString("0.###", CultureInfo.InvariantCulture)]);
    }

    private string PaceFile => Path.Combine(Folder, "pace.txt");

    private string FileOf(string id) => IdForm().IsMatch(id) ? Path.Combine(Folder, id + ".json") : throw new ArgumentException("not a transcript id", nameof(id));

    [GeneratedRegex("^[0-9a-f]{8,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdForm();
}

/// <summary>Design 47, 3-7: turns a recording into text, piece by piece, saved after each.</summary>
public static class LectureTranscriber
{
    /// <summary>R2: a longer recording is refused.</summary>
    public const double MaxSeconds = 3 * 3600;

    /// <param name="recognise">One piece (16 kHz mono) into text.</param>
    /// <param name="save">Called with the job after every piece and at the end; its result is on disk by then.</param>
    public static async Task<LectureJob> RunAsync(LectureJob job, ILectureAudio audio, Func<float[], CancellationToken, Task<string>> recognise,
        LectureTurn turn, Action<LectureJob> save, CancellationToken ct)
    {
        var cutter = new LectureCutter(job.Position);
        var pieces = job.Pieces.ToList();
        job = job with { Failure = null };

        async Task Add(LectureSound sound)
        {
            // R3: checked once more as a whole, as dictation does: a hum or a chair is no speech
            var text = SpeechGate.HasSpeech(sound.Samples) ? LectureText.Tidy(await Recognise(sound.Samples).ConfigureAwait(false)) : string.Empty;
            if (text.Length > 0) pieces.Add(new LecturePiece(sound.Start, sound.End, text));
            job = job with { Pieces = pieces.ToList(), Position = sound.End };
            save(job);
        }

        async Task<string> Recognise(float[] samples)
        {
            while (true)
            {
                var piece = await turn.TakeAsync(ct).ConfigureAwait(false);
                using var both = CancellationTokenSource.CreateLinkedTokenSource(ct, piece);
                try
                {
                    return await recognise(SpeechSegmenter.PadShort(samples), both.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (piece.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    // the microphone was pressed: this piece again afterwards
                }
            }
        }

        foreach (var frame in audio.Frames())
        {
            ct.ThrowIfCancellationRequested();
            if (cutter.Push(frame) is { } sound) await Add(sound).ConfigureAwait(false);
        }

        if (cutter.Flush() is { } last) await Add(last).ConfigureAwait(false);
        job = job with { Pieces = LectureText.WithoutRepeats(pieces), Position = job.Seconds, Done = true };
        save(job);
        return job;
    }
}

/// <summary>Design 47, 3-7: the text of a recording, by the minute.</summary>
public static partial class LectureText
{
    /// <summary>
    /// R3: three or more of the same in a row are the model running in circles over music or noise: only the first stays. Within a
    /// piece the same is done for its sentences.
    /// </summary>
    public static IReadOnlyList<LecturePiece> WithoutRepeats(IReadOnlyList<LecturePiece> pieces) => Thin(pieces, p => p.Text).ToList();

    public static string Tidy(string text) => string.Concat(Thin(Sentence().Matches(text).Select(m => m.Value).ToList(), s => s)).Trim();

    private static IEnumerable<T> Thin<T>(IReadOnlyList<T> all, Func<T, string> text)
    {
        for (var i = 0; i < all.Count;)
        {
            var same = 1;
            while (i + same < all.Count && Key(text(all[i + same])) == Key(text(all[i]))) same++;
            for (var k = 0; k < (same >= 3 ? 1 : same); k++) yield return all[i + k];
            i += same;
        }
    }

    private static string Key(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>
    /// R6: one entry per minute of the recording, the first being its first minute; empty where nothing was said. A piece counts
    /// for the minute it starts in.
    /// </summary>
    public static IReadOnlyList<string> Minutes(LectureJob job)
    {
        var minutes = new StringBuilder[Math.Max(1, (int)Math.Ceiling(job.Seconds / 60))];
        foreach (var piece in job.Pieces)
        {
            var at = Math.Clamp((int)(piece.Start / 60), 0, minutes.Length - 1);
            var minute = minutes[at] ??= new StringBuilder();
            if (minute.Length > 0) minute.Append('\n');
            minute.Append(piece.Text);
        }

        return minutes.Select(m => m?.ToString() ?? string.Empty).ToList();
    }

    // up to and with its end mark, or the rest
    [GeneratedRegex(@"[^。！？!?\n]*?(?:[。！？!?\n]+|\.(?=\s|$)|$)\s*", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();
}
