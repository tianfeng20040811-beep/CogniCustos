using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// F14 (real window on the final package, 12-24): what is asked about a subject is looked for in the student's materials before a model may answer from its
/// own memory, also when no rule and no model sorted the sentence as a question.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>
    /// A sentence on its way to the chat without a look at the materials is looked for in them by its words (a few milliseconds, no model). Found: it goes on as
    /// a question about them. Not found: nothing changes, and nothing is said about the materials. A groan with the subject's name in it is not one.
    /// </summary>
    private async Task<RouteDecision> WithMaterialsAsync(string message, RouteDecision decision, CancellationToken ct)
    {
        // "RR 调度" and nothing else, on a page of the lecture, shared a word with the topic on the window's size
        if (decision is { Route: RequestRoute.HowTo, Basis: "frame-ask" } && !RequestClassifier.IsHowTo(message, out _, out _) && !SubjectAsked.Asks(message)
            && await InMaterialsAsync(message, ct).ConfigureAwait(false)) return new RouteDecision(RequestRoute.Chat, decision.Basis, true, true, true) { ClassifierModel = decision.ClassifierModel, FrameAct = decision.FrameAct };
        if (decision.Route is not (RequestRoute.Chat or RequestRoute.Other) || decision.Basis is "small-talk" or "frame-notice" or "text-back") return decision;
        if (decision.Lookup) return SubjectAsked.OnlyGroans(message) || WorkNow.WritesTo(message) ? decision with { Lookup = false } : decision;
        if (!await InMaterialsAsync(message, ct).ConfigureAwait(false) && !(AsksSubject(message) && await InOtherTongueAsync(message, ct).ConfigureAwait(false))) return decision;
        Log?.Invoke("the materials hold what was asked: looked up, though it was sorted as talk");
        return decision with { Lookup = true, HoldChanges = true, GuidanceFirst = true };
    }

    /// <summary>The student asks about a subject, and a passage of the materials is about it. Read by the program alone.</summary>
    private async Task<bool> InMaterialsAsync(string message, CancellationToken ct)
    {
        if (message.Length > 200 || SplitAttached(message) is not null || RequestClassifier.IsSmallTalk(message) || SubjectAsked.OnlyGroans(message)) return false;
        // a text to write, a change to make, the student's own days, the portal: none of it is a question to the lectures
        if (IsWorkNow(message) || WorkNow.WantsText(message) || WorkNow.BringsText(message) || IsChangeRequest(message) || PortalTools.IsPortalQuestion(message)
            || DayAsked.Net(message, FrameClock().Date, loose: true) is not null || Knowledge.Documents().Count == 0) return false;
        var asks = SubjectAsked.Asks(message);
        var query = WeekAsked.GoesOn(LastContentQuestion(), message) ?? (IsFollowUp(message) && LastContentQuestion() is { } before ? before + " " + message : message);
        if (ReadFromPlan(query, Knowledge.Documents()).Count > 0) return true;
        var hits = await Knowledge.SearchAsync(query, 3, ct).ConfigureAwait(false);
        if (!asks) return hits.Any(h => SubjectAsked.IsAll(message, h.Text ?? h.Snippet, h.Source));
        if (hits.Any(h => SubjectAsked.Shares(SubjectAsked.Of(query), h.Text ?? h.Snippet))) return true;
        if ((await BySubjectAsync(query, ct).ConfigureAwait(false)).Count > 0) return true;
        // the question and the materials in two languages: the glossary's rows, never the model
        if (KnowledgeStore is not { } kb) return false;
        var (chinese, english) = kb.Scripts();
        var glossary = StudyGlossary.Match(query, query.Count(SearchTerms.IsCjk) >= 2 && english, query.Any(char.IsAsciiLetter) && chinese, StudyGlossary.OwnRows(kb.SaidTerms()));
        return glossary.HasTopic && (await kb.SearchWidenedAsync(query, glossary, [], 3, ct).ConfigureAwait(false)).Count > 0;
    }

    /// <summary>The question whose words the model put into the language of the lectures in this turn, those words, and whether a lecture holds them.</summary>
    private (int Turn, string Question, string Target, IReadOnlyList<string> Words, long Ms, bool Found)? _otherTongue;

    /// <summary>The turn whose question was taken for one about this program, and no page of the guide is about it.</summary>
    private int _noPage = -1;

    /// <summary>The turn whose question was taken for one about this program, and is none: the typed words go on, not the question about the program that was made of them.</summary>
    private int _asTyped = -1;

    /// <summary>
    /// A question about a subject, as far as the sentence was read: general knowledge, what no page of the guide is about, or (not read at all, or taken for a thing of the student's own) one that
    /// asks what something is or how it works and names nothing of theirs.
    /// </summary>
    private bool AsksSubject(string message) => MeantIs(MeaningReader.Know) || _noPage == _turnNo
        || _meant is null or { Read.Kind: MeaningReader.Ask } && MeantConcept.IsMatch(message) && !MeantOfMine.IsMatch(message);

    private static readonly System.Text.RegularExpressions.Regex AsksInMalay = new(@"\b(?:apa(?:kah)?|kenapa|mengapa|bagaimana(?:kah)?|macam\s+mana|terangkan|jelaskan|maksud(?:nya)?|fungsi|beza(?:nya)?|perbezaan)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 「后进先出是什么意思」, and the handout is in English: no word of the question stands in it, the list of terms does not hold it, and the model explained it from its own memory with no page
    /// beside it, the small one wrongly (12-29). The model on this computer says the question in search words of the lecture's language, once a turn, and the lectures are searched with them.
    /// A course plan is not searched here: the program reads it by itself.
    /// </summary>
    private async Task<bool> InOtherTongueAsync(string message, CancellationToken ct)
    {
        if (_otherTongue is { } seen && seen.Turn == _turnNo && seen.Question == message) return seen.Found;
        var malay = AnswerLanguage.IsMalayQuestion(message);
        if (message.Length > 160 || !(SubjectAsked.Asks(message) || malay && AsksInMalay.IsMatch(message)) || SubjectAsked.OnlyGroans(message) || SplitAttached(message) is not null || WorkNow.WantsText(message)
            || _keywordsOff || KnowledgeStore is not { } kb || OnDevice.Reasoning(Models) is not { } local) return false;
        var (chinese, english) = kb.Scripts();
        var target = malay ? english ? "en" : chinese ? "zh" : null : AnswerLanguage.Of(message) == "zh" ? english ? "en" : null : chinese ? "zh" : null;
        if (target is null || SettingsStore.Load(SettingsPath).KbModelKeywords == false) return false;
        var documents = Knowledge.Documents().ToList();
        var plans = Plans(documents, kb).Select(p => p.Document.Id).ToHashSet();
        if (documents.All(d => d.Kind == "review" || plans.Contains(d.Id))) return false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var words = await ModelKeywordsAsync(local, message, target, ct).ConfigureAwait(false);
        var ms = clock.ElapsedMilliseconds;
        var found = words.Count > 0 && !OnlyAdvice(words) && (await kb.SearchWidenedAsync(message, GlossaryMatch.None, words, 3, ct).ConfigureAwait(false)).Any(h => h.DocumentId is { } id && !plans.Contains(id));
        Log?.Invoke($"the question in the language of the lectures: {(words.Count == 0 ? "(no words)" : string.Join("|", words.Take(8)))} in {ms} ms; {(found ? "a lecture holds them" : "in no lecture")}");
        _otherTongue = (_turnNo, message, target, words, ms, found);
        return found;
    }

    /// <summary>
    /// The search words of a question on how to work or live better (「学习的时候怎么保持专注？」: focus, technique, study, strategy, attention, management). Half of them or more, and no lecture is
    /// looked for: beside fifty real lectures the page on data mining held them, and it was explained instead (12-29).
    /// </summary>
    private static readonly HashSet<string> OfAdvice = new(StringComparer.Ordinal)
    {
        "technique", "focu", "focus", "strategy", "productivity", "tip", "habit", "study", "attention", "practice", "skill", "advice", "routine", "mindset", "relaxation",
    };

    private static bool OnlyAdvice(IReadOnlyList<string> words) => words.Count > 0 && words.Count(OfAdvice.Contains) * 2 >= words.Count;

    /// <summary>The search with the asking words taken out: only for a question, and only what shares more with it than everyday words.</summary>
    private async Task<IReadOnlyList<KnowledgeHit>> BySubjectAsync(string question, CancellationToken ct)
    {
        if (!SubjectAsked.Asks(question) || SubjectAsked.Of(question) is not { Length: > 0 } subject) return [];
        return (await Knowledge.SearchAsync(subject, 3, ct).ConfigureAwait(false)).Where(h => SubjectAsked.Shares(subject, h.Text ?? h.Snippet)).ToList();
    }
}
