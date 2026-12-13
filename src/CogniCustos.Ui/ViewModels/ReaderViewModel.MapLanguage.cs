using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R80–R81 (P2-b): the map's canvas offers 中文 / English / 中英对照. Not chosen yet, it shows the answer-language
/// preference (auto: the interface language). A change draws the same box on the same page again, puts the new map where
/// the old one was and looks for the source sentences again; only then is the choice kept. A failure leaves the map as it
/// was and says M2.
/// </summary>
public sealed partial class ReaderViewModel
{
    public const string MapChinese = "zh";
    public const string MapEnglish = "en";
    public const string MapBoth = "both";

    private string? _mapLanguage;
    private RelayCommand? _chooseMapLanguage;

    /// <summary>Set by the shell: the reading preferences as the settings hold them now (null when they cannot be read).</summary>
    public Func<ReadingPreferences?>? LoadReadingPreferences { get; set; }

    /// <summary>Set by the shell: keep the map's language. Null on success, else why not.</summary>
    public Func<string, string?>? SaveMapLanguage { get; set; }

    /// <summary>
    /// The language the buttons show as chosen. 12-10 walk-through ruling: the language the open map is really in
    /// (an English map lights English even when 中文 was chosen, so pressing 中文 translates it); the choice otherwise.
    /// </summary>
    public string MapLanguage => ContentMapLanguage(MapView.Exchange is { IsMap: true } map ? map.Answer : null)
                                 ?? (_mapLanguage ??= DefaultMapLanguage());

    /// <summary>
    /// The language a map's nodes are written in: most nodes with Chinese, most of them starting with an English word
    /// ("Groupthink（群体思维）", as 中英对照 writes them): both; most with Chinese: zh ("群体思维（Groupthink）" too);
    /// hardly any: en; a mix or no nodes: null.
    /// </summary>
    public static string? ContentMapLanguage(string? answer)
    {
        var nodes = MindMapTranslation.Nodes(answer);
        if (nodes.Count == 0) return null;
        var chinese = nodes.Count(n => MindMapTranslation.HasChinese(n.Label));
        var englishFirst = nodes.Count(n => MindMapTranslation.HasChinese(n.Label) && EnglishFirst().IsMatch(ReaderHighlights.Strip(n.Label)));
        if (chinese * 5 >= nodes.Count * 4) return englishFirst * 5 >= nodes.Count * 3 ? MapBoth : MapChinese;
        return chinese * 5 <= nodes.Count ? MapEnglish : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^[\s\p{P}\d]*[A-Za-z]{3,}")]
    private static partial System.Text.RegularExpressions.Regex EnglishFirst();

    public bool MapLanguageZh => MapLanguage == MapChinese;
    public bool MapLanguageEn => MapLanguage == MapEnglish;
    public bool MapLanguageBoth => MapLanguage == MapBoth;

    public bool CanSwitchMapLanguage => !_isAsking && _service is not null && MapView.Exchange is { IsMap: true };

    public RelayCommand ChooseMapLanguageCommand => _chooseMapLanguage ??= new RelayCommand(p =>
    {
        if (p is not string language || language is not (MapChinese or MapEnglish or MapBoth) || language == MapLanguage) return;
        // 12-10 walk-through ruling: an English map and 中文 or 中英对照 pressed: its nodes are translated (the same tree)
        if (language != MapEnglish && MapLanguage == MapEnglish && MapView.Exchange is { IsMap: true } map && TranslateAnswer is not null)
        {
            _mapLanguage = language;
            SaveMapLanguage?.Invoke(language);
            _ = TranslateMapAsync(map, language == MapBoth ? MindMapTranslation.Both : MindMapTranslation.Chinese);
            return;
        }

        _ = SwitchMapLanguageAsync(language);
    });

    private string DefaultMapLanguage()
    {
        ReadingPreferences? prefs = null;
        try
        {
            prefs = LoadReadingPreferences?.Invoke();
        }
        catch
        {
            // the default below
        }

        if (prefs?.MapLanguage is MapChinese or MapEnglish or MapBoth) return prefs.MapLanguage;
        if (prefs?.Language is MapChinese or MapEnglish) return prefs.Language;
        return Localizer.Current == Localizer.Chinese ? MapChinese : MapEnglish;
    }

    /// <summary>The panel opened or the settings changed: read the choice again.</summary>
    private void RefreshMapLanguage()
    {
        _mapLanguage = null;
        OnPropertyChanged(nameof(MapLanguage));
        OnPropertyChanged(nameof(MapLanguageZh));
        OnPropertyChanged(nameof(MapLanguageEn));
        OnPropertyChanged(nameof(MapLanguageBoth));
        OnPropertyChanged(nameof(CanSwitchMapLanguage));
    }

    private void WireMapLanguage() =>
        MapView.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MindMapViewModel.IsOpen) && MapView.IsOpen) RefreshMapLanguage();
            else if (e.PropertyName == nameof(MindMapViewModel.Exchange)) RefreshMapLanguage(); // a map drawn again (translated)
        };

    public async Task SwitchMapLanguageAsync(string language)
    {
        if (_service is not { } service || MapView.Exchange is not { IsMap: true } old || _isAsking) return;
        var session = _session;
        Status = string.Empty;
        Notice = string.Empty;
        IsAsking = true;
        BusyText = string.Format(Localizer.Get("Reader.Quick.Running"), old.Question);
        _actionCts?.Dispose();
        _actionCts = new CancellationTokenSource();
        try
        {
            var (x0, y0, x1, y1) = old.Box;
            var result = await service.RunActionAsync(old.Page, x0, y0, x1, y1, old.ActionId, language, _actionCts.Token).ConfigureAwait(true);
            if (session != _session) return;
            var fresh = result.IsOk
                ? BuildQuickExchange(old.Page, old.DocumentTitle, old.ActionId, old.Question, ReaderActionForms.Map, result, old.Excerpt, old.Box)
                : null;
            if (fresh is not { IsMap: true })
            {
                Status = Localizer.Get("Reader.Map.Lang.Failed");
                return;
            }

            fresh.AddToReviewCommand = new RelayCommand(() => _ = AddToReviewAsync(fresh));
            var at = Exchanges.IndexOf(old);
            if (at >= 0) Exchanges[at] = fresh;
            else Exchanges.Add(fresh);
            WireEvidence(fresh);
            WireNote(fresh);
            WireTranslate(fresh);
            MapView.Open(fresh);
            SaveMapLanguage?.Invoke(language); // a choice that could not be kept still holds for this map
            _mapLanguage = language;
            OnPropertyChanged(nameof(MapLanguage));
            OnPropertyChanged(nameof(MapLanguageZh));
            OnPropertyChanged(nameof(MapLanguageEn));
            OnPropertyChanged(nameof(MapLanguageBoth));
        }
        catch (OperationCanceledException)
        {
            // the reader was closed
        }
        catch (Exception)
        {
            if (session == _session) Status = Localizer.Get("Reader.Map.Lang.Failed");
        }
        finally
        {
            if (session == _session)
            {
                IsAsking = false;
                BusyText = string.Empty;
            }
        }
    }
}
