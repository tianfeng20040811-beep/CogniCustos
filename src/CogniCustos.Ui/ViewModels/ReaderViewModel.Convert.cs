using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-24: a Word or PowerPoint file becomes a PDF before it opens. Word needs seconds for that, and on its first start up to
/// half a minute; it used to happen on the window's own thread, so the whole program stood still.
/// </summary>
public sealed partial class ReaderViewModel
{
    private int _opening;

    /// <summary>What to show while Word or PowerPoint is at work; null when it is done.</summary>
    public event Action<string?>? ConvertingChanged;

    /// <summary>Stop: do not open (it failed, with the reason; or, without one, another file was chosen or the open one was closed meanwhile).</summary>
    private async Task<(bool Stop, string? Reason)> ConvertFirstAsync(string path)
    {
        var mine = ++_opening;
        var session = _session;
        var service = _service ??= _factory();
        string? program;
        try { program = service.ConvertsWith(path); }
        catch (Exception) { program = null; } // Open says what is wrong with the file
        if (program is null)
        {
            ConvertingChanged?.Invoke(null); // another file may still be with Word: this one replaces it, its line goes
            return (false, null);
        }

        var words = string.Format(Localizer.Get("Reader.Converting"), program);
        ConvertingChanged?.Invoke(words);
        Status = words;
        string? failure;
        try { failure = await Task.Run(() => service.Convert(path)).ConfigureAwait(true); }
        catch (Exception ex) { failure = Localizer.Reason(ex); }
        if (mine != _opening) return (true, null);

        ConvertingChanged?.Invoke(null);
        if (session != _session)
        {
            if (Status == words) Status = string.Empty;
            return (true, null); // the reader was closed: it does not come back by itself (review 12-23, item 17)
        }

        Status = failure is null ? string.Empty : Localizer.Get("Reader.OpenFailed") + " " + failure;
        return (failure is not null, failure);
    }
}
