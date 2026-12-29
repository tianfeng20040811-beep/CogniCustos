using System;
using System.IO;
using System.Linq;
using System.Text;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R40 and R44: 存进知识库 beside 加入复习表; pressing it is the consent; once per result.</summary>
public sealed partial class ReaderExchange
{
    private bool _kbSaving;
    private string? _kbName;

    public bool CanSaveToKnowledge => _kbName is null;
    public bool SavedToKnowledge => _kbName is not null;
    public bool KnowledgeButtonEnabled => !_kbSaving;
    public string KnowledgeButtonText => Localizer.Get(_kbSaving ? "Reader.Kb.Saving" : "Reader.Kb.Save");
    public string KnowledgeSavedText => Localizer.Get("Reader.Kb.Saved");
    public string KnowledgeSavedNote => _kbName is null ? string.Empty : string.Format(Localizer.Get("Reader.Kb.SavedNote"), _kbName);
    public RelayCommand? SaveToKnowledgeCommand { get; internal set; }

    internal string KnowledgeName => _kbName ?? string.Empty;

    /// <summary>It was removed from the knowledge base: the button is there again.</summary>
    internal void LeftKnowledge()
    {
        _kbName = null;
        SetKnowledge(false, null);
    }

    internal void SetKnowledge(bool saving, string? name)
    {
        _kbSaving = saving;
        _kbName = name ?? _kbName;
        OnPropertyChanged(nameof(CanSaveToKnowledge));
        OnPropertyChanged(nameof(SavedToKnowledge));
        OnPropertyChanged(nameof(KnowledgeButtonEnabled));
        OnPropertyChanged(nameof(KnowledgeButtonText));
        OnPropertyChanged(nameof(KnowledgeSavedNote));
    }

    /// <summary>R43 and R46: the file name without extension (30 characters at most), the page, and the action.</summary>
    public string NoteName(string documentTitle)
    {
        var bare = Path.GetFileNameWithoutExtension(documentTitle);
        if (bare.Length > 30) bare = bare[..30];
        // a typed question can be long or have line breaks; a name holds its first 40 characters
        var asked = string.Join(' ', Question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (asked.Length == 0) asked = Localizer.Get("Reader.DefaultQuestion");
        if (Typed && asked.Length > 40) asked = asked[..40] + "…";
        return string.Format(Localizer.Get("Reader.Kb.Name"), bare, Page, asked);
    }

    /// <summary>R43: S3; S5 and the box (300 characters); the result without marks; the sources found; the label.</summary>
    public string NoteBody()
    {
        var bare = Path.GetFileNameWithoutExtension(DocumentTitle);
        var text = new StringBuilder().AppendLine(string.Format(Localizer.Get("Reader.Kb.Head"), bare, Page, Question));
        var box = Excerpt.Replace("\r", "").Trim();
        if (box.Length > 0) text.AppendLine(Localizer.Get("Reader.Kb.Boxed") + (box.Length > 300 ? box[..300] + "…" : box));
        text.AppendLine().AppendLine(ReaderItems.Unmarked(Answer).Trim()).AppendLine();
        foreach (var line in EvidenceRows.Select(r => r.SentenceLine).OfType<string>()) text.AppendLine(line);
        if (HiddenNote.Length > 0) text.AppendLine(HiddenNote);
        return text.Append(EvidenceLabel).ToString();
    }
}

public sealed partial class ReaderViewModel
{
    private string _openPath = string.Empty;

    /// <summary>Set by the shell: keeps a note in the knowledge base and refreshes its page.</summary>
    public Func<ReaderNote, ReaderNoteSaved>? SaveNote { get; set; }

    private void WireNote(ReaderExchange exchange) =>
        exchange.SaveToKnowledgeCommand = new RelayCommand(() => SaveToKnowledge(exchange));

    /// <summary>R40, R44: one save per result; S4 below the button, or S2 with the reason.</summary>
    public void SaveToKnowledge(ReaderExchange exchange)
    {
        if (!exchange.CanSaveToKnowledge || !exchange.KnowledgeButtonEnabled) return;
        if (SaveNote is null)
        {
            Status = Localizer.Get("Reader.Kb.Failed") + Localizer.Get("Knowledge.Error.Unsupported");
            return;
        }

        exchange.SetKnowledge(true, null);
        ReaderNoteSaved saved;
        try
        {
            saved = SaveNote(new ReaderNote(_openPath, exchange.NoteName(exchange.DocumentTitle), exchange.Page, exchange.NoteBody()));
        }
        catch (Exception ex)
        {
            saved = new ReaderNoteSaved(null, Localizer.Reason(ex));
        }

        exchange.SetKnowledge(false, saved.Name);
        if (saved.Name is null) Status = Localizer.Get("Reader.Kb.Failed") + (saved.Failure ?? string.Empty);
    }
}
