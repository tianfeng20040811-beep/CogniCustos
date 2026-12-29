using System.Diagnostics;
using System.Runtime.InteropServices;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 47, 3-7 through the bridge: recordings into text with the speech model of the microphone, one after the other, on this
/// computer only. The text is kept under the data folder's lectures\ until it goes into the knowledge base or is thrown away.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>
    /// The first estimate, before this computer has done one: seconds of work for a second of recording. Small on the processor with
    /// 8 threads took 0.41 on 12-24 (a made-up 30-minute recording, the computer busy); fewer threads take longer in proportion. Turbo on a graphics card
    /// is the 12-06 trial's figure, rounded up.
    /// </summary>
    private const double SmallPace = 0.45, TurboPace = 0.1;

    // why a recording stopped, as kept with it; anything else is the engine's own words
    private const string Moved = "@moved", NoModel = "@model";

    private readonly object _lectureSync = new();
    private readonly LectureTurn _lectureTurn = new();
    private readonly List<string> _lectureQueue = [];
    private LectureStore? _lectureFiles;
    private List<LectureJob>? _lectureJobs;
    private string? _lectureRunning;
    private CancellationTokenSource? _lectureStopping;

    public event Action? LecturesChanged;

    /// <summary>Stands in for the speech model in the self-check: the piece, its language, the text.</summary>
    internal Func<float[], string, CancellationToken, Task<string>>? LectureModel { get; set; }

    private LectureStore LectureFiles => _lectureFiles ??= new LectureStore(Path.Combine(_rt.Root, "lectures"));

    /// <summary>Under <see cref="_lectureSync"/>.</summary>
    private List<LectureJob> LectureJobs => _lectureJobs ??= LectureFiles.List().ToList();

    public bool IsRecording(string path) => RecordingReader.IsRecording(path);

    public LectureOffer OfferLecture(string path)
    {
        var name = Path.GetFileName(path);
        LectureOffer No(string key) => new(path, name, 0, 0, Localizer.Get("Lecture.Problem." + key));
        lock (_lectureSync)
            if (LectureJobs.Any(j => string.Equals(j.Path, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) && j.SameFile())) return No("Already");
        if (Recogniser(SpeechLanguages.Auto) is null) return No("NoModel");
        double seconds;
        try
        {
            seconds = new RecordingReader(path).Seconds;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or COMException { HResult: unchecked((int)0x80040154) })
        {
            return No("NoDecoder"); // a Windows without its media features (the N editions)
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[lecture] {name}: {ex.Message}");
            return No("Unreadable");
        }

        if (seconds < 1) return No("Unreadable");
        if (seconds > LectureTranscriber.MaxSeconds) return No("TooLong");
        return new LectureOffer(path, name, Minutes(seconds), Minutes(seconds * Pace()), string.Empty);
    }

    private static int Minutes(double seconds) => Math.Max(1, (int)Math.Ceiling(seconds / 60));

    private double Pace()
    {
        var engine = Voice.Model?.Id ?? string.Empty;
        return LectureFiles.Pace(engine) ?? (engine.Contains("turbo", StringComparison.OrdinalIgnoreCase) ? TurboPace
            : SmallPace * 8 / Math.Clamp(Environment.ProcessorCount / 2, 2, 8));
    }

    /// <summary>The local speech model for a recording, or null while there is none. Windows' own engine hears a microphone only.</summary>
    private Func<float[], CancellationToken, Task<string>>? Recogniser(string language)
    {
        if (LectureModel is { } made) return (samples, ct) => made(samples, language, ct);
        if (Voice.Model is not WhisperSpeechRecognizer { IsAvailable: true } whisper) return null;
        // no words of the page in view: the prompt of a dictation has nothing to do with this recording
        var options = new SpeechOptions(language, Localizer.Current, []);
        return async (samples, ct) => (await whisper.TranscribeAsync(samples, null, ct, options).ConfigureAwait(false)).Text;
    }

    public void LectureStart(string path, string language)
    {
        var full = Path.GetFullPath(path);
        LectureJob job;
        try
        {
            var file = new FileInfo(full);
            job = new LectureJob(Guid.NewGuid().ToString("N"), full, Path.GetFileName(full), file.Length, file.LastWriteTimeUtc,
                new RecordingReader(full).Seconds, DateTimeOffset.Now) { Language = SpeechLanguages.Of(language) };
        }
        catch (Exception ex)
        {
            // it was there when the question was asked: a stick pulled out meanwhile. The row says so
            Console.Error.WriteLine($"[lecture] {ex.Message}");
            job = new LectureJob(Guid.NewGuid().ToString("N"), full, Path.GetFileName(full), 0, default, 60, DateTimeOffset.Now) { Failure = Moved };
        }

        lock (_lectureSync)
        {
            LectureJobs.Add(job);
            LectureFiles.Save(job);
            if (job.Failure is null) _lectureQueue.Add(job.Id);
        }

        NextLecture();
    }

    public void LectureStop(string id)
    {
        lock (_lectureSync)
        {
            _lectureQueue.Remove(id);
            if (_lectureRunning == id) _lectureStopping?.Cancel();
        }

        LecturesChanged?.Invoke();
    }

    public void LectureResume(string id)
    {
        lock (_lectureSync)
            if (_lectureRunning != id && !_lectureQueue.Contains(id)) _lectureQueue.Add(id);
        NextLecture();
    }

    public void LectureDiscard(string id)
    {
        LectureStop(id);
        lock (_lectureSync)
        {
            LectureJobs.RemoveAll(j => j.Id == id); // the piece being recognised now is not saved any more
            LectureFiles.Delete(id);
        }

        LecturesChanged?.Invoke();
    }

    public IReadOnlyList<LectureInfo> Lectures()
    {
        lock (_lectureSync)
        {
            return LectureJobs.Select(j => new LectureInfo(j.Id, j.Name,
                j.Done ? LectureState.Ready
                : j.Id == _lectureRunning && _lectureStopping is { IsCancellationRequested: false } ? LectureState.Running
                : _lectureQueue.Contains(j.Id) ? LectureState.Waiting : LectureState.Stopped,
                (int)(Math.Min(j.Position, j.Seconds) / 60), Minutes(j.Seconds), j.Failure switch
                {
                    null => string.Empty,
                    Moved => Localizer.Get("Lecture.Problem.Moved"),
                    NoModel => Localizer.Get("Lecture.Problem.NoModel"),
                    { } words => string.Format(Localizer.Get("Lecture.Problem.Failed"), words),
                }, j is { Done: true, Pieces.Count: 0 })).ToList();
        }
    }

    public IReadOnlyList<LectureMinute> LectureMinutes(string id)
    {
        LectureJob? job;
        lock (_lectureSync) job = LectureJobs.FirstOrDefault(j => j.Id == id);
        return job is null ? [] : LectureText.Minutes(job).Select((text, i) => new LectureMinute(i + 1, text)).Where(m => m.Text.Length > 0).ToList();
    }

    public Task<KnowledgeImportResult> LectureKeepAsync(string id, string name, IReadOnlyList<int> minutes)
    {
        LectureJob? job;
        lock (_lectureSync) job = LectureJobs.FirstOrDefault(j => j.Id == id);
        if (KnowledgeStore is not { } store || job is not { Done: true })
            return Task.FromResult(new KnowledgeImportResult([], [], Localizer.Get("Knowledge.Error.Unsupported")));
        return Task.Run(() =>
        {
            KnowledgeDocument stored;
            try
            {
                // a minute left out keeps its place, so the others keep their numbers. The voices are other people's: no cloud model
                // reads the text (the design's first rule), as with files from mail
                var pages = LectureText.Minutes(job).Select((text, i) => minutes.Contains(i + 1) ? text : string.Empty).ToList();
                stored = store.Import(new MaterialImport(name, PageWords.Recording, job.Path, pages) { Cloud = false });
            }
            catch (Exception ex)
            {
                return new KnowledgeImportResult([], [], PlainErrors.Say(ex)); // the text stays
            }

            LectureDiscard(id);
            return new KnowledgeImportResult([new KnowledgeImported(stored.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), stored.Name,
                stored.Pages, stored.Passages)], [], null);
        });
    }

    /// <summary>One recording at a time: the speech model takes half of the processor.</summary>
    private void NextLecture()
    {
        lock (_lectureSync)
        {
            LectureJob? job = null;
            while (_lectureRunning is null && job is null && _lectureQueue.Count > 0)
            {
                job = LectureJobs.FirstOrDefault(j => j.Id == _lectureQueue[0] && !j.Done);
                _lectureQueue.RemoveAt(0);
            }

            if (job is not null)
            {
                _lectureRunning = job.Id;
                var stop = _lectureStopping = new CancellationTokenSource();
                _ = Task.Run(() => RunLectureAsync(job, stop.Token));
            }
        }

        LecturesChanged?.Invoke();
    }

    private async Task RunLectureAsync(LectureJob job, CancellationToken stop)
    {
        string? failure = null;
        try
        {
            if (Voice.Model is WhisperSpeechRecognizer engine) engine.Renew(); // the model that is wanted now (design 50, C5)
            if (!job.SameFile()) failure = Moved;
            else if (Recogniser(job.Language) is not { } recognise) failure = NoModel;
            else
            {
                var worked = 0.0;
                async Task<string> Timed(float[] samples, CancellationToken ct)
                {
                    var clock = Stopwatch.StartNew();
                    var text = await recognise(samples, ct).ConfigureAwait(false);
                    worked += Math.Min(clock.Elapsed.TotalSeconds, 60); // the computer asleep in the middle of a piece is not work
                    return text;
                }

                var done = await LectureTranscriber.RunAsync(job, new RecordingReader(job.Path), Timed, _lectureTurn, SaveLecture, stop).ConfigureAwait(false);
                // a chosen language is faster: the next estimate is for automatic, so only that is remembered
                if (job.Language == SpeechLanguages.Auto && LectureModel is null && done.Seconds - job.Position > 120)
                    LectureFiles.SavePace(Voice.Model?.Id ?? string.Empty, worked / (done.Seconds - job.Position));
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // stopped by the student: what is done is saved
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[lecture] stopped: {ex.Message}");
            failure = PlainErrors.Say(ex);
        }

        lock (_lectureSync)
        {
            var at = LectureJobs.FindIndex(j => j.Id == job.Id);
            if (at >= 0 && !LectureJobs[at].Done && failure is not null)
            {
                LectureJobs[at] = LectureJobs[at] with { Failure = failure };
                try { LectureFiles.Save(LectureJobs[at]); } catch (Exception) { } // the disk is what failed: the row still says so
            }

            _lectureRunning = null;
        }

        NextLecture();
    }

    private void SaveLecture(LectureJob job)
    {
        lock (_lectureSync)
        {
            var at = LectureJobs.FindIndex(j => j.Id == job.Id);
            if (at < 0) return; // thrown away meanwhile
            LectureJobs[at] = job;
            LectureFiles.Save(job);
        }

        LecturesChanged?.Invoke();
    }
}
