using System.Collections.ObjectModel;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One old file with a key in plain text: its name and the folder it is in; what is inside is never shown.</summary>
public sealed class OldKeyFileItem(string path)
{
    public string Path { get; } = path;

    public string Name { get; } = System.IO.Path.GetFileName(path);

    public string Folder { get; } = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
}

/// <summary>
/// Design 45, 1-4 (R7): the notice on Settings › 隐私设置 about files an earlier version left with a key that is not encrypted. Looked
/// for when the app starts and when the section opens, off the interface's thread (an old folder can be on a slow disk); nothing is
/// shown when there is none. 「删掉这些文件」 asks once more, and only the files on screen at that moment are deleted.
/// </summary>
public sealed class OldKeyFilesViewModel : ObservableObject
{
    private IShellDataSource? _source;
    private bool _armed;
    private bool _busy;
    private int _turn;
    private (string Key, int Count)[] _said = [];

    public OldKeyFilesViewModel()
    {
        DeleteCommand = new RelayCommand(() => _ = DeleteAsync(), () => !_busy);
        CancelCommand = new RelayCommand(() => Armed = false);
    }

    public void Attach(IShellDataSource source)
    {
        _source = source;
        _ = ReadAsync();
    }

    public ObservableCollection<OldKeyFileItem> Files { get; } = [];

    public bool HasFiles => Files.Count > 0;

    /// <summary>The block is there while there is something to delete, or to say about what was deleted.</summary>
    public bool IsShown => HasFiles || HasMessage;

    public string Header => Localizer.Get("OldKeys.Header");

    /// <summary>「这 {0} 个旧文件里有没加密的密钥。」</summary>
    public string Text => string.Format(Localizer.Get(Files.Count == 1 ? "OldKeys.Text.One" : "OldKeys.Text"), Files.Count);

    public string Note => Localizer.Get("OldKeys.Note");

    public RelayCommand DeleteCommand { get; }

    public RelayCommand CancelCommand { get; }

    public string DeleteText => Localizer.Get(_armed ? "OldKeys.DeleteConfirm" : "OldKeys.Delete");

    public string CancelText => Localizer.Get("CloudAccounts.Cancel");

    public string WarnText => Localizer.Get("OldKeys.Warn");

    public bool Armed
    {
        get => _armed;
        private set
        {
            if (Set(ref _armed, value)) OnPropertyChanged(nameof(DeleteText));
        }
    }

    public string Message => string.Join(" ", _said.Select(s => string.Format(Localizer.Get(s.Key), s.Count)));

    public bool HasMessage => _said.Length > 0;

    /// <summary>The section was left: not half way through a deletion when the student comes back.</summary>
    public void Left()
    {
        Armed = false;
        Say();
    }

    public async Task ReadAsync()
    {
        if (_source is not { } source || _busy) return;
        var turn = ++_turn;
        IReadOnlyList<string> found;
        try
        {
            found = await Task.Run(source.OldKeyFilesAsync).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return; // looked for again when the section opens
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (turn == _turn && !_busy) Show(found);
        });
    }

    private void Show(IReadOnlyList<string> found)
    {
        if (found.SequenceEqual(Files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase)) return;
        // another list than the one the first press was for
        Armed = false;
        Files.Clear();
        foreach (var path in found) Files.Add(new OldKeyFileItem(path));
        NotifyList();
    }

    private async Task DeleteAsync()
    {
        if (_source is not { } source || _busy || !HasFiles) return;
        if (!_armed)
        {
            Say();
            Armed = true;
            return;
        }

        Armed = false;
        SetBusy(true);
        var listed = Files.Select(f => f.Path).ToList();
        var deleted = 0;
        var left = listed.Count;
        IReadOnlyList<string>? now = null;
        try
        {
            (deleted, left) = await Task.Run(() => source.DeleteOldKeyFilesAsync(listed)).ConfigureAwait(false);
            now = await Task.Run(source.OldKeyFilesAsync).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // what is left is said below
        }

        Dispatcher.UIThread.Post(() =>
        {
            _turn++;
            SetBusy(false);
            if (now is not null) Show(now);
            var said = new List<(string, int)>();
            if (deleted > 0) said.Add((deleted == 1 ? "OldKeys.Done.One" : "OldKeys.Done", deleted));
            if (left > 0) said.Add((left == 1 ? "OldKeys.Left.One" : "OldKeys.Left", left));
            Say([.. said]);
        });
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        DeleteCommand.RaiseCanExecuteChanged();
    }

    private void Say(params (string Key, int Count)[] said)
    {
        _said = said;
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(HasMessage));
        OnPropertyChanged(nameof(IsShown));
    }

    private void NotifyList()
    {
        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(IsShown));
        OnPropertyChanged(nameof(Text));
    }

    public void RefreshText() => OnAllPropertiesChanged();
}
