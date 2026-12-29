using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 49, 5-2 R9: a mail's summary was written before the language changed. It is left as it is, with one button under it to
/// write it again in the language of the interface; nothing is written again by itself.
/// </summary>
public sealed class MailSummaryRewrite : ObservableObject
{
    private readonly string _key;
    private readonly Func<string, Task<MailListedInfo?>> _rewrite;
    private readonly Action<MailListedInfo> _done;
    private bool _busy;
    private bool _failed;

    public MailSummaryRewrite(string key, MailListedInfo info, Func<string, Task<MailListedInfo?>> rewrite, Action<MailListedInfo> done)
    {
        _key = key;
        Info = info;
        _rewrite = rewrite;
        _done = done;
        Command = new RelayCommand(() => _ = RunAsync(), () => !_busy);
    }

    public MailListedInfo Info { get; private set; }
    public RelayCommand Command { get; }

    /// <summary>There is a summary, its language is known, and the interface is in another one now.</summary>
    public bool IsShown => Info is { SummaryState: MailSummaryState.Ready, Summary.Length: > 0, SummaryLanguage: { } written } && written != Localizer.Current;

    public string Text => Localizer.Get("Mail.Sum.Rewrite");
    public string State => Localizer.Get(_busy ? "Mail.Sum.Rewriting" : "Mail.Sum.Rewrite.Failed");
    public bool HasState => _busy || _failed;
    public bool IsIdle => !_busy;

    public async Task RunAsync()
    {
        if (_busy) return;
        Show(busy: true, failed: false);
        MailListedInfo? now = null;
        try
        {
            now = await _rewrite(_key).ConfigureAwait(true);
        }
        catch (Exception)
        {
            // the old summary stays and the line below says so
        }

        if (now is not null) Info = now;
        Show(busy: false, failed: now is null);
        if (now is not null) _done(now);
    }

    private void Show(bool busy, bool failed)
    {
        _busy = busy;
        _failed = failed;
        foreach (var name in new[] { nameof(IsShown), nameof(State), nameof(HasState), nameof(IsIdle) }) OnPropertyChanged(name);
        Command.RaiseCanExecuteChanged();
    }
}
