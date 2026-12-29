using System.Diagnostics;
using System.Text.RegularExpressions;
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
    /// <summary>A word back to a remark: the 1.5B made things up there (design 64), the newer 2B does not (12-26).</summary>
    private bool CanTalk => CanAskSmall && OnDevice.Reasoning(Models) is { } model && !OnDevice.IsUnder(model, 1.9);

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
        // what the sentence means is known: only a question about the program goes to its guide ("数据架构师这个名字怎么样" got the page on accounts, 12-26)
        if (_meant is { Read.Kind: MeaningReader.Know or MeaningReader.Chat or MeaningReader.Text or MeaningReader.Outside }) return decision.Route == RequestRoute.HowTo ? new RouteDecision(RequestRoute.Chat, "question", false, true, true) : decision;
        // 「打印机按什么顺序处理文件」 got the page on asking the materials, and the handout says it on its third page: what names nothing of this program and stands in a lecture is asked of the lecture (12-29)
        // the typed words count, for the reader makes a question about the program of them (「入队是加在前面还是后面」 became 「怎么加课」); "its" and "it" are the thing's own
        if (_meant is { Read.Kind: MeaningReader.App, Typed: { Length: > 1 } asTyped } ofLecture && CanUnderstand && decision.Route != RequestRoute.HowTo && WithoutIt.Replace(asTyped, " ") is var bare0 && !NamesTheApp.IsMatch(bare0) && !RequestClassifier.NamesAppOrOwn(bare0)
            && Manual.AskedFor(asTyped) is null && SubjectAsked.Asks(asTyped) && (await InLecturesAsync(asTyped, ct).ConfigureAwait(false) || await InOtherTongueAsync(asTyped, ct).ConfigureAwait(false)))
        {
            _meant = ofLecture with { Read = ofLecture.Read with { Kind = MeaningReader.Know } };
            TypedGoesOn(asTyped);
            Log?.Invoke("taken for a question about the program, and a lecture holds what is asked");
            return decision;
        }

        // the page on asking the materials, for a question that speaks neither of the program nor of any file: it is the question itself that is asked
        if (_meant is { Read: { Kind: MeaningReader.App, Lean: "page:ask-materials" }, Typed: { Length: > 1 } said0 } itself && CanUnderstand && decision.Route != RequestRoute.HowTo && SubjectAsked.Asks(said0) && !NamesTheApp.IsMatch(said0) && !RequestClassifier.NamesAppOrOwn(said0)
            && !NamesFiles.IsMatch(said0))
        {
            _meant = itself with { Read = itself.Read with { Kind = MeaningReader.Know, Lean = string.Empty } };
            TypedGoesOn(said0);
            Log?.Invoke("the page on asking the materials was named, and nothing is asked about them: a question like any other");
            return decision;
        }

        // 「什么是节点」, 「缓存有什么用」, 「索引为什么能让查询变快」 got a page of the guide each (the 2B, 3 of 10 plain questions on computing, 12-29): what names nothing of this program and nothing of the
        // student's own, and asks what something is, how it works or what it is for, is asked about once more in one word, whether it is on using the program or on a subject
        if (_meant is { Read.Kind: MeaningReader.App, Typed: { Length: > 1 } plain } ofSubject && CanUnderstand && decision.Route != RequestRoute.HowTo && WithoutIt.Replace(plain, " ") is var bare1 && !NamesTheApp.IsMatch(bare1) && !RequestClassifier.NamesAppOrOwn(bare1)
            && (MeantConcept.IsMatch(plain) || WhatFor.IsMatch(plain)) && Manual.AskedFor(plain) is null && WorkNow.InChinese(plain) is var inZh
            && GuidePick.KindOf(await SmallAsync("guide kind", GuidePick.KindSystem(inZh), GuidePick.KindUser(plain, inZh), GuidePick.KindOutput, ct).ConfigureAwait(false)) is "content" or "other")
        {
            _meant = ofSubject with { Read = ofSubject.Read with { Kind = MeaningReader.Know, Lean = string.Empty, Say = FollowsOn.IsMatch(plain) ? ofSubject.Read.Say : [plain] } };
            _noPage = _turnNo;
            TypedGoesOn(plain);
            Log?.Invoke("taken for a question about the program, and it is one on a subject");
            return decision;
        }

        if (MeantIs(MeaningReader.App) && CanUnderstand && await PageOfAllAsync(message, decision, ct).ConfigureAwait(false) is { } page0) return page0;
        var ruled = decision.Route == RequestRoute.HowTo;
        if (decision.Route is RequestRoute.HowTo or RequestRoute.Chat or RequestRoute.Other && decision.Basis is not (FollowGuideBasis or "text-back") && Manual.AskedFor(message) is { } its && !TcOtherPage(its)
            && !(ruled && decision.Guide.Count > 0 && decision.Guide[0].Id == its.Id && Manual.NearestTopics(message, 1) is [var by, ..] && by.Topic.Id == its.Id))   // the rules and the words found it: the close ones are named under it, as below
            return Picked(decision, its, [], decision.ClassifierModel);
        // "hey, group meeting tomorrow at 3pm" got the page on adding an entry in the chat (3B, 12-25): a day, an hour and no question is a plan of theirs
        if (!ruled && TellsWhen(message)) return decision;
        if (!ruled && decision.Route is not (RequestRoute.Chat or RequestRoute.Other) || decision.Basis is "small-talk" or "guide-pick" or FollowGuideBasis) return decision;
        if (message.Trim().Length > GuidePick.MaxChars || SplitAttached(message) is not null) return decision;
        // the overview, nothing to pick: by its words "你能做什么" is nearest to the keyboard shortcuts (12-24)
        if (ruled && RequestClassifier.OwnTopic(message) is { } own && Manual.Topic(own, WorkNow.InChinese(message) ? "zh" : "en") is { } page)
            return Picked(decision, page, [], decision.ClassifierModel) with { Basis = decision.Basis };
        // a text to write is written, whatever it is about: "帮我写一段话，说明我为什么要恢复出厂设置" opened the topic on the AI notes once restoring counted
        // as being about this program (3B, 12-24). None of the 93 questions about the program asks for one
        if (!ruled && WorkNow.WantsText(message)) return decision;
        // "will Tuesday be a nightmare for me" is about a day of theirs, and no page of the guide is (W19)
        if (!ruled && (DayAsked.Net(message, FrameClock().Date, loose: true) is not null || DayAsked.WhetherOn(message))) return decision;
        var scored = Manual.NearestTopics(message, GuidePick.Nearest);
        if (scored.Count == 0) return decision;
        // "what happens if the time slice is too small", on a page of the lecture, got the topic on the window's size: the built-in 1.5B said it was about this
        // program (12-24). A question that names no part of the program, nobody and nothing of the student's own, and stands in the materials is about them; a 7B can tell by itself
        if (!ruled && !RequestClassifier.NamesAppOrOwn(message) && SubjectAsked.Asks(message) && OnDevice.Reasoning(Models) is { } asked && OnDevice.IsUnder(asked, GuidePick.Trusted)
            && await InMaterialsAsync(message, ct).ConfigureAwait(false)) return decision;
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
            // 待定 1457: the topic that is not in the guide is offered last, after the nearest by words. Not to a model below 7 billion:
            // the 3B took it for questions that have a page ("窗口拉窄了以后东西都挤在一起", "讲解能不能弄成 Word 交给同学"; 12-24, 7 of 93)
            List<GuideTopic> offered = OnDevice.IsUnder(model, GuidePick.Trusted) ? near : [.. near, GuidePick.NoPage(chinese)];
            choice = GuidePick.Parse(await model.CompleteConstrainedAsync(GuidePick.System(offered, chinese), GuidePick.User(message, chinese),
                GuidePick.Output(offered), limit.Token).ConfigureAwait(false), offered);
            // design 57, R1: the model has said the result is wanted in the answer; then the words must name the same topic, and be near
            // (7B, 12-17: yes for "想在第 12 页做个记号，下次好找", no for "turn these notes into bullet points", taken for the AI notes)
            var forAnswer = WorkNow.BringsText(message)
                            || IsWorkNow(message) && (choice?.Title != near[0].Title || scored[0].Score < GuidePick.WorthAsking);
            // a question the rules already read as "how do I …" is not asked about again
            if (choice is { AboutApp: true } && !ruled && !GuidePick.ForTheGuide(GuidePick.KindOf(await model.CompleteConstrainedAsync(
                    GuidePick.KindSystem(chinese), GuidePick.KindUser(message, chinese), GuidePick.KindOutput, limit.Token).ConfigureAwait(false)),
                    forAnswer))
                (choice, note, failed) = (null, "not for the guide", false);
            if (choice is { AboutApp: false } && !ruled && !WorkNow.BringsText(message) && OnDevice.IsUnder(model, GuidePick.Trusted)
                && scored[0].Score >= GuidePick.NearlyItsOwn && (scored.Count == 1 || scored[0].Score - scored[1].Score >= GuidePick.FarAhead)
                && GuidePick.KindOf(await model.CompleteConstrainedAsync(GuidePick.KindSystem(chinese), GuidePick.KindUser(message, chinese),
                    GuidePick.KindOutput, limit.Token).ConfigureAwait(false)) == "usage")
                choice = choice with { AboutApp = true, Title = near[0].Title };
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
        // 待定 1457: the model's own pick, whatever the words put first: no page shares its words
        if (GuidePick.NoPage(near[0].Language == "zh") is var none && choice.Title == none.Title)
            return Picked(decision, none, [], model.Id);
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

    /// <summary>A day and an hour, and nothing asked.</summary>
    // "I can't make it at 7, can we do 8 instead" (12-25): the guide has no page for it, whatever small words it shares with one
    // 「请问老师能不能延期」 got the page on notices (built-in, 12-25): what somebody else can or will do is not in the guide either, unless it is about what they see
    private bool TellsWhen(string message) => OtherHourEn.IsMatch(message) || OtherHourZh.IsMatch(message) || SomebodyZh.IsMatch(message) || SomebodyEn.IsMatch(message) || SaysDay(message) && (IntentFrame.AllTimes(message).Count > 0 || BareHourIn(message) is not null) && !AsksByForm(message) && !RequestClassifier.AsksHowTo(message);

    private static readonly System.Text.RegularExpressions.Regex
        SomebodyZh = new(@"^\s*(?:请问|我?想?问一?下|不知道|那|[，,\s])*(?:我们?的?|这个|这门课的?)?(?:老师|教授|助教|讲师|导师|辅导员|同学|室友|朋友|组长|组员|班长|学校|学院|系里|对方|别人|他们?|她们?)(?:们)?(?:还|也|到底|今天|明天|这次|\s)*(?:会不会|能不能|可不可以|可以不可以|愿不愿意|肯不肯|是不是|会|能|可以|愿意)(?!.*(?:看到|看见|看得到|知道|查到|读到|收到|日历|日程|待确认|助手|程序|软件|应用|资料|提醒|通知|导入|设置|记录|聊天|对话|数据|笔记|CogniCustos)).{2,24}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        SomebodyEn = new(@"^\s*(?:(?:may|can)\s+i\s+ask\s+(?:if|whether)?\s*|i\s+wonder\s+(?:if|whether)\s+|do\s+you\s+(?:know|think)\s+(?:if|whether)?\s*|so\s+|and\s+)*(?:(?:will|would|can|could|does|do|is|are|did)\s+)?(?:(?:my|the|our)\s+)?(?:lecturers?|prof(?:essor)?s?|tutors?|teachers?|supervisors?|leaders?|classmates?|group\s*mates?|room\s*mates?|friends?|faculty|university|he|she|they)\s+(?!.*\b(?:see|seen|read|know|find\s+out|access|calendar|assistant|program|app|material|reminder|notification|import|setting|record|chat|data|notes?|confirm|CogniCustos)\b)(?:(?:will|would|can|could|going\s+to|ever)\s+)?[a-z][^\n]{2,70}\?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The sentence is known to be about this program: its page out of all of them. The words decide only when it is nearly one of a page's own questions; no page at all gives the overview,
    /// of which the answer then says that it does not cover this. Null (no answer in time, not of the form) and it goes on as before.
    /// </summary>
    private async Task<RouteDecision?> PageOfAllAsync(string message, RouteDecision decision, CancellationToken ct)
    {
        if (message.Trim().Length > GuidePick.MaxChars) return null;
        var chinese = WorkNow.InChinese(message);
        // the student's own words may be a page's own question; the sentence the model made of them is not
        var typed = _meant is { } its && WorkNow.InChinese(its.Typed) == chinese && its.Typed.Trim().Length <= GuidePick.MaxChars ? its.Typed.Trim() : message.Trim();
        if ((Manual.AskedFor(typed) ?? Manual.AskedFor(message)) is { } asked && !TcOtherPage(asked)) return Picked(decision, asked, [], null);
        if (typed != message.Trim() && Manual.NearestTopics(typed, 2) is [var nearTyped, ..] both && nearTyped.Score >= GuidePick.NearlyItsOwn && (both.Count == 1 || nearTyped.Score - both[1].Score >= GuidePick.FarAhead)) return Picked(decision, nearTyped.Topic, [], null);
        var scored = Manual.NearestTopics(message, GuidePick.Nearest);
        if (scored.Count > 0 && scored[0].Score >= GuidePick.NearlyItsOwn && (scored.Count == 1 || scored[0].Score - scored[1].Score >= GuidePick.FarAhead) && !TcOtherPage(scored[0].Topic)) return Picked(decision, scored[0].Topic, [], null);
        var all = Manual.Topics(chinese ? "zh" : "en");
        if (all.Count == 0) return null;
        var title = PageRead(all, chinese) ?? GuidePick.AllParse(await SmallAsync("guide page", GuidePick.AllSystem(all, chinese), typed == message.Trim() ? typed : message.Trim() + (chinese ? $"\n（学生的原话：{typed}）" : $"\n(in the student's own words: {typed})"), GuidePick.AllOutput(all, chinese), ct).ConfigureAwait(false), all, chinese);
        if (title is null) return null;
        // "what happens if the time slice is too big", read as a question about the program, and no page is about it: a question like any other
        if (title == GuidePick.NoTopic(chinese) && !NamesTheApp.IsMatch(message) && _meant is { } read)
        {
            _meant = read with { Read = read.Read with { Kind = MeaningReader.Ask } };
            _noPage = _turnNo;
            if (_meant is { Typed: { Length: > 1 } words0 }) TypedGoesOn(words0);
            return null;
        }
        // "what happens if the time slice is too big" got the page on a week of study: a page that has nothing of what is asked about is not its page
        if (title != GuidePick.NoTopic(chinese) && WhatIf.IsMatch(typed) && !NamesTheApp.IsMatch(typed) && !RequestClassifier.NamesAppOrOwn(typed) && _meant is { } what
            && all.First(t => t.Title == title) is var taken && !SubjectAsked.Shares(SubjectAsked.Of(typed), string.Join("\n", [taken.Title, taken.Body, .. taken.Asks, .. taken.Also])))
        {
            _meant = what with { Read = what.Read with { Kind = MeaningReader.Know } };
            _noPage = _turnNo;
            if (_meant is { Typed: { Length: > 1 } words0 }) TypedGoesOn(words0);
            return null;
        }

        var topic = title == GuidePick.NoTopic(chinese) ? all.FirstOrDefault(t => t.Id == OverviewTopic) : all.First(t => t.Title == title);
        return topic is null ? null : Picked(decision, topic, scored.Where(n => n.Score >= GuidePick.WorthNaming).Select(n => n.Topic), OnDevice.Reasoning(Models)?.Id);
    }

    /// <summary>The title of the page a trained reader named itself ("page:reminders", or "page:none"); null when it named none, and the model is asked (12-26).</summary>
    private string? PageRead(IReadOnlyList<GuideTopic> all, bool chinese)
    {
        if (_meant is not { Read.Lean: { } lean } || !lean.StartsWith("page:", StringComparison.Ordinal)) return null;
        var id = lean["page:".Length..].Trim();
        if (_meant is { Typed: { } itself9 } && GuideLine.AsksItself.IsMatch(itself9.Trim()) && all.FirstOrDefault(t => t.Id == "confirm") is { } waits9)
        {
            Log?.Invoke($"the page is named: {id}; whether anything is written by itself stands on: {waits9.Id}");
            return waits9.Title;
        }

        if (_meant is { Typed: { } first9 } && FdPageOf(first9) is { } set9 && set9 != id && all.FirstOrDefault(t => t.Id == set9) is { } page9)
        {
            Log?.Invoke($"the page is named: {id}; the words ask for: {set9}");
            return page9.Title;
        }

        // 「做完能导出来不」 right after the page on quick cards, read as a question about another page that nobody named (12-27); 「垃圾邮件太多能挡一下不」 behind the page on mail: the page it named speaks of mail as well
        if (_guidePage is { } page && page.Id != id && _turnNo - page.Turn <= 1 && _meant is { Typed: { } typed9 } && typed9.Trim().Length <= (chinese ? 16 : 48) && !NamesTheApp.IsMatch(typed9) && all.FirstOrDefault(t => t.Id == page.Id) is { } stays
            && SubjectAsked.Of(typed9) is var subject9 && all.FirstOrDefault(t => t.Id == id) is var named9 && !(named9 is not null && SubjectAsked.Shares(subject9, string.Join("\n", [named9.Title, .. named9.Asks]))) && SubjectAsked.Shares(subject9, stays.Body))
        {
            Log?.Invoke($"the page is named: {id}, and the last one goes on: {page.Id}");
            return stays.Title;
        }

        Log?.Invoke("the page is named: " + id);
        return id == "none" ? GuidePick.NoTopic(chinese) : all.FirstOrDefault(t => t.Id == id)?.Title;
    }

    private static readonly Regex WhatIf = new(@"\bwhat\s+happens\s+(?:if|when)\b|\bwhat\s+if\b|会怎么?样|会如何|会发生什么", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WhatFor = new(@"(?:有|干|做|是)(?:什么|啥|何)(?:用|作用|意义|好处)|(?:用来|是)(?:干|做)(?:什么|啥|嘛)|\bwhat\b.{2,60}\b(?:for|used\s+to)\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The typed words are answered, and not the question about this program that was made of them. A sentence that leans on what was said before keeps the question that was made of it: "what about
    /// the lecturers name" alone says nothing (12-29).
    /// </summary>
    private void TypedGoesOn(string typed)
    {
        if (!FollowsOn.IsMatch(typed)) _asTyped = _turnNo;
    }

    private static readonly Regex FollowsOn = new(@"^\W*(?:and|but|or|so|also|then|(?:what|how)\s+about)\b|\b(?:it|its|that|this|them|they|those|these|one)\b|^\W*(?:那|还有|然后|所以|但)|呢\W*$|它|这个|那个|这些|那些", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"its" and "it" are the thing's own, and a page table is no page of this program.</summary>
    private static readonly Regex WithoutIt = new(@"\b(?:it|its)\b|它|\bpages?\s+(?=(?:tables?|faults?|frames?|replacement|rank)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NamesFiles = new(@"\b(?:files?\s+(?:i|we)|pdfs?|slides?|notes?|handouts?|textbooks?|books?|lectures?|courseware|documents?\s+(?:i|we)|pages?|sources?|citations?)\b|课件|文档|幻灯|笔记|课本|教材|书|页码?|出处|来源|引用|回答|查(?:资料|文件)|PDF", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex NamesTheApp = new(@"\b(?:app|application|program|programme|software|tool|assistant|you|your|cognicustos|here|settings?|pages?|buttons?)\b|程序|软件|助手|应用|你|您|这里|设置|页面|按钮", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
    private async Task<string> CanItAsync(string question, GuideHit topic, CancellationToken ct) => question.Count(c => c is '?' or '？') > 1
        ? string.Empty : GuidePick.FirstLine(question, await TopicSaysAsync(question, topic, ct).ConfigureAwait(false), topic.Language == "zh");

    /// <summary>What the one topic says about the question: yes, no, depends or unsaid; null when no model can be asked or it fails.</summary>
    private async Task<string?> TopicSaysAsync(string question, GuideHit topic, CancellationToken ct)
    {
        if (!CanPickGuide || question.Trim().Length > GuidePick.MaxChars || OnDevice.Reasoning(Models) is not IConstrainedModelProvider model) return null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(SmallLimit);
            var chinese = topic.Language == "zh";
            var said = GuidePick.CanOf(await model.CompleteConstrainedAsync(GuidePick.CanSystem(chinese), GuidePick.CanUser(topic, question),
                GuidePick.CanOutput, limit.Token).ConfigureAwait(false));
            Log?.Invoke($"guide says: {said ?? "not of the form"}");
            _guideUnsaid = said == "unsaid";
            return said;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// R6: an answer that went to small talk with nobody to pick a topic (no local model or one too small, a slow computer) gets a small line
    /// naming the three nearest, when the words are near or the small model said it is about the app. Not an answer from the student's materials.
    /// </summary>
    private ChatReply WithMaybeLine(string message, RouteDecision decision, ChatReply reply)
    {
        if (decision.Route is not (RequestRoute.Chat or RequestRoute.Other) || decision.Basis == "small-talk" || reply.ByProgram && reply.Answer != FrameMessages.T306()   // no answer came: the page it may be about helps all the more (12-26)
            || reply.Sources.Count > 0) return reply;
        if (message.Trim().Length > GuidePick.MaxChars || SplitAttached(message) is not null) return reply;
        if (CanPickGuide || TellsWhen(message)) return reply;
        // real window, 12-24 (W10): "帮我给组里写条通知，…" got "要是在问这个程序怎么用" over the notice: a text to be written, translated or reworded is no question about the program
        if (decision.Basis == "text-back" || IsWorkNow(message) || WorkNow.WantsText(message) || WorkNow.TextFor(message) is not null || WorkNow.NamesRewrite(message)) return reply;
        if (GuidePick.ToExplain(message) is { } subject && !(Manual.NearestTopics(subject, 1) is [var first, ..] && first.Score >= GuidePick.WorthNaming)) return reply;
        var titles = decision.Near;
        if (titles.Count == 0 && Manual.NearestTopics(message, 3) is { Count: > 0 } near && near[0].Score >= GuidePick.WorthNaming)
            titles = near.Select(n => n.Topic.Title).ToList();
        return titles.Count == 0 ? reply : reply with { Notes = [.. reply.Notes, GuidePick.MaybeLine(titles)] };
    }
}
