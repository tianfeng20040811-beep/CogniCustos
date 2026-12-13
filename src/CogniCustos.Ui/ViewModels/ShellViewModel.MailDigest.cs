using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 28, step 7: the important-senders card, and the sorting round that runs after each read.</summary>
public sealed partial class ShellViewModel
{
    private Task? _mailDigest;

    /// <summary>The running sorting round (tests wait on it); null when none ran.</summary>
    public Task? MailDigestTask => _mailDigest;

    private void WireImportantSenders()
    {
        Settings.EmailRetrieval.Important.Use(_source);
        MailReport.ProposeReply = (key, title) => _source.ProposeReplyTask(key, title);
        MailReport.ReplyMade += ReloadBoards;
        Settings.EmailRetrieval.Important.Changed += () =>
        {
            if (MailReport.IsOpen) OpenMailReport();
        };
    }

    /// <summary>R14: after a read, in the background; cards never wait for it. The progress goes to the settings card.</summary>
    public void StartMailDigest()
    {
        if (_mailDigest is { IsCompleted: false }) return;
        _mailDigest = RunMailDigestAsync();
    }

    private async Task RunMailDigestAsync()
    {
        var important = Settings.EmailRetrieval.Important;
        try
        {
            var progress = new Progress<(int Done, int Total)>(p =>
                important.ShowProgress(p.Total > 0 && p.Done < p.Total ? string.Format(Localizer.Get("Mail.Digest.Progress"), p.Done, p.Total) : string.Empty));
            await Task.Run(() => _source.MailDigestAsync(progress)).ConfigureAwait(true);
        }
        catch (Exception)
        {
            // a round that fails leaves the rule categories; the next read tries again
        }

        important.ShowProgress(string.Empty);
        important.Reload();
        // R25: the report follows when it is open
        if (MailReport.IsOpen) OpenMailReport();
    }
}
