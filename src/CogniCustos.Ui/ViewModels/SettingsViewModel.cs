using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Settings page state: a stable list of sections plus the current selection.
/// Section titles come from the language resources; the item instances themselves
/// are never replaced, so the ListBox selection survives a language switch.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    /// <summary>Resource keys, in the order of the sketch. Also asserted by the tests.</summary>
    private static readonly string[] SectionKeys =
    [
        "Section.General", "Section.Appearance", "Section.Model", "Section.Reader", "Section.EmailRetrieval", "Section.ChatRetrieval",
        "Section.WebsiteBrowsing", "Section.Portal", "Section.StudentNetwork", "Section.Prompt", "Section.Hotkeys",
        "Section.Privacy", "Section.KnowledgeBase", "Section.Database", "Section.Sandbox",
        "Section.Storage", "Section.Software", "Section.Notifications", "Section.Offline",
    ];

    /// <summary>
    /// The sections that have content. The others stay in <see cref="Keys"/> (the sketch) but are
    /// not listed until they do something: a section that only says "not implemented" is an
    /// entry that does nothing when pressed (plan A1). They are listed in the deviations.
    /// </summary>
    private static readonly HashSet<string> Implemented =
    [
        "Section.General", "Section.Appearance", "Section.Model", "Section.Reader", "Section.EmailRetrieval", "Section.WebsiteBrowsing",
        "Section.Portal", "Section.Privacy",
    ];

    private SettingsSectionViewModel? _selected;

    /// <param name="includeDeveloperPreview">
    /// The appearance section is the interface gallery used while building the screens; its
    /// buttons put fixture states (made-up reminders) on screen, so it is listed only with the
    /// demo data, never in the real app.
    /// </param>
    public SettingsViewModel(bool includeDeveloperPreview = true)
    {
        Sections = [];
        foreach (var key in SectionKeys)
        {
            if (!Implemented.Contains(key)) continue;
            if (key == "Section.Appearance" && !includeDeveloperPreview) continue;
            var title = key;
            Sections.Add(new SettingsSectionViewModel(key, () => Localizer.Get(title)));
        }

        _selected = Sections.FirstOrDefault(s => s.Key == "Section.Model") ?? Sections[0];
        Privacy = new PrivacyViewModel();
        Model = new ModelConfigurationViewModel();
        EmailRetrieval = new EmailRetrievalViewModel();
        WebBrowsing = new WebBrowsingViewModel();
        Portal = new PortalViewModel();
        Storage = new StorageViewModel();
        Reader = new ReaderSettingsViewModel();
    }

    /// <summary>Design 14: the content of 点读 (quick actions and reading preferences).</summary>
    public ReaderSettingsViewModel Reader { get; }

    public bool ShowReader => _selected?.Key == "Section.Reader";

    /// <summary>Design 24, 4.1: 通用 (window layout and 检查这台电脑).</summary>
    public bool ShowGeneral => _selected?.Key == "Section.General";

    /// <summary>Design 24, 4.1: 检查这台电脑.</summary>
    public EnvCheckViewModel EnvCheck { get; } = new();

    /// <summary>The content of 隐私设置: how the cloud check works, and the outbound record.</summary>
    public PrivacyViewModel Privacy { get; }

    /// <summary>Design F1: the MCP services, shown in 隐私设置 under the cloud check.</summary>
    public McpViewModel Mcp { get; } = new();

    /// <summary>The content of 邮件抓取配置.</summary>
    public EmailRetrievalViewModel EmailRetrieval { get; }

    /// <summary>The content of 网页浏览配置.</summary>
    public WebBrowsingViewModel WebBrowsing { get; }

    /// <summary>The content of 学校门户: address, sign-in and reading, and what the reader can and cannot do.</summary>
    public PortalViewModel Portal { get; }

    /// <summary>Where the big files live, and the update check.</summary>
    public StorageViewModel Storage { get; }

    /// <summary>
    /// Raised by "查看读取记录 ›" after the privacy section is selected: the page brings the portal's
    /// reading record into view (it sits below the outbound record).
    /// </summary>
    public event Action? PortalLogRequested;

    /// <summary>Asks the page to bring the portal's reading record into view.</summary>
    public void ShowPortalLog() => PortalLogRequested?.Invoke();

    /// <summary>The content of the Model Configuration section.</summary>
    public ModelConfigurationViewModel Model { get; }

    public static IReadOnlyList<string> Keys => SectionKeys;

    public ObservableCollection<SettingsSectionViewModel> Sections { get; }

    /// <summary>Two-way with the ListBox. A null write (Avalonia resets selection) is ignored on purpose.</summary>
    public SettingsSectionViewModel? Selected
    {
        get => _selected;
        set
        {
            if (value is null) return;
            if (!Set(ref _selected, value)) return;
            OnPropertyChanged(nameof(SelectedTitle));
            OnPropertyChanged(nameof(ShowPreviewGallery));
            OnPropertyChanged(nameof(ShowModelConfiguration));
            OnPropertyChanged(nameof(ShowEmailRetrieval));
            OnPropertyChanged(nameof(ShowWebBrowsing));
            OnPropertyChanged(nameof(ShowPortal));
            OnPropertyChanged(nameof(ShowPrivacy));
            OnPropertyChanged(nameof(ShowReader));
            OnPropertyChanged(nameof(ShowGeneral));
            OnPropertyChanged(nameof(ShowPlaceholder));
            if (ShowReader) Reader.Refresh();
            // the outbound record is read when its section is opened, so it is current
            if (ShowPrivacy)
            {
                Privacy.Refresh();
                _ = Privacy.ReadModelCheckAsync();
                _ = Mcp.ReadAsync();
            }
            // the portal's sign-in state and last read likewise
            if (ShowPortal) Portal.RequestRefresh();
            // the roles table looks again on this computer when its section opens (design 04, T2)
            if (ShowModelConfiguration) Model.Roles.RequestRefresh();
        }
    }

    public string SelectedTitle => _selected?.Title ?? string.Empty;

    /// <summary>The interface gallery replaces the placeholder for 界面配置 only.</summary>
    public bool ShowPreviewGallery => _selected?.Key == "Section.Appearance";

    /// <summary>Model Configuration owns the only real form so far.</summary>
    public bool ShowModelConfiguration => _selected?.Key == "Section.Model";

    /// <summary>邮件抓取配置 owns the account list.</summary>
    public bool ShowEmailRetrieval => _selected?.Key == "Section.EmailRetrieval";

    /// <summary>网页浏览配置 owns the page list.</summary>
    public bool ShowWebBrowsing => _selected?.Key == "Section.WebsiteBrowsing";

    /// <summary>学校门户 owns the address, the sign-in and the read.</summary>
    public bool ShowPortal => _selected?.Key == "Section.Portal";

    /// <summary>隐私设置 owns the outbound record.</summary>
    public bool ShowPrivacy => _selected?.Key == "Section.Privacy";

    /// <summary>The generic placeholder only shows for sections with no form at all.</summary>
    public bool ShowPlaceholder =>
        !ShowPreviewGallery && !ShowModelConfiguration && !ShowEmailRetrieval && !ShowWebBrowsing && !ShowPortal && !ShowPrivacy && !ShowReader && !ShowGeneral;

    public void RefreshTitles()
    {
        foreach (var section in Sections) section.Refresh();
        OnPropertyChanged(nameof(SelectedTitle));
        OnPropertyChanged(nameof(ShowPreviewGallery));
        OnPropertyChanged(nameof(ShowModelConfiguration));
        OnPropertyChanged(nameof(ShowEmailRetrieval));
        OnPropertyChanged(nameof(ShowWebBrowsing));
        OnPropertyChanged(nameof(ShowPortal));
        OnPropertyChanged(nameof(ShowPrivacy));
        OnPropertyChanged(nameof(ShowReader));
        OnPropertyChanged(nameof(ShowGeneral));
        OnPropertyChanged(nameof(ShowPlaceholder));
        EnvCheck.RefreshText();
        Model.RefreshText();
        Reader.RefreshText();
        EmailRetrieval.RefreshText();
        WebBrowsing.RefreshText();
        Portal.RefreshText();
        Privacy.RefreshText();
        // review T15/U14: the MCP block's state line and service names follow the language switch
        Mcp.Relocalize();
        _ = Mcp.ReadAsync();
    }
}
