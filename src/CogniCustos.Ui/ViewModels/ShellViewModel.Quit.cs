using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 21, Y4: closing the window asks only when something would be lost (an unsaved edit, or work that is running);
/// otherwise it just closes.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>What closing now would lose, one line each, in the order the dialog lists them; empty when nothing would.</summary>
    public IReadOnlyList<string> UnfinishedWork()
    {
        // the states are design 24, Y4's list; the model download and the mail folder field are added (21, Y4: "下载",
        // "设置里正在编辑还没保存的格子")
        var items = new List<string>();
        if (_sandbox is { } notes)
        {
            if (notes.Sections.Any(row => row.IsEditing)) items.Add(Localizer.Get("Quit.Item.Notes"));
            if (notes.IsEditingGuidance) items.Add(Localizer.Get("Quit.Item.Guidance"));
        }

        if (HasUnsavedNote) items.Add(Localizer.Get("Quit.Item.TodayNote")); // review 12-23, 13
        if (Settings.Model.HasUnsavedChanges || Settings.Reader.IsEditing || Settings.EmailRetrieval.CanSaveFolder
            || Advanced.Items.SelectMany(item => item.Rows).Any(row => row.IsDirty))
            items.Add(Localizer.Get("Quit.Item.Settings"));
        if (Settings.Portal.Busy) items.Add(Localizer.Get("Quit.Item.Portal"));
        if (!CanCheckMail) items.Add(Localizer.Get("Quit.Item.Mail"));
        if (Inbox.Concat(PendingPreview).Any(entry => entry.IsDownloading) || _portalDownloads.Values.Any(view => view.IsRunning)
            || Settings.Model.IsBusy || Settings.Model.Roles.Installing)
            items.Add(Localizer.Get("Quit.Item.Download"));
        if (_import is { IsReading: true }) items.Add(Localizer.Get("Quit.Item.Import"));
        if (Lectures.IsRunning) items.Add(Localizer.Get("Quit.Item.Lecture"));
        if (Settings.Storage.IsCopying) items.Add(Localizer.Get("Quit.Item.Storage"));
        if (Settings.Storage.IsDownloading) items.Add(Localizer.Get("Quit.Item.Update"));
        return items;
    }

    /// <summary>
    /// Called by the window when it is asked to close. Nothing would be lost: false, and the window closes. Otherwise the
    /// question opens and true keeps the window; "Quit anyway" runs <paramref name="quit"/>.
    /// </summary>
    public bool AskBeforeQuit(Action quit)
    {
        var items = UnfinishedWork();
        if (items.Count == 0) return false;

        // over whatever is being filled in: "Stay" goes back to it with what was typed
        Dialog.OpenOver(DialogKind.QuitAsk, Localizer.Get("Quit.Title"), string.Join(Environment.NewLine, items.Select(item => "· " + item)),
        [
            new(Localizer.Get("Quit.Stay"), Dialog.CancelCommand, true),
            new(Localizer.Get("Quit.Anyway"), new RelayCommand(() =>
            {
                Dialog.Close();
                quit();
            }), Danger: true),
        ]);
        return true;
    }
}
