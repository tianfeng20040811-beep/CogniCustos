using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 55, R17 (「认日程」): a file of a mail, or the files a card counted (M16), go to the chat as if the student pasted their
/// words there and said 「把里面的安排加进日历」. The program's answer lists the dated items with a button each (or puts the one
/// under To confirm); a picture is read on this computer first, as one sent in the chat is.
/// </summary>
public sealed partial class ShellViewModel
{
    private RelayCommand? _findDatesInMail;

    /// <summary>
    /// R17 beside a card's M16 line: the files R15 and R16 counted for it — the invitation, or the PDF, docx, txt and md
    /// attachments (not pictures in the mail's text).
    /// </summary>
    public RelayCommand FindDatesInMailCommand => _findDatesInMail ??= new RelayCommand(parameter =>
    {
        if (parameter is not InboxEntry { Mail: { } mail }) return;
        var invite = mail.DateFrom?.Kind == MailDateFromKind.InviteMany;
        var files = _source.MailFilesOf(mail.Key)
            .Where(f => f.State == MailFileRowState.Taken && !f.InText
                        && (invite
                            ? f.Kind == MailFileRowKind.Calendar
                            : f.Kind is MailFileRowKind.Pdf or MailFileRowKind.Text || f.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (files.Count == 0)
        {
            SetToast(Localizer.Get("MailFiles.FindDates.NoFiles"));
            return;
        }

        FindDatesIn(files);
    });

    void IMailFileHost.FindDatesInMailFiles(IReadOnlyList<MailFileInfo> files) => FindDatesIn(files);

    /// <summary>The layers over the chat close; the student's line goes in, and the program's answer replaces the pending one.</summary>
    private void FindDatesIn(IReadOnlyList<MailFileInfo> files)
    {
        if (files.Count == 0) return;
        MailViewer.CloseAll();
        MailReport.Close();
        if (Dialog.IsOpen) Dialog.CancelCommand.Execute(null);
        if (MailFilesList.IsOpen) MailFilesList.Close();
        var said = files.Count == 1
            ? string.Format(Localizer.Get("MailFiles.FindDates.Said"), files[0].Name)
            : Localizer.Get("MailFiles.FindDates.Said.Many");
        var language = Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "zh" : "en";
        if (files is [{ Kind: MailFileRowKind.Picture } picture])
        {
            _ = FindDatesInPictureAsync(picture, said, language);
            return;
        }

        AssistantOpen = true;
        var pending = WaitingLine();
        AddTurn(new ChatMessage(ChatRole.User, said), pending);
        var ids = files.Select(f => f.Id).ToList();
        _ = AskAndShowAsync(said, pending, () => _source.FindDatesInMailFilesAsync(ids, said, language));
    }

    /// <summary>
    /// A picture: shown with the student's line as one sent in the chat (turned upright first), read with the seconds counting
    /// and a cancel, then the program's answer (design 07, R9; 22a, G8).
    /// </summary>
    private async Task FindDatesInPictureAsync(MailFileInfo file, string said, string language)
    {
        if (IsReadingImage)
        {
            SetToast(Localizer.Get("MailFiles.FindDates.Busy"));
            return;
        }

        var image = file.Path is { Length: > 0 } path ? MailPictureLoad.Load(path, file.Name) : null;
        if (image?.Png is not { } png)
        {
            SetToast(Localizer.Get("Composer.Image.NotImage"));
            return;
        }

        AssistantOpen = true;
        var question = new ChatMessage(ChatRole.User, said) { Picture = image.Thumbnail, PictureBytes = png };
        var pending = new ChatMessage(ChatRole.Assistant, string.Format(Localizer.Get("Assistant.Image.Reading"), 0), isPending: true)
        {
            CanCancelImage = true,
        };
        AddTurn(question, pending);

        IsReadingImage = true;
        var cancel = _imageCancel = new CancellationTokenSource();
        var started = DateTime.Now;
        DispatcherTimer? timer = null;
        try
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                if (!pending.CanCancelImage) return;
                var seconds = (int)(DateTime.Now - started).TotalSeconds;
                pending.Text = string.Format(Localizer.Get("Assistant.Image.Reading"), seconds)
                               + (seconds >= 5 ? " " + Localizer.Get("Assistant.Image.FirstLoad") : string.Empty);
            };
            timer.Start();
        }
        catch (InvalidOperationException) { /* no dispatcher (tests) */ }

        var progress = new Progress<ImageAskProgress>(p =>
        {
            if (p.Stage != ImageAskStage.Read) return;
            question.PictureText = p.Text;
            question.PictureTruncated = p.Truncated;
            if (!pending.IsPending) return;   // a report posted after the answer arrived must not cover it
            pending.CanCancelImage = false;
            pending.Text = Localizer.Get("Assistant.Thinking");
        });

        try
        {
            await AskAndShowAsync(said, pending, () => _source.FindDatesInMailFilesAsync([file.Id], said, language, png, progress, cancel.Token))
                .ConfigureAwait(true);
        }
        finally
        {
            timer?.Stop();
            image.Release();
            IsReadingImage = false;
            _imageCancel = null;
            pending.CanCancelImage = false;
        }
    }
}
