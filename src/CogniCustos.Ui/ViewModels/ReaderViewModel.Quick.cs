using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 14: the quick bar under the ask box. The reader still never touches a data source: the actions come
/// through <see cref="LoadQuickActions"/>, Settings through <see cref="OpenQuickSettings"/>, the study log through
/// <see cref="QuestionAnswered"/>.
/// </summary>
public sealed partial class ReaderViewModel
{
    private int _session;
    private CancellationTokenSource? _actionCts;
    private string _busyText = string.Empty;
    private string _notice = string.Empty;
    private bool _manageArmed;
    private RelayCommand? _manageQuick;

    /// <summary>Design 14, 5.5 (P2): the map panel.</summary>
    public MindMapViewModel MapView { get; } = new();

    private RelayCommand? _openMap;

    /// <summary>"看导图" under a map result (parameter: the exchange).</summary>
    public RelayCommand OpenMapCommand => _openMap ??= new RelayCommand(p =>
    {
        if (p is ReaderExchange { IsMap: true } exchange) MapView.Open(exchange);
    });

    public string OpenMapText => Localizer.Get("Reader.Map.Open");

    /// <summary>Set by the shell: the quick actions as the settings hold them now.</summary>
    public Func<IReadOnlyList<ReaderQuickAction>>? LoadQuickActions { get; set; }

    /// <summary>Set by the shell: go to Settings › Point read (this closes the reader).</summary>
    public Action? OpenQuickSettings { get; set; }

    public ObservableCollection<ReaderQuickButton> QuickButtons { get; } = [];

    public bool HasQuickButtons => QuickButtons.Count > 0;

    public bool NoQuickButtons => QuickButtons.Count == 0;

    public bool SelectionHasText => !string.IsNullOrWhiteSpace(_selectionText);

    public bool CanRunQuick => _isOpen && _hasSelection && (SelectionHasText || CanReadBoxPicture) && !_isAsking;

    /// <summary>"正在生成：深度解析…"; empty when nothing runs.</summary>
    public string BusyText
    {
        get => _busyText;
        private set
        {
            if (!Set(ref _busyText, value)) return;
            OnPropertyChanged(nameof(FooterText));
            OnPropertyChanged(nameof(HasFooter));
        }
    }

    /// <summary>A neutral line: "已复制。", "已导出到 …".</summary>
    public string Notice
    {
        get => _notice;
        private set
        {
            if (!Set(ref _notice, value)) return;
            OnPropertyChanged(nameof(FooterText));
            OnPropertyChanged(nameof(HasFooter));
        }
    }

    public string FooterText => _busyText.Length > 0 ? _busyText : _notice;

    public bool HasFooter => FooterText.Length > 0;

    /// <summary>R41: the gear's first press while an answer is being written: leaving stops it.</summary>
    public bool ManageArmed
    {
        get => _manageArmed;
        private set
        {
            if (!value) _leaveArmed = false;
            if (!Set(ref _manageArmed, value)) return;
            OnPropertyChanged(nameof(ManageNotArmed));
        }
    }

    public bool ManageNotArmed => !_manageArmed;

    public string ManageTip => Localizer.Get("Reader.Quick.Manage");

    public string ManageArmedText => Localizer.Get("Reader.Quick.Manage.Armed");

    private bool _leaveArmed;

    /// <summary>What lies open beside the page (the course plan's list) and would close with it: false when it asks first, in its own words.</summary>
    public Func<bool>? BesideReady { get; set; }

    /// <summary>A request is running. Finished results come back with the file (ReaderViewModel.Kept.cs), so leaving loses none.</summary>
    private bool WouldLose => _isAsking;

    /// <summary>
    /// Review 12-23, item 23: the gear's question for every other way out (Esc, the navigation, the top bar, another file). The first
    /// time it says what would be lost and returns false; pressed again, or with nothing to lose, true.
    /// </summary>
    public bool ReadyToLeave()
    {
        if (_isOpen && BesideReady?.Invoke() == false) return false;
        if (!_isOpen || !WouldLose || _leaveArmed) return true;
        _leaveArmed = true;
        Status = Localizer.Get("Reader.Leave.Warn");
        return false;
    }

    public RelayCommand ManageQuickCommand => _manageQuick ??= new RelayCommand(() =>
    {
        if (WouldLose && !_manageArmed)
        {
            ManageArmed = true;
            Status = Localizer.Get("Reader.Quick.Manage.Warn");
            return;
        }

        ManageArmed = false;
        OpenQuickSettings?.Invoke();
    });

    /// <summary>Rebuilds the bar from the settings (shown actions only, in their order).</summary>
    public void ReloadQuickActions()
    {
        IReadOnlyList<ReaderQuickAction> actions;
        try
        {
            actions = LoadQuickActions?.Invoke() ?? ReaderActionDefaults.Set().Actions;
        }
        catch
        {
            actions = ReaderActionDefaults.Set().Actions;
        }

        QuickButtons.Clear();
        var number = 0;
        foreach (var action in actions.Where(a => !a.Hidden))
        {
            number++;
            // 12-10 walk-through ruling: with nothing boxed a press is still taken, to say what to do first
            QuickButtons.Add(new ReaderQuickButton(action, number <= 9 ? number : 0, () => CanRunQuick || NeedsBoxFirst, RunQuickAsync) { ShowNumber = KeysOnPage });
        }

        OnPropertyChanged(nameof(HasQuickButtons));
        OnPropertyChanged(nameof(NoQuickButtons));
    }

    /// <summary>Every button asks again whether it can run (selection, text, a request in progress).</summary>
    private void QuickStateChanged()
    {
        OnPropertyChanged(nameof(CanRunQuick));
        OnPropertyChanged(nameof(SelectionHasText));
        foreach (var button in QuickButtons) button.RunCommand.RaiseCanExecuteChanged();
    }

    /// <summary>The view calls it after copy or export.</summary>
    public void SayNotice(string text) => Notice = text;

    /// <summary>The view says a copy or export failed.</summary>
    public void SayProblem(string text) => Status = text;

    /// <summary>P3: the number keys. True when an action was started.</summary>
    public bool RunQuickByNumber(int number)
    {
        var button = QuickButtons.FirstOrDefault(b => b.Number == number);
        if (button is null || !CanRunQuick) return false;
        _ = RunQuickAsync(button);
        return true;
    }

    /// <summary>12-10 walk-through ruling: nothing is boxed yet, so a quick button only says to box a part first.</summary>
    private bool NeedsBoxFirst => _isOpen && !_hasSelection && !_isAsking;

    private string _quickHint = string.Empty;

    /// <summary>"先在页面上框一段", above the quick bar; gone once something is boxed.</summary>
    public string QuickHint
    {
        get => _quickHint;
        private set
        {
            if (!Set(ref _quickHint, value)) return;
            OnPropertyChanged(nameof(HasQuickHint));
        }
    }

    public bool HasQuickHint => _quickHint.Length > 0;

    public async Task RunQuickAsync(ReaderQuickButton button)
    {
        if (NeedsBoxFirst)
        {
            QuickHint = Localizer.Get("Reader.Quick.SelectFirst");
            return;
        }

        if (_service is null || !CanRunQuick) return;

        var session = _session;
        var page = _currentPage;
        var (x0, y0, x1, y1) = _selection;
        var excerpt = SelectionText;
        var title = Title;

        ManageArmed = false;
        Status = string.Empty;
        Notice = string.Empty;
        IsAsking = true;
        button.IsRunning = true;
        BusyText = string.Format(Localizer.Get("Reader.Quick.Running"), button.FullName);

        StopMarking(); // the new question goes first
        _hintCts?.Cancel();
        LookInBooks(button.Id, excerpt); // design 46, 2-4 R7
        try
        {
            var service = _service;
            var result = await UntilStoppedAsync(ct => service.RunActionAsync(page, x0, y0, x1, y1, button.Id, ct)).ConfigureAwait(true);
            if (session != _session) return; // closed, or another file: drop it

            if (!result.IsOk)
            {
                var why = result.Message.Length > 0 ? result.Message : Localizer.Get("Reader.Quick.Status." + result.Status);
                Status = Localizer.Get("Reader.Quick.Failed") + " " + why;
                return;
            }

            var exchange = BuildQuickExchange(page, title, button, result, excerpt, (x0, y0, x1, y1));
            exchange.AddToReviewCommand = new RelayCommand(() => _ = AddToReviewAsync(exchange));
            HandBookTerms(exchange);
            Exchanges.Add(exchange);
            var lookUp = WireEvidence(exchange); // design 27, R20 and R28
            WireNote(exchange); // design 27, R40
            WireTranslate(exchange); // design 23, S10
            OnPropertyChanged(nameof(HasExchanges));
            // user test 12-06 (#5): a mind map opens as the picture first; the outline stays in the log as the text version
            if (exchange.IsMap) MapView.Open(exchange);
            ExchangeAdded?.Invoke(this, exchange);
            QuestionAnswered?.Invoke(this, exchange); // the shell records StudyAsked(path, page, name)
            _ = MarkAsync(exchange, HintAsync(exchange, lookUp)); // design 47, 3-2, then design 50, C12: one question at a time
        }
        catch (OperationCanceledException) when (session != _session || _stopping)
        {
            SayStopped(session);
        }
        catch (Exception ex)
        {
            if (session == _session) Status = Localizer.Get("Reader.Quick.Failed") + " " + WhyNot(ex);
        }
        finally
        {
            if (session == _session)
            {
                IsAsking = false;
                button.IsRunning = false;
                BusyText = string.Empty;
            }
        }
    }

    /// <summary>A new result in the log: the view scrolls to its first line.</summary>
    public event EventHandler<ReaderExchange>? ExchangeAdded;

    private static ReaderExchange BuildQuickExchange(int page, string title, ReaderQuickButton button, ReaderActionResult result, string excerpt,
        (double, double, double, double) box = default) =>
        BuildQuickExchange(page, title, button.Id, button.FullName, button.Form, result, excerpt, box);

    /// <summary>Design 27, R81: the same from an action's id, name and form (a map drawn again in another language).</summary>
    private static ReaderExchange BuildQuickExchange(int page, string title, string actionId, string actionName, string form,
        ReaderActionResult result, string excerpt, (double, double, double, double) box)
    {
        var notes = new List<string>();
        if (result.Note.Length > 0) notes.Add(result.Note);
        MindMapParse? map = null;
        var isFlow = false;
        // design 27, R71: a text result keeps its marks only when they pass the rules
        var answer = form is ReaderActionForms.Map or ReaderActionForms.Flow ? result.Text : ReaderHighlights.Clean(result.Text);
        if (form == ReaderActionForms.Flow)
        {
            // design 33, R55 and R56: 3 to 6 steps under Q1, drawn as a flow; fewer is shown as the model wrote it (Q6)
            if (AnswerFlow.Parse(result.Text) is { } steps)
            {
                map = AnswerFlow.ToMap(steps, Localizer.Get("Reader.Quick.Name." + ReaderActionIds.Approach));
                answer = AnswerFlow.ToList(map);
                isFlow = true;
            }
            else notes.Add(Localizer.Get("Reader.Flow.Unparsed"));
            if (result.HiddenNumbers > 0) notes.Add(string.Format(Localizer.Get("Reader.Flow.Hidden"), result.HiddenNumbers));
        }

        if (form == ReaderActionForms.Map)
        {
            var bare = System.IO.Path.GetFileNameWithoutExtension(title);
            if (bare.Length > 30) bare = bare[..30];
            map = MindMapOutline.Parse(result.Text, bare + " · " + string.Format(Localizer.Get("Review.Page"), page));
            if (map is null) notes.Add(Localizer.Get("Reader.Map.Unparsed"));
            else
            {
                answer = MindMapOutline.ToMarkdown(map.Root);
                if (map.Trimmed) notes.Add(string.Format(Localizer.Get("Reader.Map.Trimmed"), MindMapOutline.MaxNodes));
            }
        }

        if (result.UsedChars < result.SelectionChars)
            notes.Add(string.Format(Localizer.Get("Reader.Quick.Clipped"), result.SelectionChars, result.UsedChars));

        return new ReaderExchange(page, actionName, answer, excerpt)
        {
            ActionId = actionId,
            DocumentTitle = title,
            Map = map,
            IsFlow = isFlow,
            HiddenNumbers = result.HiddenNumbers,
            InitialNotes = notes,
            TranslateToInit = result.TranslateTo.Length > 0 ? result.TranslateTo : null,
            Box = box,
            ModelId = result.ModelId,
            Cloud = result.Cloud,
            // design 27, R21; design 33, R58: an answer approach is looked up step by step (nothing when it is not a flow)
            Points = form != ReaderActionForms.Flow ? ReaderItems.Split(result.Text, actionId, form)
                : isFlow && map is not null ? map.Root.Children.Select(s => s.Text).ToList() : [],
        };
    }

    private bool _pageFocused;

    /// <summary>User test 12-06 (#16): the page holds the keyboard (set by the view on focus changes).</summary>
    public bool PageFocused
    {
        get => _pageFocused;
        set
        {
            if (!Set(ref _pageFocused, value)) return;
            ShowKeyNumbers();
        }
    }

    /// <summary>A box is drawn and the page has the keys: the digits run the quick actions.</summary>
    public bool KeysOnPage => HasSelection && _pageFocused;

    /// <summary>The small numbers on the quick buttons follow <see cref="KeysOnPage"/>.</summary>
    public void ShowKeyNumbers()
    {
        foreach (var button in QuickButtons) button.ShowNumber = KeysOnPage;
        OnPropertyChanged(nameof(KeysOnPage));
    }
}
