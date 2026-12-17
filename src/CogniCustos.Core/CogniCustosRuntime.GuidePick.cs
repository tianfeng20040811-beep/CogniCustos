using System.Diagnostics;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 56: a sentence the rules sent to small talk is first checked against the user guide.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The time both questions of a guide pick get together.</summary>
    public TimeSpan GuidePickLimit { get; set; } = TimeSpan.FromSeconds(6);

    /// <summary>
    /// The time they get when the model may have to be loaded first: Ollama lets one go after five idle minutes, and loading a 7B took
    /// longer than 6 seconds (12-17), so the first question after a pause fell back to the words. An answer would wait for the same loading.
    /// </summary>
    public TimeSpan GuidePickFirstLimit { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>When the model on this computer last answered a small question (the intent frame included).</summary>
    private DateTime _smallAnswered;

    private TimeSpan SmallLimit => DateTime.UtcNow - _smallAnswered < TimeSpan.FromMinutes(4) ? GuidePickLimit : GuidePickFirstLimit;

    /// <summary>How many guide picks in a row ran out of time; after two, none is asked for until the program starts again.</summary>
    private int _guideLate;

    /// <summary>Whether the small questions can be asked now: a local model held to a form, on a computer quick enough.</summary>
    private bool CanAskSmall => ClassifyByModel && !FrameLight && _guideLate < 2 && OnDevice.Reasoning(Models) is IConstrainedModelProvider;

    /// <summary>Whether a guide pick can be asked for now: the same, with a model that is not one of the smallest (R6).</summary>
    private bool CanPickGuide => CanAskSmall && OnDevice.Reasoning(Models) is { } model && !OnDevice.IsSmall(model);

    /// <summary>
    /// R3: the words put the guide topics in order, the model on this computer says whether the sentence is about this program and which
    /// of the nearest topics helps, then whether the student is after their own plans or course materials instead. R4: a how-to question the rules found goes
    /// through it too when the two ways of matching words disagree on the first topic ("电脑上没有 WebView2 怎么办"), or when the rules
    /// found no topic. The decision comes back as it was when the sentence is not about the program, nothing is near, or no pick can be
    /// asked for; when the call fails or takes too long, the words decide about a question, as they did before.
    /// </summary>
    private async Task<RouteDecision> WithGuideAsync(string message, RouteDecision decision, CancellationToken ct)
    {
        var ruled = decision.Route == RequestRoute.HowTo;
        if (!ruled && decision.Route is not (RequestRoute.Chat or RequestRoute.Other) || decision.Basis == "small-talk") return decision;
        if (message.Trim().Length > GuidePick.MaxChars || SplitAttached(message) is not null) return decision;
        var scored = Manual.NearestTopics(message, GuidePick.Nearest);
        if (scored.Count == 0) return decision;
        if (!CanPickGuide) return await ByWordsAsync(message, decision, scored, ct).ConfigureAwait(false);
        var near = scored.Select(n => n.Topic).ToList();
        if (ruled && decision.Guide.Count > 0)
        {
            // R5 (12-17 ruling, coordinator): when they agree on the topic, the close ones by words are named under it
            if (decision.Guide[0].Id == near[0].Id) return WithClosest(decision, scored);
            // what the rules found is offered as well
            near = near.Concat(decision.Guide.Select(g => Manual.Topic(g.Id, near[0].Language)).OfType<GuideTopic>()).DistinctBy(t => t.Id).ToList();
        }

        var model = (IConstrainedModelProvider)OnDevice.Reasoning(Models)!;
        var clock = Stopwatch.StartNew();
        GuidePick.Choice? choice = null;
        var (note, failed) = ("not of the form", true);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(SmallLimit);
            var chinese = near[0].Language == "zh";
            choice = GuidePick.Parse(await model.CompleteConstrainedAsync(GuidePick.System(near, chinese), GuidePick.User(message, chinese),
                GuidePick.Output(near), limit.Token).ConfigureAwait(false), near);
            // design 57, R1: the model has said the result is wanted in the answer; then the words must name the same topic, and be near
            // (7B, 12-17: yes for "想在第 12 页做个记号，下次好找", no for "turn these notes into bullet points", taken for the AI notes)
            var forAnswer = WorkNow.BringsText(message)
                            || _where == (message, true) && (choice?.Title != near[0].Title || scored[0].Score < GuidePick.WorthAsking);
            // a question the rules already read as "how do I …" is not asked about again
            if (choice is { AboutApp: true } && !ruled && !GuidePick.ForTheGuide(GuidePick.KindOf(await model.CompleteConstrainedAsync(
                    GuidePick.KindSystem(chinese), GuidePick.KindUser(message, chinese), GuidePick.KindOutput, limit.Token).ConfigureAwait(false)),
                    forAnswer))
                (choice, note, failed) = (null, "not for the guide", false);
            _smallAnswered = DateTime.UtcNow;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            note = ex is OperationCanceledException ? "timeout" : ex.GetType().Name;
        }

        _guideLate = note == "timeout" ? _guideLate + 1 : 0;

        Log?.Invoke($"guide pick: {(choice is null ? note : choice.AboutApp ? choice.Title : "not about the app")} in {clock.ElapsedMilliseconds} ms by {model.Id}");
        if (choice is null && failed && decision.Basis == "frame-ask" && Manual.SearchGuide(message) is { Count: > 0 } found && found[0].Score >= CogniCustos.Core.SelfDocs.GuideThreshold)
            return new RouteDecision(RequestRoute.HowTo, "frame-ask", false, true, true) { Guide = found, ClassifierModel = decision.ClassifierModel, FrameAct = decision.FrameAct };
        if (choice is not { AboutApp: true }) return decision;
        var byWords = OnDevice.IsUnder(model, GuidePick.Trusted) && (scored.Count == 1 || scored[0].Score - scored[1].Score >= GuidePick.ClearLead);
        return Picked(decision, byWords ? near[0] : near.First(t => t.Title == choice.Title), near, model.Id);
    }

    /// <summary>
    /// R5 when the rules and the words put the same topic first: at most two of the others, each with <see cref="GuidePick.NearShare"/> of the
    /// first one's score by words, are named under the answer; none, no line. Before (12-17, line C's window run), nothing was named here at all.
    /// The overview topic (<see cref="OverviewTopic"/>) is never named here, in either language (12-17 12:4x ruling, coordinator, for Fable to
    /// review): it speaks of every feature, so it shares words with almost any question, and once the first topic grows longer (by words, a
    /// longer topic scores lower) it reaches half the first one's score. After design 58 (a203732) added a line to 《添加、修改、删除日程》,
    /// "怎么添加日程？" named 《这个程序能做什么》 under its answer, with any model or none. The line named when the rules and the words
    /// disagree is not changed.
    /// </summary>
    private static RouteDecision WithClosest(RouteDecision decision, IReadOnlyList<NearTopic> scored) =>
        decision with
        {
            Near = scored.Skip(1).Where(n => n.Topic.Id != OverviewTopic && n.Score >= scored[0].Score * GuidePick.NearShare)
                .Take(2).Select(n => n.Topic.Title).ToList()
        };

    /// <summary>The guide topic that says what the whole app does (<c>start.md</c>, in both languages).</summary>
    private const string OverviewTopic = "start";

    private static RouteDecision Picked(RouteDecision decision, GuideTopic topic, IEnumerable<GuideTopic> near, string? model) =>
        new(RequestRoute.HowTo, "guide-pick", false, true, true)
        {
            Guide = [new GuideHit(topic.Id, topic.Language, topic.Title, topic.Body, 1, topic.Asks.Count)],
            Near = near.Where(t => t.Id != topic.Id).Take(2).Select(t => t.Title).ToList(),
            ClassifierModel = model,
            FrameAct = decision.FrameAct,
        };

    /// <summary>
    /// R6: a model too small to pick a topic from a list (the 1.5B got 2 of 45 right) is asked two smaller things: is the sentence about this
    /// program, and is it after something in the course materials? The words pick the topic. Near enough, it is the answer; less near, the
    /// nearest are named under the answer. Where the rules found a topic, no model is asked: another topic with a clear lead by words takes its
    /// place, and without one the nearest by words are named under it ("电脑上没有 WebView2 怎么办": 《检查这台电脑》, with 《读学校门户》 named).
    /// </summary>
    private async Task<RouteDecision> ByWordsAsync(string message, RouteDecision decision, IReadOnlyList<NearTopic> scored, CancellationToken ct)
    {
        var (first, near) = (scored[0], scored.Select(n => n.Topic));
        if (decision.Route == RequestRoute.HowTo)
        {
            if (decision.Guide.Count == 0) return decision;
            if (decision.Guide[0].Id == first.Topic.Id) return WithClosest(decision, scored);
            return first.Score >= GuidePick.NearEnough && (scored.Count == 1 || first.Score - scored[1].Score >= GuidePick.ClearLead)
                ? Picked(decision, first.Topic, near, decision.ClassifierModel) with { Basis = decision.Basis }
                : decision with { Near = near.Where(t => t.Id != decision.Guide[0].Id).Take(2).Select(t => t.Title).ToList() };
        }

        if (first.Score < GuidePick.WorthAsking) return decision;
        var chinese = first.Topic.Language == "zh";
        if (!GuidePick.IsAbout(await SmallAsync("about the app", GuidePick.AboutSystem(chinese), GuidePick.AboutUser(message, chinese), GuidePick.AboutOutput, ct)
                .ConfigureAwait(false))) return decision;
        var kind = first.Score < GuidePick.NearEnough ? null
            : GuidePick.KindOf(await SmallAsync("which kind", GuidePick.KindSystem(chinese), GuidePick.KindUser(message, chinese), GuidePick.KindOutput, ct).ConfigureAwait(false));
        return kind is null or "content" ? decision with { Near = near.Take(3).Select(t => t.Title).ToList() }
            : Picked(decision, first.Topic, near, OnDevice.Reasoning(Models)?.Id);
    }

    /// <summary>
    /// R9: "能。" or "要看情况。" above the topic when it answers "能不能 …" that way. The model on this computer only chooses one word out of four,
    /// and "no" is not shown; asked to write the answer itself, the 7B opened with "不能" and "No" on topics that were about something else
    /// (12-17: "does anything I type leave this computer", answered from the topic on checking the computer). Empty when no model can be
    /// asked, it fails, or it chose another word, and for two questions at once ("how do I set a reminder? will it ring on my phone?"): one
    /// word cannot say which of them it answers.
    /// </summary>
    private async Task<string> CanItAsync(string question, GuideHit topic, CancellationToken ct)
    {
        if (!CanPickGuide || question.Trim().Length > GuidePick.MaxChars || question.Count(c => c is '?' or '？') > 1 || OnDevice.Reasoning(Models) is not IConstrainedModelProvider model) return string.Empty;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(SmallLimit);
            var chinese = topic.Language == "zh";
            var said = GuidePick.CanOf(await model.CompleteConstrainedAsync(GuidePick.CanSystem(chinese), GuidePick.CanUser(topic, question),
                GuidePick.CanOutput, limit.Token).ConfigureAwait(false));
            Log?.Invoke($"guide says: {said ?? "not of the form"}");
            return GuidePick.FirstLine(question, said, chinese);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// R6: an answer that went to small talk with nobody to pick a topic (no local model or one too small, a slow computer) gets a small line
    /// naming the three nearest, when the words are near or the small model said it is about the app. Not an answer from the student's materials.
    /// </summary>
    private ChatReply WithMaybeLine(string message, RouteDecision decision, ChatReply reply)
    {
        if (decision.Route is not (RequestRoute.Chat or RequestRoute.Other) || decision.Basis == "small-talk" || reply.ByProgram
            || reply.Sources.Count > 0) return reply;
        if (message.Trim().Length > GuidePick.MaxChars || SplitAttached(message) is not null) return reply;
        if (CanPickGuide) return reply;
        var titles = decision.Near;
        if (titles.Count == 0 && Manual.NearestTopics(message, 3) is { Count: > 0 } near && near[0].Score >= GuidePick.WorthNaming)
            titles = near.Select(n => n.Topic.Title).ToList();
        return titles.Count == 0 ? reply : reply with { Notes = [.. reply.Notes, GuidePick.MaybeLine(titles)] };
    }
}
