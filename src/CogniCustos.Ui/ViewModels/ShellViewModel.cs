using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// State of the window shell: which drawer / page / panel is open, the reminder line,
/// the board, the settings page and the one dialog surface. Content and actions go
/// through <see cref="IShellDataSource"/>, which the demo fills and the sample binds to
/// the runtime; nothing here touches storage directly.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, ILocalizedViewModel
{

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly DispatcherTimer _reminderTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// Plan B5 / proposal T9: what is due is asked every half minute and shown until dismissed. The dispatcher holds a
    /// running timer, so the timer holds the view model weakly; otherwise every view model ever made stays in memory,
    /// and the interface tests make hundreds (design 50, C15).
    /// </summary>
    private static void TickReminders(ShellViewModel owner)
    {
        var weak = new WeakReference<ShellViewModel>(owner);
        var timer = owner._reminderTimer;
        timer.Tick += (_, _) =>
        {
            if (!weak.TryGetTarget(out var shell)) { timer.Stop(); return; }
            shell.CheckReminders(shell._clock());
            shell.TickStrip(shell._clock());
            shell.TickPortal(shell._clock());   // design 03, 3.8: the data source decides whether the check is due
            shell.TickMailWatch(shell._clock()); // design 48, 4-6 a: so does this one
        };
    }

    private DateTime _seenDay;

    /// <summary>The one clock (design 12, R15): the calendar, the strip, the tasks page and the reminders read it.</summary>
    private readonly Func<DateTime> _clock;

    /// <summary>Reminders closed in this run: they stay away even when the record could not be written (R6).</summary>
    private readonly HashSet<string> _dismissedThisRun = new(StringComparer.Ordinal);

    private bool _menuOpen;
    private bool _futureOpen;
    private bool _settingsOpen;
    private bool _helpOpen;
    private bool _confirming;

    /// <summary>The card whose 确认 still runs: its buttons stay off and it says "正在处理…" (01 section 4).</summary>
    private CardItem? _confirmingItem;

    /// <summary>
    /// The confirmation that is running right now. A portal material card downloads a file, so the
    /// work is not instant; the UI shows "working" and tests wait on this.
    /// </summary>
    public Task? ConfirmationInFlight { get; private set; }
    private string _inputText = string.Empty;
    private string _toast = string.Empty;
    private bool _languageMenuOpen;

    private readonly IShellDataSource _source;
    private DialogOrigin _dialogOrigin;

    /// <summary>Where the open dialog came from: it decides what "confirm" means.</summary>
    private enum DialogOrigin { None, Pending, Note }

    public ShellViewModel(IShellDataSource? source = null, Func<DateTime>? clock = null)
    {
        _clock = clock ?? (() => DateTime.Now);
        _seenDay = _clock().Date;
        _source = source ?? new DemoShellDataSource();
        Settings = new SettingsViewModel(includeDeveloperPreview: _source.IsSample);
        Settings.Privacy.Attach(() => _source.OutboundRecords(PrivacyViewModel.Shown));
        Settings.Privacy.AttachModelCheck(() => Task.Run(_source.OutboundModelCheck), _source.SetOutboundModelCheck);
        Settings.Mcp.Attach(() => Task.Run(_source.McpState), _source.SetMcp);
        Settings.Portal.Files.Attach(_source);
        Settings.Privacy.AttachPortal(() => _source.PortalAccessLog(PrivacyViewModel.PortalShown));
        Settings.Privacy.PortalClearRequested += AskClearPortalLog;
        Settings.Privacy.AttachReadText(() => _source.ReadTextStored());   // design 39, Z3
        Settings.Privacy.ReadTextClearRequested += AskClearReadText;
        WireModelSection();
        WireCloudAccounts();   // design 45, 1-4
        WireSearch();
        Today = new TodayViewModel();
        Calendar = new CalendarViewModel(() => _clock().Date);
        Dialog = new DialogViewModel();
        Reader = new ReaderViewModel(() => _source.CreateReader());
        Reader.ConvertingChanged += ShowConverting;

        // Before flagged text goes to the cloud the user is asked here, on the UI thread, and only
        // their answer releases it (plan C2/C3/C10).
        _source.SetOutboundConsent(AskOutboundAsync);

        // Study page: the reader says what happened, the shell records it and refreshes the page.
        Study = new StudyViewModel(_source, OpenStudyDocumentAsync);
        Study.ViewChanged += FollowStudyView;
        Study.Forgotten += path => Reader.Forget(path);
        Study.ViewChanged += RefreshMailFileTotals; // design 55: the knowledge page's 「邮件里的文件（5）」
        Reader.DocumentOpened += (_, _) =>
        {
            Record(() =>
            {
                _source.StudyOpened(Reader.DocumentPath, Reader.Title, Reader.PageCount);
                _source.StudyPageSeen(Reader.DocumentPath, Reader.CurrentPage);
            });
            Study.Refresh(Reader.DocumentPath);
        };
        Reader.PageShown += (_, page) => Record(() => _source.StudyPageSeen(Reader.DocumentPath, page));
        Reader.QuestionAnswered += (_, exchange) =>
        {
            Record(() => _source.StudyAsked(Reader.DocumentPath, exchange.Page, exchange.Question));
            Study.Refresh();
        };
        Reader.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ReaderViewModel.IsOpen)) return;
            UpdateNavState();
            // back from the reader: the last page has moved on
            if (!Reader.IsOpen) Study.Refresh();
        };
        Study.Refresh();

        WireReaderActions(); // design 14
        Reader.UseLayoutStore(() => _source.ReaderLayout(), layout => _source.SaveReaderLayout(layout)); // user test round 2: the three columns
        Reader.UseMarksStore((path, pages) => _source.ReaderMarks(path, pages), marks => _source.SaveReaderMarks(marks)); // design 27, R7

        // "add to review sheet" in the reader: the press is the user's consent; the shell carries it
        Reader.SaveToReview = draft =>
        {
            (ReviewItem? Item, string? Failure) result;
            try
            {
                result = _source.ReviewAdd(draft);
            }
            catch (Exception ex)
            {
                result = (null, Localizer.Reason(ex));
            }

            if (result.Failure is null) Study.Review.Refresh();
            return result.Failure;
        };
        Study.Review.Refresh();
        Advanced = new AdvancedViewModel(
            save: (row, text) =>
            {
                var result = _source.SavePromptOverride(row.PromptKey, row.SegmentId, text);
                return result;
            },
            reset: row => _source.ResetPromptOverride(row.PromptKey, row.SegmentId),
            tryRun: async item => item.ShowTry(await _source.TryPromptAsync(item.PromptKey).ConfigureAwait(true)));

        // the chevron in the model section tracks "the panel was opened from here"
        Advanced.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AdvancedViewModel.IsOpen) && !Advanced.IsOpen)
                Settings.Model.ResetAdvancedChevron();
        };
        Dialog.RequestClose += () =>
        {
            // the question about closing the window was asked over a dialog being filled in: back to it
            if (Dialog.BackToUnder()) Dialog.RefreshText(BuildDialogButtons);
            else FinishDialog();
        };
        Dialog.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DialogViewModel.Kind)) SayStripButtons();
        };

        ToggleDrawerCommand = new RelayCommand(ToggleMenu);
        ExpandDrawerCommand = new RelayCommand(ToggleFuture);
        PreviewCommand = new RelayCommand(parameter =>
        {
            if (parameter is string state) ShellScenarios.Apply(this, state);
        });
        ToggleSettingsCommand = new RelayCommand(ToggleSettings);
        ToggleHelpCommand = new RelayCommand(ToggleHelp);
        ToggleLanguageCommand = new RelayCommand(() => ApplyLanguage(Localizer.NextLanguage()));
        SetLanguageCommand = new RelayCommand(parameter =>
        {
            if (parameter is string culture) ApplyLanguage(culture);
        });
        ToggleLanguageMenuCommand = new RelayCommand(() => IsLanguageMenuOpen = !IsLanguageMenuOpen);
        GoHomeCommand = new RelayCommand(GoHome);
        SubmitInputCommand = new RelayCommand(SubmitInput);
        MicCommand = new RelayCommand(p => ToggleListening(p as string));   // press to start, press again to stop; "reader": into the reader's box
        CheckMailCommand = new RelayCommand(CheckMail);
        CheckWebCommand = new RelayCommand(() => _ = CheckWebAsync());
        ReadPortalCommand = new RelayCommand(ReadPortalFromInbox);
        CancelPortalDownloadCommand = new RelayCommand(parameter =>
        {
            if (HeadOf(parameter) is { } item) DownloadOf(item)?.Cancel();
        });
        PortalDownloadActionCommand = new RelayCommand(parameter =>
        {
            if (HeadOf(parameter) is { } item) RunPortalDownloadAction(item);
        });

        Cards =
        [
            // 1: compressed calendar — the date title plus the confirmed plan rows.
            new CardViewModel(CardKind.Calendar, "\uE787", BuildCalendar,
                onDateClick: () => Navigate(NavPage.Calendar),
                onAdd: () =>
                {
                    Navigate(NavPage.Calendar);
                    Calendar.OpenForAdd(_clock().Date);
                }),
            // 2: pending items — pink, no "+" in the sketch.
            new CardViewModel(CardKind.Pending, "\uE9D5", BuildPending,
                onItemClick: item => BeginIncoming(item, Cards[1])),
            // 3: note — pale yellow, with "+".
            new CardViewModel(CardKind.Note, "\uE70F", BuildNote,
                onItemClick: item => BeginNote(item, Cards[2]), onAdd: BeginNewNote),
        ];

        // The calendar window writes the user's own entries; the home card re-reads after each write.
        Calendar.Attach(_source, () =>
        {
            Cards[0].Refresh();
            RefreshTimeViews();
        });
        Calendar.InboxRequested += () => Navigate(NavPage.Inbox); // design 12, F13
        Calendar.LinkRequested += AskOpenLink; // design 26
        Calendar.TasksRequested += id =>
        {
            Navigate(NavPage.Tasks);
            Tasks.Reveal(id);
        };
        Calendar.MaterialRequested += (id, page) => _ = OpenKnowledgeAsync(id, page); // design 31, R24

        // Re-layout v2 (plan A8): the calendar is a page, not a floating window.
        Calendar.SetEmbedded(true);

        // proposal UC09: the study plan is the calendar page in "plan mode"; its draft is a
        // pending proposal, so every change to it re-reads the inbox
        StudyPlan = new StudyPlanViewModel(_source);
        StudyPlan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StudyPlanViewModel.IsOpen))
            {
                OnPropertyChanged(nameof(ShowCalendarMonth));
                OnPropertyChanged(nameof(ShowStudyPlan));
            }
        };
        // a block left out or a colour changed: the inbox card and the assistant's small week follow
        StudyPlan.ChoiceChanged += () =>
        {
            Cards[1].Refresh();
            RefreshPlanPictures();
        };
        StudyPlan.Changed += () =>
        {
            Cards[1].Refresh();
            Cards[0].Refresh();
            RefreshTimeViews();
            // the draft keeps its id when it is planned again: the assistant's small weeks follow it
            RefreshPlanPictures();
        };
        StudyPlan.Written += (day, count) =>
        {
            var done = StudyPlanText.Counted("Plan.Done", count, count);
            RefreshTimeViews();
            Calendar.ShowDay(day, done);
            SetToast(done);
            RefreshConfirmed();
            OfferUndo(StudyPlan.WrittenReference); // design 48, 4-3 R7: a plan is the largest group there is
        };
        StudyPlan.GuidanceRequested += () =>
        {
            Navigate(NavPage.Sandbox);
            if (!Sandbox.IsEditingGuidance) Sandbox.EditGuidanceCommand.Execute(null);
        };
        StudyPlan.TasksRequested += () => Navigate(NavPage.Tasks);
        WireCoursePlan(); // design 48, 4-1
        StudyPlan.MaterialRequested += (id, page) => _ = OpenKnowledgeAsync(id, page); // design 31, R24
        StudyPlan.CalendarRequested += next =>
        {
            Navigate(NavPage.Calendar);
            Calendar.ShowDay((next ?? _clock()).Date, string.Empty);
        };
        GoCalendarFromPlanCommand = new RelayCommand(parameter =>
        {
            Navigate(NavPage.Calendar);
            Calendar.ShowDay(parameter is ChatMessage { PlanNext: { } next } ? next.Date : _clock().Date, string.Empty);
        });
        PlanStudyCommand = new RelayCommand(StartStudyPlan);
        OpenStudyPlanCommand = new RelayCommand(OpenStudyPlan);

        // proposal UC06: the tasks page writes the student's own tasks
        Tasks = new TasksViewModel(_source, () => _clock().Date);
        Tasks.Changed += () =>
        {
            RefreshTimeViews();
            UpdateTaskBadge();
        };
        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is NavPage page) Navigate(page);
            else if (parameter is string name && Enum.TryParse<NavPage>(name, out var parsed)) Navigate(parsed);
        });
        NavLearning =
        [
            new NavItem(NavPage.Today, "\uE80F", "Nav.Today", "Ctrl+1", NavigateTo(NavPage.Today)),
            new NavItem(NavPage.Calendar, "\uE787", "Nav.Calendar", "Ctrl+2", NavigateTo(NavPage.Calendar)),
            new NavItem(NavPage.Tasks, "\uE73A", "Nav.Tasks", "Ctrl+3", NavigateTo(NavPage.Tasks)),
            new NavItem(NavPage.Study, "\uE736", "Nav.Study", "Ctrl+4", NavigateTo(NavPage.Study)),
            new NavItem(NavPage.Knowledge, "\uE8F1", "Nav.Knowledge", "Ctrl+5", NavigateTo(NavPage.Knowledge)),
        ];
        NavAi =
        [
            new NavItem(NavPage.Inbox, "\uE9D5", "Nav.Inbox", "Ctrl+6", NavigateTo(NavPage.Inbox)),
            new NavItem(NavPage.Sandbox, "\uE8A5", "Nav.Sandbox", "Ctrl+7", NavigateTo(NavPage.Sandbox)),
        ];
        Cards[1].Items.CollectionChanged += (_, _) => UpdateInboxBadge();
        UpdateNavState();
        UpdateInboxBadge();

        // Today page (visual unification): the 7-day strip, the summary line, inline decisions,
        // and an assistant panel that stays closed until it is asked something.
        ToggleAssistantCommand = new RelayCommand(() => AssistantOpen = !AssistantOpen);
        NewConversationCommand = new RelayCommand(StartConversation); // design 32, R17
        ConfirmIncomingCommand = new RelayCommand(parameter =>
        {
            if (HeadOf(parameter) is not { } item) return;
            if (item.Plan is not null)
            {
                ConfirmPlanFromInbox();
                return;
            }

            // a portal card: 确认, 归档, or 下载并收录 (which runs off the UI thread with its stage on the card)
            if (item.Portal is not null)
            {
                ConfirmPortal(item);
                return;
            }

            if (_confirming)
            {
                SetToast(Localizer.Get("Confirm.Working"));
                return;
            }

            _dialogItem = item;
            _dialogCard = Cards[1];
            _dialogOrigin = DialogOrigin.Pending;
            if (IsNotice(item)) ConfirmIgnore();   // 「知道了」: the card goes, nothing is written, nothing to ask
            else ConfirmIncoming();
        });
        IgnoreIncomingCommand = new RelayCommand(parameter =>
        {
            if (HeadOf(parameter) is not { } item) return;
            _dialogItem = item;
            _dialogCard = Cards[1];
            _dialogOrigin = DialogOrigin.Pending;
            // a portal card is set aside at once and says so (design 03, CS-4); anything else still asks once
            if (item.Portal is not null)
            {
                SetAsidePortal(item);
                return;
            }

            AskIgnore();
        });
        ReviseIncomingCommand = new RelayCommand(parameter =>
        {
            if (HeadOf(parameter) is not { } item) return;
            _dialogItem = item;
            _dialogCard = Cards[1];
            _dialogOrigin = DialogOrigin.Pending;
            _reviseFromChat = false; // [C12] the row's own 修改 goes back to the decision dialog
            ReviseIncoming();
        });
        AskSuggestionCommand = new RelayCommand(parameter =>
        {
            if (parameter is not string text || text.Length == 0) return;
            InputText = text;
            SubmitInput();
        });
        AddEntryTodayCommand = new RelayCommand(() =>
        {
            Navigate(NavPage.Calendar);
            Calendar.OpenForAdd(_clock().Date);
        });
        // The calendar's "ask the assistant": start the sentence with the selected day and
        // hand over to the assistant. What it proposes still waits in the inbox for a yes.
        AskAssistantForEntryCommand = new RelayCommand(() =>
        {
            InputText = string.Format(Localizer.Get("Calendar.AskAi.Prefill"),
                Calendar.SelectedDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            AssistantOpen = true;
            InputFocusRequested?.Invoke(this, EventArgs.Empty);
        });
        Cards[0].Items.CollectionChanged += (_, _) => RefreshOverview();
        Today.Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(RemindersText));
        RefreshOverview();

        // The backdrop also covers the reminder drawer; keep its binding in sync.
        Today.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TodayViewModel.IsListOpen))
            {
                OnPropertyChanged(nameof(IsBackdropVisible));
                RaiseFold(); // design 45, 1-3: the layer of cards makes way while the list is open (ReminderLayerShown)
            }
        };
        // the same rule for the search list (line E, 2-2)
        Search.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SearchViewModel.ShowPanel)) OnPropertyChanged(nameof(ReminderLayerShown));
        };

        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast = string.Empty;
        };

        // design 08, U6: the notice bar shows only where nothing else shows the notice
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(HasToast) or nameof(SettingsOpen) or nameof(AssistantOpen) or nameof(IsInboxPage))
            {
                OnPropertyChanged(nameof(ShowNoticeBar));
                OnPropertyChanged(nameof(ShowPanelToast));
            }
            // design 03, PC-4: walking to To confirm closes the prompt card
            if (e.PropertyName == nameof(IsInboxPage) && IsInboxPage && HasPortalPrompt) ClosePortalPrompt();
        };
        Reader.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ReaderViewModel.IsOpen)) return;
            OnPropertyChanged(nameof(ShowNoticeBar));
            OnPropertyChanged(nameof(ShowPanelToast));
        };
        WireWide(); // design 24, R2f2
        DismissNoticeCommand = new RelayCommand(() =>
        {
            _toastTimer.Stop();
            Toast = string.Empty;
        });

        TickReminders(this);
        WirePortalBin();
        // design 06, F7: "问助手" under a search that found nothing asks the words as a question
        Study.Knowledge.AskAssistant = words => { InputText = words; SubmitInputCommand.Execute(null); };
        Study.AddToKnowledgeRequested += path => _ = ImportMaterialsAsync([path]);
        _reminderTimer.Start();
        CheckReminders(_clock());

        WireConversations(); // design 32, R14: the last conversation goes on
        RefreshText();

        // something the start-up had to decide on its own (a data folder it could not find): said once, here
        string? notice = null;
        try
        {
            notice = _source.StartupNotice;
        }
        catch (Exception)
        {
            // a source that cannot answer has nothing to say
        }

        if (!string.IsNullOrWhiteSpace(notice))
            Dialog.Open(DialogKind.Info, Localizer.Get("Startup.NoticeTitle"), notice, BuildDialogButtons(DialogKind.Info), stays: true);
    }

    public SettingsViewModel Settings { get; }

    // ---------- re-layout v2: navigation, pages and the assistant panel ----------

    private NavPage _page = NavPage.Today;

    /// <summary>Parameter is a <see cref="NavPage"/> or its name ("Calendar"); used by keyboard shortcuts.</summary>
    public RelayCommand NavigateCommand { get; }

    /// <summary>The learning group of the left navigation: today, calendar, study.</summary>
    public ObservableCollection<NavItem> NavLearning { get; }

    /// <summary>The AI group of the left navigation: what waits for the user's decision.</summary>
    public ObservableCollection<NavItem> NavAi { get; }

    public NavPage CurrentPage => _page;
    public bool IsTodayPage => _page == NavPage.Today;
    public bool IsCalendarPage => _page == NavPage.Calendar;
    public bool IsTasksPage => _page == NavPage.Tasks;

    /// <summary>The tasks page.</summary>
    public TasksViewModel Tasks { get; }

    /// <summary>Overdue tasks show as a badge on the navigation item.</summary>
    private void UpdateTaskBadge()
    {
        if (NavLearning is null) return;
        Tasks.Refresh();
        foreach (var item in NavLearning.Where(i => i.Page == NavPage.Tasks)) item.Badge = Tasks.OverdueCount;
        OnPropertyChanged(nameof(TodaySummary));
    }
    public bool IsStudyPage => _page is NavPage.Study or NavPage.Knowledge;
    public bool IsInboxPage => _page == NavPage.Inbox;
    public bool IsSandboxPage => _page == NavPage.Sandbox;

    /// <summary>The conversation in the assistant panel, oldest first.</summary>
    public ObservableCollection<ChatMessage> Chat { get; } = [];

    public bool ChatIsEmpty => Chat.Count == 0;

    /// <summary>Header line of the page area on "today": the date in the chosen language.</summary>
    public string TodayTitle
    {
        get
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(Localizer.Current);
            return _clock().Date.ToString(Localizer.Get("Today.DateFormat"), culture);
        }
    }

    private string _modelBadge = string.Empty;
    private bool _modelIsCloud;

    /// <summary>Which model answers in the assistant panel: local or cloud, and its name.</summary>
    public string ModelBadge
    {
        get => _modelBadge;
        private set => Set(ref _modelBadge, value);
    }

    public bool ModelIsCloud
    {
        get => _modelIsCloud;
        private set => Set(ref _modelIsCloud, value);
    }

    /// <summary>How many things wait for a decision (one proposal counts once, however many rows it has).</summary>
    public int PendingCount => Inbox.Count;

    private RelayCommand NavigateTo(NavPage page) => new(() =>
    {
        if (Reader.ReadyToLeave()) Navigate(page);   // review 12-23, item 23
    });

    /// <summary>Switch the page area. Overlays close, so the page is what the user sees.</summary>
    public void Navigate(NavPage page)
    {
        // the reader is a page too: another page in the navigation replaces it
        if (Reader.IsOpen) Reader.Close();
        if (SettingsOpen) SettingsOpen = false;
        HelpOpen = false;
        MenuOpen = false;
        Today.CloseList();
        StudyPlan.Close(); // plan mode ends with any move; the draft stays in the inbox
        if (page == NavPage.Calendar) Calendar.Open();
        if (page == NavPage.Today) TickStrip(_clock());   // design 62, R4: what ended meanwhile gives up its place
        if (page != NavPage.Sandbox && _sandbox is not null) _sandbox.Left();
        if (page == NavPage.Sandbox) Sandbox.Refresh();
        if (page == NavPage.Tasks) Tasks.Arrive();
        if (page == NavPage.Inbox && _page != NavPage.Inbox) ShowAllInboxCards();
        // 12-24, real window: after a restart the groups confirmed before were missing until something else read the boards again
        if (page == NavPage.Inbox) RefreshConfirmed();
        // user test 12-06 (#1): the knowledge base is its own item; Study shows its documents
        if (page == NavPage.Knowledge && !Study.ShowKnowledge) Study.ShowKnowledgeCommand.Execute(null);
        // design 46, 2-3 R2 (window pass 12-17): when Study still showed the knowledge base, coming back to it read nothing and
        // looked at no file, so a file changed in between was never noticed; every arrival now does both, as the tab does
        else if (page == NavPage.Knowledge)
        {
            Study.Knowledge.Refresh();
            _ = Study.Knowledge.LookAtFilesAsync();
        }
        if (page == NavPage.Study && Study.ShowKnowledge) Study.ShowKnowledge = false;
        LeaveKnowledge(page);

        _page = page;
        UpdateNavState();
    }

    /// <summary>#1: something opened the knowledge base from inside (a source tag, a review row): the navigation follows.</summary>
    private void FollowStudyView()
    {
        if (_page is not (NavPage.Study or NavPage.Knowledge)) return;
        var want = Study.ShowKnowledge ? NavPage.Knowledge : NavPage.Study;
        if (want == _page) return;
        LeaveKnowledge(want);
        _page = want;
        UpdateNavState();
    }

    /// <summary>12-24, real window: "added to the knowledge base" still stood on the study page minutes later. The line goes with the page.</summary>
    private void LeaveKnowledge(NavPage to)
    {
        if (to == _page || to == NavPage.Knowledge) return; // on the way there a line may just have been set
        Study.Knowledge.Notice = string.Empty;
        Study.Knowledge.Error = string.Empty;
    }

    public bool IsKnowledgePage => _page == NavPage.Knowledge;

    /// <summary>The study page's title, or 知识库 when it shows the knowledge base.</summary>
    public string StudyTitle => Localizer.Get(IsKnowledgePage ? "Nav.Knowledge" : "Study.Title");

    private void UpdateNavState()
    {
        if (NavLearning is null || NavAi is null) return;
        LeaveJustConfirmed(); // design 48, 4-3 R7
        // settings marks its own button; the reader belongs to Study
        var shown = Reader is { IsOpen: true } ? NavPage.Study : _page;
        foreach (var item in NavLearning.Concat(NavAi)) item.IsActive = !_settingsOpen && item.Page == shown;
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(IsTodayPage));
        OnPropertyChanged(nameof(IsCalendarPage));
        OnPropertyChanged(nameof(ShowCalendarMonth));
        OnPropertyChanged(nameof(ShowStudyPlan));
        OnPropertyChanged(nameof(IsTasksPage));
        OnPropertyChanged(nameof(IsStudyPage));
        OnPropertyChanged(nameof(IsKnowledgePage));
        OnPropertyChanged(nameof(StudyTitle));
        OnPropertyChanged(nameof(IsInboxPage));
        OnPropertyChanged(nameof(IsSandboxPage));
    }

    private void UpdateInboxBadge()
    {
        QueueChatCardsRefresh(); // [C12] design 40, 3-3: To confirm read again, the cards in the conversation ask again
        if (NavAi is null) return;
        RefreshPendingPreview();
        foreach (var item in NavAi.Where(i => i.Page == NavPage.Inbox)) item.Badge = PendingCount;
        OnPropertyChanged(nameof(PendingCount));
        OnPropertyChanged(nameof(StudyPlanWaiting));
    }

    // ---------- today page: strip, summary, inline decisions, assistant open/closed ----------

    /// <summary>How many pending items the today page shows before "view all".</summary>
    public const int PendingPreviewCount = 2;

    private bool _assistantOpen;

    public RelayCommand ToggleAssistantCommand { get; }

    /// <summary>Clear the panel and forget the earlier turns.</summary>
    public RelayCommand NewConversationCommand { get; }

    /// <summary>Confirm a pending item straight from its row; parameter is the <see cref="CardItem"/>.</summary>
    public RelayCommand ConfirmIncomingCommand { get; }

    /// <summary>Ignore a pending item from its row; still asks once before it is dropped.</summary>
    public RelayCommand IgnoreIncomingCommand { get; }

    /// <summary>Correct a pending item from its row (opens the edit form).</summary>
    public RelayCommand ReviseIncomingCommand { get; }

    /// <summary>A suggestion row in the empty assistant panel: parameter is the text to ask.</summary>
    public RelayCommand AskSuggestionCommand { get; }

    /// <summary>The strip's "new" button: the calendar page on today with an empty form.</summary>
    public RelayCommand AddEntryTodayCommand { get; }

    /// <summary>
    /// The assistant panel is closed until it is asked something, so the page has the room.
    /// While it is closed, the input lives in a pill at the bottom of the page.
    /// </summary>
    public bool AssistantOpen
    {
        get => _assistantOpen;
        set
        {
            if (!Set(ref _assistantOpen, value)) return;
            if (value) RefreshChatCards(); // [C12] design 22, 4.1: the cards are checked when the panel shows
            if (value) PanelOpened(); // design 32, R14
            OnPropertyChanged(nameof(AssistantClosed));
            OnPropertyChanged(nameof(PageMargin));
            OnPropertyChanged(nameof(TodayScrollMargin));
            RaiseCards();
            OnPropertyChanged(nameof(ReminderDrawerMargin));
        }
    }

    public bool AssistantClosed => !_assistantOpen;

    /// <summary>
    /// The pages' margin (design 08, U1): 84 at the bottom leaves room for the ask pill; with the assistant open the
    /// pill is hidden, so the page keeps only 24.
    /// </summary>
    /// <summary>12-10 ruling (second): below a page, the ask pill's height, its 20 from the bottom and 16 more, so the last
    /// button scrolls clear of it (84 with a one-line pill, as before).</summary>
    public Avalonia.Thickness PageMargin => new(40, 28, 40, _assistantOpen ? 24 : 20 + Math.Max(48, _askPillHeight) + 16);

    /// <summary>Today and the six days after it.</summary>
    public ObservableCollection<StripDay> Strip { get; } = [];

    /// <summary>Everything that waits for a decision, one entry per proposal (the inbox page).</summary>
    public ObservableCollection<InboxEntry> Inbox { get; } = [];

    /// <summary>The first pending entries, shown on the today page with inline decisions.</summary>
    public ObservableCollection<InboxEntry> PendingPreview { get; } = [];

    /// <summary>Opens the assistant with a sentence started for the calendar's selected day.</summary>
    public RelayCommand AskAssistantForEntryCommand { get; }

    /// <summary>Raised when the assistant's input should take the keyboard (the view focuses it).</summary>
    public event EventHandler? InputFocusRequested;

    private static CardItem? HeadOf(object? parameter) => parameter switch
    {
        InboxEntry entry => entry.Head,
        CardItem item => item,
        _ => null,
    };

    public bool PendingIsEmpty => PendingCount == 0;

    public bool HasMorePending => PendingCount > PendingPreviewCount;

    public string PendingViewAllText => string.Format(Localizer.Get("Today.ViewAll"), PendingCount);

    /// <summary>One line under the date: "2 entries today · 2 to confirm".</summary>
    public string TodaySummary
    {
        get
        {
            // {0}: today's entries (deadlines are not entries); {2}: the list's deadlines due today or overdue (design 12, 5.2)
            var line = string.Format(Localizer.Get("Today.Summary"), Strip.Count > 0 ? Strip[0].EntryCount : 0, PendingCount);
            var due = _attention.Count(n => n.Kind == ReminderCard.TaskKind && n.Phase is ReminderNotice.DueToday or ReminderNotice.Overdue);
            return due == 0 ? line
                : line + " · " + (due == 1 ? Localizer.Get("Today.Summary.Tasks.One") : string.Format(Localizer.Get("Today.Summary.Tasks"), due));
        }
    }

    /// <summary>The reminder button: the number of rows in the list (R10).</summary>
    public string RemindersText => Today.Items.Count switch
    {
        0 => Localizer.Get("Today.Reminders.None"),
        1 => Localizer.Get("Today.Reminders.One"),
        var n => string.Format(Localizer.Get("Today.Reminders"), n),
    };

    public IReadOnlyList<string> Suggestions =>
    [
        Localizer.Get("Assistant.Suggest1"),
        Localizer.Get("Assistant.Suggest2"),
        Localizer.Get("Assistant.Suggest3"),
    ];

    /// <summary>Re-read the next seven days. Called when the plan, the language or the day may have changed.</summary>
    public void RefreshOverview()
    {
        if (Tasks is not null)
        {
            Tasks.Refresh();
            if (NavLearning is not null)
                foreach (var item in NavLearning.Where(i => i.Page == NavPage.Tasks)) item.Badge = Tasks.OverdueCount;
        }
        if (Strip is null || Calendar is null) return;

        var today = _clock().Date;
        IReadOnlyList<CalendarItemView> week;
        try
        {
            week = _source.CalendarItems(today, today.AddDays(6));
        }
        catch (Exception)
        {
            // The strip is an overview: a store that cannot answer must not stop the shell
            // from opening. The calendar page reports the error when it is used.
            week = [];
        }

        var byDay = week.Where(i => !i.Waiting)
            .GroupBy(i => i.Day.Date)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<CalendarItemView>)g.ToList());
        var everything = week.ToLookup(i => i.Day.Date); // design 58: what waits counts in what a day says about itself
        var weekdays = Calendar.WeekdayHeaders;

        var days = Enumerable.Range(0, 7).Select(i =>
        {
            var date = today.AddDays(i);
            return new StripDay(date, weekdays[((int)date.DayOfWeek + 6) % 7], byDay.TryGetValue(date, out var found) ? found : [],
                new RelayCommand(() =>
                {
                    Navigate(NavPage.Calendar);
                    Calendar.OpenForAdd(date);
                }), _clock(), everything[date].ToList(), EditStripEntry);
        }).ToList();
        StripFrom(days, byDay.TryGetValue(today, out var now) ? now : []);

        OnPropertyChanged(nameof(TodaySummary));
    }

    private void RefreshPendingPreview()
    {
        if (PendingPreview is null || Cards is null || Cards.Count < 2) return;

        Inbox.Clear();
        var entries = InboxEntry.Group(Cards[1].Items);
        DecoratePortalEntries(entries);
        DecorateMailEntries(entries);
        DecorateStopReading(entries); // design 48, 4-6 b
        foreach (var entry in entries)
        {
            // a study plan is corrected on its own page, never in the one-event edit form; a portal card is
            // not corrected at all (the next read would stage the portal's own version again)
            entry.CanRevise = !entry.IsPlan && !entry.IsPortal && !entry.IsNotice && _source.PendingDraftOf(entry.Head) is not null;
            entry.IsConfirming = _confirmingItem is { } running && entry.Rows.Contains(running);
            Inbox.Add(entry);
        }

        ShowInboxCards(); // design 48, 4-6 e
        PendingPreview.Clear();
        foreach (var entry in Inbox.Take(PendingPreviewCount)) PendingPreview.Add(entry);
        OnPropertyChanged(nameof(PendingIsEmpty));
        OnPropertyChanged(nameof(HasMorePending));
        OnPropertyChanged(nameof(PendingViewAllText));
        OnPropertyChanged(nameof(TodaySummary));
    }

    /// <summary>Today's reminders: the line at the top of the window.</summary>
    public TodayViewModel Today { get; }

    /// <summary>The floating calendar window (opened from the first card's date).</summary>
    public CalendarViewModel Calendar { get; }

    // ---------- study plan (proposal UC09): the calendar page in plan mode ----------

    public StudyPlanViewModel StudyPlan { get; }

    /// <summary>"Plan my study" (tasks page, today page): draft or reopen, then show the plan page.</summary>
    public RelayCommand PlanStudyCommand { get; }

    /// <summary>"View plan" (calendar banner, inbox card, assistant answer): the waiting draft.</summary>
    public RelayCommand OpenStudyPlanCommand { get; }

    /// <summary>The calendar page shows its month (plan mode is off).</summary>
    public bool ShowCalendarMonth => IsCalendarPage && !StudyPlan.IsOpen;

    /// <summary>The calendar page shows the study plan instead of the month.</summary>
    public bool ShowStudyPlan => IsCalendarPage && StudyPlan.IsOpen;

    /// <summary>A plan draft waits in the inbox: the calendar says so above the month.</summary>
    public bool StudyPlanWaiting => Cards is { Count: > 1 } && Cards[1].Items.Any(i => i.Plan is not null);

    /// <summary>The data source, for the screenshot states only (they reach the demo's fixtures).</summary>
    internal IShellDataSource Source => _source;

    private void StartStudyPlan()
    {
        Navigate(NavPage.Calendar);
        if (StudyPlan.Start() is { } failure) Calendar.Notify(failure, error: true);
    }

    private void OpenStudyPlan()
    {
        Navigate(NavPage.Calendar);
        if (!StudyPlan.Open())
        {
            Calendar.Notify(Localizer.Get("Plan.Gone"), error: true);
            Cards[1].Refresh(); // the card was stale
        }
    }

    /// <summary>
    /// "Confirm" on the plan card: written at once, unless a chosen block now overlaps the
    /// calendar; then nothing is written and the plan page opens on the conflict.
    /// </summary>
    private void ConfirmPlanFromInbox()
    {
        var (written, failure) = StudyPlan.ConfirmFromInbox();
        if (failure is not null)
        {
            SetToast(failure);
            return;
        }

        if (written) return; // the plan's events re-read the boards and say what was written
        Navigate(NavPage.Calendar);
        StudyPlan.Open();
    }

    /// <summary>
    /// The "AI notes" page: what the AI wrote in its sandbox and what it did (plan C1). It
    /// replaces the record list and the thought trace, which only ever showed fixed demo text.
    /// </summary>
    public SandboxViewModel Sandbox => _sandbox ??= new SandboxViewModel(_source, section =>
    {
        // notes are also the today page's notes card
        if (section == "notes" && Cards.Count > 2) Cards[2].Refresh();
    }) { Copy = CopyNotice() };

    private SandboxViewModel? _sandbox;

    /// <summary>The point-read window: a document on screen, a box, and an answer.</summary>
    public ReaderViewModel Reader { get; }

    /// <summary>The advanced-settings window: prompts and inference parameters (read-only in P0).</summary>
    public AdvancedViewModel Advanced { get; }

    /// <summary>One dialog surface for the incoming decision, ignore confirmation,
    /// composer and note flows.</summary>
    public DialogViewModel Dialog { get; }

    private CardItem? _dialogItem;
    private CardViewModel? _dialogCard;

    public ObservableCollection<CardViewModel> Cards { get; }

    public RelayCommand ToggleDrawerCommand { get; }
    public RelayCommand ExpandDrawerCommand { get; }

    /// <summary>Developer gallery in the settings page: parameter is a <see cref="ShellScenarios"/> state.</summary>
    public RelayCommand PreviewCommand { get; }
    public RelayCommand ToggleSettingsCommand { get; }
    public RelayCommand ToggleHelpCommand { get; }
    public RelayCommand ToggleLanguageCommand { get; }

    /// <summary>Picks a language from the menu; parameter is the culture code.</summary>
    public RelayCommand SetLanguageCommand { get; }

    public RelayCommand ToggleLanguageMenuCommand { get; }
    public RelayCommand GoHomeCommand { get; }
    public RelayCommand SubmitInputCommand { get; }

    /// <summary>The drawer's web tile: read the pages now, exactly like Check email reads mail.</summary>
    public RelayCommand CheckWebCommand { get; }

    /// <summary>
    /// Press the web tile: fetch, extract what matters into 待确认, and say what happened. Same
    /// shape as Check email, because it is the same kind of action.
    /// </summary>
    private async Task CheckWebAsync()
    {
        MenuOpen = false;
        if (WebReading) return; // the button says it is reading
        WebReading = true;
        SetToast(Localizer.Get("Tile.ReadingWeb"));

        string summary;
        try
        {
            summary = await Task.Run(() => _source.FetchWebNow());
        }
        catch (Exception ex)
        {
            SetToast(Localizer.Reason(ex));
            return;
        }
        finally
        {
            WebReading = false;
        }

        ReloadBoards();
        SetToast(summary);
    }

    private bool _webReading;

    /// <summary>The configured pages are being read; 读取网页 cannot be pressed again meanwhile (review 12-24: two presses made two cards).</summary>
    public bool WebReading
    {
        get => _webReading;
        private set
        {
            if (!Set(ref _webReading, value)) return;
            OnPropertyChanged(nameof(CanReadWeb));
            OnPropertyChanged(nameof(ReadWebText));
        }
    }

    public bool CanReadWeb => !_webReading;

    public string ReadWebText => Localizer.Get(_webReading ? "Tile.ReadingWeb" : "Inbox.ReadWeb");

    /// <summary>The microphone in the composer: one press, one utterance, text in the box.</summary>
    public RelayCommand MicCommand { get; }

    private bool _isListening;
    private string _voiceHint = string.Empty;

    public bool IsListening
    {
        get => _isListening;
        private set
        {
            if (!Set(ref _isListening, value)) return;
            MicCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(MicGlyph));
            // review U15: the colour and the tooltip follow too
            OnPropertyChanged(nameof(MicBackground));
            OnPropertyChanged(nameof(MicTooltip));
        }
    }

    /// <summary>Listening uses a filled microphone so the state is visible without a spinner.</summary>
    public string MicGlyph => IsListening ? "\uE71A" : "\uE720";

    public string MicTooltip => IsListening ? string.Format(Localizer.Get("Composer.Listening"), DictateSeconds) : Localizer.Get("Composer.Mic");

    /// <summary>#17: continuous dictation stops after at most a minute (Dictation's Max).</summary>
    public const int DictateSeconds = 60;

    /// <summary>The button turns accent-coloured while it is capturing.</summary>
    public string MicBackground => IsListening ? "MicOnBg" : "NoFill";

    public string VoiceHint
    {
        get => _voiceHint;
        private set
        {
            if (!Set(ref _voiceHint, value)) return;
            OnPropertyChanged(nameof(HasVoiceHint));
        }
    }

    public bool HasVoiceHint => _voiceHint.Length > 0;

    /// <summary>How long one press may keep listening, shown to the person so stopping is predictable.</summary>
    public const int ListenSeconds = 15;

    private CancellationTokenSource? _listenCts;

    /// <summary>
    /// Press to start, press again to stop. The three ways capture ends are all visible: the
    /// person stopping it, the recogniser deciding the sentence is finished, and the time box.
    /// </summary>
    private void ToggleListening(string? into = null)
    {
        if (IsListening)
        {
            StopListening();
            return;
        }

        _ = ListenAsync(into);
    }

    /// <summary>Stop capturing now; whatever was heard so far is kept.</summary>
    private void StopListening()
    {
        if (_listenCts is null) return;

        VoiceHint = Localizer.Get("Composer.Stopping");
        try { _listenCts.Cancel(); } catch { /* already finished */ }
    }

    /// <summary>
    /// Capture one utterance and put it in the input box. A failure is reported where the person
    /// is looking (the hint under the pill), not only as a toast.
    /// </summary>
    private async Task ListenAsync(string? into = null)
    {
        if (IsListening) return;

        var status = _source.SpeechStatus();
        if (!status.Available)
        {
            VoiceHint = status.Detail.Length > 0 ? status.Detail : Localizer.Get("Composer.MicUnavailable");
            // design 60, R5 (V7): Windows cannot listen and the local speech model is not downloaded: it is the other way
            if (!_source.SpeechModelHere()) VoiceHint += " " + Localizer.Get("Voice.Windows.Download");
            if (into == "reader") Reader.VoiceHint = VoiceHint;
            SetToast(VoiceHint);
            return;
        }

        // pressed inside the dialog's composer: the words belong there, not in the bottom box; "reader": the reader's question box
        var intoComposer = into is null && Dialog.IsOpen && Dialog.ShowComposer;
        var intoReader = into == "reader" && Reader.IsOpen;
        // design 29, R15 ①: in the reader, its title and the page's words help the speech model
        if (intoReader) _source.SetVoiceTerms(Reader.Title, Reader.CurrentPageText);
        else _source.SetVoiceTerms(null, null);
        using var cts = new CancellationTokenSource();
        _listenCts = cts;
        IsListening = true;
        var started = DateTime.Now;
        void Show(string text)
        {
            VoiceHint = text;
            if (intoReader) Reader.VoiceHint = text;
        }

        // user test 12-06 (#17): listening on for up to a minute, the time shown, each phrase added as it comes
        Show(string.Format(Localizer.Get("Voice.Listening"), Elapsed(TimeSpan.Zero)));
        Avalonia.Threading.DispatcherTimer? ticker = null;
        try
        {
            ticker = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ticker.Tick += (_, _) => Show(string.Format(Localizer.Get("Voice.Listening"), Elapsed(DateTime.Now - started)));
            ticker.Start();
        }
        catch (Exception)
        {
            ticker = null; // no dispatcher (a plain unit test)
        }

        try
        {
            var result = await _source.DictateAsync(text =>
            {
                // review U9: the reader closed while listening: the words go to the question box instead
                AddHeard(intoReader && Reader.IsOpen ? VoiceBox.Reader : intoComposer && Dialog.IsOpen ? VoiceBox.Dialog : VoiceBox.Input, text);
            }, cts.Token).ConfigureAwait(true);
            // #17: the ends that need a word say so; stopping by hand and a quiet stop after speech do not. Design 60, R5: while
            // Windows listens because the local speech model is not downloaded, a miss says where to get it (V6, V7)
            var windowsOnly = !_source.SpeechModelHere();
            Show(result.End switch
            {
                VoiceEnd.NoSound => Localizer.Get("Voice.End.NoSound"),
                VoiceEnd.HeardNoText => Localizer.Get("Voice.End.NoText") + (windowsOnly ? " " + Localizer.Get("Voice.End.NoText.Download") : string.Empty),
                VoiceEnd.MaxTime => Localizer.Get("Voice.End.MaxTime"),
                VoiceEnd.Failed => windowsOnly && result.Error.Length > 0 ? result.Error + " " + Localizer.Get("Voice.Windows.Download") : result.Error,
                _ => string.Empty,
            });
        }
        catch (OperationCanceledException)
        {
            Show(string.Empty);
        }
        catch (Exception ex)
        {
            Show(Localizer.Reason(ex));
            SetToast(Localizer.Reason(ex));
        }
        finally
        {
            ticker?.Stop();
            _listenCts = null;
            IsListening = false;
        }
    }

    /// <summary>"0:12 / 1:00".</summary>
    private static string Elapsed(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    /// <summary>The drawer's mail tile: read the permitted mailboxes now, then relist.</summary>
    public RelayCommand CheckMailCommand { get; }

    /// <summary>Short code shown on the language picker ("EN" / "中").</summary>
    public string CurrentLanguageCode => Localizer.Code(Localizer.Current);

    /// <summary>The picker's popup. Two-way with the Popup control.</summary>
    public bool IsLanguageMenuOpen
    {
        get => _languageMenuOpen;
        set => Set(ref _languageMenuOpen, value);
    }

    /// <summary>Menu rows, rebuilt on every language change; adding a language needs no XAML.</summary>
    public ObservableCollection<LanguageOption> Languages { get; } = [];

    public string InputText
    {
        get => _inputText;
        set => Set(ref _inputText, value);
    }

    /// <summary>One-line status shown in the sidebar's reasoning panel.</summary>
    public string Toast
    {
        get => _toast;
        private set
        {
            if (!Set(ref _toast, value)) return;
            if (string.IsNullOrWhiteSpace(value)) SetToastLink(string.Empty, null);
            OnPropertyChanged(nameof(HasToast));
            OnPropertyChanged(nameof(ShowPanelToast));
        }
    }

    public bool HasToast => !string.IsNullOrWhiteSpace(_toast);

    /// <summary>
    /// Design 08, U6 and G4: a notice is shown in one place, where it can be seen. The assistant panel's status line
    /// and the To confirm page's line show it already; on every other page (and over Settings or the reader, which
    /// cover both) the bar at the bottom of the page shows it.
    /// </summary>
    public bool ShowNoticeBar => HasToast && (SettingsOpen || Reader.IsOpen || (!AssistantOpen && !IsInboxPage));

    /// <summary>A click on the notice bar closes it.</summary>
    public RelayCommand DismissNoticeCommand { get; }

    /// <summary>G4: 6 s; past 36 characters one more second for every 12, at most 12 s.</summary>
    public static TimeSpan NoticeDuration(string text)
    {
        var extra = Math.Max(0, (text?.Length ?? 0) - 36);
        return TimeSpan.FromSeconds(Math.Min(12, 6 + (int)Math.Ceiling(extra / 12d)));
    }

    /// <summary>First drawer layer: the icon grid. It covers the top bar; home blurs behind it.</summary>
    public bool MenuOpen
    {
        get => _menuOpen;
        private set
        {
            if (!Set(ref _menuOpen, value)) return;
            OnPropertyChanged(nameof(MenuOffset));
            OnPropertyChanged(nameof(MenuOpacity));
            OnPropertyChanged(nameof(MenuHitTest));
            OnPropertyChanged(nameof(IsMenuActive));
            OnPropertyChanged(nameof(IsScrimVisible));
            OnPropertyChanged(nameof(HomeBlurRadius));
            OnPropertyChanged(nameof(HomeDimOpacity));
            OnPropertyChanged(nameof(IsBackdropVisible));
            if (!value) FutureOpen = false;
        }
    }

    /// <summary>
    /// Second drawer layer: opens to the LEFT of the first one, which stays where it is.
    /// "Expanding" is another drawer, not a wider one.
    /// </summary>
    public bool FutureOpen
    {
        get => _futureOpen;
        private set
        {
            if (!Set(ref _futureOpen, value)) return;
            OnPropertyChanged(nameof(FutureOffset));
            OnPropertyChanged(nameof(FutureOpacity));
            OnPropertyChanged(nameof(FutureHitTest));
            OnPropertyChanged(nameof(ExpandGlyph));
            OnPropertyChanged(nameof(HomeDimOpacity));
        }
    }

    public bool SettingsOpen
    {
        get => _settingsOpen;
        private set
        {
            if (!Set(ref _settingsOpen, value)) return;
            UpdateNavState();
            OnPropertyChanged(nameof(IsMenuActive));
            OnPropertyChanged(nameof(IsSettingsActive));
            OnPropertyChanged(nameof(IsBackdropVisible));
            OnPropertyChanged(nameof(IsScrimVisible));
        }
    }

    public bool HelpOpen
    {
        get => _helpOpen;
        private set
        {
            if (!Set(ref _helpOpen, value)) return;
            OnPropertyChanged(nameof(IsHelpActive));
            OnPropertyChanged(nameof(IsBackdropVisible));
        }
    }

    public bool IsMenuActive => _menuOpen && !_settingsOpen;
    public bool IsHelpActive => _helpOpen;
    public bool IsSettingsActive => _settingsOpen;

    /// <summary>Transparent catcher behind the help panel / reminder list.</summary>
    public bool IsBackdropVisible => (_helpOpen || Today.IsListOpen) && !_settingsOpen && !_menuOpen;

    /// <summary>Layer 1: icon grid, 390 wide (canvas units).</summary>
    public double MenuWidth => 390;

    /// <summary>Layer 2: reserved future area, 290 wide, sits left of layer 1.</summary>
    public double FutureWidth => 290;

    /// <summary>0 when open; fully off-screen (behind the rail) when closed.</summary>
    public double MenuOffset => _menuOpen ? 0 : MenuWidth + 24;

    public double MenuOpacity => _menuOpen ? 1 : 0;

    public bool MenuHitTest => _menuOpen;

    public double FutureOffset => _futureOpen ? 0 : FutureWidth + 24;

    public double FutureOpacity => _futureOpen ? 1 : 0;

    public bool FutureHitTest => _futureOpen;

    /// <summary>
    /// How soft the page behind the drawer stack is. 0 = sharp (dim only, matches the
    /// current mock); 2-4 gives a light frosted look. 界面配置 will expose this.
    /// </summary>
    public const double BlurWhenDrawerOpen = 6;

    public double HomeBlurRadius => (_menuOpen || _futureOpen) ? BlurWhenDrawerOpen : 0;

    /// <summary>Home dim while a drawer is up; a second layer dims a little more.</summary>
    public double HomeDimOpacity => _futureOpen ? 0.1 : 0.05;

    /// <summary>The dim + click catcher behind the drawer stack.</summary>
    public bool IsScrimVisible => (_menuOpen || _futureOpen) && !_settingsOpen;

    /// <summary>Footer chevron: "&lt;" opens the second layer, "&gt;" closes it.</summary>
    public string ExpandGlyph => _futureOpen ? "\uE76C" : "\uE76B";

    private void ToggleMenu()
    {
        if (SettingsOpen) SettingsOpen = false;
        HelpOpen = false;
        Today.CloseList();
        MenuOpen = !MenuOpen;
    }

    /// <summary>Layer 2 only; layer 1 never moves.</summary>
    private void ToggleFuture()
    {
        if (!MenuOpen)
        {
            MenuOpen = true;
            FutureOpen = true;
            return;
        }

        FutureOpen = !FutureOpen;
    }

    /// <summary>The page behind the stack closes one layer at a time.</summary>
    public void CloseTopDrawer()
    {
        if (FutureOpen)
        {
            FutureOpen = false;
            return;
        }

        MenuOpen = false;
    }

    private void ToggleSettings()
    {
        // settings would open under the reader
        if (!SettingsOpen && Reader.IsOpen)
        {
            if (!Reader.ReadyToLeave()) return;   // review 12-23, item 23
            Reader.Close();
        }

        MenuOpen = false;
        HelpOpen = false;
        Today.CloseList();
        SettingsOpen = !SettingsOpen;
        // reopened on the portal section: its sign-in state and last read may have changed meanwhile
        if (SettingsOpen && Settings.ShowPortal) RefreshPortalStatus();
        // 1-7 C: reopened on 离线与网络 the facts are read again, as when the section is chosen (a last time may have moved meanwhile)
        if (SettingsOpen && Settings.ShowOffline) Settings.Offline.Opened();
        // design 45, 1-7 A: reopened on 存储与数据 the sizes are counted again; closed, an armed button is put back
        if (Settings.ShowStorage)
        {
            if (SettingsOpen) Settings.Storage.Opened();
            else Settings.Storage.Left();
        }
    }

    private void ToggleHelp()
    {
        MenuOpen = false;
        Today.CloseList();
        HelpOpen = !HelpOpen;
        if (HelpOpen) Help.Refresh();
    }

    /// <summary>Design 05, F23: a guide chip under an answer opens the help panel at that topic.</summary>
    private void OpenGuideTopic(GuideRef topic)
    {
        MenuOpen = false;
        Today.CloseList();
        HelpOpen = true;
        Help.Refresh();
        Help.Open(topic.Id);
    }

    /// <summary>The help panel: the guide's topics (design 05, 5.3).</summary>
    public HelpViewModel Help => _help ??= new HelpViewModel(() => _source.GuideTopics(), id => _source.GuideTopic(id));

    private HelpViewModel? _help;

    /// <summary>
    /// Single path for language changes: swap the resource dictionary, then let the
    /// view-model-held strings re-read it. XAML text updates by itself (DynamicResource);
    /// the window's LocalizedWindow hook refreshes other windows.
    /// </summary>
    public void ApplyLanguage(string culture)
    {
        if (Localizer.Match(culture) is null) culture = Localizer.English; // not offered (Malay may be put away): the source is told what the window shows
        Localizer.SetLanguage(culture);
        ForgetSaid();
        string? failure = null;
        try
        {
            _source.LanguageChanged(culture);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex); // the screen is still switched as a whole; only the next start does not know of it (12-23)
        }

        IsLanguageMenuOpen = false;
        RefreshText();
        _ = RefreshRolesAsync(false); // the model names ("Built-in · …") are the source's words in the language they were read in
        Toast = string.Empty;
        if (failure is not null) SetToast(string.Format(Localizer.Get("Toast.LanguageNotKept"), failure));
    }

    /// <summary>
    /// What a press left on a page ("已添加。", "这不是一个网址…") is a string of its own that no re-read touches; it stood in the old language
    /// (12-24, real window). It is not said again: what it was about is over. The conversation stays as it was written.
    /// </summary>
    private void ForgetSaid()
    {
        Calendar.ForgetSaid();
        Tasks.ForgetSaid();
        Study.ForgetSaid();
        StudyPlan.ForgetSaid();
        Lectures.ForgetSaid();
        Reader.ForgetSaid();
        Sandbox.ForgetSaid();
        Dialog.ForgetSaid();
        Settings.ForgetSaid();
        VoiceHint = string.Empty;
        ImageNotice = string.Empty;
        ImageNoticeHasSettings = false;
    }

    /// <summary>
    /// Re-read every view-model string. Called by the window on open and whenever
    /// <see cref="Localizer.LanguageChanged"/> fires, so every window stays in sync.
    /// </summary>
    public void RefreshText()
    {
        OnPropertyChanged(nameof(ReadWebText));
        Settings.RefreshTitles();
        OnPropertyChanged(nameof(KeepOnTopTip));
        HeardFix.Notify();
        Lectures.RefreshText();
        PortalBin.RefreshText();
        RewordUndo(); // design 48, 4-3
        Settings.Storage.RefreshText();   // design 25, S7: the data-folder block stayed in the start-up language
        Settings.Model.SetLocalStatus(_source.LocalModelStatus());
        RefreshOcrState();
        Settings.Model.SetGpuState(_source.GpuEnabled(), _source.GpuEnabled() && _source.GpuDevice() is { Length: > 0 } gpu ? string.Format(Localizer.Get("Settings.Model.GpuDevice"), gpu) : string.Empty); // user test 12-06 (#22); review T11: no card named when it is off

        Settings.EmailRetrieval.SetMailFolders(_source.MailFolders());
        Settings.EmailRetrieval.BuildMailboxes();

        var thunderbird = _source.ThunderbirdMail();
        Settings.EmailRetrieval.SetThunderbirdStatus(thunderbird.Status, thunderbird.Available, thunderbird.Enabled);

        Settings.EmailRetrieval.SetProviders(_source.MailProviders());
        RefreshEmailAccounts();
        Settings.WebBrowsing.SetSources(_source.WebSources());
        foreach (var row in Settings.WebBrowsing.Sources)
            row.SetCookieState(_source.WebCookieSet(row.Host));

        Tasks.Refresh();
        var cloud = _source.CloudSettings();
        Settings.Model.SetCloudValues(cloud.Model, cloud.Url, cloud.Configured);
        Settings.Model.ApiKey.Note = _source.CloudKeyNote();   // design 39, Z2
        Settings.EmailRetrieval.SecretNote = _source.EmailSecretNote();   // 12-14 review: no "stored encrypted" when it cannot be
        Settings.Model.SetCloudStatus(cloud.Configured
            ? Localizer.Get("Settings.Model.CloudSaved") + " " + cloud.Model
            : Localizer.Get("Settings.Model.CloudNotConfigured"));
        CloudAccounts.RefreshText();   // design 45, 1-4
        OldKeyFiles.RefreshText();
        Calendar.RefreshText();
        StudyPlan.RefreshText();
        if (NavLearning is not null)
            foreach (var item in NavLearning.Concat(NavAi)) item.RefreshText();
        UpdateModelBadge();
        RefreshOverview();
        RefreshPendingPreview();
        Dialog.RefreshText(BuildDialogButtons);
        SayStripButtons();
        Dialog.Form?.RefreshText();
        Sandbox.RefreshText();
        Reader.RefreshText();
        CoursePlan.RefreshText();
        Timetable.RefreshText();
        Study.RefreshText();
        Outbound.RefreshText();
        Advanced.RefreshText();
        foreach (var reminder in DueReminders) reminder.RefreshText();
        MailViewer.RefreshText();
        DialogFiles.RefreshText(); // design 55
        ViewerFiles.RefreshText();
        MailFilesList.RefreshText();
        Import?.RefreshText();
        OnPropertyChanged(nameof(ImportAsideText));
        MailReport.RefreshText();
        Avatar.RefreshText();
        // who answered, reworded in the new language (design 04, T5)
        foreach (var message in Chat.Where(m => m.StampInfo is not null)) message.RefreshStamp();
        foreach (var message in Chat) message.RewordSaved(); // design 32
        History?.RefreshText();
        Saving?.RefreshText();
        Help.RefreshText();
        RefreshMailStatus();
        foreach (var card in Cards) card.Refresh();
        RefreshTimeViews();
        RebuildLanguageMenu();
        OnAllPropertiesChanged();
    }

    /// <summary>Design 49, 5-2: the interface is in Malay, which no person has proofread.</summary>
    public bool IsMalay => Localizer.Current == Localizer.Malay;

    private void RebuildLanguageMenu()
    {
        Languages.Clear();
        foreach (var code in Localizer.Languages)
        {
            var culture = code;
            Languages.Add(new LanguageOption(
                culture,
                Localizer.DisplayName(culture),
                culture == Localizer.Current,
                new RelayCommand(() => ApplyLanguage(culture))));
        }
    }

    private void GoHome()
    {
        CloseOverlays();
        Toast = string.Empty;
    }

    /// <summary>
    /// Re-layout v2: the input box is the assistant's. The question goes into the chat,
    /// a "thinking…" line holds the answer's place, and the answer replaces it. Before v2
    /// the text and the answer were both added to today's reminder line.
    /// </summary>
    private void SubmitInput()
    {
        var text = InputText.Trim();
        // a picture may be sent without words (design 07, R24)
        if (HasAttachment)
        {
            _ = SubmitWithImageAsync(text);
            return;
        }

        if (text.Length == 0) return;

        InputText = string.Empty;
        Ask(text);
    }

    /// <summary>
    /// A button under an answer (12-23): its id goes along, so it acts on what it stands under. By its words alone the last answer's
    /// button of the same name was meant, and 「忽略这一条」 under an older answer dropped the newest item.
    /// </summary>
    private void PressChoice(string label, string? action) => Ask(label, action);

    private void Ask(string text) => Ask(text, null);

    /// <summary>One question to the assistant, from the input box or from a note, or a button of an answer.</summary>
    private void Ask(string text, string? action)
    {
        AssistantOpen = true; // asking is what opens the panel
        var pending = WaitingLine();
        AddTurn(new ChatMessage(ChatRole.User, text), pending);

        _ = AskAndShowAsync(text, pending, action: action);
    }

    /// <summary>[C09] Design 22, R20: the chip pressed shows as the student's line; the program's answer replaces the pending one.</summary>
    private void PressChip(ReplyChip chip)
    {
        AssistantOpen = true;
        var pending = WaitingLine();
        AddTurn(new ChatMessage(ChatRole.User, chip.Label), pending);
        _ = AskAndShowAsync(chip.Label, pending, () => _source.PressChipAsync(chip.ActionId, chip.Label));
    }

    /// <summary>Free text goes to the backing service; the answer replaces the pending line.</summary>
    private async Task AskAndShowAsync(string text, ChatMessage pending, Func<Task<AssistantReply?>>? fetch = null, string? action = null)
    {
        using var stop = new CancellationTokenSource();
        var before = BeforeTurn(pending);
        try
        {
            var waiting = StudyPlanWaiting ? Cards[1].Items.FirstOrDefault(i => i.Plan is not null)?.Ref : null;
            var reply = fetch is not null
                ? await fetch().ConfigureAwait(true)
                : await _source.AskReplyAsync(text, ProgressFor(pending, stop, action)).ConfigureAwait(true);
            if (stop.IsCancellationRequested && !DoneAnyway(reply))
            {
                OnUi(() => ShowStopped(pending, text, before));
                return;
            }

            if (reply?.Plan is { } plan)
            {
                // a study plan: the program says what it did (no model wrote this); a draft that was
                // already waiting is that one, not a new one
                var reopened = plan.Reference is not null && plan.Reference == waiting;
                void ShowPlan()
                {
                    ShowPlanAnswer(pending, plan, reopened, reply);
                    TurnArrived(pending, reply, answered: true); // design 32, R5
                }

                if (Dispatcher.UIThread.CheckAccess()) ShowPlan();
                else Dispatcher.UIThread.Post(ShowPlan);
                return;
            }

            // design 25, R13: the program's own sentence in the bubble follows the question
            var line = reply is null || string.IsNullOrWhiteSpace(reply.Answer)
                ? Localizer.GetIn(Localizer.LanguageOf(text), "Assistant.NoAnswer")
                : reply.Answer.Trim();
            var note = NoteOf(reply);
            // a view or cancel with no draft waiting: the answer offers to plan one
            var offer = reply?.OfferPlan == true;
            void Show()
            {
                if (offer) pending.PlanLink = ChatPlanLink.Offer;
                // who really answered, under the answer (design 04, T5)
                pending.StampInfo = reply?.Stamp;
                pending.RouteInfo = reply?.Route;
                pending.SetSources(reply?.Sources ?? [], OpenSourceAsync);
                pending.SetUnconfirmed(reply?.Unconfirmed ?? [], OpenRawMaterial);
                pending.SetMailFiles(reply?.MailFiles, _source, this); // design 61, R3
                pending.SetMailFileMaterials(reply?.MailFileMaterials, id => OpenKnowledgeAsync(id, null)); // T133's 打开
                pending.SetGuide(reply?.Route?.Guide, OpenGuideTopic);
                pending.SetChoices(ChoicesBesideCards(reply), PressChoice); // #19: "which date?" answered with a press; [C12] 40, 3-2
                pending.SetChip(reply?.Chip, PressChip); // [C09] design 22, R20
                OpenFromAnswer(reply?.Open); // C13: "去日历页看这一天" opens the calendar on that day
                pending.SetTranslate(reply?.TranslateTo, TranslatorFor(reply)); // design 23, R19
                pending.ClashLine = reply?.ClashLine; // design 31, R12: under the answer, not in it
                pending.Stamp = RouteText.Line(reply?.Route, reply?.Stamp);
                pending.StampTip = RouteText.Tip(reply?.Route);
                ShowAnswer(pending, line, note);
                ShowCards(pending, reply); // [C12] design 22, 4.1: one card for each proposal the turn put under To confirm (read again just above)
                TurnArrived(pending, reply, answered: !string.IsNullOrWhiteSpace(reply?.Answer)); // design 32, R5
                _ = RefreshRolesAsync(false);
            }

            if (Dispatcher.UIThread.CheckAccess()) Show();
            else Dispatcher.UIThread.Post(Show); // a service may answer from a worker thread
        }
        catch (Exception) when (stop.IsCancellationRequested)
        {
            OnUi(() => ShowStopped(pending, text, before));
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                ShowAnswer(pending, Localizer.Reason(ex), null);
                TurnArrived(pending, null, answered: false); // design 32, R4: not saved
            });
        }
    }

    private static string? NoteOf(AssistantReply? reply)
    {
        if (reply is null) return null;
        var notes = reply.Notes.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
        return notes.Count == 0 ? null : string.Join("\n", notes);
    }

    /// <summary>
    /// The answer to a plan request: what was drafted (or reopened), the small week, and the way to
    /// the page. A plan that staged nothing still leads to the page, where it says what did not fit.
    /// </summary>
    private void ShowPlanAnswer(ChatMessage pending, StudyPlanSnapshot plan, bool reopened, AssistantReply? reply = null)
    {
        pending.PlanReference = plan.Reference;
        // one button (5.2): view the draft (or the week where not one block fitted), go to the calendar when every
        // task already has its time, offer to plan when a view or cancel found no draft
        pending.PlanNext = plan.Covered?.Next;
        pending.PlanLink = plan.IsStaged ? ChatPlanLink.Open
            : plan.Covered is not null ? ChatPlanLink.Calendar
            : reply?.OfferPlan == true ? ChatPlanLink.Offer
            : plan.HasTasks ? ChatPlanLink.Start
            : ChatPlanLink.None;
        // the program's own sentence when the source gives one (the same words as the AI notes' record); the demo's words otherwise
        var own = reply is not { Answer.Length: > 0 };
        var answer = own ? StudyPlanText.Reply(plan, reopened) : reply!.Answer.Trim();
        var note = own ? StudyPlanText.ReplyNote(plan) : NoteOf(reply);
        ShowAnswer(pending, answer, note, plan.LiveBlocks.Count > 0 ? PlanThumb.From(plan, onGrey: true) : null);
        // the page is open: it shows the draft the assistant just made or reopened
        if (ShowStudyPlan && plan.IsStaged) StudyPlan.Open();
    }

    /// <summary>The assistant's small weeks follow the waiting draft (what is left out, the colours).</summary>
    private void RefreshPlanPictures()
    {
        var plan = StudyPlan.Plan;
        foreach (var message in Chat.Where(m => m.HasPlan && m.PlanReference is not null))
        {
            if (plan is not null && plan.Reference == message.PlanReference)
                message.Plan = PlanThumb.From(plan, onGrey: true);
        }
    }

    private void ShowAnswer(ChatMessage pending, string line, string? note, PlanThumb? plan = null)
    {
        pending.WaitText = string.Empty;
        pending.CanUseLocal = false;
        pending.CanStop = false;
        pending.IsStopping = false;
        pending.StopCommand = null;
        pending.Text = line;
        pending.Note = note;
        pending.Plan = plan;
        pending.IsPending = false;
        // an answer may have proposed changes: the inbox and the cards re-read
        ReloadBoards();
        UpdateInboxBadge();
        NextInLine(pending); // after the re-read: what is waiting now was there before the next question
        // the question and what the AI did are on the AI notes page now
        if (IsSandboxPage) Sandbox.Refresh();
    }

    /// <summary>
    /// The Ollama window asks the backing store to switch; the mention that switching
    /// frees the bundled model is part of the window's own note.
    /// </summary>
    /// <summary>
    /// Hardware acceleration: the store owns the flag; the row only shows it. Switching it
    /// re-registers the provider, so it takes effect on the next model call.
    /// </summary>
    /// <summary>
    /// The primary model: saving it registers the provider immediately, so the next answer
    /// comes from the endpoint the fields describe.
    /// </summary>
    // ---------- retrieval: email accounts ----------

    private void AddEmailAccount(string address, string host, int port, string secret, int days, bool unread)
    {
        var (failure, note) = _source.AddEmailAccountWithNote(address, host, port, secret, days, unread);
        if (failure is not null)
        {
            Settings.EmailRetrieval.ShowStatus(failure);
            return;
        }

        Settings.EmailRetrieval.ClearForm();
        // 12-14 review: what happened to the password (not saved, file busy, old file moved aside) is shown with "Added"
        Settings.EmailRetrieval.ShowStatus(note is null
            ? string.Format(Localizer.Get("Settings.Email.Added"), address)
            : string.Format(Localizer.Get("Settings.Email.Added.WithNote"), address, note));
        Settings.EmailRetrieval.SecretNote = _source.EmailSecretNote();
        RefreshEmailAccounts();
        RefreshMailStatus(); // design 44: with an account, mail is set up
    }

    /// <summary>The address the question "remove this mail account?" is about.</summary>
    private string _mailAccountToRemove = string.Empty;

    private void AskRemoveEmailAccount(string address)
    {
        _mailAccountToRemove = address;
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.MailAccountRemove, Localizer.Get("Settings.Email.Remove.Title"),
            string.Format(Localizer.Get("Settings.Email.Remove.Body"), address), BuildDialogButtons(DialogKind.MailAccountRemove));
    }

    private void RemoveEmailAccount(string address)
    {
        _source.RemoveEmailAccount(address);
        Settings.EmailRetrieval.ShowStatus(string.Format(Localizer.Get("Settings.Email.Removed"), address));
        Settings.EmailRetrieval.SecretNote = _source.EmailSecretNote();
        RefreshEmailAccounts();
        RefreshMailStatus();
    }

    /// <summary>Design 44, R12: really signs in, which can take up to half a minute, so the row says so and the window stays free.</summary>
    private async void TestEmailAccount(string address)
    {
        if (Settings.EmailRetrieval.Accounts.FirstOrDefault(a => a.Address == address) is not { Testing: false } row) return;
        row.Testing = true;
        row.Say(() => Localizer.Get("Settings.Email.Testing"));
        MailAccountTest got;
        try
        {
            got = await Task.Run(() => _source.TestEmailAccountAsync(address));
        }
        catch
        {
            got = new MailAccountTest(MailProblem.Failed);
        }

        row.Testing = false;
        // the list may have been made again while it waited: the row there now says it
        (Settings.EmailRetrieval.Accounts.FirstOrDefault(a => a.Address == address) ?? row).Say(() => got.Problem == MailProblem.None
            ? string.Format(Localizer.Get("Settings.Email.TestOk"), got.Count)
            : MailText.Problem(got.Problem, address));
    }

    /// <summary>
    /// "Import from Thunderbird" reads the accounts the user already has, so nobody has to
    /// type a server twice. It reports what it found instead of silently doing nothing.
    /// </summary>
    private void ImportEmailAccounts()
    {
        var imported = _source.ImportEmailAccounts();
        Settings.EmailRetrieval.ShowStatus(imported);
        RefreshEmailAccounts();
        RefreshMailStatus();
    }

    /// <summary>Re-scan Thunderbird's profiles after the user adds an account there.</summary>
    private void RefreshThunderbird()
    {
        _source.RescanMail();
        var (status, available, enabled) = _source.ThunderbirdMail();
        Settings.EmailRetrieval.SetThunderbirdStatus(status, available, enabled);
        RefreshMailStatus();
        SetToast(status);
    }

    private void ToggleThunderbird(bool enabled)
    {
        try
        {
            _source.SetUseThunderbird(enabled);
        }
        catch (Exception ex)
        {
            // the box goes back to what is stored (12-23)
            var stored = _source.ThunderbirdMail();
            Settings.EmailRetrieval.SetThunderbirdStatus(stored.Status, stored.Available, stored.Enabled);
            SetToast(Localizer.Get("Sandbox.SaveFailed") + " " + Localizer.Reason(ex));
            return;
        }

        var (status, available, _) = _source.ThunderbirdMail();
        Settings.EmailRetrieval.SetThunderbirdStatus(status, available, enabled);
        // design 11, R40: the first time on, say that only the inboxes were ticked
        RefreshMailStatus(); // "read now" can be pressed at once: it stayed grey until the page was opened again (real mailbox, 12-29)
        SetToast(Localizer.Get(enabled && _source.TakeThunderbirdFirstOn() ? "Mail.Thunderbird.FirstOn" : enabled ? "Mail.Toast.On" : "Mail.Toast.Off"));
    }

    /// <summary>A switch on one mailbox folder: persist it and keep the list in sync.</summary>
    private void ToggleMailFolder(string account, string folder, bool enabled)
    {
        _source.SetMailFolderEnabled(account, folder, enabled);
        RefreshMailFolders();
        SetToast(string.Format(Localizer.Get("Mail.Toast.Folder"), account, folder, Localizer.Get(enabled ? "Mail.Toast.Reads" : "Mail.Toast.Skips")));
    }

    /// <summary>A mailbox switch: every folder of that mailbox follows it.</summary>
    private void ToggleMailbox(string mailbox, bool enabled)
    {
        foreach (var folder in Settings.EmailRetrieval.MailFolders.Where(f => f.Mailbox == mailbox))
        {
            _source.SetMailFolderEnabled(folder.Account, folder.Folder, enabled);
        }

        RefreshMailFolders();
        SetToast(string.Format(Localizer.Get("Mail.Toast.Mailbox"), mailbox, Localizer.Get(enabled ? "Mail.Toast.Reads" : "Mail.Toast.Skips")));
    }

    private void OnlyMailbox(string mailbox)
    {
        _source.SetOnlyMailbox(mailbox);
        RefreshMailFolders();
        SetToast(string.Format(Localizer.Get("Mail.Toast.Only"), mailbox));
    }

    private void RefreshMailFolders()
    {
        Settings.EmailRetrieval.SetMailFolders(_source.MailFolders());
        Settings.EmailRetrieval.BuildMailboxes();
        RefreshMailStatus(); // the last box taken away, or the first one ticked (12-29)
    }

    private void RefreshEmailAccounts()
    {
        Settings.EmailRetrieval.SetAccounts(_source.EmailAccounts());
        Settings.EmailRetrieval.ShowAccountsNote = _source.MailAccountsNote();
    }

    // ---------- retrieval: web pages ----------

    /// <summary>Re-read the sources after an approval change, so the rows show the new state.</summary>
    private void RefreshWebSources()
    {
        Settings.WebBrowsing.SetAllowedDomains(_source.WebAllowedDomains());
        Settings.WebBrowsing.SetSources(_source.WebSources());
        foreach (var row in Settings.WebBrowsing.Sources)
            row.SetCookieState(_source.WebCookieSet(row.Host));
    }

    /// <summary>Read one page now and put the verdict on its row; never opens a login form.</summary>
    private async Task ReadWebOnceAsync(WebSourceRow row)
    {
        row.ShowVerdict(Localizer.Get("Settings.Web.Reading"));
        try
        {
            row.ShowVerdict(await _source.ReadWebOnceAsync(row.Url).ConfigureAwait(true));
        }
        catch (Exception ex)
        {
            row.ShowVerdict(Localizer.Reason(ex));
        }
    }

    private void AddWebSource(string url)
    {
        if (_source.AddWebSource(url) is { } failure)
        {
            Settings.WebBrowsing.ShowStatus(failure);
            return;
        }

        Settings.WebBrowsing.NewUrl = string.Empty;
        Settings.WebBrowsing.ShowStatus(_source.WebSourceNote ?? Localizer.Get("Settings.Web.Added")); // review item 30
        Settings.WebBrowsing.SetSources(_source.WebSources());
        foreach (var row in Settings.WebBrowsing.Sources)
            row.SetCookieState(_source.WebCookieSet(row.Host));
    }

    private void RemoveWebSource(string url)
    {
        _source.RemoveWebSource(url);
        // the address goes back into the box below when that is empty: one press on 添加网页 puts the page back
        if (Settings.WebBrowsing.NewUrl.Trim().Length == 0) Settings.WebBrowsing.NewUrl = url;
        Settings.WebBrowsing.ShowStatus(Localizer.Get("Settings.Web.Removed"));
        Settings.WebBrowsing.SetSources(_source.WebSources());
        foreach (var row in Settings.WebBrowsing.Sources)
            row.SetCookieState(_source.WebCookieSet(row.Host));
    }

    /// <summary>Rebuild everything the user can see from the data source.</summary>
    public void ReloadBoards()
    {
        foreach (var card in Cards) card.Refresh();
        RefreshPortalBin();
        RefreshConfirmed(); // design 48, 4-3
        RefreshPortalDaily();

        // the calendar, the strip, the Today list and the cards read the data again (design 12, R7, F9)
        RefreshTimeViews();

        // a draft withdrawn because every block in it was over says so once (R11)
        string? notice = null;
        try
        {
            notice = _source.TakeStudyPlanNotice();
        }
        catch (Exception)
        {
            // a source that cannot answer has nothing to say
        }

        if (!string.IsNullOrWhiteSpace(notice)) SetToast(notice);
    }

    /// <summary>「去日历」 under an answer that found every task already planned: the month, on the next study entry.</summary>
    public RelayCommand GoCalendarFromPlanCommand { get; }

    /// <summary>
    /// The connection test: one real request to what is typed in the form, off the UI thread.
    /// The result line shows the endpoint's own error text when it fails — "找不到模型" is never
    /// a verdict this method can produce.
    /// </summary>
    private void TestCloud(string model, string url, string apiKey)
    {
        Settings.Model.BeginTest();

        _ = Task.Run(async () =>
        {
            CloudTestResult result;
            try
            {
                result = await _source.TestCloudAsync(model, url, apiKey).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                result = new CloudTestResult(false, Localizer.Reason(ex), 0);
            }

            Dispatcher.UIThread.Post(() => Settings.Model.ShowTestResult(result));
        });
    }

    private void SaveCloud(string model, string url, string apiKey)
    {
        if (_source.SaveCloud(model, url, apiKey) is { } failure)
        {
            // inline as well as a toast: the reason has to be readable next to the fields
            Settings.Model.ShowSaveFailure(failure);
            SetToast(failure);
            return;
        }

        Settings.Model.MarkSaved(model);

        var saved = _source.CloudSettings();
        Settings.Model.SetCloudValues(saved.Model, saved.Url, saved.Configured);
        Settings.Model.ApiKey.Note = _source.CloudKeyNote();   // design 39, Z2
        Settings.Model.SetCloudStatus(saved.Configured
            ? Localizer.Get("Settings.Model.CloudSaved") + " " + model
            : Localizer.Get("Settings.Model.CloudNotConfigured"));
        UpdateModelBadge();
        SetToast(Localizer.Get("Settings.Model.CloudSavedShort"));
    }

    private void RemoveCloud()
    {
        if (_source.RemoveCloud() is { } failure)
        {
            Settings.Model.ShowSaveFailure(failure);
            SetToast(failure);
            return;
        }

        Settings.Model.MarkRemoved();
        Settings.Model.SetCloudStatus(Localizer.Get("Settings.Model.CloudNotConfigured"));
        UpdateModelBadge();
        SetToast(Localizer.Get("Settings.Model.Removed"));
    }

    private void ToggleGpu(bool enabled)
    {
        if (_source.SetGpu(enabled) is { } failure)
        {
            SetToast(failure);
            return;
        }

        Settings.Model.SetGpuState(_source.GpuEnabled(), _source.GpuEnabled() && _source.GpuDevice() is { Length: > 0 } gpu ? string.Format(Localizer.Get("Settings.Model.GpuDevice"), gpu) : string.Empty); // user test 12-06 (#22); review T11: no card named when it is off
        // review T11: the built-in model already loaded keeps its device until the app is opened again
        SetToast(Settings.Model.GpuStateLabel + " " + Localizer.Get("Settings.Model.GpuRestart"));
    }

    private void EnableOllama(string model)
    {
        if (_source.EnableOllama(model) is { } failure)
        {
            SetToast(failure);
            return;
        }

        Settings.Model.CompleteOllamaSwitch(true, _source.LocalModelStatus());
        SetToast(_source.LocalModelStatus());
    }

    /// <summary>The Model Configuration form reports intent through events; the shell answers.</summary>
    private void WireModelSection()
    {
        Settings.Model.AdvancedRequested += OpenAdvanced;
        // Check opens the picker (the list of sizes plus the hardware recommendation); the download
        // only starts once a model is chosen
        Settings.Model.CheckRequested += () =>
        {
            Settings.Model.RefreshModelChoices(_source.LocalModelOptions(), _source.RecommendedLocalModelId());
            Settings.Model.OpenModelPicker();
        };
        Settings.Model.ModelInstallRequested += id => _ = InstallChosenModelAsync(id);
        Settings.Model.InstallCancelRequested += () => _listInstall?.Cancel(); // design 50, C6
        // "add custom models and services": the roles table is where models sit side by side (design 04, 5.2)
        Settings.Model.AddRequested += () => Settings.Model.RequestScrollToRoles();
        WireModelRoles();
        Settings.Model.DeleteRequested += AskRemoveLocalModel;
        Settings.Model.OllamaEnableRequested += EnableOllama;
        Settings.Model.GpuToggleRequested += ToggleGpu;
        Settings.Model.CloudSaveRequested += SaveCloud;
        Settings.Model.CloudRemoveRequested += RemoveCloud;
        Settings.Model.CloudTestRequested += TestCloud;

        Settings.EmailRetrieval.AddRequested += AddEmailAccount;
        Settings.EmailRetrieval.RemoveRequested += AskRemoveEmailAccount;
        Settings.EmailRetrieval.TestRequested += TestEmailAccount;
        Settings.EmailRetrieval.ImportRequested += ImportEmailAccounts;
        Settings.EmailRetrieval.AccountsNoteCloseRequested += () =>
        {
            _source.DismissMailAccountsNote();
            Settings.EmailRetrieval.ShowAccountsNote = false;
        };
        Settings.EmailRetrieval.RescanRequested += RefreshThunderbird;
        Settings.EmailRetrieval.UseThunderbirdRequested += ToggleThunderbird;
        Settings.EmailRetrieval.MailFolderToggleRequested += ToggleMailFolder;
        Settings.EmailRetrieval.MailboxToggleRequested += ToggleMailbox;
        Settings.EmailRetrieval.OnlyMailboxRequested += OnlyMailbox;
        WireMailSettings();
        Settings.WebBrowsing.AddRequested += AddWebSource;
        Settings.WebBrowsing.AllowRequested += row =>
        {
            var failure = _source.AllowWebDomain(row.Host);
            Settings.WebBrowsing.ShowStatus(failure ?? Localizer.Get("Settings.Web.AllowOk") + " " + row.Host);
            RefreshWebSources();
        };
        Settings.WebBrowsing.RevokeRequested += row =>
        {
            var failure = _source.RevokeWebDomain(row.Host);
            Settings.WebBrowsing.ShowStatus(failure ?? Localizer.Get("Settings.Web.RevokeOk") + " " + row.Host);
            RefreshWebSources();
        };
        Settings.WebBrowsing.ReadOnceRequested += row => _ = ReadWebOnceAsync(row);
        Settings.WebBrowsing.CookieSaveRequested += row =>
        {
            var failure = _source.SetWebCookie(row.Host, row.CookieText.Trim());
            if (failure is null)
            {
                row.CookieText = string.Empty;      // never keep the credential on screen
                row.SetCookieState(true);
            }
            Settings.WebBrowsing.ShowStatus(failure ?? Localizer.Get("Settings.Web.CookieSaved") + " " + row.Host);
        };
        Settings.WebBrowsing.CookieClearRequested += row =>
        {
            var failure = _source.ClearWebCookie(row.Host);
            if (failure is null) row.SetCookieState(false);
            Settings.WebBrowsing.ShowStatus(failure ?? Localizer.Get("Settings.Web.CookieCleared") + " " + row.Host);
        };
        Settings.WebBrowsing.RemoveRequested += RemoveWebSource;

        // 学校门户 (plan section 十.3): address, sign-in and read; the shell answers in ShellViewModel.Portal.cs.
        // It replaces the older scan hook: the read runs off the UI thread in the source and every read ends
        // with ReloadBoards() (TW a84e0b2 / ccb1e40 made the same two fixes on the old hook).
        WirePortalSection();

        // design 24, 4.1: 检查这台电脑 in Settings › General
        WireEnvCheck();

        // design 45, 1-7 B: 程序详情 reads its facts from the source and opens the licences and the source folder
        WireSoftware();

        // design 45, 1-7 C: 离线与网络 reads its facts from the source; its links open the sections with the switches
        WireOffline();

        // design 45, 1-7 A: 存储与数据 counts in the background; its clears use the confirmations that already exist
        WireStorage();

        // storage: where the big files live, and the update check
        Settings.Storage.SetCurrent(_source.DataRootPath(), _source.AppVersion());
        Settings.Storage.DataRootRequested += async path =>
        {
            // the copy runs off the UI thread with its progress; the new folder is saved only once it worked,
            // and then the app has to be restarted at once (01 section 6)
            if (Settings.Storage.IsCopying) return;
            // design 49, 5-4 R5, R6: a folder that already holds data is asked about, never copied into
            if (!await FolderTakesACopyAsync(path).ConfigureAwait(true)) return;
            Settings.Storage.BeginCopy();
            var progress = new Progress<double>(Settings.Storage.ReportCopy);
            string? failure;
            try
            {
                failure = await _source.ChangeDataRootAsync(path, progress).ConfigureAwait(true);
            }
            catch (Exception)
            {
                failure = Localizer.Get("Portal.Error.Failed");
            }

            static string Restart() => Localizer.Get("Settings.Storage.Restart");
            Settings.Storage.EndCopy(failure ?? Restart(), failure is null ? Restart : null);
        };
        WireUpdates();
    }

    /// <summary>
    /// Open the advanced panel on whatever the backing store currently reports. P0 shows the
    /// prompts and parameters read-only; the panel is a window over the settings page, so the
    /// page stays where it was when it closes.
    /// </summary>
    private void OpenAdvanced()
    {
        try
        {
            Advanced.Open(_source.AdvancedSnapshot());
        }
        catch (Exception ex)
        {
            SetToast(Localizer.Reason(ex));
        }
    }

    /// <summary>Screenshots and tests: show a notice the way any action would (design 08, U6).</summary>
    public void ShowNotice(string text) => SetToast(text);

    private string? _converting;

    /// <summary>12-24: the line stays while Word or PowerPoint works on a file, and goes when it is done. An open reader shows it in its own line.</summary>
    private void ShowConverting(string? words)
    {
        if (words is null)
        {
            if (_converting is not null && Toast == _converting) SetToast(string.Empty);
            _converting = null;
            return;
        }

        if (Reader.IsOpen) return;
        SetToast(words);
        _toastTimer.Stop();
        _converting = words;
    }

    private void SetToast(string text)
    {
        SetToastLink(string.Empty, null);
        Toast = text;
        _toastTimer.Stop();
        if (!HasToast) return;
        _toastTimer.Interval = NoticeDuration(text);
        _toastTimer.Start();
    }

    /// <summary>
    /// Escape closes the top-most layer (design 08, U7). Both windows call this, so the real program and the
    /// sandbox behave the same. Top-most first: a menu, the question before sending to the cloud (Escape = don't
    /// send), a mail's kept text, the dialog, the help panel (it opens over the reader), the calendar, the reader,
    /// the advanced panel, then the page's own layers and the shell overlays.
    /// </summary>
    private bool _askWarmed;

    /// <summary>Design 40, 10.2-4: the cursor entered an ask box; the first time in this run the source warms the local model up.</summary>
    public void AskBoxFocused()
    {
        if (_askWarmed) return;
        _askWarmed = true;
        _source.WarmUpAsk();
    }

    public void CloseTopmost()
    {
        if (IsLanguageMenuOpen) IsLanguageMenuOpen = false;
        else if (Avatar.IsMenuOpen) Avatar.IsMenuOpen = false;
        else if (Avatar.IsViewOpen) Avatar.IsViewOpen = false; // user test 12-06: the large picture covers the window
        else if (IsPictureViewOpen) ClosePicture(); // user test 12-07: a sent picture, large, covers the window too
        else if (Outbound.IsOpen) Outbound.CancelCommand.Execute(null);
        // design 55, step 5: the import dialog opens over the files from mail; Escape cancels it (not while it adds)
        else if (ImportOpen && Import is { } import) { if (import.CancelCommand.CanExecute(null)) import.CancelCommand.Execute(null); }
        // 12-23: these two cover the window as well; Esc closed the page behind them and left them standing
        else if (SavedOpen) CloseSavedCommand.Execute(null);
        else if (MailViewer.IsOpen) MailViewer.Close();
        else if (MailReport.IsOpen) MailReport.Close();
        else if (Dialog.IsOpen) Dialog.CancelCommand.Execute(null);
        else if (MailFilesList.IsOpen) MailFilesList.Close();
        else if (HelpOpen) CloseFloating();
        else if (AssistantOpen && Chat.FirstOrDefault(m => m.NoteEditing) is { } noted) CancelNoteCommand.Execute(noted); // R28
        else if (AssistantOpen && History.IsOpen) History.StepBack(); // design 32: beside the page, so before the page's own layers
        // design 48, 4-1 and 4-2: the two lists lie over their page, so they go before it (Esc shut the document and the list with it)
        else if (Reader.IsOpen && CoursePlan.IsOpen) CoursePlan.CloseCommand.Execute(null);
        else if (CurrentPage == NavPage.Calendar && Timetable.IsOpen && !SettingsOpen && !MenuOpen) Timetable.CloseCommand.Execute(null);
        else if (Calendar.IsVisible) Calendar.Close();
        else if (Reader.MapView.CardOpen) Reader.MapView.CloseCard(); // design 33, R11: the node card before the map panel
        else if (Reader.MapView.IsOpen) Reader.MapView.Close(); // design 14, 5.5: the map panel before the reader
        else if (Reader.IsOpen && Reader.HasSelection) Reader.ClearSelection(); // user test 12-06 (#10): the box before the reader
        else if (Reader.IsOpen) { if (Reader.ReadyToLeave()) Reader.Close(); }
        else if (Advanced.IsOpen) Advanced.Close();
        else if (IsTasksPage && !SettingsOpen && Tasks.CancelPending()) { }
        // the study plan: its colour panel first, then back to the month (the draft stays where it is)
        else if (ShowStudyPlan && !SettingsOpen && !MenuOpen && StudyPlan.Colors.IsOpen) StudyPlan.Colors.Close();
        else if (ShowStudyPlan && !SettingsOpen && !MenuOpen && StudyPlan.Looks.IsOpen) StudyPlan.Looks.Close();
        else if (ShowStudyPlan && !SettingsOpen && !MenuOpen) StudyPlan.Close();
        else if (IsSandboxPage && !SettingsOpen && !MenuOpen && Sandbox.History.IsOpen) Sandbox.History.Close(); // design 47, 3-5
        else CloseOverlays();
    }

    // ---------- reminders (plan B5; design 12) ----------

    /// <summary>At most this many reminder cards are on screen; the rest are counted (R9).</summary>
    public const int RemindersShown = 3;

    /// <summary>The Today list as last read (R10); the cards are its reminding rows.</summary>
    private IReadOnlyList<ReminderNotice> _attention = [];

    /// <summary>The reminder cards on screen, most urgent first.</summary>
    public ObservableCollection<ReminderCard> DueReminders { get; } = [];

    public bool HasDueReminders => DueReminders.Count > 0;

    private int _reminderOverflow;

    /// <summary>How many reminding rows did not fit on the three cards.</summary>
    public int ReminderOverflow
    {
        get => _reminderOverflow;
        private set
        {
            if (!Set(ref _reminderOverflow, value)) return;
            OnPropertyChanged(nameof(HasReminderOverflow));
            OnPropertyChanged(nameof(ReminderOverflowText));
        }
    }

    /// <summary>
    /// What the link under the cards counts. The today page's button says how many rows the list has (R10), so there it is every row without a card:
    /// "3 条提醒" over two cards and nothing else leaves one unexplained (12-24). On another page only what is waiting behind the cards.
    /// </summary>
    public int ReminderRest => (OnTodayPage ? Math.Max(_reminderOverflow, Today.Items.Count - DueReminders.Count) : _reminderOverflow) + DueReminders.Count(c => c.IsBehind);

    public bool HasReminderOverflow => ReminderRest > 0;

    /// <summary>"还有 2 条提醒"; a click opens the Today list.</summary>
    public string ReminderOverflowText => ReminderRest == 1
        ? Localizer.Get("Reminder.More.One")
        : string.Format(Localizer.Get("Reminder.More"), ReminderRest);

    private RelayCommand? _openReminderList;

    public RelayCommand OpenReminderListCommand => _openReminderList ??= new RelayCommand(() =>
    {
        Navigate(NavPage.Today);
        Today.OpenList();
    });

    /// <summary>
    /// After any write (calendar, tasks, a confirmation, the study plan, a read): the calendar, the 7-day strip,
    /// the Today list and the cards all read the data again (design 12, R7, F9).
    /// </summary>
    public void RefreshTimeViews()
    {
        if (Calendar is null || Today is null) return;
        Calendar.Reload();
        Dialog.Form?.CheckClashes(again: true); // design 31, R11: an open edit form asks again after the calendar is read
        RefreshOverview();
        CheckReminders(_clock());
    }

    /// <summary>
    /// Ask the data source for the Today list at <paramref name="now"/>, rebuild the list, and reconcile the cards
    /// with it (R7): a card no longer due goes, one still due is updated in place, a new one comes in. A reminder
    /// must never break the app, so a failing source leaves the screen as it was (R16).
    /// </summary>
    public void CheckReminders(DateTime now)
    {
        // a window left open past midnight: the title, the strip, the calendar's today and the texts move together (R15)
        if (now.Date != _seenDay)
        {
            _seenDay = now.Date;
            Calendar.Reload();
            RefreshOverview();
            OnPropertyChanged(nameof(TodayTitle));
        }

        IReadOnlyList<ReminderNotice> list;
        try
        {
            list = _source.Attention(now);
        }
        catch
        {
            return;
        }

        _attention = list;
        var today = now.Date;
        Today.SetRows(list.Select(n => new ReminderItem(n.Title, n.IsOverdue)
        {
            When = WhenText.Standalone(n, today),
            Notice = n,
            OpenCommand = new RelayCommand(() => OpenItem(n)),
            JoinCommand = n.Link is { } link && n.Kind == ReminderCard.BlockKind ? new RelayCommand(() => AskOpenLink(link)) : null,
        }).ToList());

        var due = list.Where(n => n.Reminding && !_dismissedThisRun.Contains(n.Key))
            .OrderBy(n => n.Priority).ThenBy(n => n.At).ThenBy(n => n.Key, StringComparer.Ordinal)
            .ToList();
        NotifyNewReminders(due, now); // design 45, 1-3 R2
        var shown = due.Take(RemindersShown).ToList();
        var keys = shown.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in DueReminders.Where(c => !keys.Contains(c.Key)).ToList()) DueReminders.Remove(gone);
        for (var i = 0; i < shown.Count; i++)
        {
            var existing = DueReminders.FirstOrDefault(c => c.Key == shown[i].Key);
            if (existing is null)
            {
                var card = new ReminderCard(shown[i], DismissReminder, OpenReminder, () => _clock().Date, CompleteReminder,
                    c => { if (c.Notice.Link is { } link) AskOpenLink(link); }, FoldByHand);
                DueReminders.Insert(i, card);
                NewReminderCard(card); // 12-10 walk-through ruling: pops up; off the today page it folds again, or waits for an answer
                continue;
            }

            existing.Update(shown[i]);
            var at = DueReminders.IndexOf(existing);
            if (at != i) DueReminders.Move(at, i);
        }

        ReminderOverflow = Math.Max(0, due.Count - RemindersShown);
        OnPropertyChanged(nameof(HasDueReminders));
        RaiseFold();
        OnPropertyChanged(nameof(RemindersText));
        OnPropertyChanged(nameof(TodaySummary));
    }

    /// <summary>知道了: this reminder (this key) does not come back, also after a restart (R6); the next one moves up.</summary>
    private void DismissReminder(ReminderCard card)
    {
        _dismissedThisRun.Add(card.Key);
        try
        {
            _source.DismissReminder(card.Key, _clock());
        }
        catch
        {
            // the run still remembers it; a restart may show it once more (R6)
        }

        DueReminders.Remove(card);
        OnPropertyChanged(nameof(HasDueReminders));
        CheckReminders(_clock());
    }

    /// <summary>去日历 counts as seen too, then opens the item's day with its row marked (R8).</summary>
    /// <summary>Design 12, F14: 完成 on a deadline's card ticks the task off; the card goes and the lists follow.</summary>
    private void CompleteReminder(ReminderCard card)
    {
        if (card.TaskId is not { } id) return;
        string? refused;
        try
        {
            refused = _source.SetTaskDone(id, true);
        }
        catch (Exception ex)
        {
            refused = Localizer.Reason(ex);
        }

        if (refused is not null)
        {
            SetToast(refused);
            return;
        }

        DismissReminder(card);
        SetToast(Localizer.Get("Calendar.Done.Task"));
        ReloadBoards();
    }

    private void OpenReminder(ReminderCard card)
    {
        var notice = card.Notice;
        DismissReminder(card);
        if (card.IsWaiting)
        {
            // design 12, O7: a waiting item opens To confirm, where it can be confirmed
            Today.CloseList();
            Navigate(NavPage.Inbox);
            return;
        }

        OpenItem(notice);
    }

    /// <summary>A row of the reminder list, or a card: its day on the calendar, its row marked. Not "got it".</summary>
    private void OpenItem(ReminderNotice notice)
    {
        Today.CloseList();
        Navigate(NavPage.Calendar);
        Calendar.Reveal(notice.At.Date, notice.ItemRef);
    }

    /// <summary>The dialog shown before flagged text goes to the cloud.</summary>
    public OutboundConsentViewModel Outbound { get; } = new();

    /// <summary>Cloud calls run off the UI thread; the question is always shown on it.</summary>
    private Task<OutboundAnswer> AskOutboundAsync(OutboundPrompt prompt) =>
        Avalonia.Threading.Dispatcher.UIThread.CheckAccess()
            ? Outbound.AskAsync(prompt)
            : Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Outbound.AskAsync(prompt));

    /// <summary>The study page: documents read, where the user left off, and the pages asked about most.</summary>
    public StudyViewModel Study { get; }

    /// <summary>Open a document from the study page at a page; null on success, else the reason.</summary>
    private async Task<string?> OpenStudyDocumentAsync(string path, int page)
    {
        // the reader is a full page: get the drawer and the settings page out of its way
        ClosePanels();
        return await Reader.OpenAsync(path, page, ClosePanels).ConfigureAwait(true);
    }

    /// <summary>
    /// The reading record is a convenience: a write that fails must not get in the way of
    /// reading, so the failure is dropped here and the page simply shows what was stored.
    /// </summary>
    private static void Record(Action write)
    {
        try
        {
            write();
        }
        catch (Exception)
        {
            // see above
        }
    }

    /// <summary>Show a one-line message on the reasoning panel; used by the reader too.</summary>
    public void Notify(string text) => SetToast(text);

    public void CloseOverlays()
    {
        Reader.Close();
        ClosePanels();
    }

    /// <summary>
    /// What a click beside a floating panel closes: the help panel, the reminder list and the
    /// language menu. The page under them stays open, the reader included.
    /// </summary>
    public void CloseFloating()
    {
        HelpOpen = false;
        IsLanguageMenuOpen = false;
        Today.CloseList();
    }

    /// <summary>Everything except the reader: used when the reader itself is what opens.</summary>
    public void ClosePanels()
    {
        Advanced.Close();
        Settings.Model.ResetAdvancedChevron();
        MenuOpen = false;
        SettingsOpen = false;
        HelpOpen = false;
        IsLanguageMenuOpen = false;
        Today.CloseList();
    }

    // ---------- mock data (localised through the resources) ----------

    private (string, string, IReadOnlyList<CardItem>) BuildCalendar() => _source.CalendarCard();

    private (string, string, IReadOnlyList<CardItem>) BuildPending() => _source.PendingCard();

    private (string, string, IReadOnlyList<CardItem>) BuildNote() => _source.NoteCard();

    // ---------- dialogs (incoming decision / ignore / composer / note) ----------

    private void BeginIncoming(CardItem item, CardViewModel card)
    {
        // a study plan's details are the plan page itself
        if (item.Plan is not null)
        {
            OpenStudyPlan();
            return;
        }

        _dialogItem = item;
        _dialogCard = card;
        _dialogOrigin = DialogOrigin.Pending;
        _reviseFromChat = false; // [C12]
        OpenDialog(DialogKind.IncomingDecision, Localizer.Get("Dialog.Incoming.Title"), item.Summary);
    }

    private void BeginNote(CardItem item, CardViewModel card)
    {
        _dialogItem = item;
        _dialogCard = card;
        _dialogOrigin = DialogOrigin.Note;
        OpenDialog(DialogKind.NoteChoice, Localizer.Get("Dialog.Note.Title"), item.Title);
    }

    private void OpenDialog(DialogKind kind, string title, string body, bool composer = false,
        bool editor = false, string editorText = "", string composerText = "", bool bodyWithEntry = false)
    {
        // a decision about a pending item shows the item the way its row does
        var entry = _dialogOrigin == DialogOrigin.Pending
                    && kind is DialogKind.IncomingDecision or DialogKind.IgnoreConfirm or DialogKind.Composer
            ? EntryFor(_dialogItem)
            : null;
        LoadDialogFiles(entry); // design 55, step 4
        if (kind == DialogKind.IgnoreConfirm && entry is { IsPlan: false }) entry = new InboxEntry(entry.Rows) { AsksIgnore = true };
        Dialog.Open(kind, title, body, BuildDialogButtons(kind), composer, editor, editorText, composerText, entry,
            bodyWithEntry: bodyWithEntry);
    }

    /// <summary>The inbox entry a pending row belongs to (all rows of one proposal), or the row alone.</summary>
    private InboxEntry? EntryFor(CardItem? item)
    {
        if (item is null) return null;
        return InboxEntry.Group(Cards[1].Items).FirstOrDefault(entry => entry.Rows.Contains(item)) ?? new InboxEntry([item]);
    }

    /// <summary>Buttons for a kind; also used to re-label them after a language switch.</summary>
    private IEnumerable<DialogButton> BuildDialogButtons(DialogKind kind) => kind switch
    {
        DialogKind.IncomingDecision => IncomingButtons(),
        DialogKind.EntryEdit => StripEditButtons(),
        DialogKind.EntryPairedTask => StripPairedButtons(),
        DialogKind.PendingEdit =>
        [
            new(Localizer.Get("Revise.Save"), new RelayCommand(SaveRevision), true),
            new(Localizer.Get("Revise.Back"), new RelayCommand(BackToDecision)),
        ],
        DialogKind.IgnoreConfirm => IgnoreButtons(),
        DialogKind.PortalBinAsk or DialogKind.PortalBinDelete or DialogKind.PortalClear => PortalBinButtons(kind),
        DialogKind.RawMaterial => RawMaterialButtons(),
        DialogKind.OpenLink =>
        [
            new(Localizer.Get("Link.Ask.Open"), new RelayCommand(OpenAskedLink), true),
            new(Localizer.Get("Link.Ask.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.ReadTextClear =>
        [
            new(Localizer.Get("Privacy.ClearRead.Yes"), new RelayCommand(ClearReadText), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.MailAccountRemove =>
        [
            new(Localizer.Get("Settings.Email.Remove.Yes"), new RelayCommand(() => { Dialog.Close(); RemoveEmailAccount(_mailAccountToRemove); }), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.ConversationsClear =>
        [
            new(Localizer.Get("Chat.Hist.Clear.Do"), new RelayCommand(ClearConversations), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.PortalLogClear =>
        [
            new(Localizer.Get("Privacy.Portal.Clear.Yes"), new RelayCommand(ClearPortalLog), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.PortalSignOut =>
        [
            new(Localizer.Get("Portal.SignOut.Yes"), new RelayCommand(() => _ = SignOutPortalAsync()), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.Composer =>
        [
            new(Localizer.Get("Dialog.Send"), new RelayCommand(SendComposer), true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.NoteChoice =>
        [
            new(Localizer.Get("Dialog.Edit"), new RelayCommand(EditNote), true),
            new(Localizer.Get("Dialog.AiHandle"), new RelayCommand(ComposeFromNote)),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.Info =>
        [
            new(Localizer.Get("Dialog.Ok"), Dialog.CancelCommand, true),
        ],
        DialogKind.LocalModelDelete =>
        [
            new(Localizer.Get("Dialog.Delete"), new RelayCommand(ConfirmRemoveLocalModel), true, Danger: true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        DialogKind.NoteEdit =>
        [
            new(Localizer.Get("Dialog.Save"), new RelayCommand(SaveNote), true),
            new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
        ],
        _ => [],
    };

    /// <summary>A mail's card that only tells something (<see cref="InboxEntry.IsNotice"/>).</summary>
    private static bool IsNotice(CardItem item) => item.Mail?.TellsOnly == true;

    /// <summary>A mail's card whose entry is called off or put off (<see cref="InboxEntry.TakesOff"/>).</summary>
    private static bool TakesOff(CardItem? item) => item?.Mail?.Change is { Settled: true, Kind: MailChangeKind.CalledOff or MailChangeKind.PutOff };

    /// <summary>Confirm, ignore, and edit when the source can correct this item (proposal UC10).</summary>
    private IEnumerable<DialogButton> IncomingButtons()
    {
        if (_dialogItem is { Portal: not null } portalItem) return PortalIncomingButtons(portalItem);
        if (_dialogItem is { } told && IsNotice(told))
        {
            var seen = new List<DialogButton> { new(Localizer.Get("Mail.Notice.Seen"), new RelayCommand(ConfirmIgnore), true) };
            if (told.RawId is { } toldRaw) seen.Add(new DialogButton(Localizer.Get("Raw.FromCard"), new RelayCommand(() => OpenRawById(toldRaw))));
            return seen;
        }

        // design 48, 4-4: not before the entry is said (R5); something called off has its own words (R6)
        var change = _dialogItem?.Mail?.Change;
        var buttons = new List<DialogButton>
        {
            new(Localizer.Get(TakesOff(_dialogItem) ? "Mail.Change.TakeOff" : "Dialog.Confirm"), new RelayCommand(ConfirmIncoming, () => change is not { Asks: true }), true),
            new(Localizer.Get(TakesOff(_dialogItem) ? "Mail.Notice.Seen" : "Dialog.Ignore"), new RelayCommand(AskIgnore)),
        };
        if (_dialogItem is { } item && _source.PendingDraftOf(item) is not null)
            buttons.Add(new DialogButton(Localizer.Get("Dialog.Revise"), new RelayCommand(ReviseIncoming)));
        // design 06, F10: the card's own text can go into the knowledge base; the card stays in To confirm
        if (_dialogItem is { RawId: { } rawId })
            buttons.Add(new DialogButton(Localizer.Get("Raw.FromCard"), new RelayCommand(() => OpenRawById(rawId))));
        return buttons;
    }

    // ---------- design 26: 进入课堂 ----------

    /// <summary>The link the open-link question is about, while it is open.</summary>
    private LinkView? _linkAsked;

    /// <summary>
    /// R17, R18: only a press on 进入课堂 opens a link. A usual meeting site over https, or a site the student trusted, opens at
    /// once; any other site asks first, with "don't ask again for this site"; an http address asks every time, without it.
    /// </summary>
    public void AskOpenLink(LinkView link)
    {
        if (link.Ask == LinkView.No)
        {
            OpenLinkNow(link.Url);
            return;
        }

        _linkAsked = link;
        var http = link.Ask == LinkView.Always;
        Dialog.Open(DialogKind.OpenLink, string.Format(Localizer.Get("Link.Ask.Title"), link.Host),
            Localizer.Get(http ? "Link.Ask.Http" : "Link.Ask.Body"), BuildDialogButtons(DialogKind.OpenLink),
            remember: http ? string.Empty : Localizer.Get("Link.Ask.Remember"));
    }

    private void OpenAskedLink()
    {
        if (_linkAsked is not { } link) return;
        var trust = Dialog.Remember && link.Ask == LinkView.First;
        _linkAsked = null;
        FinishDialog();
        if (trust)
        {
            try
            {
                _source.TrustLinkHost(link.Host);
            }
            catch (Exception ex)
            {
                SetToast(Localizer.Reason(ex));
            }
        }

        OpenLinkNow(link.Url);
        // the next press on the same site does not ask again: the rows read the link's answer afresh
        if (trust) RefreshTimeViews();
    }

    private void OpenLinkNow(string url)
    {
        string? refused;
        try
        {
            refused = _source.OpenLink(url);
        }
        catch (Exception ex)
        {
            refused = Localizer.Reason(ex);
        }

        if (refused is not null) SetToast(string.Format(Localizer.Get("Link.OpenFailed"), refused));
    }

    private void ShowInfoDialog(string titleKey, string bodyKey) =>
        Dialog.Open(DialogKind.Info, Localizer.Get(titleKey), Localizer.Get(bodyKey),
            BuildDialogButtons(DialogKind.Info));

    private void AskRemoveLocalModel() =>
        Dialog.Open(DialogKind.LocalModelDelete, Localizer.Get("Settings.Model.DeleteTitle"),
            Localizer.Get("Settings.Model.DeleteBody"),
            BuildDialogButtons(DialogKind.LocalModelDelete));

    private void ConfirmRemoveLocalModel()
    {
        if (_source.DeleteBuiltIn(out var message) is { } failure)
        {
            SetToast(failure);
            FinishDialog();
            return;
        }

        Settings.Model.SetLocalStatus(_source.LocalModelStatus());
        SetToast(message);
        FinishDialog();
    }

    /// <summary>
    /// Installs the model the person picked in the list (with progress), then switches to it.
    /// Downloading is I/O, so it runs off the UI thread; every completion comes back through the
    /// dispatcher.
    /// </summary>
    private async Task InstallChosenModelAsync(string id)
    {
        // the roles table can open the list while a file is on its way: one at a time, and the line says which
        if (_listInstall is not null)
        {
            SetToast(Settings.Model.InstallNote);
            return;
        }

        Settings.Model.BeginInstall(id);
        using var stop = new CancellationTokenSource();
        _listInstall = stop;

        var progress = new Progress<double>(fraction =>
            Dispatcher.UIThread.Post(() => Settings.Model.ReportInstallProgress(fraction)));

        string? failure;
        try
        {
            failure = await Task.Run(() => _source.InstallLocalModel(id, progress, stop.Token));
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        _listInstall = null;
        Settings.Model.EndInstall();
        if (stop.IsCancellationRequested && failure is not null)
        {
            // the student stopped it: said once, and nothing stays under the row as a reason would
            Settings.Model.EndInstallBusy();
            SetToast(Localizer.Get("Settings.Roles.Install.Cancelled"));
            return;
        }

        if (failure is not null)
        {
            Settings.Model.FailInstall(failure);
            SetToast(failure);
            return;
        }

        Settings.Model.EndInstall();

        var switchFailure = _source.SwitchToBuiltIn();
        Settings.Model.EndInstallBusy();

        if (switchFailure is not null)
        {
            SetToast(switchFailure);
            return;
        }

        Settings.Model.SetLocalStatus(_source.LocalModelStatus());
        SetToast(_source.LocalModelStatus());
    }

    /// <summary>Confirmation path: the source writes the proposal, then the item leaves the list.</summary>
    private void ConfirmIncoming()
    {
        if (_dialogItem is not { } confirmed || string.IsNullOrWhiteSpace(confirmed.Title))
        {
            FinishDialog();
            return;
        }

        // a portal material card downloads a file inside the apply: keep that off the UI thread,
        // and say so, or the window looks frozen until the download is done
        if (_confirming)
        {
            SetToast(Localizer.Get("Confirm.Working"));
            return;
        }

        _confirming = true;
        _confirmingItem = confirmed;
        RefreshPendingPreview(); // the card's buttons go grey at once and it says it is working
        SetToast(Localizer.Get("Confirm.Working"));
        ConfirmationInFlight = ConfirmIncomingAsync(confirmed, _dialogCard);
    }

    /// <summary>
    /// Runs off the UI thread. While it runs the student can open or decide another card, so the end
    /// acts on the card it was given (<paramref name="confirmed"/>, <paramref name="card"/>), never on
    /// the shared dialog fields, and closes the dialog only if it still shows this card.
    /// </summary>
    private async Task<string?> ConfirmIncomingAsync(CardItem confirmed, CardViewModel? card, bool say = true)
    {
        try
        {
            var wrote = say ? WroteWhere(confirmed) : null; // read before the write: afterwards the proposal is no longer waiting
            // The write can be refused by the backing store (a change set that does not apply).
            // In that case nothing is added and the item stays in place.
            var failure = await Task.Run(() => _source.IncomingConfirmed(confirmed));
            if (failure is { } reason)
            {
                SetToast(reason);
                CloseIfShowing(confirmed);
                return reason; // [C12] design 22, 4.1: a card in the conversation shows it and keeps its buttons
            }

            // what was written shows when the data is read again (design 12, F9; for a portal card F1): no row made up by hand
            // (a file or an archived item would land on the today line as if it were an event)
            RemoveDecided(confirmed, card);
            CloseIfShowing(confirmed);
            ReloadBoards();
            if (Toast == Localizer.Get("Confirm.Working")) SetToast(string.Empty); // it is done
            SayWritten(wrote);
            if (say) OfferUndo(confirmed.Ref); // design 48, 4-3 R7: the notice says where it went and goes, the line on the page takes it back
            return null;
        }
        finally
        {
            _confirming = false;
            _confirmingItem = null;
            RefreshPendingPreview(); // a card that stayed (the write was refused) gets its buttons back
        }
    }

    // ---------- correcting a pending item ----------

    private void ReviseIncoming()
    {
        if (_dialogItem is not { } item || _source.PendingDraftOf(item) is not { } draft)
        {
            SetToast(Localizer.Get("Revise.Nothing"));
            return;
        }

        // design 31, R10 and R11: the form says what its date and times overlap; the item itself is left out (R5: waiting:{id})
        var except = item.Ref is { Length: > 0 } reference ? $"waiting:{reference}" : null;
        Dialog.Open(DialogKind.PendingEdit, Localizer.Get("Revise.Title"), string.Empty,
            BuildDialogButtons(DialogKind.PendingEdit),
            form: new PendingEditViewModel(draft, (day, start, end) => _source.Clashes(day, start, end, except),
                (day, start, end) => day < _clock().Date ? null
                    : DayLoad.Of(_source.CalendarItems(day, day).Where(i => i.Ref != except), start, end)));
    }

    private void BackToDecision()
    {
        if (_reviseFromChat)
        {
            FinishDialog(); // [C12] design 22, 4.1: from a card in the conversation there is no decision dialog to go back to
            return;
        }

        if (_dialogItem is { } item && _dialogCard is { } card) BeginIncoming(item, card);
        else FinishDialog();
    }

    private RelayCommand? _pickMailChange;

    /// <summary>Design 48, 4-4 R5: the entry a mail's notice is about, picked on its card (the list's or the dialog's). The card stays and shows that change.</summary>
    public RelayCommand PickMailChangeCommand => _pickMailChange ??= new RelayCommand(parameter =>
    {
        if (parameter is not MailChangeChoiceView choice) return;
        var inDialog = Dialog.IsOpen && _dialogItem is { } open && open.Ref == choice.Card.Ref;
        var failure = _source.PickMailChange(choice.Card, choice.Key);
        Cards[1].Refresh();
        RefreshChatCards();
        if (inDialog && Cards[1].Items.FirstOrDefault(i => i.Ref == choice.Card.Ref) is { } again) BeginIncoming(again, Cards[1]);
        if (failure is not null) SetToast(failure);
    });

    /// <summary>Save the corrections and show the decision again with what will now be written.</summary>
    private void SaveRevision()
    {
        if (_dialogItem is not { } item || Dialog.Form is not { } form || form.StopsAtBadDate()) return;

        if (_source.RevisePending(item, form.ToDraft()) is { } failure)
        {
            form.Error = failure;
            return;
        }

        // read the proposal again: its rows are rendered from what would now be written
        var reference = item.Ref;
        Cards[1].Refresh();
        if (_reviseFromChat)
        {
            // [C12] design 22, 4.1: from a card in the conversation the decision dialog is skipped; the card is drawn again
            FinishDialog();
            RefreshChatCards();
            SetToast(Localizer.Get("Revise.Saved"));
            return;
        }

        var again = Cards[1].Items.FirstOrDefault(i => !string.IsNullOrEmpty(reference) && i.Ref == reference) ?? item;
        BeginIncoming(again, Cards[1]);
        SetToast(Localizer.Get("Revise.Saved"));
    }

    // a plan's card in the dialog already says what it is; its one-line summary would only repeat it
    private void AskIgnore()
    {
        // a portal card asks with its own words (保留 on a gone card; "it may appear again" on the others)
        if (AskPortalIgnore()) return;
        if (TakesOff(_dialogItem))
        {
            ConfirmIgnore();   // 「知道了」: the entry stays, nothing to ask
            return;
        }

        if (AskMailIgnore()) return;
        // design 02, R34: giving up a plan draft asks with its own words and says how many blocks stay out of the calendar
        if (_dialogItem is { Plan: { } plan })
        {
            OpenDialog(DialogKind.IgnoreConfirm, Localizer.Get("Plan.DiscardTitle"),
                string.Format(Localizer.Get("Plan.DiscardBody"), plan.Blocks.Count(b => b.Chosen)), bodyWithEntry: true);
            return;
        }

        OpenDialog(DialogKind.IgnoreConfirm, Localizer.Get("Dialog.IgnoreTitle"), Localizer.Get("Dialog.IgnoreBody"), bodyWithEntry: true);
    }

    /// <summary>The portal card's second button: no dialog, one line in the status, the card leaves; a failure leaves it.</summary>
    private void SetAsidePortal(CardItem item)
    {
        if (item.Portal is not { } portal || _source.IncomingIgnored(item) is { } failure)
        {
            SetToast(Localizer.Get("Portal.Confirm.Failed"));
            return;
        }

        FinishDialog();
        ReloadBoards();
        SetToast(Localizer.Get(portal.Kind switch
        {
            PortalCardKind.Gone => "Portal.Toast.Kept",
            PortalCardKind.Submitted => "Portal.Toast.NotDone",
            _ => "Portal.Toast.SetAside",
        }));
    }

    private void ConfirmIgnore()
    {
        var reload = false;
        if (_dialogItem is { } ignored)
        {
            string? failure;
            try
            {
                failure = _source.IncomingIgnored(ignored);
            }
            catch (Exception ex)
            {
                failure = string.Format(Localizer.Get("Confirm.IgnoreFailed"), Localizer.Reason(ex));
            }

            if (failure is not null)
            {
                SetToast(failure);
                FinishDialog();
                return;
            }

            // an ignored plan is gone: the plan page keeps nothing of it
            if (ignored.Plan is not null && StudyPlan.Plan?.Reference == ignored.Ref) StudyPlan.Forget();

            // a portal card: the inbox is read again from the source, as after confirming one (F1)
            reload = ignored.Portal is not null;
        }

        var title = _dialogItem is { Portal: null, Plan: null } item ? item.Heading ?? item.Title : null;
        FinishDialog(removeSource: true);
        if (reload) ReloadBoards();
        if (title is not null) SetToast(string.Format(Localizer.Get("Confirm.Done.Ignored"), title));
    }

    private void ComposeFromNote() =>
        OpenDialog(DialogKind.Composer, Localizer.Get("Dialog.Composer.Title"),
            _dialogItem?.Title ?? string.Empty, composer: true, composerText: _dialogItem?.Title ?? string.Empty);

    /// <summary>"Let AI handle it": the note and the instruction go to the assistant; the note stays as it is.</summary>
    private void SendComposer()
    {
        var typed = Dialog.ComposerText.Trim();
        var note = _dialogItem?.Title?.Trim() ?? string.Empty;
        FinishDialog();
        if (typed.Length == 0 && note.Length == 0) return;

        var question = typed.Length == 0 || typed == note
            ? string.Format(Localizer.Get("Note.AskAi"), note)
            : note.Length == 0 || typed.Contains(note, StringComparison.Ordinal)
                ? typed
                : string.Format(Localizer.Get("Note.AskAiWith"), typed, note);
        Ask(question);
    }

    /// <summary>
    /// A decided item leaves its card. One proposal can show as several rows (one per place it writes
    /// to): once it is decided, all of them leave. Only the pending card: notes use the reference as an index.
    /// </summary>
    private void RemoveDecided(CardItem item, CardViewModel? card)
    {
        var reference = item.Ref;
        card?.Remove(item);
        if (card is not null && Cards.Count > 1 && ReferenceEquals(card, Cards[1]) && !string.IsNullOrEmpty(reference))
        {
            foreach (var sibling in card.Items.Where(i => i.Ref == reference).ToList()) card.Remove(sibling);
        }
    }

    /// <summary>Close the dialog only when it still shows this item (the student may have moved on).</summary>
    private void CloseIfShowing(CardItem item)
    {
        if (_dialogItem is null || ReferenceEquals(_dialogItem, item)) FinishDialog();
    }

    /// <summary>The one way a dialog ends: forget the item, forget the origin, close the surface.</summary>
    private void FinishDialog(bool removeSource = false)
    {
        if (removeSource && _dialogItem is not null) RemoveDecided(_dialogItem, _dialogCard);
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        _reviseFromChat = false; // [C12]
        Dialog.Close();
        _stripItem = null;
        ArmStripDelete(false);
    }
}
