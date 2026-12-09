using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 03, F13 and F14: "Not taken" on To confirm, the recycle bin and "what is kept" in the portal settings, the three
/// dialogs, and the check that moves things along (run from the reminder timer; the data source decides when it is due).
/// </summary>
public sealed partial class ShellViewModel
{
    private IReadOnlyList<string> _binIds = [];
    private bool _binAskHasLook;

    public PortalBinViewModel PortalBin { get; } = new();

    private void WirePortalBin()
    {
        PortalBin.PutBackRequested += item => PutBackPortal(item.Row.Ref);
        PortalBin.RestoreRequested += item => PutBackPortal(item.Row.Id.StartsWith("c:", StringComparison.Ordinal) ? item.Row.Id[2..] : item.Row.Id);
        PortalBin.DeleteRequested += item => AskBinDelete([item.Row.Id]);
        PortalBin.PurgeAllRequested += () => AskBinPurge(PortalBin.Bin.Select(b => b.Row.Id).ToList(), withLook: false);
        PortalBin.ClearRequested += AskClearPortalContent;
    }

    /// <summary>Reads what was not taken, the bin and the counts again (after every portal action and on the boards' reload).</summary>
    public void RefreshPortalBin()
    {
        try
        {
            PortalBin.Show(_source.PortalSetAside(), _source.PortalBin(), _source.PortalStored());
        }
        catch (Exception)
        {
            // "Not taken" that cannot be read is simply not shown (5.2)
            PortalBin.Show([], [], PortalStoredInfo.Empty);
        }
    }

    private void PutBackPortal(string reference)
    {
        PortalActionResult result;
        try
        {
            result = _source.PortalPutBack(reference);
        }
        catch (Exception)
        {
            result = new PortalActionResult(false, PortalProblem.Failed);
        }

        ReloadBoards();
        SetToast(result.Ok ? Localizer.Get("Portal.Toast.PutBack")
            : result.Problem == PortalProblem.TaskGone ? Localizer.Get("Portal.Error.TaskGone")
            : result.Problem == PortalProblem.TooLate ? Localizer.Get("Portal.Error.TooLate")
            : Localizer.Get("Portal.Confirm.Failed"));
    }

    private void AskBinDelete(IReadOnlyList<string> ids)
    {
        _binIds = ids;
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.PortalBinDelete, Localizer.Get("Portal.Bin.DeleteTitle"), Localizer.Get("Portal.Bin.DeleteBody"),
            BuildDialogButtons(DialogKind.PortalBinDelete));
    }

    /// <summary>The 30-day question, and 全部清理 (which has no "show me"). Any answer counts as answered (RB-2), so it is noted now.</summary>
    private void AskBinPurge(IReadOnlyList<string> ids, bool withLook, DateTime? oldest = null)
    {
        if (ids.Count == 0) return;
        _binIds = ids;
        _binAskHasLook = withLook;
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        var first = oldest ?? PortalBin.Bin.Select(b => b.Row.BinnedOn).DefaultIfEmpty(_clock().Date).Min();
        Dialog.Open(DialogKind.PortalBinAsk, Localizer.Get("Portal.Bin.AskTitle"),
            string.Format(Localizer.Get("Portal.Bin.AskBody"), ids.Count, first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            BuildDialogButtons(DialogKind.PortalBinAsk));
        if (withLook)
            try { _source.PortalBinAnswered(_clock()); } catch (Exception) { /* asked again next time */ }
    }

    private void AskClearPortalContent()
    {
        var stored = _source.PortalStored();
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.PortalClear, Localizer.Get("Portal.Clear.Title"),
            string.Format(Localizer.Get("Portal.Clear.Body"), stored.Waiting, stored.SetAside, stored.Bin, stored.Pages),
            BuildDialogButtons(DialogKind.PortalClear));
    }

    private IEnumerable<DialogButton> PortalBinButtons(DialogKind kind) => kind switch
    {
        DialogKind.PortalBinDelete =>
        [
            new(Localizer.Get("Portal.Bin.DeleteYes"), new RelayCommand(PurgeChosen), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.PortalBinAsk => _binAskHasLook
            ?
            [
                new(Localizer.Get("Portal.Bin.AskYes"), new RelayCommand(PurgeChosen), true, Danger: true),
                new(Localizer.Get("Portal.Bin.AskNo"), Dialog.CancelCommand),
                new(Localizer.Get("Portal.Bin.AskLook"), new RelayCommand(LookInBin)),
            ]
            :
            [
                new(Localizer.Get("Portal.Bin.AskYes"), new RelayCommand(PurgeChosen), true, Danger: true),
                new(Localizer.Get("Portal.Bin.AskNo"), Dialog.CancelCommand),
            ],
        DialogKind.PortalClear =>
        [
            new(Localizer.Get("Portal.Clear.Yes"), new RelayCommand(ClearPortalContent), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        _ => [],
    };

    private void PurgeChosen()
    {
        FinishDialog();
        var ids = _binIds;
        _binIds = [];
        PortalBin.Working = true;
        PortalActionResult result;
        try
        {
            result = _source.PortalBinDelete(ids);
        }
        catch (Exception)
        {
            result = new PortalActionResult(false, PortalProblem.Failed);
        }
        finally
        {
            PortalBin.Working = false;
        }

        RefreshPortalBin();
        SetToast(result.Ok ? string.Format(Localizer.Get("Portal.Bin.Done"), result.Items) : Localizer.Get("Portal.Bin.Failed"));
    }

    /// <summary>「看看有什么」: Settings, school portal, with the bin open.</summary>
    private void LookInBin()
    {
        FinishDialog();
        OpenSettingsSection("Section.Portal");
        RefreshPortalBin();
        PortalBin.BinOpen = true;
    }

    private void ClearPortalContent()
    {
        FinishDialog();
        PortalActionResult result;
        try
        {
            result = _source.PortalClearContent();
        }
        catch (Exception)
        {
            result = new PortalActionResult(false, PortalProblem.Failed);
        }

        ReloadBoards();
        SetToast(result.Ok ? Localizer.Get("Portal.Clear.Done")
            : result.Problem == PortalProblem.Busy ? PortalText.Problem(PortalProblem.Busy)
            : Localizer.Get("Portal.Bin.Failed"));
    }

    /// <summary>
    /// The portal check (3.8), from the reminder timer: the data source runs it when it is due. Moved cards reload the boards; the
    /// 30-day question opens only when no other dialog is open and the reader is closed (RB-2), else the next tick tries again.
    /// </summary>
    public void TickPortal(DateTime now)
    {
        PortalTickInfo info;
        try
        {
            info = _source.PortalTick(now);
        }
        catch (Exception)
        {
            return;
        }

        if (info.Changed) ReloadBoards();
        ActOnPortalTick(info, now);
        if (info.BinAsk is { } ask && !Dialog.IsOpen && !Reader.IsOpen && ask.Ids.Count > 0)
            AskBinPurge(ask.Ids, withLook: true, ask.Oldest);
    }
}
