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
        Settings.EmailRetrieval.Rules.Use(_source);
        Settings.EmailRetrieval.Rules.Changed += RefreshMailCards; // a card offers 「以后不读」 only for a sender on neither list, and its tag may be gone
        Settings.EmailRetrieval.Important.Changed += RefreshMailCards;
        Settings.EmailRetrieval.Rules.Changed += () =>
        {
            if (MailReport.IsOpen) OpenMailReport();
        };
        MailReport.TrustSender = TrustSender; // design 48, 4-6 d
        MailReport.ProposeReply = (key, title) => _source.ProposeReplyTask(key, title);
        MailReport.RewriteSummary = key => Task.Run(() => _source.RewriteMailSummaryAsync(key));
        MailReport.ReplyMade += ReloadBoards;
        Settings.EmailRetrieval.Important.Changed += () =>
        {
            if (MailReport.IsOpen) OpenMailReport();
        };
    }

    /// <summary>The waiting cards read again: what they say about a sender (the tag, design 48, 4-6 d) comes with the card.</summary>
    private void RefreshMailCards()
    {
        if (Cards is { Count: > 1 }) Cards[1].Refresh();
        RefreshPendingPreview();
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
        try
        {
            // design 48, 4-6 d: after the important senders, the ones the student does not know
            if (await Task.Run(() => _source.MailGuessAsync()).ConfigureAwait(true) > 0) RefreshMailCards();
        }
        catch (Exception)
        {
            // without the tags the cards are as they were; the next read looks again
        }

        // R25: the report follows when it is open
        if (MailReport.IsOpen) OpenMailReport();
    }
}
