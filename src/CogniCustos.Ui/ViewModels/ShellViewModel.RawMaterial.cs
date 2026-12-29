using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Unconfirmed material an answer mentioned (design 06, F6).</summary>
public sealed record UnconfirmedMaterialInfo(string Id, string Title, string Kind);

/// <summary>The original of an unconfirmed piece, read by the application, the first 4000 characters.</summary>
public sealed record RawMaterialInfo(string Id, string Title, string Kind, string Source, DateTime FetchedAt, int Characters,
    string Text, bool Truncated);

/// <summary>"查看：标题" under an answer.</summary>
public sealed class UnconfirmedChip
{
    public UnconfirmedChip(UnconfirmedMaterialInfo info, Action<UnconfirmedChip> open)
    {
        Info = info;
        OpenCommand = new RelayCommand(() => open(this));
    }

    public UnconfirmedMaterialInfo Info { get; }
    public string Label => string.Format(Localizer.Get("Raw.Look"), Info.Title);
    public RelayCommand OpenCommand { get; }
}

/// <summary>
/// Design 06, F6: the dialog that shows an unconfirmed piece the application read (no model in between), with 收进知识库,
/// 不收，以后别提 and 取消. Whichever of the first two, the chip leaves that answer.
/// </summary>
public sealed partial class ShellViewModel
{
    public const int RawPreviewChars = 4000;

    private string? _rawShown;

    private void OpenRawMaterial(UnconfirmedChip chip) => OpenRawById(chip.Info.Id);

    /// <summary>F6 and F10: the same dialog, from a chip under an answer or from a card's detail.</summary>
    private void OpenRawById(string rawId)
    {
        RawMaterialInfo? info;
        try
        {
            info = _source.RawMaterial(rawId);
        }
        catch (Exception)
        {
            info = null;
        }

        if (info is null)
        {
            DropUnconfirmed(rawId);
            SetToast(Localizer.Get("Raw.Gone"));
            return;
        }

        _rawShown = info.Id;
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        var line = string.Format(Localizer.Get("Raw.Line"), info.Kind, info.Source,
            WhenText.Stamp(info.FetchedAt, DateTime.Today), info.Characters);   // design 25, R11 (C11)
        var body = line + "\n\n" + info.Text + (info.Truncated ? "\n\n" + Localizer.Get("Raw.Truncated") : string.Empty)
                   + "\n\n" + Localizer.Get("Raw.Explain");
        Dialog.Open(DialogKind.RawMaterial, Localizer.Get("Raw.Title"), body, BuildDialogButtons(DialogKind.RawMaterial));
    }

    private IEnumerable<DialogButton> RawMaterialButtons() =>
    [
        new(Localizer.Get("Raw.Accept"), new RelayCommand(() => _ = AcceptRawAsync()), true),
        new(Localizer.Get("Raw.Dismiss"), new RelayCommand(DismissRaw)),
        new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
    ];

    private async Task AcceptRawAsync()
    {
        var id = _rawShown;
        FinishDialog();
        if (id is null) return;
        string? failure;
        try
        {
            failure = await _source.RawAccept(id).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is null)
        {
            DropUnconfirmed(id);
            Study.Knowledge.Refresh();
        }

        SetToast(failure is null ? Localizer.Get("Raw.Accepted") : failure);
    }

    private void DismissRaw()
    {
        var id = _rawShown;
        FinishDialog();
        if (id is null) return;
        bool done;
        try { done = _source.RawDismiss(id); }
        catch (Exception) { done = false; }
        if (done) DropUnconfirmed(id);
        SetToast(Localizer.Get(done ? "Raw.Dismissed" : "Raw.Gone"));
    }

    /// <summary>Takes the chip of that piece out of every answer that shows it.</summary>
    private void DropUnconfirmed(string id)
    {
        foreach (var message in Chat) message.RemoveUnconfirmed(id);
    }
}
