using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

public sealed record GuideRef(string Id, string Title);

/// <summary>
/// How a request was sorted and what the turn did (design 05, L1), as codes; the words come from the
/// language files. Kind: study-plan command how-to materials planner chat other mail. Did: "" guide
/// guide-verbatim guide-none selfdocs passages proposals no-proposal unsorted mail.
/// </summary>
public sealed record AnswerRoute(string Kind, string Did, int Count = 0, IReadOnlyList<GuideRef>? Guide = null,
    string Basis = "", string? ClassifierModel = null, string? Check = null, int? CheckMs = null);

public sealed record GuideTopicInfo(string Id, string Title);

public sealed record GuideTopicText(string Id, string Title, string Body)
{
    /// <summary>What it is for, in one line; the way there, click by click (12-29). Empty: the line is not shown.</summary>
    public string About { get; init; } = string.Empty;
    public string Where { get; init; } = string.Empty;
}

/// <summary>The line under an answer: kind · who answered · what was done (5.1).</summary>
public static class RouteText
{
    public static string Line(AnswerRoute? route, AnswerStamp? stamp)
    {
        var who = ShellViewModel.StampText(stamp);
        if (route is null) return who;
        if (who.Length == 0) return string.Empty;
        var parts = new List<string> { Localizer.Get("Assistant.Route.Kind." + route.Kind), who };
        var did = Did(route);
        if (did.Length > 0) parts.Add(did);
        return string.Join(" · ", parts);
    }

    private static string Did(AnswerRoute route) => route.Did switch
    {
        "" => string.Empty,
        "mail" when route.Count == 1 => string.Format(Localizer.Get("Assistant.Route.Did.mail.One"), 1),
        "guide" or "passages" or "proposals" or "mail" => string.Format(Localizer.Get("Assistant.Route.Did." + route.Did), route.Count),
        // the page with its own sentence above it, and the page that does not say it: the words of the two they are like ("!Assistant.Route.Did.guide-line!" stood there, 01-01)
        "guide-line" => Localizer.Get("Assistant.Route.Did.guide-page"),
        "guide-unsaid" => Localizer.Get("Assistant.Route.Did.guide-none"),
        _ => Localizer.Get("Assistant.Route.Did." + route.Did),
    };

    /// <summary>The tooltip: what the line says, then how it was sorted.</summary>
    public static string Tip(AnswerRoute? route)
    {
        if (route is null) return Localizer.Get("Assistant.Stamp.Tip");
        var tip = Localizer.Get("Assistant.Route.Tip.Head") + "\n" + Basis(route);
        return CheckLine(route) is { Length: > 0 } check ? tip + "\n" + check : tip;
    }

    /// <summary>How the text was checked before it went to the cloud; empty when it did not go.</summary>
    public static string CheckLine(AnswerRoute route) => route.Check switch
    {
        null => string.Empty,
        "model-clean" => string.Format(Localizer.Get("Assistant.Route.Check.model-clean"),
            ((route.CheckMs ?? 0) / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)),
        "rules" or "rules-flagged" or "model-flagged" or "unscreened" => Localizer.Get("Assistant.Route.Check." + route.Check),
        _ => string.Empty,
    };

    /// <summary>"分类：按规则（要求改动）" / "分类：本机模型 qwen2.5:3b 判断的" / "分类：本机模型 qwen2.5:3b 读出的意图（是提问）".</summary>
    public static string Basis(AnswerRoute route) => route.Basis switch
    {
        "model" => string.Format(Localizer.Get("Assistant.Route.Tip.Model"), Short(route.ClassifierModel)),
        "undecided" or "" => Localizer.Get("Assistant.Route.Tip.Undecided"),
        _ when ReadByModel(route) => string.Format(Localizer.Get("Assistant.Route.Tip.Frame"), Short(route.ClassifierModel),
            BasisWords(route.Basis)),
        _ => string.Format(Localizer.Get("Assistant.Route.Tip.Rule"), BasisWords(route.Basis)),
    };

    /// <summary>The words for what a sentence was sorted as; a kind without words of its own is told as the one it is most like, never as its key (12-27).</summary>
    private static string BasisWords(string basis)
    {
        var key = "Assistant.Route.Basis." + basis;
        var words = Localizer.Get(key);
        return words.Length > 0 && !words.Contains(key, StringComparison.Ordinal) ? words : Localizer.Get("Assistant.Route.Basis." + basis switch
        {
            "own-days" or "holiday-asked" or "twice-asked" => "frame-day",
            "clear-asked" => "frame-c13",
            _ when basis.StartsWith("guide-", StringComparison.Ordinal) => "howto-guide",
            _ => "question",
        });
    }

    /// <summary>
    /// Design 22, section 5 (C10): an intent the local model read (frame-*) names that model, not "by rule"; "frame-light" (not read on a
    /// slow computer) and "frame-failed" (the model read nothing) were sorted by the program's rules. Designs 56 and 57: so are a guide topic
    /// the model picked and a text it took for one to translate or reword.
    /// </summary>
    private static bool ReadByModel(AnswerRoute route) =>
        (route.Basis is "guide-pick" or "follow-guide" or "text-back" || route.Basis.StartsWith("frame-", StringComparison.Ordinal) && route.Basis is not ("frame-light" or "frame-failed" or "frame-day"))   // 22a Q1: what is on a day is read by the program, no model is asked
        && !string.IsNullOrEmpty(route.ClassifierModel);

    private static string Short(string? id) => id is null ? string.Empty : id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : id;
}

/// <summary>The help panel: the guide's topics, one topic's text, or the old page notes when there is no guide (5.3).</summary>
public sealed class HelpViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<GuideTopicInfo>> _topics;
    private readonly Func<string, GuideTopicText?> _topic;
    private GuideTopicText? _current;
    private bool _gone;

    public HelpViewModel(Func<IReadOnlyList<GuideTopicInfo>> topics, Func<string, GuideTopicText?> topic)
    {
        _topics = topics;
        _topic = topic;
        OpenCommand = new RelayCommand(id => { if (id is string s) Open(s); });
        BackCommand = new RelayCommand(() =>
        {
            Current = null;
            ShowGone = false;
        });
    }

    public ObservableCollection<GuideTopicInfo> Topics { get; } = [];

    public RelayCommand OpenCommand { get; }
    public RelayCommand BackCommand { get; }

    public GuideTopicText? Current
    {
        get => _current;
        private set
        {
            if (!Set(ref _current, value)) return;
            OnPropertyChanged(nameof(IsList));
            OnPropertyChanged(nameof(IsTopic));
            OnPropertyChanged(nameof(IsFallback));
            OnPropertyChanged(nameof(TopicTitle));
            OnPropertyChanged(nameof(TopicBody));
            OnPropertyChanged(nameof(TopicAbout));
            OnPropertyChanged(nameof(TopicWhere));
            OnPropertyChanged(nameof(HasTopicAbout));
            OnPropertyChanged(nameof(HasTopicWhere));
        }
    }

    public bool IsTopic => _current is not null;
    public bool IsList => _current is null && Topics.Count > 0;
    public bool IsFallback => _current is null && Topics.Count == 0;
    public string TopicTitle => _current?.Title ?? string.Empty;
    public string TopicBody => _current?.Body ?? string.Empty;
    public string TopicAbout => _current?.About ?? string.Empty;
    public string TopicWhere => _current?.Where ?? string.Empty;
    public bool HasTopicAbout => TopicAbout.Length > 0;
    public bool HasTopicWhere => TopicWhere.Length > 0;

    public bool ShowGone
    {
        get => _gone;
        private set => Set(ref _gone, value);
    }

    public void Refresh()
    {
        IReadOnlyList<GuideTopicInfo> topics;
        try { topics = _topics(); }
        catch (Exception) { topics = []; }
        Topics.Clear();
        foreach (var t in topics) Topics.Add(t);
        OnPropertyChanged(nameof(IsList));
        OnPropertyChanged(nameof(IsFallback));
    }

    /// <summary>One topic by its id; a topic that cannot be read sends the panel back to the list with a sentence.</summary>
    public void Open(string id)
    {
        GuideTopicText? text;
        try { text = _topic(id); }
        catch (Exception) { text = null; }
        if (Topics.Count == 0) Refresh();
        ShowGone = text is null;
        Current = text;
    }

    public void RefreshText()
    {
        var open = _current?.Id;
        Refresh();
        if (open is not null)
        {
            var text = _topic(open);
            Current = text;
        }
    }
}

/// <summary>Design 05, F23: one guide topic under an answer.</summary>
/// <summary>One button under an answer (user test 12-06, #19).</summary>
public sealed record ReplyChoice(string Label, CogniCustos.Ui.Mvvm.RelayCommand Command);

public sealed class GuideChip
{
    public GuideChip(GuideRef topic, Action<GuideRef> open)
    {
        Topic = topic;
        OpenCommand = new CogniCustos.Ui.Mvvm.RelayCommand(() => open(topic));
    }

    public GuideRef Topic { get; }
    public string Title => Topic.Title;
    public CogniCustos.Ui.Mvvm.RelayCommand OpenCommand { get; }
}
