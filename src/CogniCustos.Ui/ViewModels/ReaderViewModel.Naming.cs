using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R12: a grey suggested name in the row, with 采用 and 不要.</summary>
public sealed partial class ReaderPageRow
{
    private string? _suggestion;
    private RelayCommand? _use;
    private RelayCommand? _dismiss;

    public string? Suggestion
    {
        get => _suggestion;
        internal set
        {
            if (!Set(ref _suggestion, value)) return;
            OnPropertyChanged(nameof(HasSuggestion));
        }
    }

    public bool HasSuggestion => _suggestion is not null;
    public string SuggestedText => Localizer.Get("Reader.Names.Suggested");
    public string UseText => Localizer.Get("Reader.Names.Use");
    public string DismissText => Localizer.Get("Reader.Names.Dismiss");
    public RelayCommand UseSuggestionCommand => _use ??= new RelayCommand(() => _owner.UseSuggestion(this));
    public RelayCommand DismissSuggestionCommand => _dismiss ??= new RelayCommand(() => _owner.DismissSuggestion(this));
}

/// <summary>
/// Design 27, R10–R13: "让 AI 起名" only when pressed. Pages without a name in the open groups (all pages when not grouped),
/// from the current page's group on, at most 40, ten per call; suggestions only, nothing changes until the student uses one.
/// </summary>
public sealed partial class ReaderViewModel
{
    public const int NamingMax = 40;
    public const int NamingBatch = 10;

    private CancellationTokenSource? _namingCts;
    private bool _isNaming;
    private (int First, int Last) _namingPages;
    private RelayCommand? _suggestNames;
    private RelayCommand? _cancelNaming;
    private RelayCommand? _useAll;
    private RelayCommand? _dismissAll;

    public bool IsNaming
    {
        get => _isNaming;
        private set
        {
            if (!Set(ref _isNaming, value)) return;
            NamingChanged();
        }
    }

    public bool CanSuggestNames => MarksReady && !_isNaming && NamingPages().Count > 0;
    public string SuggestNamesText => Localizer.Get("Reader.Names.Suggest");
    public string NamingText => string.Format(Localizer.Get("Reader.Names.Naming"), _namingPages.First, _namingPages.Last);
    public string CancelNamingText => Localizer.Get("Reader.Names.Cancel");
    public int SuggestionCount => _pageRows.Count(r => r.HasSuggestion);
    public bool HasSuggestions => SuggestionCount > 0;
    public string UseAllText => string.Format(Localizer.Get("Reader.Names.UseAll"), SuggestionCount);
    public string DismissAllText => Localizer.Get("Reader.Names.DismissAll");

    public RelayCommand SuggestNamesCommand => _suggestNames ??= new RelayCommand(() => _ = SuggestNamesAsync(), () => CanSuggestNames);
    public RelayCommand CancelNamingCommand => _cancelNaming ??= new RelayCommand(() => _namingCts?.Cancel());
    public RelayCommand UseAllSuggestionsCommand => _useAll ??= new RelayCommand(UseAllSuggestions);
    public RelayCommand DismissAllSuggestionsCommand => _dismissAll ??= new RelayCommand(DismissAllSuggestions);

    /// <summary>R10: the pages to name, in order.</summary>
    internal List<int> NamingPages()
    {
        IEnumerable<ReaderPageRow> rows = _pageRows;
        if (_groups.Count > 0)
        {
            var start = _groups.FindIndex(g => g.First <= _currentPage && _currentPage <= g.Last);
            var open = _groups.Skip(Math.Max(0, start)).Where(g => g.IsExpanded).ToList();
            rows = _pageRows.Where(r => open.Any(g => g.First <= r.Page && r.Page <= g.Last));
        }

        return rows.Where(r => !r.HasName && !r.HasSuggestion).Select(r => r.Page).Take(NamingMax).ToList();
    }

    /// <summary>R10–R13: ten pages per call; A10 while it runs; A14 with no model, A13 when nothing came back.</summary>
    public async Task SuggestNamesAsync()
    {
        if (_service is not { } service || _isNaming) return;
        var pages = NamingPages();
        if (pages.Count == 0) return;
        var session = _session;
        _namingCts?.Dispose();
        _namingCts = new CancellationTokenSource();
        var ct = _namingCts.Token;
        IsNaming = true;
        var got = 0;
        var noModel = false;
        try
        {
            for (var i = 0; i < pages.Count; i += NamingBatch)
            {
                var batch = pages.Skip(i).Take(NamingBatch).ToList();
                _namingPages = (batch[0], batch[^1]);
                OnPropertyChanged(nameof(NamingText));
                var names = await Task.Run(() => service.SuggestPageNamesAsync(batch, ct), ct).ConfigureAwait(true);
                if (session != _session) return;
                if (names is null)
                {
                    noModel = true;
                    break;
                }

                foreach (var (page, name) in names)
                {
                    var row = _pageRows.FirstOrDefault(r => r.Page == page);
                    if (row is null || row.HasName || !batch.Contains(page)) continue;
                    var clipped = ClipPageName(name);
                    if (clipped.Length == 0) continue;
                    row.Suggestion = clipped;
                    got++;
                }

                NamingChanged();
            }

            if (noModel) Status = Localizer.Get("Reader.Names.NoModel");
            else if (got == 0) Status = Localizer.Get("Reader.Names.None");
        }
        catch (OperationCanceledException)
        {
            // the suggestions so far stay
        }
        catch (Exception ex)
        {
            if (session == _session) Status = Localizer.Reason(ex);
        }
        finally
        {
            if (session == _session) IsNaming = false;
        }
    }

    internal void UseSuggestion(ReaderPageRow row)
    {
        if (row.Suggestion is not { } name) return;
        row.Suggestion = null;
        row.Name = name;
        MarksChanged();
        NamingChanged();
    }

    internal void DismissSuggestion(ReaderPageRow row)
    {
        row.Suggestion = null;
        NamingChanged();
    }

    private void UseAllSuggestions()
    {
        var any = false;
        foreach (var row in _pageRows.Where(r => r.HasSuggestion))
        {
            row.Name = row.Suggestion;
            row.Suggestion = null;
            any = true;
        }

        if (any) MarksChanged();
        NamingChanged();
    }

    private void DismissAllSuggestions()
    {
        foreach (var row in _pageRows) row.Suggestion = null;
        NamingChanged();
    }

    /// <summary>Closing the file drops what was not used (R12).</summary>
    private void ResetNaming()
    {
        _namingCts?.Cancel();
        _isNaming = false;
        NamingChanged();
    }

    private void NamingChanged()
    {
        OnPropertyChanged(nameof(IsNaming));
        OnPropertyChanged(nameof(CanSuggestNames));
        OnPropertyChanged(nameof(NamingText));
        OnPropertyChanged(nameof(SuggestionCount));
        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(UseAllText));
        _suggestNames?.RaiseCanExecuteChanged();
    }
}
