using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 14: the reader's quick bar reads the student's actions through the shell, and its gear opens Settings.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>A list that cannot be read is no reason to say a thing is gone.</summary>
    private static bool StillThere(Func<bool> look)
    {
        try { return look(); }
        catch (Exception) { return true; }
    }

    private void WireReaderActions()
    {
        Reader.LoadQuickActions = () =>
        {
            try
            {
                return _source.ReaderActions().Actions;
            }
            catch
            {
                return ReaderActionDefaults.Set().Actions;
            }
        };
        // design 27, R41 and R44: a result kept in the knowledge base; its page shows it at once
        Reader.SaveNote = note =>
        {
            var saved = _source.SaveReaderNote(note);
            if (saved.Name is not null) Study.Knowledge.Refresh();
            return saved;
        };
        Reader.OpenMaterial = (id, page) => _ = OpenKnowledgeAsync(id, page); // design 46, 2-4 R7
        // design 53, row 30: a result that comes back with its file says "added" only while that is so
        Reader.OnReviewSheet = (path, exchange) => StillThere(() => _source.ReviewItems()
            .Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase) && i.Page == exchange.Page && i.Question == exchange.Question));
        Reader.InKnowledge = name => StillThere(() => _source.KnowledgeDocuments().Any(d => d.Name == name));
        // design 23, S10: the reader's translate button goes the chat's way
        Reader.TranslateAnswer = (answer, to, model) => _source.TranslateAnswerAsync(answer, to, model);
        // design 27, R31: E12, read when a result comes
        Reader.LoadAutoEvidence = () =>
        {
            try
            {
                return _source.ReaderActions().Preferences.AutoEvidence;
            }
            catch
            {
                return true;
            }
        };
        // design 27, R80: the map's language, read and kept with the reading preferences
        Reader.LoadReadingPreferences = () =>
        {
            try
            {
                return _source.ReaderActions().Preferences;
            }
            catch
            {
                return null;
            }
        };
        Reader.SaveMapLanguage = language =>
        {
            try
            {
                var prefs = _source.ReaderActions().Preferences;
                return _source.SaveReadingPreferences(prefs with { MapLanguage = language });
            }
            catch (Exception ex)
            {
                return Localizer.Reason(ex);
            }
        };
        // opening Settings closes the reader (ToggleSettings does it)
        Reader.OpenQuickSettings = () => OpenSettingsSection("Section.Reader");
        Settings.Reader.Attach(_source, () => Reader.ReloadQuickActions());
    }
}
