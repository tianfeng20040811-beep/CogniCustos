using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 48, 4-6 a: mail is read when it arrives. The reminder timer asks the data source, which looks at the ticked mail files once a
/// minute. The cards come in as after any read; a notification goes out only when the window is not in front, and says how many, no more.
/// </summary>
public sealed partial class ShellViewModel
{
    private bool _mailLooking;
    private bool _mailNoticeSent;

    /// <summary>The look that runs, or ran last (tests wait on it).</summary>
    public Task? MailWatchTask { get; private set; }

    /// <summary>A question is being answered: the model has work, and mail can wait for the next look.</summary>
    private bool IsAnswering => Reader.IsAsking || Chat.Any(m => m.IsPending);

    public void TickMailWatch(DateTime now)
    {
        if (_mailLooking || _mailReading || IsAnswering) return;
        _mailLooking = true;
        MailWatchTask = LookForMailAsync(now);
    }

    private async Task LookForMailAsync(DateTime now)
    {
        try
        {
            if (!await _source.MailArrivedAsync(now) || _mailReading || IsAnswering) return; // asked again at the next look
            var read = await ReadMailCoreAsync(arrived: true);
            if (read is { Problem: MailProblem.None, Cards: > 0 }) NotifyNewMail(read.Cards);
        }
        catch (Exception)
        {
            // a look that fails changes nothing; the next one tries again
        }
        finally
        {
            _mailLooking = false;
        }
    }

    private void NotifyNewMail(int cards)
    {
        if (_windowInFront || !NotifyPrefs.SendWindows || !TrayAvailable()) return;
        if (Send(string.Format(Localizer.Get("Mail.Watch.Notice"), cards), Localizer.Get("Mail.Watch.NoticeWhere"))) _mailNoticeSent = true;
    }

    private void WireMailWatch()
    {
        var mail = Settings.EmailRetrieval;
        mail.WatchRequested += on =>
        {
            _source.SetMailWatch(on);
            mail.ShowWatch(_source.MailWatch());
        };
        try
        {
            mail.ShowWatch(_source.MailWatch());
        }
        catch (Exception)
        {
            mail.ShowWatch(false);
        }
    }
}
