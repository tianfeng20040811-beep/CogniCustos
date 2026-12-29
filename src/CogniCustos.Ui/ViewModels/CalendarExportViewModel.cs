using System.Text;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 49, 6.4: 日历 › 更多 › 导出到手机日历（.ics）. The student picks the days (R1: the next 30, the next 90 or every day
/// ahead; 90 when nothing is changed) and whether class links go in (R5: only when ticked, since the file may be passed on).
/// The page asks where to save; this writes the file and then says what it holds and what it does not do (R6). What goes in
/// is the data source's to decide (Core's IcsWriter): confirmed entries and the deadlines of tasks not done yet (R2).
/// </summary>
public sealed class CalendarExportViewModel : ObservableObject
{
    /// <summary>R1: the three choices in days, today counting; null is every day ahead.</summary>
    private static readonly int?[] Ranges = [30, 90, null];

    private readonly Func<IShellDataSource?> _source;
    private readonly Func<DateTime> _today;
    private int _range = 1;
    private bool _withLinks;
    private int[] _counts = [0, 0, 0];
    private string _problemKey = string.Empty;
    private bool _busy;

    private Func<string>? _note;
    private bool _noteIsError;
    private string? _savedPath;

    public CalendarExportViewModel(Func<IShellDataSource?> source, Func<DateTime> today)
    {
        _source = source;
        _today = today;
        ShowInFolderCommand = new RelayCommand(ShowInFolder);
        CloseNoteCommand = new RelayCommand(() => SetNote(null, false, null));
    }

    public bool Days30 { get => _range == 0; set { if (value) Range = 0; } }

    public bool Days90 { get => _range == 1; set { if (value) Range = 1; } }

    public bool DaysAll { get => _range == 2; set { if (value) Range = 2; } }

    public string Days30Text => string.Format(Localizer.Get("Calendar.Export.Days30"), _counts[0]);

    public string Days90Text => string.Format(Localizer.Get("Calendar.Export.Days90"), _counts[1]);

    public string DaysAllText => string.Format(Localizer.Get("Calendar.Export.DaysAll"), _counts[2]);

    /// <summary>R5: class links go in only when ticked.</summary>
    public bool WithLinks { get => _withLinks; set => Set(ref _withLinks, value); }

    /// <summary>The choices show once the counts were read; when they could not be, the line below says why instead.</summary>
    public bool ShowsChoices => _problemKey.Length == 0;

    /// <summary>The line under the choices: why nothing can be exported now; empty when something can.</summary>
    public string StateText => _problemKey.Length > 0 ? Localizer.Get(_problemKey)
        : _counts[_range] > 0 ? string.Empty
        : Localizer.Get(_counts[2] == 0 ? "Calendar.Export.NoneAhead" : "Calendar.Export.None");

    public bool HasStateText => StateText.Length > 0;

    /// <summary>导出… is pressable: the counts were read, the chosen days hold something, and no save box is open.</summary>
    public bool CanExport => !_busy && _problemKey.Length == 0 && _counts[_range] > 0;

    /// <summary>The line on the calendar page after an export: what was saved and as what, or why not.</summary>
    public string Note => _note?.Invoke() ?? string.Empty;

    public bool HasNote => _note is not null;

    public bool NoteIsError => _noteIsError;

    /// <summary>R6: what a saved file does not do, under the saved line.</summary>
    public bool ShowsSnapshot => _note is not null && !_noteIsError;

    public bool ShowsInFolder => _savedPath is not null;

    public bool ShowsRetry => _note is not null && _noteIsError;

    public RelayCommand ShowInFolderCommand { get; }

    public RelayCommand CloseNoteCommand { get; }

    private DateOnly Today => DateOnly.FromDateTime(_today());

    private int Range
    {
        get => _range;
        set
        {
            if (_range == value) return;
            _range = value;
            OnPropertyChanged(nameof(Days30));
            OnPropertyChanged(nameof(Days90));
            OnPropertyChanged(nameof(DaysAll));
            RaiseState();
        }
    }

    /// <summary>Reads how many entries each choice holds; the page calls it as the panel opens. The choices stay as they were.</summary>
    public void Prepare()
    {
        _problemKey = string.Empty;
        var counts = new int[Ranges.Length];
        try
        {
            for (var i = 0; i < Ranges.Length; i++)
            {
                if (_source()?.ExportCalendar(Today, Ranges[i], withLinks: false, countOnly: true) is not { } export)
                {
                    _problemKey = "Calendar.Error.Unsupported";
                    break;
                }
                counts[i] = export.Count;
            }
        }
        catch (Exception)
        {
            _problemKey = "Calendar.Export.ReadFailed";
        }
        _counts = _problemKey.Length == 0 ? counts : [0, 0, 0];
        OnPropertyChanged(nameof(Days30Text));
        OnPropertyChanged(nameof(Days90Text));
        OnPropertyChanged(nameof(DaysAllText));
        OnPropertyChanged(nameof(ShowsChoices));
        RaiseState();
    }

    /// <summary>
    /// 导出… was pressed: the file for the chosen days, read again now (the calendar may have changed since the panel opened).
    /// Null when there is nothing to save, or while a save box from the first press is still open (53 #11); the page then
    /// opens nothing. Every non-null answer ends in <see cref="SaveTo"/> or <see cref="Cancelled"/>.
    /// </summary>
    public CalendarExport? Begin()
    {
        if (_busy) return null;
        CalendarExport? export;
        try
        {
            export = _source()?.ExportCalendar(Today, Ranges[_range], _withLinks);
        }
        catch (Exception)
        {
            export = null;
        }
        if (export is null)
        {
            SetNote(() => Localizer.Get("Calendar.Export.ReadFailed"), true, null);
            return null;
        }
        if (export.Count == 0)
        {
            Prepare();
            return null;
        }
        _busy = true;
        RaiseState();
        return export;
    }

    /// <summary>The save box was closed without a place: nothing is written and nothing is said.</summary>
    public void Cancelled()
    {
        _busy = false;
        RaiseState();
    }

    /// <summary>
    /// Writes the file as UTF-8 without a byte order mark, through a file beside it, so a failure leaves no half file and does not
    /// touch one that was there (the save box asked before replacing it). Then says what was saved (R6) or why not (25 R5).
    /// </summary>
    public bool SaveTo(string path, CalendarExport export)
    {
        _busy = false;
        RaiseState();
        var part = path + ".part";
        try
        {
            File.WriteAllText(part, export.Text, new UTF8Encoding(false));
            File.Move(part, path, overwrite: true);
        }
        catch (Exception)
        {
            try { File.Delete(part); }
            catch (Exception) { }
            SetNote(() => Localizer.Get("Calendar.Export.SaveFailed"), true, null);
            return false;
        }
        var name = Path.GetFileName(path);
        var count = export.Count;
        SetNote(() => string.Format(Localizer.Get(count == 1 ? "Calendar.Export.Done.One" : "Calendar.Export.Done"), count, name), false, path);
        return true;
    }

    /// <summary>The save box itself failed (no place could be given): said like a failed write.</summary>
    public void SaveFailed()
    {
        _busy = false;
        RaiseState();
        SetNote(() => Localizer.Get("Calendar.Export.SaveFailed"), true, null);
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Days30Text));
        OnPropertyChanged(nameof(Days90Text));
        OnPropertyChanged(nameof(DaysAllText));
        OnPropertyChanged(nameof(Note));
        RaiseState();
    }

    private void ShowInFolder()
    {
        if (_savedPath is not { } path || Path.GetDirectoryName(path) is not { } folder) return;
        _source()?.OpenFolder(folder, path);
    }

    private void SetNote(Func<string>? note, bool isError, string? savedPath)
    {
        _note = note;
        _noteIsError = isError;
        _savedPath = savedPath;
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(HasNote));
        OnPropertyChanged(nameof(NoteIsError));
        OnPropertyChanged(nameof(ShowsSnapshot));
        OnPropertyChanged(nameof(ShowsInFolder));
        OnPropertyChanged(nameof(ShowsRetry));
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(HasStateText));
        OnPropertyChanged(nameof(CanExport));
    }
}
