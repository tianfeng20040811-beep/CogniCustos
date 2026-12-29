using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Questions that one row of a course plan answers (12-25; the reader is <see cref="PlanTable"/>). Only for a course that is named, or when there is one plan: with several plans and none
/// named, the ways that were there before look through all of them.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What was asked last of which plan, so that "what does it cover?" and "and Assignment 2?" are about the same course.</summary>
    private (int Turn, PlanTable.Asked Asked, HashSet<long> Documents)? _planTalk;

    /// <summary>The question names something of a plan that stands in the calendar as well: then the calendar tells its day, and the materials are left alone.</summary>
    private bool _planInCalendar;

    /// <summary>
    /// "When is Test 1 of ABC123 and what is the late penalty there?": each half is asked of the plan as if it came alone, the second one right after the first. Only when the plan answers
    /// every one of them; else the whole question goes on.
    /// </summary>
    private async Task<ChatReply?> PlanHalvesAsync(string message, CancellationToken ct)
    {
        var (kept, missing, code) = (_planTalk, _noCourse, CodeOf(message).Length > 0 ? CodeAsTyped(message) : string.Empty);
        // "In ABC333, how much is the midterm and when is it?": the course in front is no question of its own
        if (code.Length > 0) message = Regex.Replace(message, $@"^\s*(?:(?:in|for|about|on|with)\s+|关于|在|对于)?{Regex.Escape(code)}\s*(?:这门)?(?:课程?|course|class)?(?:里|中)?\s*[,，:：]\s*(?=\S)", string.Empty, RegexOptions.IgnoreCase);
        if (PlanClause.Pieces(message) is not { Count: 2 or 3 } halves || message.Length > 140) return null;
        // "how much are quiz 2 and the final exam", 「小测是哪周，期中呢」: the rest is asked in the words of the first
        if (PlanTable.Read(halves[0]) is { What: PlanTable.Want.Week or PlanTable.Want.Share, Thing.Length: > 0 } first0)
            halves = [halves[0], .. halves.Skip(1).Select(h => PlanTable.Read(h) is null && FactHalf.IsMatch(h) ? h.Any(SearchTerms.IsCjk) ? Regex.Replace(h, "呢$", string.Empty) + (first0.What == PlanTable.Want.Week ? "是第几周" : "占多少") : (first0.What == PlanTable.Want.Week ? "when is " : "how much is ") + Regex.Replace(h, @"^(?:and|what\s+about|how\s+about)\s+", string.Empty, RegexOptions.IgnoreCase) : h)];
        var replies = new List<ChatReply>();
        foreach (var half in halves)
        {
            var whole = code.Length > 0 && CodeOf(half).Length == 0 && replies.Count == 0 ? half.Any(SearchTerms.IsCjk) ? code + " " + half : half + " of " + code : half;
            if ((await PlanAskedAsync(whole, ct, afterStudy: true, half: true).ConfigureAwait(false) ?? await FactHalfAsync(whole, ct).ConfigureAwait(false)) is not { } reply) { (_planTalk, _noCourse) = (kept, missing); return null; }
            replies.Add(reply);
        }

        var said = replies.Select(r => r.Answer).Distinct().ToList();
        Log?.Invoke($"course plan: {halves.Count} things asked at once, each read from its rows");
        return replies[0] with { Answer = said.Count == 1 ? said[0] : string.Join("\n", said.Select(s => "- " + s.Replace("\n- ", "\n  - "))), Sources = replies.SelectMany(r => r.Sources).DistinctBy(s => (s.Name, s.Page)).ToList() };
    }

    // a part of the plan and nothing else: "the final exam", "quiz 1", 「期中呢」
    private static readonly Regex FactHalf = new(@"^(?:(?:and|what\s+about|how\s+about)\s+)?(?:the\s+|my\s+)?(?:(?:final|mid-?term|lab|group|written)\s+)?(?:exam|test|quiz(?:zes)?|assignments?|project|presentation|final|mid-?term|lab|report|homework)s?(?:\s*\d)?(?:\s+(?:exam|test|report))?$|^(?:期中|期末|小测|测验|作业|项目|考试|实验|报告|汇报)(?:考试?|测验)?[一二三四五\d]?(?:呢)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>「谁教的，几学分」: who teaches it and where it is, when one plan alone can be meant.</summary>
    private async Task<ChatReply?> FactHalfAsync(string half, CancellationToken ct)
    {
        if (KnowledgeStore is not { } kb || PlanClause.Of(half) is not { Kind: PlanClause.Want.Place or PlanClause.Want.Teacher or PlanClause.Want.ClassTime } asked) return null;
        var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
        if (CodeOf(half) is { Length: > 0 } code) plans = plans.Where(p => CodeOf(p.Document.Name) == code).ToList();
        if (plans is not [var one] || await Task.Run(() => PlanFact.Said(asked.Kind, one.Pages), ct).ConfigureAwait(false) is not { } fact) return null;
        return ChatReply.Of(PlanFact.Answer(fact)) with { ByProgram = true, Sources = SourcesOf([fact.Hit]), Retrieval = PlanTrace(1) };
    }

    /// <summary>
    /// Asked of so many days late with several plans and no course, or of two things at once: the study way knows what was talked of before and takes each thing by its own rule (12-24), so
    /// it is asked first, and the plans only when it has nothing.
    /// </summary>
    private bool _planAfterStudy;

    /// <summary>The study way told a part, and said that it did not find the rest.</summary>
    private bool _restOpen;

    private async Task<ChatReply?> PlanAskedAsync(string message, CancellationToken ct, bool afterStudy = false, bool half = false)
    {
        _planInCalendar = _planAfterStudy = false;
        // "cool, dinner at aunties that night 7 till late, say 11": no question, and none on late work (12-28)
        if (NwReader && !AsksByForm(message) && TcTellsATime.IsMatch(message)) return null;
        // 「期末考试是1月6日吗」: the calendar says yes or no, and to 「ABC441 期末考试在日历里吗」 as well
        if (DayAsked.WhetherOn(message)) return null;
        // "how many exams do I have": those of the calendar, all of them (12-25: the entries of the next seven days were told)
        if (InCalendarAsked(message) is not null || (MaExamsEn.IsMatch(message) || !PlanJustTalkedOf() && (LtExamsEn.IsMatch(message) || LtExamsZh.IsMatch(message))) && (await AheadAsync(ct).ConfigureAwait(false)).Any(a => !a.Task && TitleExam.IsMatch(a.Title)))
        {
            _planInCalendar = true;
            return null;
        }

        // "when are the exams in ABC221?": what the calendar has of them, and the tests the plan gives a week
        if (!half && !afterStudy && CurrentFrame is not { Waiting: not "none" } && await ExamsOfCourseAsync(message, ct).ConfigureAwait(false) is { } exams) return exams;
        var typed = message;
        message = PlanOneThing.Replace(Respelled.Of(LocalEnglish.Bare(message), []), m => m.Groups["zh"].Success ? m.Groups["zh"].Value : $"{m.Groups["q"].Value}{m.Groups["x"].Value}");
        // "final leh", 「小测二？」, right after a plan was talked of
        if (_planTalk is { } lately && _turnNo - lately.Turn <= 1 && message.Length < 30 && message.Trim().TrimEnd('?', '？', '。', '.') is { Length: > 1 } alone && PlanTable.IsKind(alone)) message = alone.Any(SearchTerms.IsCjk) ? alone + "呢" : "what about " + alone;
        if (AddedUp.IsMatch(message)) message = AddedUp.Replace(message, "一共");   // 「期末和实验加起来占多少」 adds nothing to the calendar
        message = LocalMalay.PlanQuestion(message) ?? ((_planTalk is { } told && _turnNo - told.Turn <= 1 || _noCourse is var (at, _, _, _) && _turnNo - at == 1) ? LocalMalay.PlanMore(message) : null) ?? message;
        // "and what does it cover?" of the course that was just said to be missing
        if (_noCourse is var (turn, missing, there, of) && _turnNo - turn == 1 && message.Length < 50 && CodeOf(message).Length == 0
            && (PlanTable.Read(message) is { } still && PlanTable.IsPronoun(still.Thing) || of is not null && PlanTable.Next(Regex.Replace(message.Trim(), @"^(?:and|so|then)\s+|^那么?", string.Empty, RegexOptions.IgnoreCase), of) is not null))
        {
            _noCourse = (_turnNo, missing, there, of);
            return ChatReply.Of(FrameMessages.T264(missing, there)) with { ByProgram = true };
        }

        // "is the final open book?" had no answer in the plan, or a model gave one: "how much is it worth?" is of that final all the same
        var soft = _planSoft is { } quiet && _turnNo - quiet.Turn <= 2 && !(_planTalk is { } plain && plain.Turn >= quiet.Turn) ? quiet : ((int Turn, PlanTable.Asked Asked, HashSet<long> Documents)?)null;
        // 12-29: "what time is it now?" right after "when is Test 1?" was told "Week 9" once more
        var before = FxClockAsked.IsMatch(message) || AkClockZh.IsMatch(message) ? null : _planTalk is { } then && _turnNo - then.Turn <= 1 && message.Length < 50 ? PlanTable.Next(message, then.Asked) : soft is { } s0 && message.Length < 50 ? PlanTable.Next(message, s0.Asked) : null;
        if (KnowledgeStore is not { } kb || before is null && !PlanTable.MayAsk(message) && !(half && message.Length > 2) && !(CodeOf(message).Length > 0 && OfACourse.IsMatch(message))
            // a question about the plan while the program waits for an hour is answered from its rows all the same; another way read "week 8, mid-term test" for the quiz (4B, 12-26)
            || CurrentFrame is { Waiting: not "none" } waits && !(message.Length <= 120 && (AsksByForm(message) || message.TrimEnd().EndsWith('?')) && OnlyValue(waits, message) is null) || WorkNow.WantsText(message) || PortalTools.IsPortalQuestion(message) || IsChangeRequest(message) && StudyTurn.LateDays(message) is null) return null;
        var documents = Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList();
        if (documents.Count == 0) return null;
        var plans = Plans(documents, kb);
        if (plans.Count == 0) return null;

        // 「两门课的期末各占多少」, "how much is the final in both courses?": each plan is asked, whatever was talked of before
        var everyCourse = CodeOf(message).Length == 0 && EveryCourse.IsMatch(message);
        if (everyCourse) message = Regex.Replace(EveryCourse.Replace(message, " ").Trim(' ', ',', '，'), "占(?:得|的)?(?:最|更|比较)?(?:多|高|重|大|少)$", "占多少");

        // the course: its code, or the name that stands at the top of its plan
        var code = CodeOf(message);
        List<string> NamesOfPlan((KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages) p) => [.. PlanTitles(p.Document.Name, p.Pages.FirstOrDefault()?.Text ?? string.Empty)];
        // "How are ABC131 and ABC333 graded?": both of them
        var codes = CodeInName.Matches(message).Select(m => CodeOf(m.Value)).ToHashSet(StringComparer.Ordinal);
        var named = code.Length > 0 ? plans.Where(p => codes.Contains(CodeOf(p.Document.Name)) || codes.Contains(CodeOf(Regex.Replace(p.Pages.FirstOrDefault()?.Text ?? string.Empty, @"\n[\s\S]*$", string.Empty)))).ToList()
            : plans.Where(p => NamesOfPlan(p).Any(t => message.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
        // 「操作系统的期中」 of a plan that is written in English
        var courses = code.Length > 0 || named.Count > 0 ? [] : StudyGlossary.CoursesIn(message);
        if (courses.Count > 0) named = plans.Where(p => StudyGlossary.NamesOne(courses, p.Document.Name + "\n" + p.Pages.FirstOrDefault()?.Snippet)).ToList();
        if (code.Length > 0 && named.Count == 0) return await NoSuchCourseAsync(message, code, documents, kb, plans.Select(p => p.Document.Name).ToList(), ct).ConfigureAwait(false);
        var talk = everyCourse ? null : soft ?? (_planTalk is { } last && _turnNo - last.Turn <= 2 ? last : ((int Turn, PlanTable.Asked Asked, HashSet<long> Documents)?)null);
        var after = before is not null && talk is not null;   // "which week is it", said right after the plan was talked of
        var sure = named.Count > 0 || after;
        if (named.Count == 0) named = talk is { } t ? plans.Where(p => t.Documents.Contains(p.Document.Id)).ToList() : plans.Count == 1 ? [plans[0]] : [];
        var question = StudyGlossary.WithoutCourses(PlanTable.Without(message, named.SelectMany(NamesOfPlan).Concat(code.Length > 0 ? [code, CodeAsTyped(message)] : [])), courses).TrimStart('的', ' ', '：', ':', ',', '，');
        // "For the database course, what is the final worth?": what is left of the course in front
        if (named.Count > 0) question = InFront.Replace(question, string.Empty);
        // two or three things at once: the study way has its own words for them and is asked first; then each one is read from its row
        if (!half && before is null && PlanClause.Pieces(question) is { Count: 2 or 3 } && !WorkNow.BringsText(question) && (PlanTable.LateAndMore(question) || PlanTable.Read(question) is null))
        {
            // "when is the quiz and when is the mid-term test?": plain questions, each with its thing (the study way told of the second one alone, 12-26)
            if (!afterStudy && PlanClause.Pieces(question) is { } parts && PlanTable.Read(parts[0]) is { What: PlanTable.Want.Week or PlanTable.Want.Share, Thing.Length: > 0 } && parts.Skip(1).All(p => FactHalf.IsMatch(p) || PlanTable.Read(p) is { What: PlanTable.Want.Week or PlanTable.Want.Share, Thing: { Length: > 0 } part1 } && !PlanTable.IsPronoun(part1))
                && await PlanHalvesAsync(message, ct).ConfigureAwait(false) is { } plainly) return plainly;
            if (!afterStudy) { _planAfterStudy = true; return null; }
            if (await PlanHalvesAsync(message, ct).ConfigureAwait(false) is { } both) return both;
            if (PlanTable.AsksMore(question)) return null;
        }

        if (WorkNow.BringsText(question) || (before ?? PlanTable.Read(question)) is not { } asked)
        {
            if (!half && PlanTable.KindIn(question) is { } spokenOf) _planSoft = (_turnNo, new PlanTable.Asked(PlanTable.Want.Week, spokenOf), (named.Count > 0 ? named : plans).Select(p => p.Document.Id).ToHashSet());
            return null;
        }

        if (asked.What == PlanTable.Want.Together && asked.Of.Split('\n') is [var oneOf, var otherOf]) _twoParts = (oneOf, otherOf, _turnNo);
        if (asked.Mine && !sure && talk is null) return null;   // 「我有几个作业要交」 is about the tasks
        // "what does it cover?", said right after
        if (PlanTable.IsPronoun(asked.Thing) || asked is { Thing.Length: 0, Claim.Length: > 0 })
        {
            if (talk is { Asked.Thing.Length: > 1 } earlier) asked = asked with { Thing = earlier.Asked.Thing };
            // "put the final exam on 6 January", and then "what is it worth?": the entry spoken of last
            else if (asked.What is PlanTable.Want.Share or PlanTable.Want.Covers && await FocusAsync(2, ct).ConfigureAwait(false) is { } focus && PlanTable.Without(focus.Name, CodeOf(focus.Name).Length > 0 ? [CodeAsTyped(focus.Name)] : []) is { Length: > 1 } bare && PlanTable.IsKind(bare))
            {
                asked = asked with { Thing = bare };
                if (CodeOf(focus.Name) is { Length: > 0 } its && plans.Where(p => CodeOf(p.Document.Name) == its).ToList() is { Count: > 0 } own) (named, sure) = (own, true);
            }
            else return null;
        }

        if (!afterStudy && asked.What == PlanTable.Want.Late && StudyTurn.LateDays(message) is not null && named.Count == 0)
        {
            _planAfterStudy = true;
            return null;
        }

        // "when" of a thing that stands in the calendar: its day and hour are told, not the week of the plan ("When is my final?" with two plans went to a model, and the built-in one made
        // up "December 11th to January 1st", walk of 029887b1, 12-25)
        if (asked.OnlyWhen && asked.Thing.Length > 1 && (await AheadAsync(ct).ConfigureAwait(false)).Any(a => (code.Length == 0 || CodeOf(a.Title) is "" || CodeOf(a.Title) == code) && PlanTable.NamesOf(asked.Thing).Any(g => g.Any(n => PlanTable.Has(a.Title, n)))))
        {
            // "When is my final and how much is it worth?", 「期末占多少，是哪天」: the day from here, the share from the plan; "and when is it?" right after the share as well
            if ((half || before is not null) && await DayOfAsync(typed, message, (code.Length > 0 ? CodeAsTyped(message) is { Length: > 0 } typedCode ? typedCode + " " : code + " " : string.Empty) + asked.Thing, ct).ConfigureAwait(false) is { } itsDay)
            {
                _planTalk = (_turnNo, asked, before is not null && _planTalk is { } was ? was.Documents : (named.Count > 0 ? named : plans).Select(p => p.Document.Id).ToHashSet());
                return itsDay;
            }

            if (!half)
            {
                // "how much is it worth?" comes next: the plan of that course is kept in mind
                var ofIt = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => PlanTable.NamesOf(asked.Thing).Any(g => g.Any(n => PlanTable.Has(a.Title, n)))).Select(a => CodeOf(a.Title)).Where(c => c.Length > 0).Distinct().ToList();
                var itsPlans = named.Count > 0 ? named : plans.Where(p => ofIt.Contains(CodeOf(p.Document.Name))).ToList() is { Count: > 0 } coded ? coded : plans;
                _planTalk = (_turnNo, asked, itsPlans.Select(p => p.Document.Id).ToHashSet());
                _planInCalendar = true;
                return null;
            }
        }

        // no plan gives the final a week, and none is in the calendar: what they do say of it, and how it gets in
        var those = named.Count > 0 ? named : plans;
        var ofWeek = asked is { OnlyWhen: false, What: PlanTable.Want.Week };   // 「期末考试是第几周」
        if (!half && (!sure || after) && (asked.OnlyWhen || ofWeek && !(await AheadAsync(ct).ConfigureAwait(false)).Any(a => PlanTable.NamesOf(asked.Thing).Any(g => g.Any(n => PlanTable.Has(a.Title, n))))) && PlanTable.IsKind(asked.Thing) && those.All(p => PlanTable.WeeksOf(asked, p.Pages).Count == 0)
            && those.Select(p => (p.Document.Name, Lines: PlanTable.LinesOf(asked.Thing, p.Pages))).Where(p => p.Lines.Count is > 0 and < 5).Take(6).ToList() is { Count: > 0 } onlyNamed)
        {
            _sbWeekless = _sentenceFrom;
            var saying = onlyNamed.SelectMany(p => p.Lines.Take(2).Select(l => (p.Name, l.Text, l.Hit))).ToList();
            Keep(typed, saying.Select(s => s.Hit.DocumentId));
            _planTalk = (_turnNo, asked, saying.Select(s => s.Hit.DocumentId).OfType<long>().ToHashSet());
            return ChatReply.Of(FrameMessages.T266(asked.Thing, saying.Select(s => (s.Name, s.Text)).ToList(), ofWeek)) with { ByProgram = true, Sources = SourcesOf(saying.Select(s => s.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(saying.Count) };
        }

        // none is named: the one plan that says it, or what each of them says. The week of a thing has its own way for that
        if (named.Count == 0 || named.Count > 1 && asked.What is PlanTable.Want.All or PlanTable.Want.Together or PlanTable.Want.Share)
        {
            if (asked.What is not (PlanTable.Want.Late or PlanTable.Want.Covers or PlanTable.Want.CoversIt or PlanTable.Want.Share or PlanTable.Want.All or PlanTable.Want.Together or PlanTable.Want.Credits)) return null;
            var each = (named.Count > 1 ? named : plans).Select(p => (Plan: p, Said: PlanRow(asked, message, [p], sure: false))).Where(a => a.Said is not null).ToList();
            if (each.Count is 0 or > 6) return null;
            named = each.Select(a => a.Plan).ToList();
            if (each.Count > 1)
            {
                var hits = each.SelectMany(a => a.Said!.Value.Hits).DistinctBy(h => (h.DocumentId, h.Page)).ToList();
                Keep(typed, hits.Select(h => h.DocumentId));
                _planTalk = (_turnNo, asked, named.Select(p => p.Document.Id).ToHashSet());
                var alike = each.Select(a => Regex.Match(a.Said!.Value.Text, @"^\S+").Value).Distinct().Count() == 1 || everyCourse;
                return ChatReply.Of((alike ? PromptLanguage.A("每门课写的是：", "Course by course:", "Mengikut kursus:") : PromptLanguage.A("几门课写的不一样：", "It is not the same in each course:", "Tidak sama bagi setiap kursus:")) + string.Concat(each.Select(a => $"\n- {a.Plan.Document.Name}{PromptLanguage.A("：", ": ", ": ")}{a.Said!.Value.Text.Replace("\n- ", "; ").Replace("\n", " ")}")))
                    with { ByProgram = true, Sources = SourcesOf(hits), Retrieval = PlanTrace(hits.Count) };
            }
        }

        if (await Task.Run(() => PlanRow(asked, message, named, sure), ct).ConfigureAwait(false) is not { } answer)
        {
            // "how much is the lab report worth?" where the plan has no lab report: what the mark is made of, and that this is not in it
            if (half || asked.What != PlanTable.Want.Share || !PlanTable.IsCourseWork(asked.Thing) || named is not [var its0] || PlanTable.Mentions(string.Join("\n", its0.Pages.Select(p => p.Text)), asked.Thing)
                || PlanRow(new PlanTable.Asked(PlanTable.Want.All, string.Empty), message, named, sure: true) is not { } made) return null;
            SpokeOf(asked.Thing, [.. (await AheadAsync(ct).ConfigureAwait(false)).Select(a => a.Title)]);
            Keep(typed, made.Hits.Select(h => h.DocumentId));
            _planSoft = (_turnNo, new PlanTable.Asked(PlanTable.Want.Share, string.Empty), named.Select(p => p.Document.Id).ToHashSet());
            return ChatReply.Of(FrameMessages.T274NoShare(made.Text, asked.Thing)) with { ByProgram = true, Sources = SourcesOf(made.Hits.DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(made.Hits.Count) };
        }

        Keep(typed, answer.Hits.Select(h => h.DocumentId));
        var week = asked.What is PlanTable.Want.Week or PlanTable.Want.InWeek && PlanTable.WeeksOf(asked, named.SelectMany(p => p.Pages).ToList()) is [var one] ? one.Week : asked.Week;
        _planTalk = (_turnNo, asked with { Thing = asked.Thing.Length > 1 ? asked.Thing : talk?.Asked.Thing ?? string.Empty, Week = week }, named.Select(p => p.Document.Id).ToHashSet());
        if (asked.What is PlanTable.Want.Share or PlanTable.Want.Week or PlanTable.Want.InWeek) _planRowsAt = _sentenceFrom;
        if (asked.What == PlanTable.Want.Week && PlanTable.WeeksOf(asked, named.SelectMany(p => p.Pages).ToList()).Count == 0) _sbWeekless = _sentenceFrom;   // 「ABC123 期末考什么时候」: it was told that none is given
        Log?.Invoke($"course plan: {asked.What} of \"{asked.Thing}\", read from its rows by the program");
        return ChatReply.Of(answer.Text) with { ByProgram = true, Sources = SourcesOf(answer.Hits.DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(answer.Hits.Count) };
    }

    /// <summary>
    /// 「把 ABC441 的教学计划写进日历」, "put the ABC221 course plan into my calendar" (walk of 029887b1, 12-25): it was asked which day the plan is on. Reading a plan into the calendar has its
    /// own button and its own page of the guide, and that page is shown.
    /// </summary>
    private RouteDecision? PlanIntoCalendar(string message) =>
        message.Length <= 90 && CurrentFrame is not { Waiting: not "none" } && PlanGoesIn.IsMatch(message) && Manual.Topic("course-plan", message.Any(SearchTerms.IsCjk) ? "zh" : "en") is { } page
            ? Picked(new RouteDecision(RequestRoute.HowTo, "question", true, true, true), page, [], null) : null;

    private static readonly Regex PlanGoesIn = new(
        @"^\W*(?:请|帮我|帮忙|麻烦你?|我想要?|我要|能不能|能否|可不可以|可以|能|你)*\s*(?:把|将)?[^，,。！!？?\n]{0,20}?(?:(?:教学|课程|学期|授课)\s*(?:计划|安排|大纲|进度|日历)表?|大纲|syllabus|course\s+(?:plan|outline))\s*(?:里的?|中的?|上的?)?(?:所有的?|全部的?)?(?:日期|安排|考试|作业|截止日期?|内容|东西)?(?:和(?:日期|安排|考试|作业|截止日期?))?\s*(?:都|全部|全|一次性?|直接)*\s*(?:写进?|写到|写入|加进?|加到|加入|放进?|放到|导入|导进|导到|存进|存到|记进|记到|录入|录进|同步到|弄进|搬进|填进)\s*(?:到|进)?\s*(?:我的?)?日历"
        + @"|^\W*(?:(?:please|pls|can\s+you|could\s+you|would\s+you|i\s+(?:want|need|would\s+like)\s+(?:you\s+)?to|i['’]d\s+like\s+to|help\s+me(?:\s+to)?|let['’]?s)\s+)*(?:put|add|import|copy|write|load|enter|get|move|save|sync|transfer|bring)\s+(?:all\s+)?(?:(?:the\s+)?(?:dates?|exams?|deadlines?|events?|everything|weeks?)(?:\s+and\s+(?:dates?|exams?|deadlines?))?\s+(?:of|in|from|on)\s+)?(?:(?:the|my|this|that|our|a)\s+)?(?:[\w'’-]+\s+){0,4}?(?:(?:course|teaching|lesson|semester|module)\s+(?:plan|outline|schedule|guide|calendar)|syllabus)(?:\s+(?:of|for)\s+[\w ]{2,30}?)?\s+(?:in(?:to)?|on(?:to)?|to)\s+(?:my|the)\s+calendar"
        + @"|^\W*(?:tolong\s+|boleh\s+(?:kamu\s+|anda\s+)?|saya\s+(?:nak|mahu)\s+)*(?:masukkan|tambah(?:kan)?|letak(?:kan)?|import|simpan)\s+(?:semua\s+)?(?:tarikh\s+(?:dalam|dari(?:pada)?)\s+)?(?:pelan\s+(?:kursus|pengajaran)|rangka\s+kursus|silibus|sukatan\s+pelajaran)\b[^,.\n]{0,40}?\b(?:ke|dalam|di)\b[^,.\n]{0,10}?\bkalendar\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AddedUp = new("加起来|加在一起|合起来|合在一起|加一起", RegexOptions.CultureInvariant),
        // "what about assignment 2, when is it due", 「作业二呢，第几周交」
        PlanOneThing = new(@"^\s*(?:and\s+|so\s+|ok(?:ay)?[,\s]+)*(?:what|how)\s+about\s+(?<x>[^,?\n]{3,40}?)\s*[,?]\s*(?=.*\b(?:it|that|they)\b)(?<q>(?:and\s+)?(?:when|how\s+much|how\s+many\s+marks|what|which\s+week)\b[^?\n]{0,24}?\s)(?:it|that|they)\b|^\s*(?:那么?)?(?<zh>[^，,。？?\n]{2,14}?)\s*呢[，,？?\s]+(?=(?:它|是|要|在|得)?(?:第几周|哪[一几]?周|占|多少|考什么|考哪|几分))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        EveryCourse = new(@"^\s*(?:哪(?:一)?门课(?:程)?的?(?=.{2,10}占(?:得|的)?(?:最|更|比较)?(?:多|高|重|大|少))|(?:这|那|我的?|我们的?)?(?:两|三|四|五|六|几|各|每|所有|全部)(?:的)?门?(?:课程?)(?:里|中)?的?)|\s*\b(?:in|for|of)\s+(?:(?:all|both|each|every)(?:\s+(?:of\s+)?(?:the|my|our))?\s+(?:two\s+|three\s+|four\s+)?(?:courses?|subjects?|modules?|classes|class)|each\s+of\s+(?:the|my|our)\s+(?:courses|subjects|modules|classes))\b", Loose),
        InFront = new(@"^\s*(?:(?:for|in|about|on|of|with)\s+)?(?:the\s+|my\s+|our\s+)?(?:course|class|module|subject|one)?\s*[,，:：]\s*(?=\S)|^\s*(?:for|in|about)\s+(?:the\s+|my\s+|our\s+)?(?:course|class|module|subject)\s+(?=(?:how|what|when|which|is|are|does|do)\b)", Loose);

    /// <summary>An answer from a plan holds a line of the calendar: it is kept as something of their own, and never goes to the cloud as background.</summary>
    private bool _dayInPlan;

    /// <summary>The day of a thing of a plan that stands in the calendar, asked for under the name the plan talk has for it.</summary>
    private async Task<ChatReply?> DayOfAsync(string typed, string message, string name, CancellationToken ct)
    {
        var asked = OtherTongue.Of(message.Any(SearchTerms.IsCjk) ? name + "是什么时候" : $"when is my {name}?", await NamesThereAsync(ct).ConfigureAwait(false));
        if (await WhenIsAsync(asked, missing: false, ct, typed).ConfigureAwait(false) is not { } day) return null;
        lock (_turns)
            if (_turns.Count > 0 && _turns[^1].Answer == day.Answer.Trim()) _turns.RemoveAt(_turns.Count - 1);   // the whole answer is remembered, once
        (_dayInPlan, _listedTurn) = (true, _turnNo);
        return day with { ByProgram = true };
    }

    private static string PlanTrace(int passages) => $"{passages} passage(s), stage=program, keywords-ms=0";

    private static string CodeAsTyped(string message) => CodeInName.Match(message).Value;

    /// <summary>The course that was asked about and is nowhere, with the plans there are.</summary>
    private (int Turn, string Course, IReadOnlyList<string> Plans, PlanTable.Asked? Asked)? _noCourse;

    private static readonly Regex OfACourse = new(@"老师|讲师|教授|谁教|谁上|学分|教材|课本|参考书|讲[些了]?(?:什么|啥|哪些)|学[些了]?(?:什么|啥|哪些)|内容|考核|评分|大纲|(?:课程|教学)(?:计划|安排)|\b(?:lecturer|teach(?:es|ing)?|taught|credits?|textbook|reading\s+list|about|topics?|syllabus|outline|assess(?:ment|ed)?|grad(?:ed|ing)|pensyarah|jam\s+kredit|buku\s+teks|silibus)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        AsksOne = new(@"[?？]\s*$|什么|啥|哪|几|多少|谁|怎么|吗|^\W*(?:who|what|which|when|where|how|is|are|does|do|can|tell\s+me|siapa|apa|bila|berapa|di\s+mana)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// "When is Test 1 of PQR999?" with nothing of that course anywhere: both models told the week of another course's test (12-25). A question about a course that is in no material,
    /// not in the calendar, the tasks or the mails gets just that, with the plans there are.
    /// </summary>
    private async Task<ChatReply?> NoSuchCourseAsync(string message, string code, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb, IReadOnlyList<string> plans, CancellationToken ct)
    {
        var typed = CodeAsTyped(message);
        var question = PlanTable.Without(message, [code, typed]).TrimStart('的', ' ', '：', ':', ',', '，');
        if (WorkNow.BringsText(question) || message.Length > 120) return null;
        var asked = PlanTable.Read(question);
        if (asked is null && !(OfACourse.IsMatch(question) && AsksOne.IsMatch(message))) return null;
        bool Its(string? text) => text is { Length: > 0 } && CodeInName.Matches(text).Any(m => Regex.Replace(m.Value, @"[\s_-]", string.Empty).ToUpperInvariant() == code);
        lock (_turns) if (_turns.Any(t => Its(t.Question) && !AsksOne.IsMatch(t.Question))) return null;   // the student told of it a moment ago
        if (documents.Any(d => Its(d.Name) || kb.PageTexts(d.Id).Values.Any(Its))) return null;
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var today = FrameClock().Date;
        var titles = (await Schedule.ListRangeAsync(Iso(today.AddDays(-400)), Iso(today.AddDays(400)), ct).ConfigureAwait(false)).Select(b => b.Title)
            .Concat((await Tasks.ListAsync(ct).ConfigureAwait(false)).Select(t => t.Title))
            .Concat(CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(today.AddDays(-400)), DateOnly.FromDateTime(today.AddDays(400))).Select(w => w.Title));
        if (titles.Any(Its)) { _planInCalendar = true; return null; }
        if (Mail.Recent(today.AddDays(-120), today, 500).Any(m => Its(m.Subject) || Its(m.Preview) || Its(m.Evidence)) || UnconfirmedHits(typed).Count > 0) return null;
        (_planTalk, _noCourse) = (null, (_turnNo, typed, plans, asked));
        Log?.Invoke($"no material of {code}: told by the program");
        return ChatReply.Of(FrameMessages.T264(typed, plans)) with { ByProgram = true };
    }

    /// <summary>What a plan is called at its top and in its file name, without the code: "Systems Analysis and Design", 计算机网络.</summary>
    private static IEnumerable<string> PlanTitles(string file, string first)
    {
        var lines = first.Replace("\r", string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(2).Prepend(Regex.Replace(Regex.Replace(file, @"\.\w{2,5}$", string.Empty), "[_-]+", " "));
        foreach (var line in lines)
        {
            if (CodeInName.Match(line) is { Success: true } m) yield return m.Value;
            var title = Regex.Replace(CodeInName.Replace(line, " "), @"课程(?:安排|计划|大纲|说明)表?|教学(?:计划|大纲|安排)|\b(?:course|teaching|unit|module)\s*(?:plan|outline|info(?:rmation)?|schedule|guide)\b|\bsyllabus\b|[（(].*$", " ", RegexOptions.IgnoreCase);
            title = Regex.Replace(title, @"\s+", " ").Trim(' ', '-', '–', ':', '：', '|', '·');
            if (title.Any(SearchTerms.IsCjk) ? title.Length is > 2 and < 16 : title.Contains(' ') && title.Length is > 7 and < 60) yield return title;
        }
    }

    private static (string Text, IReadOnlyList<KnowledgeHit> Hits)? PlanRow(PlanTable.Asked asked, string message, IReadOnlyList<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)> plans, bool sure)
    {
        // 「那周有考试吗」, of a week with a quiz in it: "no, week 8" was only true of the mid-term. The line of that week is shown (12-28)
        if (asked.What == PlanTable.Want.InWeek && asked.Week is > 0 and var week8 && EvAnyTest.IsMatch(asked.Thing.Trim()) && PlanRow(new PlanTable.Asked(PlanTable.Want.Contents, string.Empty) { Week = week8 }, message, plans, sure) is { } line8 && EvTestWord.IsMatch(line8.Text)) return line8;
        var pages = plans.SelectMany(p => p.Pages).ToList();
        string File(KnowledgeHit h) => plans.FirstOrDefault(p => p.Document.Id == h.DocumentId).Document?.Name ?? h.Source;
        static string Quoted(string text) => PromptLanguage.A($"资料里写的是「{text.TrimEnd('.', '。')}」。", $"The material says: \"{text.TrimEnd('.', '。')}\".", $"Bahan menyatakan: \"{text.TrimEnd('.', '。')}\".");
        static string Gap() => PromptLanguage.A(string.Empty, " ", " ");
        switch (asked.What)
        {
            case PlanTable.Want.Contents:
                return WeekAsked.In(asked.Week!.Value, pages) is { Count: > 0 } has ? (WeekAsked.Contents(asked.Week.Value, has), has.Select(l => l.Hit).ToList()) : null;
            case PlanTable.Want.All:
                return PlanTable.AllOf(pages);
            case PlanTable.Want.Credits:
                return PlanTable.CreditsOf(pages) is var (credits, row, on) ? (credits + PromptLanguage.A("。", ".", ".") + Gap() + Quoted(row), [on]) : null;
            case PlanTable.Want.Together:
                return PlanTable.Together(asked, pages);
            case PlanTable.Want.Share:
                return PlanTable.ShareOf(asked.Thing, pages) is var (share, line, hit) ? ((asked.Claim.Length > 0 ? PlanTable.YesOrNo(asked.Claim, share) : string.Empty) + PromptLanguage.A($"{share}。", $"{share}.", $"{share}.") + Gap() + Quoted(line), [hit])
                    : PlanTable.ShareOfKind(asked.Thing, pages) is var (ofKind, at) ? (ofKind, [at]) : asked.Claim.Length == 0 ? PlanTable.SharesOfKind(asked.Thing, pages) : null;
            case PlanTable.Want.Late:
            {
                var rules = PlanTable.LateRules(pages);
                if (rules.Count == 0) return null;
                // 「作业迟了两天半」, "a day and a half late": the plan speaks of whole days (EverydayLast.cs)
                if (ElHalfDay.Match(message) is { Success: true } half9 && !half9.Groups["z"].Success && ElHalfDayLate(PkRead(pages), message, message.Any(SearchTerms.IsCjk)) is { } halves9) return ((halves9 + Gap() + Quoted(rules[0].Text)).Trim(), [rules[0].Hit]);
                if (StudyTurn.LateDays(message) is { } late && rules.Where(r => PlanTable.RuleFor(r.Text, asked.Thing)).Select(r => (r.Hit, Rule: StudyTurn.LateRuleIn(r.Text, string.Empty))).Where(r => r.Rule is not null).ToList() is [var (from, its)] && its is var (per, unit, most, rule))
                {
                    most ??= rules.Select(r => StudyTurn.LateRuleIn(r.Text, string.Empty)?.Most).FirstOrDefault(m => m is not null);
                    return ((LateSum(late.Days, per, unit, most) + Gap() + Quoted(rule)).Trim(), [from]);
                }

                // a rule for the lab reports is none for the project
                if (asked.Thing.Length > 1 && !rules.Any(r => PlanTable.RuleFor(r.Text, asked.Thing)))
                    return (PromptLanguage.A($"资料里没有写「{asked.Thing}」晚交怎么算，写了的是：", $"The materials do not say what happens when \"{asked.Thing}\" is late. What they do say:", $"Bahan tidak menyatakan akibatnya jika \"{LocalMalay.Named(asked.Thing)}\" lewat dihantar. Yang dinyatakan:")
                        + string.Concat(rules.Select(r => "\n- " + r.Text)), rules.Select(r => r.Hit).ToList());
                return rules.Count == 1 ? (Quoted(rules[0].Text), [rules[0].Hit])
                    : (PromptLanguage.A("关于晚交，资料里写的是：", "About late work the materials say:", "Tentang kerja yang dihantar lewat, bahan menyatakan:") + string.Concat(rules.Select(r => "\n- " + r.Text)), rules.Select(r => r.Hit).ToList());
            }

            case PlanTable.Want.CoversIt:
            {
                // "does Test 1 cover class diagrams?": yes when a row of its weeks has it, no when only a row outside them has; else the line itself
                if (PlanTable.CoveredBy(asked.Thing, pages) is not { Scope: true, Rows.Count: > 0 } scope) goto case PlanTable.Want.Covers;
                var rows = PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, asked.Of), pages);
                if (rows.FirstOrDefault(r => scope.Rows.Contains(r.Text)) is { } within)
                    return (PromptLanguage.A("考。", "Yes. ", "Ya. ") + Quoted(scope.Line) + Gap() + PromptLanguage.A($"「{within.Text}」在这几周里。", $"\"{within.Text}\" is in these weeks.", $"\"{within.Text}\" termasuk dalam minggu-minggu ini."), [scope.Hit, within.Hit]);
                // "the stars", and the row has the "Star log": that is a part of the grade and no topic (12-28)
                if (rows.FirstOrDefault(r => WeekAsked.OpensWithWeek(r.Text)) is { } outside && !PlanTable.SharesIn(pages).Parts.Any(p => PlanTable.NamesOf(asked.Of).Any(g => g.Any(n => PlanTable.Has(p.Name, n)))))
                    return (PromptLanguage.A("按这一行看，不在范围里。", "Going by this line, no. ", "Mengikut baris ini, tidak. ") + Quoted(scope.Line) + Gap() + PromptLanguage.A($"「{outside.Text}」不在这几周里。", $"\"{outside.Text}\" is not in these weeks.", $"\"{outside.Text}\" tidak termasuk dalam minggu-minggu ini."), [scope.Hit, outside.Hit]);
                goto case PlanTable.Want.Covers;
            }

            case PlanTable.Want.Covers:
            {
                if (PlanTable.CoveredBy(asked.Thing, pages) is not { } its) return null;
                if (!its.Scope && PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, asked.Thing), pages).FirstOrDefault(w => WeekAsked.OpensWithWeek(w.Text)) is { Text.Length: > 0 } inWeek && inWeek.Text != its.Line)
                    return (PromptLanguage.A($"资料里没有写「{asked.Thing}」考哪些内容。它那一周写的是：「{inWeek.Text}」。", $"The material does not say what \"{asked.Thing}\" covers. Its week says: \"{inWeek.Text}\".", $"Bahan tidak menyatakan isi yang diliputi oleh \"{LocalMalay.Named(asked.Thing)}\". Minggunya menyatakan: \"{inWeek.Text}\"."), [inWeek.Hit]);
                if (!its.Scope) return (PromptLanguage.A($"资料里没有写「{asked.Thing}」考哪些内容，写到它的是：「{its.Line}」。", $"The material does not say what \"{asked.Thing}\" covers. It says: \"{its.Line}\".", $"Bahan tidak menyatakan isi yang diliputi oleh \"{LocalMalay.Named(asked.Thing)}\". Yang dinyatakan: \"{its.Line}\"."), [its.Hit]);
                if (its.Rows.Count == 0) return (Quoted(its.Line), [its.Hit]);
                return (Quoted(its.Line) + PromptLanguage.A("\n这几周的内容是：", "\nThese weeks are about:", "\nKandungan minggu-minggu ini:") + string.Concat(its.Rows.Select(r => "\n- " + r)), [its.Hit]);
            }

            default:
            {
                var weeks = PlanTable.WeeksOf(asked, pages);
                if (weeks.Count > 4) return null;
                if (weeks.Count == 0)
                {
                    // no week, and a date: "Final essay: due 8 January 2027"
                    if (PlanTable.DateOf(asked, pages) is var (date, dayRow, dated)) return (PromptLanguage.A($"{date}。", $"{date}.", $"{date}.") + Gap() + Quoted(dayRow), [dated]);
                    // the plan has the thing, and gives it no week: "Final exam 40%"
                    if (PlanTable.LinesOf(asked.Thing, pages) is not { Count: > 0 and < 5 } lines || !sure) return null;
                    return (PromptLanguage.A($"资料里没有写「{asked.Thing}」在第几周，写到它的是：", $"The material gives no week for \"{asked.Thing}\". It says:", $"Bahan tidak menyatakan minggu bagi \"{LocalMalay.Named(asked.Thing)}\". Yang dinyatakan:")
                        + (lines.Count == 1 ? PromptLanguage.A($"「{lines[0].Text}」。", $" \"{lines[0].Text}\".", $" \"{lines[0].Text}\".") : string.Concat(lines.Select(l => "\n- " + l.Text))), lines.Select(l => l.Hit).ToList());
                }

                if (asked.What == PlanTable.Want.Week) return (WeekAsked.Answer(asked.Thing, weeks, File), weeks.Select(w => w.Hit).ToList());
                var there = weeks.Where(w => w.Week <= asked.Week && (w.Until ?? w.Week) >= asked.Week).ToList();
                var told = there.Count > 0 ? there : weeks;
                return ((there.Count > 0 ? PromptLanguage.A("是，", "Yes: ", "Ya: ") : PromptLanguage.A("不是，", "No. ", "Tidak. ")) + WeekAsked.Answer(asked.Thing, told, File), told.Select(w => w.Hit).ToList());
            }
        }
    }

    internal static string LateSum(int days, int per, string unit, int? most)
    {
        var marks = unit is "分" || unit.StartsWith('m') || unit.StartsWith("point", StringComparison.OrdinalIgnoreCase);
        // "10% per day, up to 3 days", and it is five: the rule itself is told, and no sum
        if (most is < 0 && days > -most) return PromptLanguage.A($"计划里最多写到迟交 {-most} 天，{days} 天怎么算没写。", $"The plan speaks of up to {-most} days late; it does not say what happens after {days}.", $"Pelan hanya menyebut sehingga {-most} hari lewat; ia tidak menyatakan apa yang berlaku selepas {days} hari.");
        return most is > 0 && days > most ? PromptLanguage.A($"晚交 {days} 天就不收了，最多晚 {most} 天。", $"{days} days late is too late: nothing is accepted after {most} days.", $"Lewat {days} hari tidak diterima: hadnya {most} hari.")
            : PromptLanguage.A($"晚交 {days} 天扣 {per * days}{(marks ? " 分" : "%")}（每天 {per}{(marks ? " 分" : "%")}）。", $"{days} {(days == 1 ? "day" : "days")} late costs {per * days}{(marks ? " marks" : "%")} ({per}{(marks ? " marks" : "%")} a day).",
                $"Lewat {days} hari: ditolak {per * days}{(marks ? " markah" : "%")} ({per}{(marks ? " markah" : "%")} sehari).");
    }
}

public static partial class FrameMessages
{
    private const int MostPlans = 5;

    /// <summary>12-25: asked when something is that stands in no calendar and has no week in any plan: what the plans say of it, and that its day can be told here.</summary>
    public static string T266(string thing, IReadOnlyList<(string File, string Line)> said, bool week = false) => (week ? PromptLanguage.A(
        $"「{thing}」在第几周，课程计划里没有写，日历里也没有。写到它的是：", $"Your course plans do not say which week \"{thing}\" is in, and it is not in your calendar. What they say of it:", $"Pelan kursus anda tidak menyatakan minggu bagi \"{LocalMalay.Named(thing)}\", dan ia tiada dalam kalendar anda. Yang dinyatakan:") : PromptLanguage.A(
        $"「{thing}」是哪天，日历里没有，课程计划里也没有写。写到它的是：", $"\"{thing}\" is not in your calendar, and your course plans do not say when it is. What they say of it:", $"\"{LocalMalay.Named(thing)}\" tiada dalam kalendar anda, dan pelan kursus anda tidak menyatakan tarikhnya. Yang dinyatakan:"))
        + string.Concat(said.Select(s => $"\n- {s.File}{PromptLanguage.A("：", ": ", ": ")}{s.Line}"))
        + PromptLanguage.A("\n知道日期以后直接告诉我，我记进日历。", "\nWhen you know the day, tell me and I will put it in your calendar.", "\nApabila anda tahu tarikhnya, beritahu saya dan saya akan masukkannya ke dalam kalendar.");

    /// <summary>A course that is nowhere (12-25): the plans there are, and the two ways to get an answer.</summary>
    public static string T264(string course, IReadOnlyList<string> plans)
    {
        var names = plans.Take(MostPlans).ToList();
        var more = plans.Count - names.Count;
        return PromptLanguage.A(
            $"知识库、日历和任务里都没有 {course}，这个我答不出来。现有的课程计划是：{string.Join("、", names.Select(n => $"《{n}》"))}{(more > 0 ? $"，还有 {more} 份" : string.Empty)}。把 {course} 的课程计划导入「知识库」以后再问我；知道日期的话，也可以直接告诉我，我记进日历。",
            $"There is nothing about {course} in Knowledge, your calendar or your tasks, so I can't answer that. The course plans here are: {string.Join(", ", names)}{(more > 0 ? $" and {more} more" : string.Empty)}. Import the plan of {course} in Knowledge and ask me again. If you know the date, tell me and I will put it down.",
            $"Tiada apa-apa tentang {course} di halaman Rujukan atau dalam kalendar dan tugas anda, jadi saya tidak dapat menjawab soalan itu. Pelan kursus yang ada: {string.Join(", ", names)}{(more > 0 ? $" dan {more} lagi" : string.Empty)}. Import pelan kursus {course} di halaman Rujukan, kemudian tanya sekali lagi. Jika anda tahu tarikhnya, beritahu saya dan saya akan mencatatnya.");
    }
}
