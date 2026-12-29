using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 34, 3.2 and 5.3: the second-round timings of <c>--measure</c> (<c>round2</c>). Each one calls the method the program
/// itself uses, on a throwaway data folder inside the results folder, so the real data is never touched (M9):
///
///   frame   one intent-frame call (<see cref="CogniCustosRuntime.FrameAsync"/>) until the frame is checked
///           (<see cref="IntentFrame.Check"/>); design 22's matrix sentences 5, 8, 13, 18 and 20; one untimed, then 2 each.
///   kbkeys  design 23's second layer, the one model call that turns the question into search words; the time is the
///           program's own <c>keywords-ms</c> on its retrieval line; 「用例建模放在哪个星期讲？」 over library E (two pages); 10.
///   kbfind  a Chinese question over English material: the first pass, then the glossary pass, no model; 10.
///
/// Writes <c>round2_samples.csv</c> as it goes and <c>round2_summary.csv</c> from it. Without a local model the two model rows
/// are <c>skipped</c> with the reason and the exit code stays 0. C4 adds the P2 rows:
///   evidence  design 27's check of four reworded points against <c>ABC123_L3</c> page 2, 15-second limit; 5.
///   speech    design 29's speech model on a sentence spoken by a Windows voice; skipped without a voice or model; 5.
///   evidence-cross  design 43: points in another language than the page, on its three made-up pages; 3 each. It says how many
///             sentences are right, so it also runs alone: <c>--only evidence-cross</c>. Every point goes to evidence_cross_points.csv.
/// </summary>
internal static partial class Measure
{
    public static readonly (string Id, string Text)[] FrameSentences =
    [
        ("m5", "周五下午三点到五点去图书馆"),
        ("m8", "明天晚上8点提醒我交作业"),
        ("m13", "Add dentist appointment next Tuesday at 3pm"),
        ("m18", "考试是12月20日吗"),
        ("m20", "今天好累，明天再说吧"),
    ];

    // 12-29: a week of the plan is read from its row by the program now, so the search words are timed with a question on a lecture in English
    public const string KeysQuestion = "环形缓冲区有什么用？";
    private const string LecturePage = "Lecture 3: Queues\nA queue serves its items in the order they came. A circular buffer keeps a queue in an array of fixed length without moving the items: the end wraps round to the start.";
    public const string FindQuestion = "ABC221 的作业什么时候交？";
    private const int FrameRuns = 2;
    private const int KbRuns = 10;

    /// <summary>Library E of design 23, 7.3 (made up).</summary>
    private static readonly string[] LibraryE =
    [
        "Course Plan ABC221 Systems Analysis. Lecturer: Dr Example. Venue: Hall B2. Week 1: Introduction to systems analysis. Week 2: Requirements elicitation. Week 3: Use case modelling.",
        "Assessment. Assignment 1 (20%) is due in week 6. Test 1 (15%) is in week 9. Group presentation (15%) is in week 13. Final exam: 50%.",
    ];

    private static readonly string[] Round2Columns = ["model_id", "measure", "input", "run", "ok", "ms", "note"];
    private static readonly string[] Round2SummaryColumns = ["model_id", "measure", "samples_ok", "samples_failed", "median_ms", "p90_ms", "min_ms", "max_ms", "note"];
    private const string Round2File = "round2_samples.csv";

    /// <summary>
    /// The real run: a throwaway data folder under <paramref name="work"/> with the model the settings name (or <c>--model</c>),
    /// the cloud off. Nothing in the real data folder is read except the settings.
    /// </summary>
    /// <param name="crossOnly">Design 43, 7.5: only <c>evidence-cross</c>.</param>
    private static void MeasureRound2(Action<string> log, string folder, AppSettings settings, string? choice, string language, string work, bool crossOnly = false)
    {
        var home = Path.Combine(work, "round2-home");
        Directory.CreateDirectory(Path.Combine(home, "state"));
        var own = settings with { DataRoot = null, CloudEnabled = false, KbModelKeywords = null };
        if (choice == "builtin") own = own with { LocalModelSource = "builtin" };
        else if (choice is not null && choice.StartsWith("ollama:", StringComparison.OrdinalIgnoreCase))
            own = own with { LocalModelSource = "ollama", OllamaModel = choice["ollama:".Length..] };
        SettingsStore.Save(Path.Combine(home, "state", "settings.json"), own);

        var (runtime, vision) = AppRuntime.Build(home, borrowLocalModel: false);
        PromptCatalog.ConfigureLanguage(language);
        var model = OnDevice.Reasoning(runtime.Models);
        var why = model is null ? "no local model is set up; use --model ollama:<name> or --model builtin" : null;
        log($"round2: {(model is null ? "no local model (" + why + ")" : model.Id)}");
        if (crossOnly)
        {
            Round2EvidenceCross(log, folder, runtime, model?.Id, why);
            return;
        }

        Round2(log, folder, runtime, model?.Id, why);
        Round2Evidence(log, folder, runtime, vision, model?.Id, why);
        Round2EvidenceCross(log, folder, runtime, model?.Id, why);
        Round2Speech(log, folder, model?.Id);
    }

    /// <summary>Design 34, 3.2: <c>ABC123_L3</c> page 2 and four points that say its sentences in other words (none is a quote).</summary>
    public static readonly string[] EvidencePoints =
    [
        "The last item put on a stack is the first one taken off.",
        "Popping takes away whatever sits at the top of the stack.",
        "Peeking lets you see the top item while leaving it in place.",
        "Very deep recursion may exhaust memory because each unfinished call keeps a frame.",
        // 12-11 ruling: two points that are not on page 2 (a correct check finds neither)
        "A hash table finds an item by its key in constant time on average.",
        "Merge sort splits the list in half and merges the sorted halves.",
    ];

    /// <summary>How many of <see cref="EvidencePoints"/> are on the page (the first four); the rest are not.</summary>
    private const int EvidenceOnPage = 4;

    public const string SpeechSentence = "Add a revision session on Friday at eight pm";
    private const int EvidenceRuns = 5, SpeechRuns = 5;
    private static readonly TimeSpan EvidenceLimit = TimeSpan.FromSeconds(15);

    /// <summary>The lecture the evidence timing opens: <c>eval\usability\ABC123_L3.pdf</c> next to the program or in the repository.</summary>
    private static string? LecturePdf(IReadOnlyList<string>? starts = null)
    {
        foreach (var start in starts ?? [AppContext.BaseDirectory, Environment.CurrentDirectory])
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, "eval", "usability", "ABC123_L3.pdf");
                if (File.Exists(path)) return path;
            }
        return null;
    }

    /// <summary>
    /// evidence: design 27's check of the points against the page, the reader's own <c>EvidenceAsync</c> with the 15-second
    /// limit, from the call until the check is done. Valid when it ended inside the limit; 5 runs.
    /// </summary>
    private static void Round2Evidence(Action<string> log, string folder, CogniCustosRuntime runtime, IVisionModel? vision, string? modelId, string? skip,
        IReadOnlyList<string>? searchFrom = null)
    {
        var id = modelId ?? "none";
        var pdf = LecturePdf(searchFrom);
        // the package does not carry the evaluation material (eval\usability\ABC123_L3.pdf): the row says so
        if (skip is null && pdf is null) skip = NoLecture;
        if (skip is not null)
        {
            Round2Row(log, folder, id, "evidence", "L3 p.2", 0, false, null, "skipped: " + skip);
            return;
        }

        var reader = new RuntimeReaderService(runtime, vision, _ => { });
        if (reader.Open(pdf!) is { } failure)
        {
            Round2Row(log, folder, id, "evidence", "L3 p.2", 0, false, null, "skipped: open failed " + Clean(failure));
            return;
        }

        log($"round2 evidence: page 2 has {reader.PageText(2).Length} characters");
        log($"round2 evidence: page 2 has {reader.PageText(2).Length} characters");
        try
        {
            for (var run = 1; run <= EvidenceRuns; run++)
            {
                var clock = Stopwatch.StartNew();
                ReaderEvidenceResult? result = null;
                string? error = null;
                try { result = reader.EvidenceAsync(2, 0, 0, 1, 1, EvidencePoints, id, false, EvidenceLimit).GetAwaiter().GetResult(); }
                catch (Exception ex) { error = ex.GetType().Name; }
                clock.Stop();
                // review m6: since c7e4d39 the first look-up has 15 s and the second one up to EvidencePick.Budget (8 s) more,
        // so the run as a whole times out only past 23 s; the first look-up's own timeout still comes from the result
        var timedOut = result?.TimedOut == true || clock.Elapsed > EvidenceLimit + EvidencePick.Budget;
                var ok = result is not null && !timedOut;
                var note = result is null ? (error ?? "nothing to look up with")
                    : $"{(timedOut ? "timeout; " : "")}{result.Outcome}, on the page found {result.Points.Take(EvidenceOnPage).Count(p => p.State == ReaderEvidenceStates.Found)} of {EvidenceOnPage}, "
                      + $"not on the page found {result.Points.Skip(EvidenceOnPage).Count(p => p.State == ReaderEvidenceStates.Found)} of {result.Asked - EvidenceOnPage}, not looked up {result.NotLookedUp}{(result.NoModel ? ", no model" : "")}";
                Round2Row(log, folder, id, "evidence", "L3 p.2", run, ok, clock.Elapsed.TotalMilliseconds, Clean(note));
            }
        }
        finally { reader.Close(); }
    }

    private const int CrossRuns = 3;
    private const string CrossPointsFile = "evidence_cross_points.csv";
    private static readonly string[] CrossPointsColumns = ["model_id", "page", "run", "point", "right_sentence", "state", "shown_sentence", "is_right"];

    /// <summary>
    /// evidence-cross: design 43's section 8, the reader's own look-up on each page in batches of six points, three times. One
    /// row for a page and a run, valid when it reaches the line fixed in design 43, 7.5; one line for every point in
    /// <c>evidence_cross_points.csv</c>. One untimed call first: in the app the model has just written the explanation.
    /// </summary>
    private static void Round2EvidenceCross(Action<string> log, string folder, CogniCustosRuntime runtime, string? modelId, string? skip)
    {
        var id = modelId ?? "none";
        var provider = runtime.Models.All.FirstOrDefault(m => m.Id == modelId);
        if (skip is not null || provider is null)
        {
            Round2Row(log, folder, id, "evidence-cross", "E, F and Z", 0, false, null, "skipped: " + (skip ?? "no such model"));
            return;
        }

        try
        {
            using var warm = new CancellationTokenSource(TimeSpan.FromSeconds(SampleTimeoutSeconds));
            provider.CompleteAsync("Answer in one word.", "Ready?", warm.Token).GetAwaiter().GetResult();
        }
        catch (Exception ex) { log("round2 evidence-cross: the first call failed: " + ex.GetType().Name); }

        var file = Path.Combine(folder, CrossPointsFile);
        if (!File.Exists(file)) File.WriteAllText(file, MeasureStats.CsvLine(CrossPointsColumns) + "\r\n", CsvEncoding);
        var lecture = new DocLecture(runtime.Models);
        foreach (var page in new[] { EvidenceCrossPages.E, EvidenceCrossPages.F, EvidenceCrossPages.Z })
            for (var run = 1; run <= CrossRuns; run++)
            {
                var asked = EvidencePick.AsksAcross(provider.Id, page == EvidenceCrossPages.Z);
                var clock = Stopwatch.StartNew();
                var score = new EvidenceCrossPages.Score(0, 0, 0, 0);
                var late = 0;
                foreach (var batch in EvidenceCrossPages.Batches(page))
                {
                    var result = lecture.EvidenceAsync(2, batch.Select(p => p.Text).ToList(), page.Text, "", provider, EvidenceLimit).GetAwaiter().GetResult();
                    if (result.TimedOut) late++;
                    score = EvidenceCrossPages.Sum(score, EvidenceCrossPages.Of(page, batch, result.Points));
                    foreach (var (point, got) in batch.Zip(result.Points))
                    {
                        var shown = page.Sentences.ToList().FindIndex(s => ReaderEvidence.Normalize(s) == ReaderEvidence.Normalize(got.Quote)) + 1;
                        var cells = new[]
                        {
                            id, page.Name, run.ToString(CultureInfo.InvariantCulture), point.Text, point.Right.ToString(CultureInfo.InvariantCulture), got.State.ToString(),
                            got.Quote.Length == 0 ? "" : shown > 0 ? shown.ToString(CultureInfo.InvariantCulture) : got.Quote,
                            got.Quote.Length == 0 ? "" : point.Right > 0 && shown == point.Right ? "1" : "0",
                        };
                        File.AppendAllText(file, MeasureStats.CsvLine(cells) + "\r\n", new UTF8Encoding(false));
                    }
                }

                clock.Stop();
                Round2Row(log, folder, id, "evidence-cross", "page " + page.Name, run, EvidenceCrossPages.Passes(page, score, asked), clock.Elapsed.TotalMilliseconds,
                    $"{(asked ? "asked by number" : "program only")}; right {score.Right} of {page.Supported}; shown {score.Shown}; as source {score.Sources}, wrong {score.WrongSources}"
                    + (late > 0 ? $"; first look-up out of time {late}" : ""));
            }
    }

    /// <summary>
    /// speech: design 29's <c>WhisperSpeechRecognizer.TranscribeAsync</c> on the fixed sentence, spoken by an English
    /// Windows voice at 16 kHz mono; one call per run over the padded segment. Without an English voice or a speech model
    /// the row is skipped. Valid when text came back; the note says whether "revision" and "friday" are in it.
    /// </summary>
    private static void Round2Speech(Action<string> log, string folder, string? modelId)
    {
        var id = modelId ?? "none";
        float[]? samples;
        try { samples = SynthesiseEnglish(SpeechSentence); }
        catch (Exception ex) { samples = null; log("round2 speech: synthesis failed " + ex.GetType().Name); }
        if (samples is null)
        {
            Round2Row(log, folder, id, "speech", "s1", 0, false, null, "skipped: no English Windows voice");
            return;
        }

        using var whisper = new CogniCustos.Adapters.WhisperSpeechRecognizer(null, AppContext.BaseDirectory);
        whisper.Configure(new SpeechOptions(SpeechLanguages.Of("en"), "en-US", []));
        if (!whisper.IsAvailable)
        {
            Round2Row(log, folder, "model:" + whisper.Choice.Id, "speech", "s1", 0, false, null, "skipped: " + Clean(whisper.Detail));
            return;
        }

        var segment = SpeechSegmenter.PadShort(samples);
        for (var run = 1; run <= SpeechRuns; run++)
        {
            var clock = Stopwatch.StartNew();
            string text;
            try { text = whisper.TranscribeAsync(segment, SpeechLanguages.English).GetAwaiter().GetResult().Text; }
            catch (Exception ex) { text = ""; log("round2 speech: " + ex.GetType().Name); }
            clock.Stop();
            var heard = text.Contains("revision", StringComparison.OrdinalIgnoreCase) && text.Contains("friday", StringComparison.OrdinalIgnoreCase);
            Round2Row(log, folder, whisper.Id, "speech", "s1", run, text.Length > 0, clock.Elapsed.TotalMilliseconds,
                Clean($"key words {(heard ? "heard" : "missed")}: {text}"));
        }
    }

    /// <summary>16 kHz mono from an English Windows voice (the self-test's way), or null when there is none.</summary>
    private static float[]? SynthesiseEnglish(string sentence)
    {
#pragma warning disable CA1416 // Windows only, like the program
        using var synth = new System.Speech.Synthesis.SpeechSynthesizer();
        var voice = synth.GetInstalledVoices().FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "en");
        if (voice is null) return null;
        synth.SelectVoice(voice.VoiceInfo.Name);
        using var stream = new MemoryStream();
        synth.SetOutputToAudioStream(stream, new System.Speech.AudioFormat.SpeechAudioFormatInfo(SpeechGate.SampleRate,
            System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
        synth.Speak(sentence);
        synth.SetOutputToNull();
#pragma warning restore CA1416
        var bytes = stream.ToArray();
        var samples = new float[bytes.Length / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        return samples;
    }

    private static void Round2Row(Action<string> log, string folder, string id, string measure, string input, int run, bool ok, double? ms, string note)
    {
        var file = Path.Combine(folder, Round2File);
        if (!File.Exists(file)) File.WriteAllText(file, MeasureStats.CsvLine(Round2Columns) + "\r\n", CsvEncoding);
        File.AppendAllText(file, MeasureStats.CsvLine([id, measure, input, run.ToString(CultureInfo.InvariantCulture), ok ? "1" : "0",
            ms is { } m ? m.ToString("0", CultureInfo.InvariantCulture) : "", note]) + "\r\n", new UTF8Encoding(false));
        log($"round2 {measure} {input} run {run}: {(ok ? $"{ms:0} ms" : "not ok")}{(note.Length > 0 ? " (" + note + ")" : "")}");
    }

    /// <summary>The three timings on <paramref name="runtime"/>; <paramref name="skip"/> set: the two model rows are skipped for it.</summary>
    private static void Round2(Action<string> log, string folder, CogniCustosRuntime runtime, string? modelId, string? skip)
    {
        var file = Path.Combine(folder, Round2File);
        if (!File.Exists(file)) File.WriteAllText(file, MeasureStats.CsvLine(Round2Columns) + "\r\n", CsvEncoding);
        var id = modelId ?? "none";
        void Row(string measure, string input, int run, bool ok, double? ms, string note)
        {
            File.AppendAllText(file, MeasureStats.CsvLine([id, measure, input, run.ToString(CultureInfo.InvariantCulture), ok ? "1" : "0",
                ms is { } m ? m.ToString("0", CultureInfo.InvariantCulture) : "", note]) + "\r\n", new UTF8Encoding(false));
            log($"round2 {measure} {input} run {run}: {(ok ? $"{ms:0} ms" : "not ok")}{(note.Length > 0 ? " (" + note + ")" : "")}");
        }

        runtime.Knowledge.Import(new MaterialImport("ABC221_course_plan.pdf", "material", Path.Combine(runtime.Root, "ABC221_course_plan.pdf"), LibraryE));

        // frame
        if (skip is not null) Row("frame", "all", 0, false, null, "skipped: " + skip);
        else
        {
            var today = DateTime.Today;
            runtime.FrameAsync(FrameSentences[0].Text, null, [], false, null, today).GetAwaiter().GetResult();   // untimed
            for (var run = 1; run <= FrameRuns; run++)
                foreach (var (input, text) in FrameSentences)
                {
                    var clock = Stopwatch.StartNew();
                    var call = runtime.FrameAsync(text, null, [], false, null, today).GetAwaiter().GetResult();
                    var checkedFrame = call.Frame is { } f ? IntentFrame.Check(f, text, 0) : null;
                    clock.Stop();
                    Row("frame", input, run, checkedFrame is not null, clock.Elapsed.TotalMilliseconds,
                        checkedFrame is not null ? "act " + checkedFrame.Act : Clean(call.Failure ?? "no frame"));
                }
        }

        // kbkeys: the program's own time for the search words; the turn is stopped as soon as its line is written
        runtime.Knowledge.Import(new MaterialImport("ABC123_Lecture_3.pdf", "material", Path.Combine(runtime.Root, "ABC123_Lecture_3.pdf"), [LecturePage]));
        if (skip is not null) Row("kbkeys", "q", 0, false, null, "skipped: " + skip);
        else
            for (var run = 1; run <= KbRuns; run++)
            {
                runtime.ResetConversation();
                string? line = null;
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                void Listen(string l)
                {
                    if (l.StartsWith("the question in the language of the lectures: ", StringComparison.Ordinal) && Regex.Match(l, @": (?<w>.*) in (?<ms>\d+) ms; (?<f>.*)$") is { Success: true } said)
                        line = $"stage={(said.Groups["f"].Value.StartsWith("a lecture", StringComparison.Ordinal) ? "model" : "none")}, keywords-ms={said.Groups["ms"].Value}, model-words={said.Groups["w"].Value}";
                    else if (l.StartsWith("knowledge retrieval: ", StringComparison.Ordinal)) line = l;
                    else return;
                    stop.Cancel();
                }

                runtime.Log += Listen;
                try { runtime.ChatReplyAsync(KeysQuestion, null, stop.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { line ??= "error " + ex.GetType().Name; }
                finally { runtime.Log -= Listen; }

                var ms = line is null ? null : Regex.Match(line, @"keywords-ms=(\d+)") is { Success: true } m ? (double?)double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
                var stage = line is null ? null : Regex.Match(line, @"stage=(\w+)") is { Success: true } s ? s.Groups[1].Value : null;
                var words = line is null ? null : Regex.Match(line, @"model-words=([^,]*?)(?: in \d+ ms)?$") is { Success: true } w ? w.Groups[1].Value : null;
                // a call that was made and ended inside the program's own wait (design 23, decision 6)
                var ok = ms is > 0 && ms < KeywordWaitMs;
                var note = line is null ? "no retrieval line" : ms is null or 0 ? $"second layer not asked (stage {stage})" : $"stage {stage}; words {words ?? "-"}";
                Row("kbkeys", "q", run, ok, ms is > 0 ? ms : null, Clean(note));
            }

        // kbfind: no model
        for (var run = 1; run <= KbRuns; run++)
        {
            var clock = Stopwatch.StartNew();
            var (hits, stage) = FindLikeTheProgram(runtime, FindQuestion);
            clock.Stop();
            var first = hits.FirstOrDefault();
            Row("kbfind", "q", run, hits.Count > 0, clock.Elapsed.TotalMilliseconds,
                $"{hits.Count} passage(s), stage {stage}{(first is null ? "" : ", first p." + first.Page)}");
        }
    }

    /// <summary>
    /// CogniCustosRuntime.FindMaterialAsync's first two passes (design 23, R1–R6) with the same public calls: the full-text
    /// search, then, when nothing is found and the scripts differ, the glossary and the widened search.
    /// </summary>
    private static (IReadOnlyList<KnowledgeHit> Hits, string Stage) FindLikeTheProgram(CogniCustosRuntime runtime, string query)
    {
        var hits = runtime.Knowledge.SearchAsync(query, 3).GetAwaiter().GetResult();
        if (hits.Count > 0) return (hits, "first");
        if (runtime.KnowledgeStore is not { } kb) return (hits, "none");
        var (chinese, english) = kb.Scripts();
        var asked = SearchTerms.ForQuery(query);
        var fromChinese = query.Count(SearchTerms.IsCjk) >= 2 && english;
        var fromEnglish = asked.Any(t => t.Any(c => c is >= 'a' and <= 'z')) && chinese;
        var glossary = fromChinese || fromEnglish ? StudyGlossary.Match(query, fromChinese, fromEnglish) : GlossaryMatch.None;
        if (!glossary.HasTopic) return (hits, "none");
        hits = kb.SearchWidenedAsync(query, glossary, [], 3).GetAwaiter().GetResult();
        return (hits, hits.Count > 0 ? "glossary" : "none");
    }

    /// <summary>For choosing the kbkeys question: each question through the first two passes on library E, on a throwaway runtime.</summary>
    private static int KbFindTry(IReadOnlyList<string> questions)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        var home = Path.Combine(Scratch.Root, "cc-kbfind-try-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var runtime = CogniCustosRuntime.Create(home);
            runtime.Knowledge.Import(new MaterialImport("ABC221_course_plan.pdf", "material", Path.Combine(runtime.Root, "ABC221_course_plan.pdf"), LibraryE));
            foreach (var q in questions)
            {
                var (hits, stage) = FindLikeTheProgram(runtime, q);
                Console.WriteLine($"kbfind-try: {q} -> stage {stage}, {hits.Count} passage(s){(hits.FirstOrDefault() is { } h ? ", first p." + h.Page : "")}");
            }
            return 0;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(home, true); } catch { }
        }
    }

    private static string Clean(string s)
    {
        var t = Regex.Replace(s, @"\s+", " ").Trim();
        return t.Length > 120 ? t[..120] : t;
    }

    /// <summary>Design 23, decision 6: the program stops waiting for the search words at 6 seconds (CogniCustosRuntime.KeywordWait).</summary>
    private const double KeywordWaitMs = 6000;

    /// <summary>For the dry run: the three timings with a made-up model on a throwaway runtime; true when every row is there.</summary>
    private const string NoLecture = "no evaluation material here (eval\\usability\\ABC123_L3.pdf is not in the package)";

    /// <param name="searchFrom">Where to look for the lecture; null: next to the program and the current folder.</param>
    private static bool DryRunRound2(string folder, out string summary, IReadOnlyList<string>? searchFrom = null)
    {
        var lecture = LecturePdf(searchFrom) is not null;
        var home = Path.Combine(Scratch.Root, "cc-round2-check-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            var runtime = CogniCustosRuntime.Create(home);
            runtime.ClassifyByModel = false;
            var fake = new MadeUpStreaming();
            runtime.AddModel(fake);
            Round2(_ => { }, folder, runtime, fake.Id, null);
            Round2Evidence(_ => { }, folder, runtime, null, fake.Id, null, searchFrom);
            Round2EvidenceCross(_ => { }, folder, runtime, fake.Id, null);
            // speech needs a Windows voice and the speech model, so the dry run writes its skipped row only
            Round2Row(_ => { }, folder, fake.Id, "speech", "s1", 0, false, null, "skipped: dry run");
            var rows = MeasureStats.ReadCsv(Path.Combine(folder, Round2File));
            // with the material: five evidence runs; without it (the package): its one skipped row, which must say why
            var evidenceRows = lecture ? EvidenceRuns : 1;
            var expected = FrameSentences.Length * FrameRuns + KbRuns + KbRuns + evidenceRows + 3 * CrossRuns + 1;
            var found = rows.Count(r => r["measure"] == "kbfind" && r["ok"] == "1");
            var evidence = rows.Count(r => r["measure"] == "evidence" && r["run"] != "0");
            var evidenceOk = lecture ? evidence == EvidenceRuns
                : rows.Count(r => r["measure"] == "evidence") == 1 && rows.Any(r => r["measure"] == "evidence" && r["note"] == "skipped: " + NoLecture);
            summary = $"round2 rows {rows.Count}/{expected}, kbfind found {found}/{KbRuns}, "
                      + (lecture ? $"evidence runs {evidence}/{EvidenceRuns}" : "evidence skipped (no evaluation material here)");
            return rows.Count == expected && found == KbRuns && evidenceOk;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(home, true); } catch { /* a temporary folder; left for the system to clean */ }
        }
    }

    /// <summary>round2_summary.csv from round2_samples.csv alone (M12); the rows for the note.</summary>
    private static List<string[]> SummariseRound2(string folder)
    {
        var path = Path.Combine(folder, Round2File);
        var result = new List<string[]>();
        if (!File.Exists(path)) return result;
        var lines = new List<string> { MeasureStats.CsvLine(Round2SummaryColumns) };
        foreach (var group in MeasureStats.ReadCsv(path).GroupBy(r => (r["model_id"], r["measure"])))
        {
            var ok = group.Where(r => r["ok"] == "1" && r["ms"].Length > 0).Select(r => double.Parse(r["ms"], CultureInfo.InvariantCulture)).ToList();
            var failed = group.Count(r => r["ok"] != "1");
            var notes = new List<string>();
            var skipped = group.FirstOrDefault(r => r["note"].StartsWith("skipped", StringComparison.Ordinal));
            if (skipped is not null) notes.Add(skipped["note"]);
            // kbkeys: why the second layer was not asked (an earlier pass found it), said once
            notes.AddRange(group.Where(r => r["ok"] != "1" && r["note"].StartsWith("second layer not asked", StringComparison.Ordinal))
                .Select(r => r["note"]).Distinct());
            var p90 = MeasureStats.P90(ok);
            if (p90 is null && ok.Count > 0) notes.Add("p90 withheld under 10 samples");
            var cells = new[]
            {
                group.Key.Item1, group.Key.Item2, ok.Count.ToString(CultureInfo.InvariantCulture), (skipped is null ? failed : 0).ToString(CultureInfo.InvariantCulture),
                ok.Count > 0 ? F(MeasureStats.Median(ok)) : "", F(p90), ok.Count > 0 ? F(ok.Min()) : "", ok.Count > 0 ? F(ok.Max()) : "", string.Join("; ", notes),
            };
            lines.Add(MeasureStats.CsvLine(cells));
            result.Add(cells);
        }

        WriteCsv(Path.Combine(folder, "round2_summary.csv"), lines);
        return result;
    }

    /// <summary>The note's part for round 2: definitions and the table.</summary>
    private static string Round2Note(List<string[]> rows)
    {
        if (rows.Count == 0) return string.Empty;
        var md = new StringBuilder();
        md.AppendLine();
        md.AppendLine("## Second-round timings (ms)");
        md.AppendLine();
        md.AppendLine("- **frame**: one call that turns a sentence into the intent frame, from the call until the frame has been checked against the sentence. Five fixed sentences (below); one untimed call first, then two runs of each. A sample is valid when a frame came back.");
        md.AppendLine("- **kbkeys**: the one model call of the second retrieval layer, which turns a Chinese question into English search words for English material. The time is the one the program records itself; the turn is stopped as soon as the search is done, so answer writing is not included. A sample is valid when the call was made and ended inside the program's own 6-second limit. Question: " + KeysQuestion + " over a made-up two-page English course plan.");
        md.AppendLine("- **kbfind**: one search of a Chinese question over English material without a model: the full-text search and then the glossary search. Question: ABC221 的作业什么时候交？ A sample is valid when at least one passage was found.");
        md.AppendLine("- **evidence**: the intensive-reading check of four points against page 2 of a made-up three-page lecture (ABC123_L3), with the program's own 15-second limit, from the call until the check is done. None of the four points is a sentence of the page, so the model is asked. Five runs; a sample is valid when it ended inside the limit, otherwise it is counted as a timeout.");
        md.AppendLine("- **evidence-cross**: the same check with points written in another language than the page: twelve Chinese points against each of two made-up English pages (E and F, F written after the rest was finished) and six English points against a made-up Chinese page (Z), at most six points at a time, three runs of each page. The time is the whole page. A sample is valid when it reaches the line fixed before the first run: with a model that is asked by number, six of the eight points of page E with a sentence on it show that sentence and none is called a source wrongly, three of the four on page Z and none called a source; with a small model, which is not asked and leaves it to the program, two thirds of the shown sentences are right and none is called a source. `evidence_cross_points.csv` has every point.");
        md.AppendLine("- **speech**: one call of the offline speech model on the sentence \"Add a revision session on Friday at eight pm\", spoken by an English Windows voice at 16 kHz. Five runs; a sample is valid when text came back. Synthesised speech, not a person speaking.");
        md.AppendLine("- Statistics as above. `round2_samples.csv` has every sample, `round2_summary.csv` is computed from it alone.");
        md.AppendLine();
        md.AppendLine("| Model | Timing | Valid | Failed | Median | p90 | Min | Max | Note |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var row in rows) md.AppendLine("| " + string.Join(" | ", row.Select(c => c.Replace("|", "/"))) + " |");
        md.AppendLine();
        md.AppendLine("Frame sentences: " + string.Join("; ", FrameSentences.Select(s => $"{s.Id} {s.Text}")) + ".");
        return md.ToString();
    }
}
