namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-7: a recording the student chose, before anything is done with it.</summary>
/// <param name="Problem">Why it cannot be turned into text; empty when it can.</param>
public sealed record LectureOffer(string Path, string Name, int Minutes, int EstimateMinutes, string Problem);

public enum LectureState { Waiting, Running, Stopped, Ready }

/// <summary>A recording being turned into text, or its text waiting to be read.</summary>
/// <param name="Failure">Why it stopped by itself; empty when it did not.</param>
/// <param name="Empty">Done, and no speech was heard.</param>
public sealed record LectureInfo(string Id, string Name, LectureState State, int DoneMinutes, int Minutes, string Failure, bool Empty = false);

/// <summary>What was heard in one minute; the first is 1.</summary>
public sealed record LectureMinute(int Minute, string Text);

/// <summary>Design 47, 3-7: recordings of a lecture into text for the knowledge base, on this computer only.</summary>
public partial interface IShellDataSource
{
    /// <summary>A file the speech model reads instead of the text reader (wav, mp3, m4a).</summary>
    bool IsRecording(string path) => false;

    /// <summary>R1: how long it is and how long it will take; opens the file, so not on the UI thread.</summary>
    LectureOffer OfferLecture(string path) => new(path, System.IO.Path.GetFileName(path), 0, 0, Localization.Localizer.Get("Import.Problem.Unsupported"));

    /// <param name="language">What is spoken in it: a key of <see cref="SpeechLanguageKeys"/>; "auto" listens for Chinese or English in every piece.</param>
    void LectureStart(string path, string language) { }

    /// <summary>The languages a recording can be said to be in, automatic first.</summary>
    static readonly IReadOnlyList<string> SpeechLanguageKeys = ["auto", "zh", "en", "ms"];

    /// <summary>R4: stop after what is done; going on starts there, also after the program was closed.</summary>
    void LectureStop(string id) { }
    void LectureResume(string id) { }

    /// <summary>R7: the text and everything kept for it is deleted; the recording is not touched (R8).</summary>
    void LectureDiscard(string id) { }

    IReadOnlyList<LectureInfo> Lectures() => [];

    /// <summary>The minutes with text, in order.</summary>
    IReadOnlyList<LectureMinute> LectureMinutes(string id) => [];

    /// <summary>R7: kept under this name, only the minutes given; what was kept for the work is deleted then.</summary>
    Task<KnowledgeImportResult> LectureKeepAsync(string id, string name, IReadOnlyList<int> minutes) =>
        Task.FromResult(new KnowledgeImportResult([], [], Localization.Localizer.Get("Knowledge.Error.Unsupported")));

    /// <summary>One of <see cref="Lectures"/> moved on; may come from any thread.</summary>
    event Action? LecturesChanged { add { } remove { } }
}
