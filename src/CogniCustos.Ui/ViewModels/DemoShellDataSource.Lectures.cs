using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-7 in the demo: made-up recordings in every state; a new one is done at once.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>Empty at start; the screenshots fill it.</summary>
    public List<LectureInfo> DemoLectures { get; } = [];

    public event Action? LecturesChanged;

    public bool IsRecording(string path) => Path.GetExtension(path).ToLowerInvariant() is ".wav" or ".mp3" or ".m4a";

    public LectureOffer OfferLecture(string path) => new(path, Path.GetFileName(path), 52, 19, string.Empty);

    public void LectureStart(string path, string language) => Put(new LectureInfo("d" + DemoLectures.Count, Path.GetFileName(path), LectureState.Ready, 52, 52, string.Empty));

    public void LectureStop(string id) => Turn(id, LectureState.Stopped);
    public void LectureResume(string id) => Turn(id, LectureState.Running);

    public void LectureDiscard(string id)
    {
        DemoLectures.RemoveAll(l => l.Id == id);
        LecturesChanged?.Invoke();
    }

    public IReadOnlyList<LectureInfo> Lectures() => DemoLectures.ToList();

    public IReadOnlyList<LectureMinute> LectureMinutes(string id) =>
        DemoSentences.Select((s, i) => new LectureMinute(i < 3 ? i + 1 : i + 4, s + DemoSentences[(i + 2) % DemoSentences.Length])).ToList();

    public Task<KnowledgeImportResult> LectureKeepAsync(string id, string name, IReadOnlyList<int> minutes)
    {
        LectureDiscard(id);
        Knowledge.RemoveAll(d => d.Id == "rec-" + id);
        Knowledge.Add(Demo("rec-" + id, name, KnowledgeOrigin.Recording, "demo-lecture.m4a", 52, [], minutes.Count, 0, false, from: "demo-lecture.m4a") with { Cloud = false });
        return Task.FromResult(new KnowledgeImportResult([new KnowledgeImported("rec-" + id, name, 52, minutes.Count)], [], null));
    }

    public void Put(LectureInfo lecture)
    {
        DemoLectures.Add(lecture);
        LecturesChanged?.Invoke();
    }

    private void Turn(string id, LectureState state)
    {
        var at = DemoLectures.FindIndex(l => l.Id == id);
        if (at >= 0) DemoLectures[at] = DemoLectures[at] with { State = state };
        LecturesChanged?.Invoke();
    }
}
