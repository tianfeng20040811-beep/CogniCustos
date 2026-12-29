using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 27, R41 and R42: a close-reading result kept as an AI summary in the knowledge base.</summary>
public sealed partial class RuntimeShellDataSource
{
    public ReaderNoteSaved SaveReaderNote(ReaderNote note)
    {
        if (KnowledgeStore is not { } store)
            return new ReaderNoteSaved(null, CogniCustos.Ui.Localization.Localizer.Get("Knowledge.Error.Unsupported"));
        try
        {
            // R42: the same name as a document already there gets " 2", " 3", …
            var taken = store.Documents().Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var name = note.Name;
            for (var n = 2; taken.Contains(name); n++) name = note.Name + " " + n;
            var hash = File.Exists(note.FilePath) ? ReaderMarksStore.Hash(note.FilePath)[..16] : "unknown";
            store.Import(new MaterialImport(name, "summary", null, [note.Body], Author: "model",
                SourceRef: "reader:" + hash + "#p" + note.Page, Representation: "summary"));
            return new ReaderNoteSaved(name, null);
        }
        catch (Exception ex)
        {
            return new ReaderNoteSaved(null, PlainErrors.Say(ex));
        }
    }
}
