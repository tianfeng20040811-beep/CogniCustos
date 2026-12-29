using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-7: recordings of a lecture into text, reached from "import materials".</summary>
public sealed partial class ShellViewModel
{
    private IReadOnlyList<string> _recordingsNext = [];
    private LecturesViewModel? _lectures;

    public LecturesViewModel Lectures => _lectures ??= new LecturesViewModel(_source, LectureKept, LectureOver);

    /// <summary>The recordings of the last choice: how long each will take, and the consent of those who can be heard.</summary>
    private async Task AskRecordingsAsync()
    {
        var paths = _recordingsNext;
        _recordingsNext = [];
        if (paths.Count > 0) await Lectures.AskAsync(paths).ConfigureAwait(true);
    }

    /// <summary>It took minutes and the student is somewhere else by now; on the knowledge page the row says it.</summary>
    private void LectureOver(LectureRow row)
    {
        if (!IsKnowledgePage) SetToast(string.Format(Localizer.Get(row.HasFailure ? "Lecture.Over.Failed" : "Lecture.Over"), row.Name));
    }

    private void LectureKept(KnowledgeImported stored)
    {
        Navigate(NavPage.Study);
        Study.OpenKnowledge(stored.DocumentId, null);
        Study.Knowledge.Error = string.Empty;
        Study.Knowledge.Notice = string.Format(Localizer.Get("Lecture.Kept"), stored.Name, stored.Passages);
    }
}
