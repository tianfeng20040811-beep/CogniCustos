using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 27, R7 and 5.2: page names and flags in &lt;Root&gt;\state\reader-marks.json, keyed by the file's SHA-256.</summary>
public sealed partial class RuntimeShellDataSource
{
    private ReaderMarksStore? _readerMarks;

    private ReaderMarksStore ReaderMarksStore => _readerMarks ??= new ReaderMarksStore(_rt.Root);

    public ReaderPageMarks? ReaderMarks(string path, int pageCount)
    {
        try
        {
            var hash = ReaderMarksStore.Hash(path);
            var marks = ReaderMarksStore.Get(hash, pageCount);
            return new ReaderPageMarks(hash, marks.Names, marks.Flags);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public string? SaveReaderMarks(ReaderPageMarks marks)
    {
        if (marks.FileKey.Length != 64) return "no file key";
        try
        {
            ReaderMarksStore.Save(marks.FileKey, new ReaderFileMarks(marks.Names, marks.Flags));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PlainErrors.Say(ex);
        }
    }
}
