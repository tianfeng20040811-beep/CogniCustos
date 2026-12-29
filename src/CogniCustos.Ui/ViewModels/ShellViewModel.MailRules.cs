using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 48, 4-6 b and d: 「以后不读这个发件人」 and 「不是」 on a mail card.</summary>
public sealed partial class ShellViewModel
{
    private RelayCommand? _stopReadingSender;

    /// <summary>Parameter: the card. The card itself stays: that mail was read already, and its matter still waits.</summary>
    public RelayCommand StopReadingSenderCommand => _stopReadingSender ??= new RelayCommand(parameter =>
    {
        if (parameter is not InboxEntry { Mail: { SenderAddress.Length: > 0 } mail }) return;
        SetToast(Settings.EmailRetrieval.Rules.NotRead.Add(mail.SenderAddress)
                 ?? string.Format(Localizer.Get("Mail.NotRead.Stopped"), mail.SenderAddress));
    });

    private RelayCommand? _notDoubt;

    /// <summary>4-6 d: 「不是」 beside a tag. Parameter: the card.</summary>
    public RelayCommand NotDoubtCommand => _notDoubt ??= new RelayCommand(parameter =>
    {
        if (parameter is InboxEntry { Mail: { SenderAddress.Length: > 0 } mail }) TrustSender(mail.SenderAddress);
    });

    private void TrustSender(string address) =>
        SetToast(Settings.EmailRetrieval.Rules.Trusted.Add(address) ?? string.Format(Localizer.Get("Mail.Doubt.Trusted"), address));

    private void DecorateStopReading(IReadOnlyList<InboxEntry> entries)
    {
        var mails = entries.Where(e => e.Mail is { SenderAddress.Length: > 0 }).ToList();
        if (mails.Count == 0) return;
        try
        {
            var can = _source.CanStopReading(mails.Select(e => (e.Mail!.SenderName, e.Mail.SenderAddress)).ToList());
            for (var i = 0; i < mails.Count && i < can.Count; i++) mails[i].CanStopReading = can[i];
        }
        catch (Exception)
        {
            // without the lists the cards do not offer it
        }
    }
}
