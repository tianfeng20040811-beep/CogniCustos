using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>43 made-up study conversations on the real models (12-24): half a sentence is read with the question before it (<see cref="StudyTurn"/>).</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The last question to the materials, whole, what it asked about and which materials answered it.</summary>
    private sealed record StudyThread(string Question, string Subject, IReadOnlyList<long> Documents, int Turn, string About);

    /// <summary>What this turn asks: the whole question, whether what was said before has to go along with it, and what the program found out about it.</summary>
    private sealed record StudyNow(string Message, string Question, bool Whole)
    {
        /// <summary>Said above the answer: another lecture has it, a word was misspelt, there are four of them and not five.</summary>
        public IReadOnlyList<string> Notes { get; init; } = [];
        public string? Claim { get; init; }
        /// <summary>The line of the material that answers it, said to the model as well.</summary>
        public string? Line { get; init; }
        /// <summary>What was talked of before, for a search that finds nothing for the whole question.</summary>
        public string? About { get; init; }
        public string? Thing { get; init; }
        public IReadOnlyList<KnowledgeHit> Passages { get; init; } = [];
        /// <summary>What is looked for, when it is not the question itself ("starvation" stands as "starve").</summary>
        public string? Search { get; init; }
        /// <summary>The files of the course that is meant; empty for all.</summary>
        public IReadOnlyList<KnowledgeDocument> Files { get; init; } = [];
    }

    private StudyThread? _study;
    private StudyNow? _studyNow;

    /// <summary>「接下来做什么」 is about the student's day also when a lecture has the word 接下来; right after a model's answer it may go on about that.</summary>
    private bool AsksWhatToDo(string message) => DayAsked.WhatToDo(message, FrameClock().Date) is { } toDo && (!toDo.Assumed || !_afterModel);

    /// <summary>"How much is Test 1 worth and when is it?": two things of a course plan, and nothing of that name, no day and no "my" of the student's own.</summary>
    private async Task<bool> AsksPlanAsync(string said, CancellationToken ct) =>
        Regex.Replace(said, @"^\s*(?:我?想(?:问|知道)(?:一?下)?|请问|问一?下)\s*", string.Empty) is var message && (StudyTurn.AsksPlanWeek(message) || PlanClause.In(message).Clauses.Count > 1) && !SaysWhen(message) && !SaysDay(message) && !DayAsked.SaysOwn(message) && !IsChangeRequest(message)
        && SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false)).Count == 0;

    private StudyNow? NowAsked(string message) => _studyNow is { } now && now.Message == message ? now : null;

    /// <summary>An answer of the program, a way to the materials, or neither: then the sentence goes on as it always did.</summary>
    private async Task<(ChatReply? Reply, RouteDecision? Route)> StudyTurnAsync(string message, CancellationToken ct)
    {
        _studyNow = null;
        var returns = StudyTurn.Returns(message);
        message = StudyTurn.WithoutScene(message);
        if (StudyTurn.PlaceOfThat(message, _study?.Question) is { } itsPlace) message = itsPlace;
        if (message.Length > 160 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } && (!PlanClause.OfPlan(message) || SaysWhen(message))) return default;   // 「几点？」 waits, and 「那门课期末占多少来着」 is no answer to it
        if (StudyTurn.SaysAgain(message))
        {
            if (TmLookAt.IsMatch(message) && LastAsked().Length == 0) return (FrameReply(FrameMessages.T282()) with { ByProgram = true }, null);   // "can you read this" as the first thing said
            lock (_turns)
                if (Told() is { Count: > 0 } told && told[^1].Answer.Trim() is { Length: > 0 } last) return (ChatReply.Of(last) with { ByProgram = true }, null);
            return (ChatReply.Of(PromptLanguage.A("这次对话里前面还没有回答可以重复。", "There is no earlier answer in this conversation to repeat.", "Tiada jawapan terdahulu dalam perbualan ini yang boleh diulang.")) with { ByProgram = true }, null);
        }

        if (KnowledgeStore is not { } kb) return default;
        // "what is on this week", with a course plan imported: nothing is named but the days, and those are the calendar's
        if (message.Length <= 60 && OwnWords(message, message.Any(SearchTerms.IsCjk)).Length <= 2 && CodeIn(message).Length == 0 && PlanTable.Read(message) is null && DayAsked.Read(message, FrameClock().Date) is { Days.Count: > 0, Assumed: false }) return default;
        var documents = Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList();
        if (documents.Count == 0 || WorkNow.WantsText(message) || WorkNow.BringsText(message) || PortalTools.IsPortalQuestion(message) || RequestClassifier.IsSmallTalk(message) || SubjectAsked.OnlyGroans(message)) return default;
        var thread = _study is { } s && _turnNo - s.Turn <= 2 ? s : null;
        // "and test 1 for the other course?"
        message = StudyTurn.NamedOther(message);
        // 「崩了」 stands as 崩溃 on every page
        var spoken = OsName.Replace(Regex.Replace(Regex.Replace(message, "崩(?!溃|盘|塌)(?:掉了|掉|了)?", "崩溃"), @"到底|究竟|(?<=\w{3})\s+then(?=\s*\?*\s*$)", string.Empty, RegexOptions.IgnoreCase), "operating systems");
        var planned = Plans(documents, kb).Select(p => p.Document.Id).ToHashSet();
        var lectured = documents.Where(d => !planned.Contains(d.Id)).Take(60).SelectMany(d => PagesOf(d, kb)).ToList();
        (string From, string To)? swapped = StudyTurn.Swapped(spoken, lectured);
        if (swapped is { } halves) spoken = spoken.Replace(halves.From, halves.To, StringComparison.Ordinal);
        if (thread is not null && StudyTurn.OtherCourse.IsMatch(message) && !(StudyTurn.Pair(thread.Question) is not null && message.Contains("other one", StringComparison.OrdinalIgnoreCase)) && Plans(documents, kb).Select(p => CodeOf(p.Document.Name)).Where(c => c.Length > 0).Distinct().ToList() is { Count: 2 } courses
            && documents.Where(d => thread.Documents.Contains(d.Id)).Select(d => CodeOf(d.Name)).Distinct().ToList() is [var talked] && courses.Contains(talked)) spoken = StudyTurn.OtherCourse.Replace(spoken, courses.First(c => c != talked));
        var notes = new List<string>();
        var next = thread is null || StudyTurn.CoverAsked(message) is not null || PointAsked.In(message) is not null && StudyTurn.Pair(thread.Question) is null ? null : StudyTurn.After(spoken, thread.Question, thread.Subject, thread.About);
        // 「操作系统那份」 to "which of the two do you mean"
        if (next is null && thread is { Documents.Count: 0 } && FileAsked.Several(thread.Question, documents).Count > 1 && StudyTurn.Course(message.Trim().TrimEnd('。', '.', '！', '!')) is { } chosen) next = new StudyTurn.Next(StudyTurn.OfCourse(thread.Question, chosen), true);
        // "how many marks is it worth" after "does ABC331 have a midterm": still that course
        if (next is { Whole: true } && CodeOf(next.Question).Length == 0 && StudyGlossary.CoursesIn(next.Question).Count == 0 && CodeOf(thread!.Question) is { Length: > 0 } stays && PlanClause.OfPlan(next.Question))
            next = next with { Question = next.Question.Any(SearchTerms.IsCjk) ? stays + " " + next.Question : $"{next.Question} for {stays}" };
        // 「那要是进程的帧太少会怎样」, "typical value?": found nowhere by itself, it goes on about the page before
        if (next is null && thread is not null && _turnNo - thread.Turn <= 1 && thread.Documents.Count > 0 && StudyTurn.GoesOn(message) && !PlanClause.OfPlan(message) && StudyTurn.WeeksAsked(spoken) is null && StudyTurn.CoverAsked(message) is null && !StudyTurn.AsksWhere(message) && !StudyTurn.AsksExam(message) && PointAsked.In(message) is null
            && !await InMaterialsAsync(message, ct).ConfigureAwait(false)) next = new StudyTurn.Next(thread.About.TrimEnd('?', '？') + (message.Any(SearchTerms.IsCjk) ? "，" : "? ") + message, false);
        // "ok back to it, who has to declare the max need": it goes on where they were
        if (next is null && returns && thread is { Documents.Count: > 0 } && !PlanClause.OfPlan(message) && StudyTurn.CoverAsked(message) is null && !StudyTurn.AsksWhere(message) && PointAsked.In(message) is null) next = new StudyTurn.Next(message, true);

        // "那明天呢" after a lecture is about tomorrow
        if (next is not null && !StudyTurn.OnlyDays(message) && (SaysWhen(message) || DayAsked.Net(message, FrameClock().Date, loose: true) is not null || RequestClassifier.IsHowTo(message, out _, out _))) next = null;
        if (next is null && StudyTurn.BareLecture(spoken, _study?.Question) is { } lectureSaid) next = new StudyTurn.Next(lectureSaid, true);
        var question = next?.Question ?? spoken;
        // 「S 锁能几个事务一起拿吗」, put together out of 「S 呢」, is looked up as if it had been typed so
        if (next is { Whole: true } && question.Length <= 24 && Regex.IsMatch(question, "^[A-Z] (?:锁|模式)")) next = null;
        // 「跟死锁一周吗」, 「那周我有别的事吗」: the week is one of the plan
        var ofWeeks = StudyTurn.AsksMineThatWeek(message) || StudyTurn.OnlyWeeks(spoken);
        if (next is null && !ofWeeks && (SaysWhen(message) || IsChangeRequest(message) && StudyTurn.LateDays(message) is null)) return default;

        // "and Assignment 2?" after "When is Test 1 of ABC123?": put together, and read from the rows of the plan like the first one
        if (question != message && await PlanAskedAsync(question, ct).ConfigureAwait(false) is { } ofRow) return (ofRow, null);
        var files = OfCourseAsked(question, documents, kb);
        // "第三讲讲了什么" with two third lectures: which one is asked, never guessed
        if (FileAsked.Several(question, files) is { Count: > 1 } several)
        {
            Keep(question, []);
            return (ChatReply.Of(WhichFile(several)) with { ByProgram = true }, null);
        }

        // nobody but the lecturer knows; a model made up an answer
        if (thread is { Subject.Length: > 1 } && StudyTurn.AsksExam(message))
        {
            var scope = Plans(documents, kb).Where(p => documents.All(d => !thread.Documents.Contains(d.Id) || CodeOf(d.Name) == CodeOf(p.Document.Name))).SelectMany(p => p.Pages)
                .SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Where(x => StudyTurn.ExamScope.IsMatch(x)).Select(x => (Sentence: x, Hit: h))).FirstOrDefault();
            Keep(thread.Question, thread.Documents.Select(d => (long?)d), thread.About);
            return (ChatReply.Of(scope.Hit is { } said
                    ? PromptLanguage.A($"资料里写的考试范围是：「{scope.Sentence}」。「{thread.Subject}」在不在里面，照这一句看。", $"The material says of the exam: \"{scope.Sentence}\". Go by that for \"{thread.Subject}\".", $"Bahan menyatakan tentang peperiksaan: \"{scope.Sentence}\". Rujuk ayat ini untuk \"{thread.Subject}\".")
                    : PromptLanguage.A($"资料里没有写考试考哪些内容，所以说不准「{thread.Subject}」考不考。问一下老师最稳妥。", $"Your materials do not say what the exam covers, so I can't tell whether \"{thread.Subject}\" is in it. Your lecturer can.", $"Bahan anda tidak menyatakan skop peperiksaan, jadi saya tidak dapat memastikan sama ada \"{thread.Subject}\" termasuk. Tanya pensyarah anda."))
                with { ByProgram = true, Sources = scope.Hit is { } at ? SourcesOf([at]) : [] }, null);
        }

        if (thread is not null && StudyTurn.AsksWhere(message) && StudyTurn.Pair(thread.Question) is { } pair)
        {
            var pages = documents.OrderBy(d => !thread.Documents.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).ToList();
            var at = new[] { pair.A, pair.B }.Select(t => (Thing: t, Found: StudyTurn.Written(t, pages))).Where(t => t.Found is not null).ToList();
            if (at.Count > 0)
            {
                Keep(thread.Question, at.Select(t => t.Found!.Value.Hit.DocumentId), thread.About);
                return (ChatReply.Of(WhereLine(at.Select(t => (t.Thing, t.Found!.Value.Hit)))) with { ByProgram = true, Sources = SourcesOf(at.Select(t => t.Found!.Value.Hit).Distinct().ToList()) }, null);
            }
        }

        if (thread is { Subject.Length: > 1 } && StudyTurn.AsksWhere(message) && StudyTurn.Written(thread.Subject, documents.OrderBy(d => !thread.Documents.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).ToList()) is { } place)
        {
            Keep(thread.Question, [place.Hit.DocumentId], thread.About);
            return (ChatReply.Of(PromptLanguage.A($"在{At(place.Hit)}：「{place.Sentence}」", $"In {At(place.Hit)}: \"{place.Sentence}\"", $"Dalam {At(place.Hit)}: \"{place.Sentence}\"")) with { ByProgram = true, Sources = SourcesOf([place.Hit]) }, null);
        }

        // "which lecture is that from", and no one thing was asked about: the page nearest to the whole question
        if (thread is { Documents.Count: > 0 } && StudyTurn.AsksWhere(message) && StudyTurn.Best(thread.Question, documents.Where(d => thread.Documents.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).ToList()) is { } nearest)
        {
            Keep(thread.Question, [nearest.DocumentId], thread.About);
            return (ChatReply.Of(PromptLanguage.A($"在{At(nearest)}。", $"In {At(nearest)}.", $"Dalam {At(nearest)}.")) with { ByProgram = true, Sources = SourcesOf([nearest]) }, null);
        }

        // what a page says is on the page: a model made "does not cover" of it
        if (next is null or { Whole: true } && StudyTurn.AsksPageWords(question) && FileAsked.Of(question, files) is { Page: { } page } onPage && PagesOf(onPage.Document, kb).FirstOrDefault(h => h.Page == page) is { Text.Length: > 0 and < 900 } words)
        {
            Keep(question, [words.DocumentId]);
            return (ChatReply.Of(PromptLanguage.A($"{At(words)}写的是：", $"{At(words)} says:", $"{At(words)} menyatakan:") + "\n" + words.Text) with { ByProgram = true, Sources = SourcesOf([words]) }, null);
        }

        if (LateEach(question, documents, kb) is { } each) return (each, null);
        if (ReadOut(message, spoken, question, thread, files, documents, lectured, kb) is { } read) return (read, null);
        // 「索引到底在哪讲的」
        if (StudyTurn.PlaceOf(question) is { } whose && !PlanClause.OfPlan(question) && StudyTurn.Written(whose, documents.SelectMany(d => PagesOf(d, kb)).ToList()) is not null) question = whose.Any(SearchTerms.IsCjk) ? $"资料里有没有讲{whose}" : $"do the materials cover {whose}";
        if (CoverAnswer(question, files, documents, thread, kb) is { } covers) return (covers, null);
        // 「ACID 里的 D 是啥」: the 1.5B said isolation, for D and for C
        if (StudyTurn.LetterOf(message, thread?.About) is { } letter && StudyTurn.LetterRead(letter.Letters, letter.One, documents.Take(60).SelectMany(d => PagesOf(d, kb)).ToList()) is { } stands)
        {
            Keep(PromptLanguage.A(stands.Name + "是什么", "what is " + (stands.English.Length > 0 ? stands.English : stands.Name), "what is " + stands.English), [stands.Hit.DocumentId], $"{letter.Letters} 里的 {letter.One}");
            var inEnglish = stands.English.Equals(stands.Name, StringComparison.OrdinalIgnoreCase) ? string.Empty : PromptLanguage.A($"（{stands.English}）", $" ({stands.English})", $" ({stands.English})");
            return (ChatReply.Of(PromptLanguage.A($"{letter.Letters} 里的 {letter.One} 是「{stands.Name}」{inEnglish}。资料里写的是「{stands.Line}」。", $"The {letter.One} in {letter.Letters} is \"{stands.Name}\"{inEnglish}. The material says: \"{stands.Line}\".", $"{letter.One} dalam {letter.Letters} ialah \"{stands.Name}\"{inEnglish}. Bahan menyatakan: \"{stands.Line}\"."))
                with { ByProgram = true, Sources = SourcesOf([stands.Hit]) }, null);
        }

        // 「LRU 全称是啥」 after a question with FIFO in it: both small models gave the full name of FIFO
        if (StudyTurn.FullNameOf(question) is { } initials && StudyTurn.FullNameRead(initials, documents.Take(60).SelectMany(d => PagesOf(d, kb)).ToList()) is { } full)
        {
            var inChinese = full.Other.Length > 0 ? PromptLanguage.A($"，中文叫「{full.Other}」", string.Empty, string.Empty) : string.Empty;
            IEnumerable<long?> from = full.Hit is { } at ? [at.DocumentId] : [];
            Keep(question, from, initials);
            return (ChatReply.Of(PromptLanguage.A($"{initials} 的全称是 {full.Name}{inChinese}。", $"{initials} stands for {full.Name}.", $"{initials} ialah singkatan bagi {full.Name}.") + (full.Hit is { } where ? PromptLanguage.A($"资料里有：{At(where)}。", $" It is in {At(where)}.", $" Ada dalam {At(where)}.") : string.Empty))
                with { ByProgram = true, Sources = full.Hit is { } source ? SourcesOf([source]) : [] }, null);
        }

        // "which weeks have tests or presentations", 「哪几周有考试」: the rows of the plan that have one
        if (StudyTurn.AsksWeeksWith(question) && Plans(files, kb) is { Count: > 0 } withRows && withRows.SelectMany(p => p.Pages.SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty).Split('\n').Where(StudyTurn.AssessedWeek).Select(l => (Code: CodeOf(p.Document.Name), Line: l.Trim(), Hit: h)))).ToList() is { Count: > 0 and < 16 } assessed)
        {
            Keep(question, assessed.Select(a => a.Hit.DocumentId));
            return (ChatReply.Of(PromptLanguage.A("资料里写的是：", "The materials say:", "Bahan anda menyatakan:") + string.Concat(assessed.Select(a => $"\n- {(withRows.Count > 1 && a.Code.Length > 0 ? a.Code + PromptLanguage.A("：", ": ") : string.Empty)}{a.Line}"))) with { ByProgram = true, Sources = SourcesOf(assessed.Select(a => a.Hit).Distinct().ToList()) }, null);
        }

        // 「用一句话说」 to the 1.5B: it turned the sentence round, and the page has one
        if (thread is not null && StudyTurn.AsksOneSentence(message) && OnDevice.Reasoning(Models)?.Id.StartsWith("builtin", StringComparison.Ordinal) == true
            && StudyTurn.HeldTogether(thread.Question, documents.Where(d => thread.Documents.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).ToList()) is [var single] && single.Sentence.Any(SearchTerms.IsCjk) == (PromptLanguage.A("中", "e", "m") == "中"))
        {
            Keep(thread.Question, [single.Hit.DocumentId], thread.About);
            return (ChatReply.Of(PromptLanguage.A($"资料里就有一句：「{single.Sentence}」（{At(single.Hit)}）", $"The material has it in one sentence: \"{single.Sentence}\" ({At(single.Hit)})", $"Bahan ada menyatakannya dalam satu ayat: \"{single.Sentence}\" ({At(single.Hit)})")) with { ByProgram = true, Sources = SourcesOf([single.Hit]) }, null);
        }

        // 「差多少」 after "which has a bigger final"
        if (thread is not null && StudyTurn.AsksGap(message) && PlanClause.In(thread.Question) is { Clauses: [{ Kind: PlanClause.Want.Share }] } && PlanAnswer(thread.Question, documents, thread, kb) is { Reply: { } compared }
            && Regex.Matches(compared.Answer, @"(\d{1,3})\s*[%％]").Select(m => int.Parse(m.Groups[1].Value)).ToList() is { Count: 2 } twoShares)
            return (compared with { Answer = PromptLanguage.A($"差 {Math.Abs(twoShares[0] - twoShares[1])} 个百分点。", $"The difference is {Math.Abs(twoShares[0] - twoShares[1])} percentage points. ", $"Bezanya {Math.Abs(twoShares[0] - twoShares[1])} mata peratusan. ") + compared.Answer }, null);

        // "who invented it": nothing is written of that, and a model said the answer before again
        if (thread is { Subject.Length: > 1 } && StudyTurn.AsksWhoMade(message) && !StudyTurn.SaysWhoMade(thread.Subject, lectured))
        {
            Keep(thread.Question, thread.Documents.Select(d => (long?)d), thread.About);
            return (ChatReply.Of(PromptLanguage.A($"资料里没有写「{thread.Subject}」是谁提出的。", $"Your materials do not say who came up with \"{thread.Subject}\".", $"Bahan anda tidak menyatakan siapa yang memperkenalkan \"{thread.Subject}\".")) with { ByProgram = true, Sources = [] }, null);
        }

        // "how many marks for it" of the convoy effect: no plan gives marks to it
        if (thread is { Subject.Length: > 1 } && StudyTurn.AsksMarks(message) && !PlanClause.OfPlan(thread.Question) && Plans(documents, kb) is { Count: > 0 } marking && marking.All(p => FactOf(new PlanClause(PlanClause.Want.Share, thread.Subject), p.Pages, string.Empty) is null))
        {
            Keep(thread.Question, thread.Documents.Select(d => (long?)d), thread.About);
            return (ChatReply.Of(PromptLanguage.A($"资料里没有写「{thread.Subject}」占多少分，课程计划只写了各项考核的比重。", $"Your materials do not say how many marks \"{thread.Subject}\" carries. The course plan only gives the share of each assessment.", $"Bahan anda tidak menyatakan markah untuk \"{thread.Subject}\". Pelan kursus hanya memberikan peratusan setiap penilaian.")) with { ByProgram = true, Sources = [] }, null);
        }

        // 「ABC331 第十周是啥」: the plan has weeks and not that one; a model made one up
        if (WeekAsked.WeekOf(question) is { } weekAsked && Plans(files, kb) is [var thePlan] && WeekAsked.In(weekAsked, thePlan.Pages).Count == 0 && Enumerable.Range(1, 20).Count(w => WeekAsked.In(w, thePlan.Pages).Count > 0) > 2)
        {
            Keep(question, [thePlan.Document.Id]);
            return (ChatReply.Of(PromptLanguage.A($"《{thePlan.Document.Name}》里没有写第 {weekAsked} 周的内容。", $"\"{thePlan.Document.Name}\" has nothing for week {weekAsked}.", $"Tiada apa-apa untuk minggu {weekAsked} dalam \"{thePlan.Document.Name}\".")) with { ByProgram = true, Sources = [] }, null);
        }

        // 「那周之前讲啥」 after a week was named
        if (StudyTurn.BesideWeek(message) is not 0 and var step && thread is not null && PlanClause.In(thread.Question).Clauses.LastOrDefault(c => c.Kind == PlanClause.Want.Week) is { } weekThing)
        {
            var at = Plans(OfCourseAsked(thread.Question, documents, kb), kb).Select(p => (p.Pages, Fact: WeekFact(weekThing, p.Document, p.Pages, documents, kb))).Where(p => p.Fact is not null).ToList();
            if (at.Count == 1 && int.TryParse(at[0].Fact!.Value, out var its) && WeekAsked.In(its + step, at[0].Pages) is { Count: > 0 } beside)
            {
                Keep(thread.Question, [beside[0].Hit.DocumentId], thread.About);
                return (ChatReply.Of(WeekAsked.Contents(its + step, beside)) with { ByProgram = true, Sources = SourcesOf([beside[0].Hit]) }, null);
            }
        }

        // 「索引那周还讲别的吗」: the plan has the week of the one, and what stands in that week
        if (StudyTurn.WeekOfThing(message) is { } withIt && (withIt.Length > 1 ? withIt : thread?.Subject ?? string.Empty) is { Length: > 1 } itsThing)
        {
            var weeks = Plans(OfCourseAsked(itsThing, documents, kb), kb).Select(p => (p.Pages, Fact: FactOf(new PlanClause(PlanClause.Want.Week, itsThing), p.Pages, string.Empty))).Where(p => p.Fact is not null).ToList();
            if (weeks.Count == 1 && int.TryParse(weeks[0].Fact!.Value, out var number) && WeekAsked.In(number, weeks[0].Pages) is { Count: > 0 } rows)
            {
                Keep(message, [rows[0].Hit.DocumentId], thread?.About);
                return (ChatReply.Of(WeekAsked.Contents(number, rows) + (rows.Count == 1 ? PromptLanguage.A("这一周没有写别的。", " Nothing else is written for that week.", " Tiada apa-apa lagi yang ditulis untuk minggu itu.") : string.Empty)) with { ByProgram = true, Sources = SourcesOf([rows[0].Hit]) }, null);
            }
        }

        // "I think the final for OS is 45 percent, right?": the plan has the number
        if (StudyTurn.ShareClaimed(question) is { } share && PlanAnswer(share.Question, documents, thread, kb) is { Reply: { } numbers })
        {
            var percents = Regex.Matches(numbers.Answer, @"(\d{1,3})\s*[%％]").Select(m => int.Parse(m.Groups[1].Value)).Distinct().ToList();
            return (percents.Count != 1 ? numbers : numbers with { Answer = (percents[0] == share.Number ? PromptLanguage.A("对，", "Yes, ", "Ya, ") : PromptLanguage.A($"不是 {share.Number}%，是 ", $"No, not {share.Number}%. It is ", $"Bukan {share.Number}%, tetapi ")) + numbers.Answer.TrimStart() }, null);
        }

        if (PlanClause.OfPlan(question) && PlanAnswer(question, documents, thread, kb) is { } plan)
        {
            if (plan.Reply is { } told) return (told, null);
            _studyNow = new StudyNow(message, plan.Left ?? question, true) { Notes = plan.Notes, Passages = plan.Passages, Files = files.Count < documents.Count ? files : [] };
            return (null, Route());
        }

        // "…，顺便说说这两个在第几讲": the program knows where, the 3B guessed "lecture 2"
        if (StudyTurn.WithoutWhere(question) is { Length: > 3 } asksToo)
        {
            var things = StudyTurn.Pair(asksToo) is { } two ? new[] { two.A, two.B } : [StudySubject(asksToo)];
            var plansToo = Plans(documents, kb).Select(p => p.Document.Id).ToHashSet();
            var lectures = documents.Where(d => !plansToo.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).ToList();
            var at = things.Where(t => t.Length > 1).Select(t => (Thing: t, Found: StudyTurn.Written(t, lectures))).Where(t => t.Found is not null).ToList();
            if (at.Count > 0)
            {
                notes.Add(WhereLine(at.Select(t => (t.Thing, t.Found!.Value.Hit))));
                question = asksToo;
                next ??= new StudyTurn.Next(question, true);
            }
        }

        var claimed = StudyTurn.Claimed(question);
        var named = FileAsked.Of(question, files) is { } one ? one.Document : null;
        // a word of the lectures in a question: they are read, whatever else stands in the sentence
        var guide = string.Concat(Manual.NearestTopics(message, GuidePick.Nearest).Select(n => n.Topic.Title + "\n" + n.Topic.Body));
        var term = next is null && (LooksLikeQuestion(question) || AsksByForm(question) || SubjectAsked.Asks(question) || StudyTurn.AsYes(question) is not null || Slang.IsMatch(question) || claimed is not null) && !AsksToDo(message) ? StudyTurn.TermIn(question, lectured, guide) : null;
        if (term is not null && RequestClassifier.IsHowTo(question.Replace(term, " ", StringComparison.OrdinalIgnoreCase), out _, out _)) term = null;
        if (swapped is { } turned) notes.Add(PromptLanguage.A($"资料里写作「{turned.To}」。", $"The materials write \"{turned.To}\".", $"Bahan menggunakan \"{turned.To}\"."));
        var asks = term is not null || claimed is not null || next is not null || SubjectAsked.Asks(question) || question.Length <= 40 && SomeWord.IsMatch(question);
        // held against each other: both courses are read, not only the one the word was found in first
        if (StudyGlossary.CoursesIn(question) is { Count: 2 } both && Both(question, both, documents, kb) is { Count: > 1 } sides)
        {
            _studyNow = new StudyNow(message, question, true) { Passages = sides };
            return (null, Route());
        }

        // "is 3NF stricter than BCNF": both models said yes with 「BCNF 比第三范式更严格」 before them
        if (StudyTurn.Compares(question) && StudyTurn.HeldTogether(question, files.SelectMany(d => PagesOf(d, kb)).ToList()) is [var held2])
        {
            Keep(question, [held2.Hit.DocumentId]);
            return (ChatReply.Of(PromptLanguage.A($"看资料原话，{At(held2.Hit)}写的是：「{held2.Sentence}」", $"Go by the material. {At(held2.Hit)} says: \"{held2.Sentence}\"", $"Rujuk bahan. {At(held2.Hit)} menyatakan: \"{held2.Sentence}\"")) with { ByProgram = true, Sources = SourcesOf([held2.Hit]) }, null);
        }

        if (next is null && !asks && named is null) return default;
        if (next is null && term is null && RequestClassifier.IsHowTo(message, out _, out _)) return default;
        // 「老师说更新丢失和脏读是一回事，对吗」: the page has a line for each
        if (claimed is { } same && StudyTurn.SaidSame(same.Claim) is { } twain && StudyTurn.Written(twain.A, lectured) is { } first && StudyTurn.Written(twain.B, lectured) is { } second && first.Sentence != second.Sentence)
        {
            Keep(question, [first.Hit.DocumentId, second.Hit.DocumentId], $"{twain.A}{(twain.A.Any(SearchTerms.IsCjk) ? "和" : " and ")}{twain.B}");
            return (ChatReply.Of(PromptLanguage.A("资料里是分开写的两样：", "The materials keep the two apart:", "Bahan menyebutnya sebagai dua perkara yang berasingan:") + $"\n- {At(first.Hit)}{PromptLanguage.A("：「", ": \"", ": \"")}{first.Sentence}{PromptLanguage.A("」", "\"", "\"")}\n- {At(second.Hit)}{PromptLanguage.A("：「", ": \"", ": \"")}{second.Sentence}{PromptLanguage.A("」", "\"", "\"")}")
                with { ByProgram = true, Notes = notes, Sources = SourcesOf(new[] { first.Hit, second.Hit }.Distinct().ToList()) }, null);
        }

        // "the slides say the TLB hit ratio is 95%, right?": the page has the number
        if (claimed is { } figure && Regex.Match(figure.Claim, @"(\d{1,3}(?:\.\d+)?)\s*[%％]") is { Success: true } percent && StudyTurn.TermIn(figure.Claim, lectured, string.Empty) is { } of
            && lectured.Where(h => StudyTurn.Speaks(h.Text ?? h.Snippet, of)).SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Where(s => Regex.IsMatch(s, @"\d\s*[%％]")).Select(s => (Sentence: s, Hit: h))).ToList() is [var stated])
        {
            var number = Regex.Match(stated.Sentence, @"(\d{1,3}(?:\.\d+)?)\s*[%％]").Groups[1].Value;
            Keep(question, [stated.Hit.DocumentId], of.Any(SearchTerms.IsCjk) ? of + "是什么" : "what is " + of);
            var no2 = StudyTurn.LectureNumber(question) is > 0 and var lectureNo && StudyTurn.LectureNumber(stated.Hit.Source) != lectureNo ? PromptLanguage.A($"它也不在第 {lectureNo} 讲。", $" It is not in lecture {lectureNo} either.", $" Perkara ini juga tiada dalam kuliah {lectureNo}.") : string.Empty;
            return (ChatReply.Of((number == percent.Groups[1].Value ? PromptLanguage.A($"对，是 {number}%。", $"Yes, {number}%.", $"Ya, {number}%.") : PromptLanguage.A($"不是 {percent.Groups[1].Value}%，是 {number}%。", $"No, not {percent.Groups[1].Value}%. It is {number}%.", $"Bukan {percent.Groups[1].Value}%, tetapi {number}%.")) + no2 + "\n"
                + PromptLanguage.A($"{At(stated.Hit)}写的是：「{stated.Sentence}」", $"{At(stated.Hit)} says: \"{stated.Sentence}\"", $"{At(stated.Hit)} menyatakan: \"{stated.Sentence}\"")) with { ByProgram = true, Sources = SourcesOf([stated.Hit]) }, null);
        }

        // "linux crashes once a week right": the page has another rate for it, in a list where the week belongs to something else
        if (claimed is { } rate && StudyTurn.RateOf(rate.Claim) is { } often && StudyTurn.RateSaid(often.Thing, lectured) is { } itsRate)
        {
            Keep(question, [itsRate.Hit.DocumentId]);
            var agrees = string.Equals(Regex.Replace(often.Rate, @"\s+", " "), itsRate.Rate, StringComparison.OrdinalIgnoreCase);
            return (ChatReply.Of((agrees ? PromptLanguage.A($"对，是 {itsRate.Rate}。", $"Yes, {itsRate.Rate}.", $"Ya, {itsRate.Rate}.") : PromptLanguage.A($"不是 {often.Rate}，是 {itsRate.Rate}。", $"No, not {often.Rate}. It is {itsRate.Rate}.", $"Bukan {often.Rate}, tetapi {itsRate.Rate}.")) + "\n"
                + PromptLanguage.A($"{At(itsRate.Hit)}写的是：「{itsRate.Line}」", $"{At(itsRate.Hit)} says: \"{itsRate.Line}\"", $"{At(itsRate.Hit)} menyatakan: \"{itsRate.Line}\"")) with { ByProgram = true, Sources = SourcesOf([itsRate.Hit]) }, null);
        }

        // "LRU 也会有 Belady 异常，是真的吗": the 1.5B said yes, and the page says it never does
        if (claimed is { } belief && StudyTurn.CountSaid(question) is null && StudyTurn.Contradicted(belief.Claim, documents.Take(60).SelectMany(d => PagesOf(d, kb)).ToList()) is { } no)
        {
            Keep(question, [no.Hit.DocumentId]);
            return (ChatReply.Of(PromptLanguage.A("不对，资料里写的正好相反。", "No, the material says the opposite.", "Tidak, bahan menyatakan sebaliknya.") + "\n" + PromptLanguage.A($"{At(no.Hit)}写的是：「{no.Sentence}」", $"{At(no.Hit)} says: \"{no.Sentence}\"", $"{At(no.Hit)} menyatakan: \"{no.Sentence}\""))
                with { ByProgram = true, Sources = SourcesOf([no.Hit]) }, null);
        }

        if (claimed is { Thing.Length: > 1 } held && StudyTurn.CountSaid(question) is null && StudyTurn.Against(held.Claim, held.Thing, (named is null ? documents : [named, .. documents.Where(d => d.Id != named.Id)]).SelectMany(d => PagesOf(d, kb)).ToList()) is { } against && held.Claim.Any(SearchTerms.IsCjk) == against.Quote.Any(SearchTerms.IsCjk))   // words of two languages cannot be held against each other
        {
            Keep(question, [against.Hit.DocumentId]);
            var off = against.Claimed.Any(SearchTerms.IsCjk) ? $"「{against.Claimed}」" : string.Join(PromptLanguage.A("、", ", "), against.Missing.Take(3).Select(w => PromptLanguage.A($"「{w}」", $"\"{w}\"")));
            var opening = against.Missing.Count == 0 && against.SameSense ? PromptLanguage.A("对，和资料一致。", "Yes, that agrees with the material.", "Ya, ini sepadan dengan bahan.")
                : against.Missing.Count == 0 ? PromptLanguage.A("请对照资料原话，肯定和否定不一样。", "Compare it with the material: one says yes where the other says no.", "Bandingkan dengan bahan: satu mengiakan, satu menafikan.")
                : PromptLanguage.A($"资料里不是这么写的，那一句里没有{off}。", $"The material does not put it that way; that passage has nothing about {off}.", $"Bahan tidak menyatakan begitu; petikan itu tidak menyebut {off}.");
            var elsewhere = named is not null && against.Hit.DocumentId != named.Id ? PromptLanguage.A($"它也不在《{named.Name}》里。", $" It is not in \"{named.Name}\" either.", $" Perkara ini juga tiada dalam \"{named.Name}\".") : string.Empty;
            return (ChatReply.Of(opening + elsewhere + "\n" + PromptLanguage.A($"{At(against.Hit)}写的是：「{against.Quote}」", $"{At(against.Hit)} says: \"{against.Quote}\"", $"{At(against.Hit)} menyatakan: \"{against.Quote}\"")) with { ByProgram = true, Sources = SourcesOf([against.Hit]) }, null);
        }

        // 「两段锁协议能防死锁不」: the 3B said yes, and the page says it cannot
        if (claimed is null && StudyTurn.AsYes(question) is { } yes && StudyTurn.Contradicted(yes, lectured) is { } denied)
        {
            Keep(question, [denied.Hit.DocumentId]);
            return (ChatReply.Of(PromptLanguage.A("按资料，不是这样。", "By the material, no.", "Mengikut bahan, tidak.") + "\n" + PromptLanguage.A($"{At(denied.Hit)}写的是：「{denied.Sentence}」", $"{At(denied.Hit)} says: \"{denied.Sentence}\"", $"{At(denied.Hit)} menyatakan: \"{denied.Sentence}\""))
                with { ByProgram = true, Sources = SourcesOf([denied.Hit]) }, null);
        }

        string? search = null;
        var respelt = false;
        // "死琐是什么", "whats the convoi effect": nothing is written so; one letter or one character away something is
        if (asks && named is null && await RespeltAsync(question, !await InMaterialsAsync(question, ct).ConfigureAwait(false), documents, kb, ct).ConfigureAwait(false) is { } spelt)
        {
            notes.Add(PromptLanguage.A($"资料里没有「{spelt.From}」，下面按「{spelt.To}」来答。", $"\"{spelt.From}\" is not in your materials; this is about \"{spelt.To}\".", $"\"{spelt.From}\" tiada dalam bahan anda; ini tentang \"{spelt.To}\"."));
            if (spelt.Same) search = spelt.Question;
            else question = spelt.Question;
            respelt = next is null;
            next ??= new StudyTurn.Next(question, true);
        }

        // 「死锁有五个条件，第五个是什么」: the materials count four
        if (StudyTurn.CountSaid(question) is { } count && StudyTurn.CountWritten(count.Zh, count.En, PagesOn(question, files, kb)) is { } written && written.Number != count.Number)
        {
            Keep(question, [written.Hit.DocumentId]);
            var line = PromptLanguage.A($"资料里写的是 {written.Number} 个，不是 {count.Number} 个：「{written.Line}」。", $"Your materials give {written.Number}, not {count.Number}: \"{written.Line}\".", $"Bahan anda menyatakan {written.Number}, bukan {count.Number}: \"{written.Line}\".");
            if (written.Items.Count > 0) { NoteTalked(line + string.Concat(written.Items.Select((t, i) => $"\n{i + 1}. {t}"))); return (ChatReply.Of(line + string.Concat(written.Items.Select((t, i) => $"\n{i + 1}. {t}"))) with { ByProgram = true, Sources = SourcesOf([written.Hit]) }, null); }
            notes.Add(line);
        }

        // 「数据库第3讲里说的共享锁」: it stands in lecture 6
        if (named is not null && Elsewhere(question, named, documents, kb) is { } other)
        {
            notes.Add(PromptLanguage.A($"《{named.Name}》里没有写到「{other.Thing}」，它在《{other.Hit.Source}》第 {other.Hit.Page} 页。", $"\"{named.Name}\" says nothing of \"{other.Thing}\"; it is in \"{other.Hit.Source}\", page {other.Hit.Page}.",
                $"\"{named.Name}\" tidak menyebut \"{other.Thing}\"; perkara ini ada dalam \"{other.Hit.Source}\", halaman {other.Hit.Page}."));
            _studyNow = new StudyNow(message, StudyTurn.WithoutLecture(question), next?.Whole ?? true) { Notes = notes, Claim = claimed?.Claim, Thing = other.Thing, Passages = [other.Hit] };
            return (null, Route());
        }

        // 「等锁最多等多久来着」 got the guide's page on reminders: the sentence with the thing and a number in it stands in a lecture
        if ((next is null || respelt) && named is null && claimed is null && StudyTurn.AsksAmount(question) && !RequestClassifier.NamesAppOrOwn(message)
            && StudyTurn.WithNumber(question, files.Take(60).SelectMany(d => PagesOf(d, kb)).ToList(), string.Concat(Manual.NearestTopics(message, GuidePick.Nearest).Select(n => n.Topic.Title + "\n" + n.Topic.Body))) is { } amount
            && (term is null || !StudyTurn.IsLettered(term) || StudyTurn.Speaks(amount.Hit.Text ?? amount.Hit.Snippet, term)))   // 「X 锁能几个事务一起拿吗」 is no question for the page with 四个特性
        {
            if (amount.Line is { } itsLine) notes.Add(PromptLanguage.A($"资料里写的是：「{itsLine}」（{At(amount.Hit)}）", $"The material says: \"{itsLine}\" ({At(amount.Hit)})", $"Bahan menyatakan: \"{itsLine}\" ({At(amount.Hit)})"));
            _studyNow = new StudyNow(message, question, true) { Notes = notes, Passages = [amount.Hit], Line = amount.Line };
            return (null, Route());
        }

        // 「用户态线程有啥好处，毛病又是啥」: the pages headed 优点 and 不足 were passed over
        if (named is null && claimed is null && StudyTurn.SidesOf(question, lectured.Where(h => files.Any(d => d.Id == h.DocumentId)).ToList()) is { Count: > 0 } sidesOf)
        {
            _studyNow = new StudyNow(message, question, next?.Whole ?? true) { Notes = notes, Passages = sidesOf };
            return (null, Route());
        }

        // 「页表是干嘛的」: a frame model took it for something to write down, and the 3B told of a sandbox. A page says what it is
        if (next is null && named is null && claimed is null && term is null && !(StudyTurn.AsksWhatIs(question) is { } what && files.Take(60).SelectMany(d => PagesOf(d, kb)).Any(h => Defines(h, StudyGlossary.SayingsOf(what))))) return default;
        if (claimed is not null && next is null && named is null && term is null && !await InMaterialsAsync(claimed.Value.Claim + "?", ct).ConfigureAwait(false)) return default;
        // the search by the whole sentence went past the page that has the word: the pages with it are read
        IReadOnlyList<KnowledgeHit> withTerm = [];
        if ((term ?? (swapped?.To)) is { } sought && (swapped is not null || StudyTurn.IsLettered(sought) || (await Knowledge.SearchAsync(question, 3, ct).ConfigureAwait(false)).FirstOrDefault() is not { } top || !StudyTurn.Speaks(top.Text ?? top.Snippet, sought)))
        {
            var askedWords = SearchTerms.ForIndex(question).Where(w => w.Length > 1).ToHashSet(StringComparer.Ordinal);
            withTerm = lectured.Where(h => files.Any(d => d.Id == h.DocumentId) && StudyTurn.Speaks(h.Text ?? h.Snippet, sought)).OrderByDescending(h => SearchTerms.ForIndex(h.Text ?? h.Snippet).Distinct().Count(askedWords.Contains)).Take(2).ToList();
        }

        _studyNow = new StudyNow(message, question, next?.Whole ?? true) { Notes = notes, Passages = withTerm, About = next is null ? null : thread?.Subject, Claim = claimed?.Claim, Thing = claimed?.Thing, Search = search, Files = files.Count < documents.Count ? files : [] };
        return (null, Route());

        static RouteDecision Route() => new(RequestRoute.Chat, "question", true, true, true);
    }

    private static readonly Regex Slang = new(@"啥|咋|干嘛|几时|来着$", RegexOptions.CultureInvariant);

    // "the final for OS", "OS lab report"; not "how does the OS recover"
    private static readonly Regex OsName = new(@"(?<![A-Za-z])OS(?=\s+(?:final|exam|midterm|test|quiz|course|class|lecture|lab|project|homework|assignment|report|slides|notes|plan)|\s+is\s+\d|\s+(?:or|and|vs\.?)\s|期|考|作业|实验|课|的|\s*[?,.]?\s*$)(?<!\ban\s+OS)", RegexOptions.CultureInvariant);

    private static readonly Regex SomeWord = new(@"^\W*(?:what'?s|define|explain|tell\s+me\s+about|讲讲|说说|解释|介绍)|^\W*[A-Za-z][A-Za-z\-]*(?:\s+[A-Za-z][A-Za-z\-]*){0,2}\W*$|^\W*[\u4e00-\u9fff]{2,6}\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string WhereLine(IEnumerable<(string Thing, KnowledgeHit Hit)> at) =>
        string.Join(PromptLanguage.A("；", "; "), at.Select(t => PromptLanguage.A($"「{t.Thing}」在{At(t.Hit)}", $"\"{t.Thing}\" is in {At(t.Hit)}", $"\"{t.Thing}\" ada dalam {At(t.Hit)}"))) + PromptLanguage.A("。", ".");

    private static string At(KnowledgeHit h) => PromptLanguage.A($"《{h.Source}》{(h.Page is { } p ? $"第 {p} 页" : string.Empty)}", $"\"{h.Source}\"{(h.Page is { } q ? $", page {q}" : string.Empty)}", $"\"{h.Source}\"{(h.Page is { } r ? $", halaman {r}" : string.Empty)}");

    private void Keep(string question, IEnumerable<long?> documents, string? about = null, string? subjectSaid = null)
    {
        // "is it in the OS slides": kept with the thing in place of "it"
        if (subjectSaid is { Length: > 1 } && StudyTurn.CoverAsked(question) is { } cover && cover.Thing != subjectSaid) question = subjectSaid.Any(SearchTerms.IsCjk) ? $"资料里有没有讲{subjectSaid}" : $"do the materials cover {subjectSaid}";
        var subject = StudySubject(question);
        // after "is it in the slides" or "…, right?", "explain it" is about the thing and not about the asking
        if (about is null && subject.Length > 1 && (StudyTurn.CoverAsked(question) is not null || StudyTurn.Claimed(question) is not null))
            about = subject.Any(SearchTerms.IsCjk) ? subject + "是什么" : "what is " + subject;
        // "what happens if there arent enough frames for page table" is still about the page table
        if (subject.Length < 2 && _study is { Subject.Length: > 1 } was && _turnNo - was.Turn <= 1 && question.Contains(was.Subject, StringComparison.OrdinalIgnoreCase)) subject = was.Subject;
        _study = new StudyThread(question, subject, documents.OfType<long>().Distinct().ToList(), _turnNo, about ?? question);
    }

    /// <summary>The pages of two courses for one thing, two of each.</summary>
    private IReadOnlyList<KnowledgeHit>? Both(string question, IReadOnlyList<StudyGlossary.Row> courses, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb)
    {
        var bare = StudyTurn.Tidy(SubjectAsked.Of(StudyGlossary.WithoutCourses(question.Split('，', ',')[0], courses)));
        var thing = Regex.Replace(bare, @"\b(?:in|vs|versus|and|of|between|differences?|different)\b|里面?|中|的|和|跟|与|有|什么|不同|不一样|区别", " ", RegexOptions.IgnoreCase).Trim();
        if (thing.Length is < 2 or > 20) return null;
        var plans = Plans(documents, kb);
        var pages = new List<KnowledgeHit>();
        foreach (var course in courses)
        {
            var codes = plans.Where(p => StudyGlossary.NamesOne([course], p.Document.Name + "\n" + p.Pages.FirstOrDefault()?.Snippet)).Select(p => CodeOf(p.Document.Name)).ToHashSet(StringComparer.Ordinal);
            var own = documents.Where(d => codes.Contains(CodeOf(d.Name)) && plans.All(p => p.Document.Id != d.Id)).SelectMany(d => PagesOf(d, kb)).Where(h => StudyTurn.Speaks(h.Text ?? h.Snippet, thing))
                .OrderByDescending(h => StudyTurn.Speaks((h.Text ?? h.Snippet).Split('\n')[0], thing)).ThenByDescending(h => Regex.Matches(h.Text ?? string.Empty, Regex.Escape(thing), RegexOptions.IgnoreCase).Count).Take(2).ToList();
            if (own.Count == 0) return null;
            pages.AddRange(own);
        }

        return pages;
    }

    /// <summary>The one thing a question is about, short enough to stand for "it"; empty when there are several.</summary>
    private static string StudySubject(string question)
    {
        // 「那短作业优先呢」 names 短作业优先
        question = Regex.Replace(question, @"^\s*(?:那么?(?![个些种里边样道])|(?:and|so|then)\s+(?:(?:what|how)\s+about\s+)?|(?:what|how)\s+about\s+)\s*(?=\S{2})", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (StudyTurn.CoverAsked(question) is { } cover) return cover.Thing;
        // "what's the final about?": the final, and not "final about"
        if (Regex.Match(question, @"^\s*what(?:['’]?s|\s+is|\s+are|\s+will)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?,.]{3,40}?)\s+(?:going\s+to\s+)?(?:be\s+)?about\s*\?*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } about && PlanTable.IsKind(about.Groups["t"].Value)) return about.Groups["t"].Value.Trim();
        if (PlanClause.Brought(question) is { } brought) return brought;
        if (StudyTurn.LateDays(question) is not null && LateThing.Match(question) is { Success: true } handedIn) return handedIn.Value;
        if (PlanClause.In(question).Clauses.FirstOrDefault(c => c.Thing.Length > 0) is { } asked) return asked.Thing;
        if (StudyTurn.Claimed(question) is { } claimed) return claimed.Thing;
        question = Regex.Replace(question, @"\s+(?:like\s+i'?m\s+(?:five|5|a\s+(?:kid|child|beginner))|in\s+(?:simple|easy|plain)\s+(?:words|terms|english)|simply|briefly)\b", string.Empty, RegexOptions.IgnoreCase);
        if (StudyTurn.HeldAgainst(question) is { } compared) return compared;   // "is a safe state the same as no deadlock": "it" is the safe state
        // "define the working set": "working" is no word of the asking there
        if (StudyTurn.AsksWhatIs(question) is { } defined && defined.Split(' ').Length is 2 or 3 && !defined.Any(SearchTerms.IsCjk) && StudyGlossary.CoursesIn(defined).Count == 0) return StudyTurn.Tidy(defined);
        var first = Sized.Replace(question.Split('，', ',', '；', ';', '？', '?')[0].Trim(), string.Empty);
        var subject = StudyTurn.Tidy(StudyGlossary.WithoutCourses(SubjectAsked.Of(FileAsked.Subject(first)), StudyGlossary.CoursesIn(first)));
        return subject.Length is > 1 and <= 30 && subject.Split(' ').Length <= 4 ? subject : string.Empty;
    }

    /// <summary>What a turn asked of the materials, kept for the half sentence that may come next.</summary>
    private void KeepStudy(string message, ChatReply reply, Trace trace)
    {
        // 「那个协议叫啥」: "it" in the next sentence is what the answer named
        if (StudyTurn.NameGiven(message, reply.Answer) is { } name) Keep(name.Any(SearchTerms.IsCjk) ? name + "是什么" : "what is " + name, trace.Passages.Select(p => p.DocumentId));
        else if (NowAsked(message) is { } now) Keep(now.Question, trace.Passages.Select(p => p.DocumentId));
        else if ((trace.Passages.Count > 0 || (SubjectAsked.Asks(message) || SomeWord.IsMatch(message)) && trace.Staged.Count == 0 && !SaysWhen(message)) && !IsChangeRequest(message)) Keep(message, trace.Passages.Select(p => p.DocumentId));
    }

    private static IReadOnlyList<KnowledgeHit> PagesOf(KnowledgeDocument document, SqliteKnowledgeBase kb) =>
        kb.PageTexts(document.Id).Select(p => KeyValuePair.Create(p.Key, SearchTerms.Unjoined(p.Value))).OrderBy(p => p.Key).Select(p => new KnowledgeHit(document.Name, p.Value.Length > 160 ? SensitiveContentChecker.ClipSafely(p.Value, 160) : p.Value, 1, p.Key > 0 ? p.Key : null, document.Id, p.Value, null, "keyword", document.Kind)).ToList();

    private static readonly Regex CodeInName = new(@"(?<![A-Za-z])(?!(?:of|or|to|at|in|on|by|is|the|and|for|out|get|got|than|page|room|over|have|need|with|from|only|just|like|max|min|rm|bus|line|With|From|Only|Just|Like|Have|Need|Over|Room|Page|Than|Line|The|And|For|Get|Got|Out)[\s_-]?\d)(?i:[A-Za-z]{2,4})[\s_-]?\d{3,4}[A-Za-z]?(?![\dA-Za-z])", RegexOptions.CultureInvariant);

    private static string CodeOf(string name) => CodeInName.Match(name) is { Success: true } m ? Regex.Replace(m.Value, @"[\s_-]", string.Empty).ToUpperInvariant() : string.Empty;

    /// <summary>The files looked through for rows of weeks and shares, each once.</summary>
    private readonly Dictionary<(long Id, long At), bool> _readAsPlan = [];

    /// <summary>A course plan by its name or its first lines, else by what stands in it: "ABC362.pdf" with its weeks and its shares was no plan, and the question for the share of the final went to a model (12-25).</summary>
    private bool IsPlan(KnowledgeDocument document, SqliteKnowledgeBase kb)
    {
        if (PlanClause.IsPlan(document.Name, kb.PassagesOf(document.Id, null, 0, 1).Passages.FirstOrDefault().Text ?? string.Empty)) return true;
        if (document.Pages > 12 || document.Kind == "review") return false;
        var key = (document.Id, document.ImportedAt.UtcTicks);
        lock (_readAsPlan)
            if (_readAsPlan.TryGetValue(key, out var known)) return known;
        var reads = PlanTable.ReadsAsPlan(PagesOf(document, kb));
        lock (_readAsPlan) _readAsPlan[key] = reads;
        return reads;
    }

    private IReadOnlyList<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)> Plans(IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb) =>
        documents.Where(d => d.Pages <= 30 && IsPlan(d, kb)).Take(12).Select(d => (d, PagesOf(d, kb))).ToList();

    /// <summary>The files of the course the question names: by its code, or by the code its plan has. All of them when it names none, or none is found.</summary>
    private IReadOnlyList<KnowledgeDocument> OfCourseAsked(string question, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb)
    {
        var codes = CodeOf(question) is { Length: > 0 } code ? [code] : new HashSet<string>(StringComparer.Ordinal);
        if (codes.Count == 0 && StudyGlossary.CoursesIn(question) is { Count: > 0 } courses)
            codes = Plans(documents, kb).Where(p => StudyGlossary.NamesOne(courses, p.Document.Name + "\n" + p.Pages.FirstOrDefault()?.Snippet)).Select(p => CodeOf(p.Document.Name)).Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);
        return codes.Count > 0 && documents.Where(d => codes.Contains(CodeOf(d.Name))).ToList() is { Count: > 0 } own ? own : documents;
    }

    private static string WhichFile(IReadOnlyList<KnowledgeDocument> files) => PromptLanguage.A("有这几份都对得上，你说的是哪一份？说课程名就行。", "These all fit. Which one do you mean? The name of the course is enough.", "Semua ini sepadan. Yang mana satu? Nama kursusnya sudah mencukupi.")
        + string.Concat(files.Take(5).Select(f => "\n- " + f.Name));

    private ChatReply? CoverAnswer(string question, IReadOnlyList<KnowledgeDocument> files, IReadOnlyList<KnowledgeDocument> documents, StudyThread? thread, SqliteKnowledgeBase kb)
    {
        if (StudyTurn.CoverAsked(question) is not { } asked) return null;
        var thing = Regex.IsMatch(asked.Thing, "^(?:it|they|that|this|它|这个|那个)$", RegexOptions.IgnoreCase) ? thread?.Subject ?? string.Empty : asked.Thing;
        if (thing.Length < 2) return null;
        var named = FileAsked.Of(question, files)?.Document;
        // "它", "里面", "the lecture" is the one talked of; with none, all of them
        var scope = named is not null ? [named]
            : files.Count < documents.Count ? files
            : thread is { Documents.Count: 1 } && !Regex.IsMatch(asked.Where, @"讲义|课件|资料|materials?|slides?|notes?", RegexOptions.IgnoreCase) ? documents.Where(d => d.Id == thread.Documents[0]).ToList() : documents;
        var plans = Plans(scope, kb).Select(p => p.Document.Id).ToHashSet();
        KnowledgeHit[] Read(IEnumerable<KnowledgeDocument> from) => from.OrderBy(d => plans.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).ToArray();
        var found = StudyTurn.Written(thing, Read(scope));
        var elsewhere = found is null && scope.Count < documents.Count ? StudyTurn.Written(thing, Read(documents.Where(d => scope.All(o => o.Id != d.Id)))) : null;
        var hit = (found ?? elsewhere)?.Hit;
        Keep(question, found is null ? scope.Count == 1 ? [scope[0].Id] : [] : [hit!.DocumentId], null, thing);
        var where = scope.Count == 1 ? PromptLanguage.A($"《{scope[0].Name}》里", $"\"{scope[0].Name}\"", $"\"{scope[0].Name}\"") : files.Count < documents.Count && scope.Select(d => CodeOf(d.Name)).Distinct().ToList() is [{ Length: > 0 } ofOne] ? PromptLanguage.A($"{ofOne} 的资料里", $"The {ofOne} materials", $"Bahan {ofOne}")
            : PromptLanguage.A("导入的资料里", "Your materials", "Bahan anda");
        var said = found is { } yes ? PromptLanguage.A($"有，在{At(yes.Hit)}：「{yes.Sentence}」", $"Yes, in {At(yes.Hit)}: \"{yes.Sentence}\"", $"Ya, dalam {At(yes.Hit)}: \"{yes.Sentence}\"")
            : PromptLanguage.A($"没有，{where}没有写到「{thing}」。", $"No. {(scope.Count == 1 ? where + " does" : where + " do")} not mention \"{thing}\".", $"Tidak. {where} tidak menyebut \"{thing}\".")
              + (elsewhere is { } there ? PromptLanguage.A($"{At(there.Hit)}有：「{there.Sentence}」", $" {At(there.Hit)} does: \"{there.Sentence}\"", $" {At(there.Hit)} ada menyebutnya: \"{there.Sentence}\"") : string.Empty);
        return ChatReply.Of(said) with { ByProgram = true, Sources = hit is null ? [] : SourcesOf([hit]) };
    }

    /// <summary>
    /// What a plan says, read out by the program: all of it as an answer, or a part of it above the model's answer. With no course named, the one talked of; and when two
    /// plans say different things, both, each under its course.
    /// </summary>
    private (ChatReply? Reply, IReadOnlyList<string> Notes, IReadOnlyList<KnowledgeHit> Passages, string? Left)? PlanAnswer(string question, IReadOnlyList<KnowledgeDocument> documents, StudyThread? thread, SqliteKnowledgeBase kb)
    {
        var plans = Plans(documents, kb);
        if (plans.Count == 0) return null;
        var (clauses, all) = PlanClause.In(question);
        // "is it the same person as databases" names a second course: each clause looks for its own
        var last = string.Empty;
        var parts = question.Split(['，', ',', '；', ';', '？', '?'], StringSplitOptions.RemoveEmptyEntries).SelectMany(p => Regex.Split(p, @"\s+and\s+", RegexOptions.IgnoreCase)).ToList();
        IReadOnlyList<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)> Named(string text) =>
            CodeOf(text) is { Length: > 0 } code ? plans.Where(p => CodeOf(p.Document.Name) == code).ToList()
            : StudyGlossary.CoursesIn(text) is { Count: > 0 } courses ? plans.Where(p => StudyGlossary.NamesOne(courses, p.Document.Name + "\n" + p.Pages.FirstOrDefault()?.Snippet)).ToList() : [];
        var named = Named(question);
        if (named.Count == 0 && (CodeOf(question).Length > 0 || StudyGlossary.CoursesNamed(question).Count > 0)) return null;   // a course with no plan here
        var talked = thread is null ? [] : plans.Where(p => documents.Any(d => thread.Documents.Contains(d.Id) && CodeOf(d.Name) is { Length: > 0 } c && c == CodeOf(p.Document.Name))).ToList();
        var from = named.Count > 0 ? named : WhichOne.IsMatch(question) ? plans : talked.Count == 1 ? talked : plans;

        if (StudyTurn.LateDays(question) is { } late)
        {
            var thing = clauses.FirstOrDefault(c => c.Thing.Length > 0)?.Thing ?? (LateThing.Match(question) is { Success: true } m ? m.Value : LateThing.Match(thread?.Question ?? string.Empty).Value);
            thing = StudyTurn.WithoutCourse(thing);
            var rules = from.SelectMany(p => p.Pages.Select(h => (Hit: h, Rule: StudyTurn.LateRuleIn(h.Text ?? h.Snippet, thing)))).Where(r => r.Rule is not null).ToList();
            // "Late work loses 10% of the mark per day" is said of the report as well
            if (rules.Count == 0 && thing.Length > 1) rules = from.SelectMany(p => p.Pages.Select(h => (Hit: h, Rule: StudyTurn.LateRuleIn(h.Text ?? h.Snippet, string.Empty)))).Where(r => r.Rule is { } general && PlanTable.RuleFor(general.Line, thing)).ToList();
            // a rule for the lab reports is none for the project
            if (rules.Count == 0 && thing.Length > 1 && from.SelectMany(p => p.Pages.Select(h => (Hit: h, Rule: StudyTurn.LateRuleIn(h.Text ?? h.Snippet, string.Empty)))).Where(r => r.Rule is not null).ToList() is { Count: > 0 } others)
            {
                Keep(question, others.Select(o => o.Hit.DocumentId));
                return (ChatReply.Of(PromptLanguage.A($"资料里没有写「{thing}」晚交怎么算，写了的是：", $"The materials do not say what happens when \"{thing}\" is late. What they do say:", $"Bahan tidak menyatakan akibatnya jika \"{LocalMalay.Named(thing)}\" lewat dihantar. Yang dinyatakan:")
                    + string.Concat(others.Take(4).Select(o => "\n- " + o.Rule!.Value.Line))) with { ByProgram = true, Sources = SourcesOf(others.Select(o => o.Hit).Distinct().ToList()) }, [], [], null);
            }

            if (rules.Count == 1)
            {
                var (per, unit, most, line) = rules[0].Rule!.Value;
                var many = late.Days;
                var sum = LateSum(many, per, unit, most);
                // 「作业二占几分，迟交两天扣多少」, and no row gives 作业二 a share of its own: the plan way knows the one of its kind, and tells both
                if (clauses.Any(c => c.Kind == PlanClause.Want.Share && c.Thing.Length > 1 && from.All(p => FactOf(c, p.Pages, string.Empty) is null)) && StudyTurn.LateDays(thread?.Question ?? string.Empty) is null) return null;
                Keep(question, [rules[0].Hit.DocumentId]);
                // 「数据库作业占几分啊，晚一天交扣不扣」 asks two things
                if (clauses.Where(c => c.Kind == PlanClause.Want.Share && c.Thing.Length > 1).Select(c => from.Select(p => FactOf(c, p.Pages, string.Empty)).OfType<PlanFact.Fact>().ToList()).FirstOrDefault(f => f.Count == 1) is [var worth]
                    && StudyTurn.LateDays(thread?.Question ?? string.Empty) is null)   // said once
                    sum = PlanFact.Answer(worth) + "\n" + sum;
                return (ChatReply.Of(sum + PromptLanguage.A($"资料里写的是「{line}」。", $" The material says: \"{line}\".", $" Bahan menyatakan: \"{line}\".")) with { ByProgram = true, Sources = SourcesOf([rules[0].Hit]) }, [], [], null);
            }
        }

        // "Can I bring a calculator?": the sentence that has it, of each course that is meant
        if (PlanClause.Brought(question) is { } thingToBring)
        {
            var rows = from.SelectMany(p => p.Pages.SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Where(x => StudyGlossary.SayingsOf(thingToBring).Any(n => StudyTurn.Holds(x, n))).Select(x => (Code: CodeOf(p.Document.Name), Sentence: x, Hit: h)))).ToList();
            // "能带手机吗": the plan says what may be brought and nothing of a phone; a model made a rule of it
            var unsaid = rows.Count == 0;
            if (unsaid) rows = from.SelectMany(p => p.Pages.SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Where(x => ExamRule.IsMatch(x)).Select(x => (Code: CodeOf(p.Document.Name), Sentence: x, Hit: h)))).ToList();
            if (rows.Count > 0 && unsaid)
            {
                Keep(question, rows.Select(r => r.Hit.DocumentId));
                return (ChatReply.Of(PromptLanguage.A($"资料里没有写到「{thingToBring}」，关于考试写的是：", $"The materials do not mention \"{thingToBring}\". What they say of the exam:", $"Bahan tidak menyebut \"{thingToBring}\". Tentang peperiksaan, bahan menyatakan:")
                    + string.Concat(rows.Take(5).Select(r => $"\n- {(from.Count > 1 && r.Code.Length > 0 ? r.Code + PromptLanguage.A("：", ": ") : string.Empty)}{r.Sentence}"))) with { ByProgram = true, Sources = SourcesOf(rows.Select(r => r.Hit).Distinct().ToList()) }, [], [], null);
            }

            if (rows.Count > 0)
            {
                Keep(question, rows.Select(r => r.Hit.DocumentId));
                return (ChatReply.Of(rows.Count == 1 && from.Count == 1 ? PromptLanguage.A($"资料里写的是：「{rows[0].Sentence}」", $"The material says: \"{rows[0].Sentence}\"", $"Bahan menyatakan: \"{rows[0].Sentence}\"")
                    : PromptLanguage.A("资料里写的是：", "The materials say:", "Bahan anda menyatakan:") + string.Concat(rows.Take(5).Select(r => $"\n- {(from.Count > 1 && r.Code.Length > 0 ? r.Code + PromptLanguage.A("：", ": ") : string.Empty)}{r.Sentence}")))
                    with { ByProgram = true, Sources = SourcesOf(rows.Select(r => r.Hit).Distinct().ToList()) }, [], [], null);
            }
        }

        // 「数据库那门课哪一项占分最多，占多少」 (12-25): the shares the plan gives, the largest named; the 3B said that it depends on the course
        if (PlanFact.AsksLargest(question) && from.Select(p => (Code: CodeOf(p.Document.Name), Rows: PlanFact.AllShares(p.Pages))).Where(p => p.Rows.Count > 0).ToList() is { Count: > 0 } shares)
        {
            Keep(question, shares.SelectMany(s => s.Rows).Select(r => r.Hit.DocumentId));
            var told = shares.Take(5).Select(s =>
            {
                var most = s.Rows.Where(r => r.Share == s.Rows.Max(x => x.Share)).ToList();
                var names = string.Join(PromptLanguage.A("、", ", ", ", "), most.Select(r => r.Name));
                var every = string.Join(PromptLanguage.A("、", ", ", ", "), s.Rows.Select(r => $"{r.Name} {r.Said}"));
                return (shares.Count > 1 && s.Code.Length > 0 ? s.Code + PromptLanguage.A("：", ": ") : string.Empty)
                    + PromptLanguage.A($"占得最多的是{names}：{most[0].Said}。资料里写的各项是：{every}。", $"{names} counts the most: {most[0].Said}. The material lists: {every}.", $"{names} paling tinggi peratusannya: {most[0].Said}. Bahan menyenaraikan: {every}.");
            });
            return (ChatReply.Of(string.Join("\n", told)) with { ByProgram = true, Sources = SourcesOf(shares.SelectMany(s => s.Rows).Select(r => r.Hit).Distinct().ToList()) }, [], [], null);
        }

        // "is it open book or closed book": the sentences on the exam, whichever words they use
        if (BookAsked.IsMatch(question) && from.SelectMany(p => p.Pages.SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Where(x => ExamRule.IsMatch(x)).Select(x => (Code: CodeOf(p.Document.Name), Sentence: x, Hit: h)))).ToList() is { Count: > 0 } onExam)
        {
            Keep(question, onExam.Select(r => r.Hit.DocumentId));
            return (ChatReply.Of(PromptLanguage.A("关于考试，资料里写的是：", "What the materials say of the exam:", "Tentang peperiksaan, bahan menyatakan:")
                + string.Concat(onExam.Take(5).Select(r => $"\n- {(from.Count > 1 && r.Code.Length > 0 ? r.Code + PromptLanguage.A("：", ": ") : string.Empty)}{r.Sentence}"))) with { ByProgram = true, Sources = SourcesOf(onExam.Select(r => r.Hit).Distinct().ToList()) }, [], [], null);
        }

        var facts = new List<(string Label, string Line, KnowledgeHit Hit, PlanClause Asked, string Value)>();
        var missing = clauses.Count == 0;
        var ofKind = new List<string>();
        var dayHead = string.Empty;
        // "索引是第几周讲的，那周之后隔多久小测": the course that has the first has the rest
        IReadOnlyList<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)>? settled = null, ofLast = null;
        foreach (var clause in clauses)
        {
            var its = clause.Kind == PlanClause.Want.SameTeacher && parts.FirstOrDefault(p => PlanClause.Of(p) is { Kind: PlanClause.Want.SameTeacher }) is { } own && Named(own) is { Count: > 0 } other ? other
                : clause.Kind == PlanClause.Want.SameTeacher ? from : Named(clause.Said) is { Count: > 0 } ofOwn ? ofLast = ofOwn : ofLast ?? (clauses.Count == 1 && named.Count > 0 ? named : parts.Select(Named).FirstOrDefault(n => n.Count > 0)) ?? settled ?? from;
            var got = its.Select(p => (p.Document, Fact: FactOf(clause, p.Pages, last))).Where(f => f.Fact is not null).ToList();
            // "TLB" is in no plan; the lecture that has it is, by its title
            if (got.Count == 0 && (named.Count > 0 ? its : plans).Select(p => (p.Document, Fact: WeekFact(clause, p.Document, p.Pages, documents, kb))).Where(f => f.Fact is not null).ToList() is { Count: 1 } byLecture) got = byLecture;
            if (got.Count == 1 && its.Count > 1) settled = its.Where(p => p.Document.Id == got[0].Document.Id).ToList();
            if (got.Count == 0)
            {
                if (clause.Kind == PlanClause.Want.Share && its.Count == 1 && StudyTurn.WithoutCourse(clause.Thing).Trim(' ', '的') is var part && PlanTable.ShareOfKind(part, its[0].Pages) is var (ofAll, _)) ofKind.Add(ofAll);
                else missing = true;
                continue;
            }

            foreach (var (document, fact) in got) facts.Add((CodeOf(document.Name), fact!.Line, fact.Hit, clause, fact.Value));
            // the hours of the course the sentence began with, held against these
            if (clause.With is { } begun && Named(begun) is { Count: 1 } its0 && FactOf(clause, its0[0].Pages, last) is { } own0 && got.Count == 1 && its0[0].Document.Id != got[0].Document.Id)
            {
                facts.Insert(facts.Count - 1, (CodeOf(its0[0].Document.Name), own0.Line, own0.Hit, clause, own0.Value));
                if (StudyTurn.DayOf(own0.Line) is { } day0 && StudyTurn.DayOf(got[0].Fact!.Line) is { } day1) dayHead = day0 == day1 ? PromptLanguage.A("是同一天。", "The same day. ", "Hari yang sama. ") : PromptLanguage.A("不是同一天。", "Not the same day. ", "Bukan hari yang sama. ");
            }

            if (clause.Kind == PlanClause.Want.Week) last = got[0].Fact!.Value;
        }

        // one course is meant, and its plan says nothing of it
        if (facts.Count == 0 && all && from.Count == 1 && named.Count == 1 && clauses.All(c => c.Thing.Length > 1))
        {
            // it does, in other words than were looked for (12-25: "does not mention Test 1", and it stood there)
            if (PlanTable.LinesOf(StudyTurn.WithoutCourse(clauses[0].Thing), from[0].Pages) is { Count: > 0 and < 6 } there)
            {
                Keep(question, [from[0].Document.Id]);
                return (ChatReply.Of(PromptLanguage.A($"关于「{clauses[0].Thing}」，《{from[0].Document.Name}》里写的是：", $"What \"{from[0].Document.Name}\" says of \"{clauses[0].Thing}\":", $"Tentang \"{LocalMalay.Named(clauses[0].Thing)}\", \"{from[0].Document.Name}\" menyatakan:")
                    + string.Concat(there.Select(l => "\n- " + l.Text))) with { ByProgram = true, Sources = SourcesOf(there.Select(l => l.Hit).Distinct().ToList()) }, [], [], null);
            }

            Keep(question, [from[0].Document.Id]);
            return (ChatReply.Of(PromptLanguage.A($"《{from[0].Document.Name}》里没有写到「{clauses[0].Thing}」。", $"\"{from[0].Document.Name}\" does not mention \"{clauses[0].Thing}\".", $"\"{from[0].Document.Name}\" tidak menyebut \"{LocalMalay.Named(clauses[0].Thing)}\".")) with { ByProgram = true, Sources = [] }, [], [], null);
        }

        if (facts.Count == 0) return clauses.Count > 0 && all && named.Count == 0 ? null : (null, [], PagesFor(from), null);
        // one thing of one named course has its own answer already, with the same words
        var teachers = facts.Where(f => f.Asked.Kind is PlanClause.Want.Teacher or PlanClause.Want.SameTeacher).Select(f => f.Value).Distinct().Count();
        var head = facts.Any(f => f.Asked.Kind == PlanClause.Want.SameTeacher) && teachers > 1 ? PromptLanguage.A("不是同一位老师。", "Not the same person. ", "Bukan orang yang sama. ") : string.Empty;
        var courses = facts.Select(f => f.Label).Distinct().Count();
        if (teachers == 1 && courses > 1 && facts.Any(f => f.Asked.Kind == PlanClause.Want.SameTeacher)) head = PromptLanguage.A("是同一位老师。", "The same person. ", "Orang yang sama. ");
        var lines = facts.Select(f => (courses > 1 && f.Label.Length > 0 ? f.Label + PromptLanguage.A("：", ": ") : string.Empty) + f.Line).Distinct().ToList();
        head = dayHead + head;
        var text = head + (lines.Count == 1 ? PlanFact.Answer(new PlanFact.Fact(facts[0].Asked.Kind is PlanClause.Want.Week or PlanClause.Want.Gap ? PromptLanguage.A($"第 {facts[0].Value} 周", $"Week {facts[0].Value}", $"Minggu {facts[0].Value}") : facts[0].Value, facts[0].Line, facts[0].Hit)) : PromptLanguage.A("资料里写的是：", "The materials say:", "Bahan anda menyatakan:") + string.Concat(lines.Select(l => "\n- " + l)));
        // the rest of the sentence is for the lectures, unless it is about how the course is run as well
        if (!all && PlanClause.Rest(question) is { Length: > 3 } rest && !PlanClause.OfPlan(rest)) return (null, [text], [], rest);
        if (ofKind.Count > 0) text += string.Concat(ofKind.Select(k => "\n" + k));
        _restOpen = missing && all;
        if (missing && all) text += PromptLanguage.A("\n别的那部分，我在资料里没有找到。", "\nI did not find the rest in the materials.", "\nSaya tidak menemukan yang selebihnya dalam bahan.");
        if (!all) return (null, [text], PagesFor(settled ?? from), null);
        Keep(question, facts.Select(f => f.Hit.DocumentId));
        return (ChatReply.Of(text) with { ByProgram = true, Sources = SourcesOf(facts.Select(f => f.Hit).Distinct().ToList()) }, [], [], null);

        static IReadOnlyList<KnowledgeHit> PagesFor(IReadOnlyList<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)> of) => of.Take(2).SelectMany(p => p.Pages.Take(3)).ToList();
    }

    /// <summary>The week of a thing; "TLB" is in no plan, and the lecture that has it is, by its title.</summary>
    private PlanFact.Fact? WeekFact(PlanClause clause, KnowledgeDocument plan, IReadOnlyList<KnowledgeHit> pages, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb)
    {
        if (clause is not { Kind: PlanClause.Want.Week, Thing.Length: > 1 }) return null;
        if (FactOf(clause, pages, string.Empty) is { } own) return own;
        return StudyTurn.Written(clause.Thing, documents.Where(d => d.Id != plan.Id && !IsPlan(d, kb)).SelectMany(d => PagesOf(d, kb)).ToList()) is { } lecture && CodeOf(lecture.Hit.Source) == CodeOf(plan.Name)
            && FileAsked.Topic(lecture.Hit.Source) is { Length: > 1 } title ? FactOf(clause with { Thing = title }, pages, string.Empty) : null;
    }

    // "which allows a calculator" is asked of every course
    private static readonly Regex WhichOne = new(@"^\W*(?:and\s+|so\s+)?which\s+(?:one\s+|course\s+|class\s+|of\s+them\s+)?(?:allows?|lets?|has|gives?)\b|哪(?:一)?(?:门|个)(?:课)?(?:可以|能|让|准|允许)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BookAsked = new(@"开卷|闭卷|\b(?:open|closed)[-\s]book\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ExamRule = new(@"(?:可以|能|准|许).{0,4}带|开卷|闭卷|\b(?:open|closed)[-\s]book\b|\bis\s+allowed\b|\bmay\s+bring\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"how long is a time slice usually" and 「时间片一般多长」 are about the time slice.</summary>
    private static readonly Regex Sized = new(@"^(?:compare|define|describe|explain)\s+|^(?:so\s+)?how\s+(?:long|big|large|small|short|fast|slow|high|low|often)\s+(?:is|are|was|were|should|does|do|can)\s+(?:an?\s+|the\s+)?|\s+(?:usually|normally|typically|in\s+practice|exactly|in\s+general|be|take|last)(?=\s*$|\s+(?:usually|normally|typically|in\s+practice)\s*$)|(?:一般|通常|大概|应该|要)*(?:是|有|取|设)?多(?:长|大|少|久|快|高|小)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LateThing = new(@"实验报告|作业|报告|论文|项目|\b(?:lab\s+reports?|assignments?|homework|reports?|essays?|projects?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static PlanFact.Fact? FactOf(PlanClause clause, IReadOnlyList<KnowledgeHit> pages, string lastWeek)
    {
        if (clause.Kind is PlanClause.Want.Place or PlanClause.Want.Teacher or PlanClause.Want.SameTeacher or PlanClause.Want.ClassTime) return PlanFact.Said(clause.Kind, pages);
        if (clause.Thing.Length < 2) return null;
        // "Test 2" is no "Assignment 2", and 第一次测验 is "Test 1" there (12-25: the "1" alone found the foot of the page)
        if (StudyTurn.WithoutCourse(clause.Thing).Trim(' ', '的') is var numbered && (PlanTable.Numbered(numbered) || clause.Kind != PlanClause.Want.Share && SbTheFinal.IsMatch(numbered)))   // the week of the final is not that of the only test (12-29)
        {
            if (clause.Kind == PlanClause.Want.Share) return PlanTable.ShareOf(numbered, pages) is var (share, line, at) ? new PlanFact.Fact(share, line, at) : null;
            if (PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, numbered) { Due = true }, pages) is not [var only]) return null;
            return new PlanFact.Fact(only.Week.ToString(System.Globalization.CultureInfo.InvariantCulture), only.Text + (clause.Kind == PlanClause.Want.Gap && int.TryParse(lastWeek, out var since) && only.Week > since
                ? PromptLanguage.A($"（隔 {only.Week - since} 周）", $" ({only.Week - since} weeks later)", $" ({only.Week - since} minggu kemudian)") : string.Empty), only.Hit);
        }

        IReadOnlyList<string> names = StudyGlossary.SayingsOf(clause.Thing);
        // "group presentation" is 小组汇报 there
        if (names.Count == 1 && clause.Thing.Split(' ') is { Length: > 1 } words && words[^1].Length > 2 && !words[^1].Any(char.IsAsciiDigit)) names = [.. names, .. StudyGlossary.SayingsOf(words[^1])];
        // 「数据库期末」, "final": the exam at the end, without the course
        if (StudyTurn.WithoutCourse(clause.Thing) is var alone && alone != clause.Thing && alone.Length > 1) names = [.. names, .. StudyGlossary.SayingsOf(alone)];
        else alone = clause.Thing;
        if (Regex.IsMatch(alone, "^(?:finals?|期末|期终)$", RegexOptions.IgnoreCase)) names = [.. names, "final exam", "期末考试", "final examination"];
        // 「期中考」 is 期中小测 there
        if (Regex.IsMatch(alone, @"\bdemo$", RegexOptions.IgnoreCase)) names = [.. names, alone + "nstration"];
        if (Regex.Replace(alone, "(?:大?考|考试|测验|测)$", string.Empty) is { Length: > 1 } bare && bare != alone) names = [.. names, .. StudyGlossary.SayingsOf(bare)];
        if (clause.Kind == PlanClause.Want.Share)
            return names.Select(n => PlanFact.Find(new PlanFact.Question(PlanFact.Kind.Share, null, n), pages)).FirstOrDefault(f => f is not null);
        if (names.Select(n => WeekAsked.Find(n, pages)).FirstOrDefault(w => w.Count == 1) is not [var week]) return null;
        return clause.Kind == PlanClause.Want.Gap && int.TryParse(lastWeek, out var before) && week.Week > before
            ? new PlanFact.Fact(week.Week.ToString(System.Globalization.CultureInfo.InvariantCulture), week.Text + PromptLanguage.A($"（隔 {week.Week - before} 周）", $" ({week.Week - before} weeks later)", $" ({week.Week - before} minggu kemudian)"), week.Hit)
            : new PlanFact.Fact(week.Week.ToString(System.Globalization.CultureInfo.InvariantCulture), week.Text, week.Hit);
    }

    /// <summary>The pages that speak of what is counted: 「死锁的三个必要条件」, "the three conditions for deadlock".</summary>
    private IReadOnlyList<KnowledgeHit> PagesOn(string question, IReadOnlyList<KnowledgeDocument> files, SqliteKnowledgeBase kb)
    {
        var words = SearchTerms.ForIndex(question).ToHashSet(StringComparer.Ordinal);
        var names = StudyGlossary.Rows.Where(r => r.Topic && (r.Chinese.Any(z => question.Contains(z, StringComparison.Ordinal)) || r.English.Any(e => e.Split(' ').All(words.Contains)))).SelectMany(r => r.Chinese.Concat(r.English)).ToList();
        if (names.Count == 0 && StudySubject(Regex.Split(question, "有|的|have|has|say", RegexOptions.IgnoreCase)[0]) is { Length: > 1 } own) names = [own];
        return names.Count == 0 ? [] : files.Take(60).SelectMany(d => PagesOf(d, kb)).Where(h => names.Any(n => StudyTurn.Holds(h.Source.Replace('_', ' ') + " " + h.Text, n))).ToList();
    }

    /// <summary>The file that was named does not say it, and one other page does.</summary>
    private (string Thing, KnowledgeHit Hit)? Elsewhere(string question, KnowledgeDocument named, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb)
    {
        var thing = StudyTurn.Claimed(question) is { } claimed ? claimed.Thing : SubjectAsked.Of(FileAsked.Subject(question));
        thing = StudyTurn.Tidy(Regex.Replace(StudyGlossary.WithoutCourses(thing, StudyGlossary.CoursesIn(question)), @"\b(?:it|says?|said|for|about|does|do|with|to)\b", string.Empty, RegexOptions.IgnoreCase));
        if (thing.Length is < 2 or > 30 || StudyTurn.Written(thing, PagesOf(named, kb)) is not null) return null;
        var plans = Plans(documents, kb).Select(p => p.Document.Id).ToHashSet();
        return StudyTurn.Written(thing, documents.Where(d => d.Id != named.Id && !plans.Contains(d.Id)).OrderBy(d => CodeOf(d.Name) != CodeOf(named.Name)).SelectMany(d => PagesOf(d, kb)).ToList()) is { } there ? (thing, there.Hit) : null;
    }

    private (int Documents, long Last, HashSet<string> Words)? _kbWords;

    /// <summary>One word of the question put right: 死琐 → 死锁 by its sound, convoi → convoy by one letter. Null when nothing found is any better.</summary>
    private async Task<(string From, string To, string Question, bool Same)?> RespeltAsync(string question, bool nothing, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb, CancellationToken ct)
    {
        var tries = new List<(string From, string To, bool Same)>();
        var heard = new HomophoneFix(StudyGlossary.Rows.Where(r => r.Topic).SelectMany(r => r.Chinese), []).Fix(question);
        if (nothing && heard.Changes is [var sound]) tries.Add((sound.From, sound.To, false));
        // "time slice" is nowhere in the materials, and "quantum" is
        if (tries.Count == 0 && StudySubject(question) is { Length: > 3 } thing && !thing.Any(SearchTerms.IsCjk) && question.Contains(thing, StringComparison.OrdinalIgnoreCase) && StudyGlossary.SayingsOf(thing) is { Count: > 1 } sayings
            && documents.Take(60).SelectMany(d => PagesOf(d, kb)).ToList() is var all && !all.Any(h => StudyTurn.HasWords(h.Text ?? h.Snippet, thing))
            && sayings.FirstOrDefault(s => !s.Any(SearchTerms.IsCjk) && !s.Equals(thing, StringComparison.OrdinalIgnoreCase) && all.Any(h => StudyTurn.HasWords(h.Text ?? h.Snippet, s))) is { } sibling)
            tries.Add((question.Substring(question.IndexOf(thing, StringComparison.OrdinalIgnoreCase), thing.Length), sibling, false));
        if (tries.Count == 0 && documents.Sum(d => d.Passages) < 8000)
        {
            var last = documents.Max(d => d.Id);
            if (_kbWords is not { } known || known.Documents != documents.Count || known.Last != last)
                _kbWords = known = (documents.Count, last, documents.SelectMany(d => kb.PageTexts(d.Id).Values).SelectMany(t => Regex.Matches(t, "[A-Za-z]{5,}").Select(m => m.Value.ToLowerInvariant())).ToHashSet(StringComparer.Ordinal));
            var stems = known.Words.Select(SearchTerms.Stem).ToHashSet(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(question, @"(?<![A-Za-z])[A-Za-z]{6,}(?![A-Za-z])"))   // "three" is no "there"
            {
                // the thing asked about stands nowhere, though another word of the question does ("how is starvation solved")
                if (!nothing && !StudySubject(question).Contains(m.Value, StringComparison.OrdinalIgnoreCase)) continue;
                var word = m.Value.ToLowerInvariant();
                if (known.Words.Contains(word) || stems.Contains(SearchTerms.Stem(word)) || known.Words.Any(k => k.StartsWith(word, StringComparison.Ordinal))) continue;   // "recover" where "recovery" stands
                if (known.Words.Where(k => k[0] == word[0] && OneLetterOff(word, k)).Select(SearchTerms.Stem).Distinct().ToList() is [var near]) tries.Add((m.Value, near, false));
                else if (known.Words.Where(k => k.Length >= 5 && Family(k) == Family(word)).MinBy(k => k.Length) is { } kin) tries.Add((m.Value, kin, true));
            }
        }

        foreach (var (from, to, same) in tries.Take(2))
            if (question.Replace(from, to, StringComparison.Ordinal) is var fixedQuestion && (char.IsAsciiLetter(to[0]) || await InMaterialsAsync(fixedQuestion.EndsWith('?') ? fixedQuestion : fixedQuestion + "?", ct).ConfigureAwait(false))) return (from, to, fixedQuestion, same);
        return null;
    }

    /// <summary>starvation, starve, starving: one word in its forms.</summary>
    internal static string Family(string word) => Regex.Replace(word, "(?:ations?|ating|ates?|ings?|ed|ers?|es|e|s)$", string.Empty) is { Length: >= 5 } root ? root : word;

    /// <summary>One letter put in, left out or changed, or two that changed places.</summary>
    internal static bool OneLetterOff(string a, string b)
    {
        if (a == b || Math.Abs(a.Length - b.Length) > 1) return false;
        var from = 0;
        while (from < Math.Min(a.Length, b.Length) && a[from] == b[from]) from++;
        var end = 0;
        while (end < Math.Min(a.Length, b.Length) - from && a[^(end + 1)] == b[^(end + 1)]) end++;
        var (x, y) = (a[from..^end], b[from..^end]);
        // "writing" is no "waiting": a vowel is not mistyped for a consonant
        if (x.Length == 1 && y.Length == 1) return "aeiouy".Contains(x[0]) == "aeiouy".Contains(y[0]);
        return x.Length <= 1 && y.Length <= 1 || x.Length == 2 && y.Length == 2 && x[0] == y[1] && x[1] == y[0];
    }

    /// <summary>What the model gets instead of the bare message, and which claim it is to hold against the material.</summary>
    private static string StudyWords(StudyNow now)
    {
        var asked = now.Whole || now.Question == now.Message ? now.Question + (now.Line is { } line ? PromptLanguage.L($"\n资料里有这一句：「{line}」照它回答。", $"\nThe material has this line: \"{line}\". Answer by it.") : string.Empty)
            : StudyTurn.AsksOfAnother(now.Message) ? PromptLanguage.L($"学生先问了：{now.Question}\n现在换了一个问：{now.Message}\n同样的问题，只回答现在说的这一个，不要再讲先问的那一个。",
                $"The student first asked: {now.Question}\nNow they ask the same about another thing: {now.Message}\nAnswer for that thing only, not for the first one.")
            : PromptLanguage.L($"学生先问了：{now.Question}\n现在接着说：{now.Message}\n还是回答先问的那件事，按现在说的来讲。",
            $"The student first asked: {now.Question}\nNow they say: {now.Message}\nAnswer the first question again, the way they now want it.");
        return now.Claim is not { } claim ? asked : asked + PromptLanguage.L($"\n学生以为：「{claim}」。这可能不对。先拿资料原话和它对照：一样就说「对」，不一样就先说「不对」，再说资料里是怎么写的。",
            $"\nThe student believes: \"{claim}\". This may be wrong. Hold it against the material's own words: if they agree, say \"Yes\"; if they differ, begin with \"No\" and say what the material says.");
    }

    /// <summary>「页表是干嘛的」 found the page on the TLB, "a cache of page table entries": the page that says what it is goes first.</summary>
    private IReadOnlyList<KnowledgeHit> WithDefinition(string question, IReadOnlyList<KnowledgeHit> used, SqliteKnowledgeBase kb)
    {
        if (used.Count == 0 || StudyTurn.AsksWhatIs(question) is not { } thing) return used;
        var names = StudyGlossary.SayingsOf(thing);
        bool Says(KnowledgeHit h) => Defines(h, names);
        if (used.Any(Says)) return used;
        var files = used.Select(h => h.DocumentId).Distinct().Take(3).ToList();
        return Knowledge.Documents().Where(d => files.Contains(d.Id)).SelectMany(d => PagesOf(d, kb)).FirstOrDefault(Says) is { } page ? [page, .. used.Where(u => u.DocumentId != page.DocumentId || u.Page != page.Page)] : used;
    }

    private static bool Defines(KnowledgeHit h, IReadOnlyList<string> names) => OriginalWords.Sentences(h.Text ?? h.Snippet).Any(s => names.Any(n => Regex.IsMatch(s, @"^(?:\d+[.、]\s*)?(?:The\s+|An?\s+)?" + Regex.Escape(n)
        + @"s?(?:（[^）]*）|\s*\([^)]*\))?\s*(?:是|指|：|:|把|用|(?:is|are|means|maps?|holds?|lists?)\b)", RegexOptions.IgnoreCase)));

    // what the program says to the model, read out by it
    private static readonly string[] ToolRefused = ["Answer the first question again, the way they now want it.", "还是回答先问的那件事，按现在说的来讲。",
        "这一轮带了资料、网页内容或学生的笔记，不会执行不经确认的操作。", "请直接回答问题，并告诉学生这一步没有做。",
        "Materials, web text or the student's notes are in this turn, so nothing is done without confirmation.", "Answer the question and say this was not done."];

    // the same with a few words changed: 「这一轮带了参考资料、学生笔记或问题内容，没有执行未经确认的操作」
    private static readonly Regex RefusedAloud = new(@"(?:这一轮|本轮|这次)[^。\n]{0,40}(?:不会|没有|不能|未)执行(?:任何)?(?:不经|未经|没有经过|需要)确认|\bnothing\s+(?:is|was)\s+done\s+without\s+(?:your\s+)?confirmation", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OnlyPromises = new(@"^(?:好的?[，,]\s*)?我(?:会|将|来)(?:在|先|为|给|帮|把|撰写|写).{0,50}$|^(?:ok(?:ay)?,?\s+)?i(?:\s+will|'ll)\s+(?:write|draft|prepare|create|put)\b.{0,50}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The heading over the passages, copied by the 1.5B in front of its answer.</summary>
    private static readonly Regex CopiedHeading = new(@"^\s*-+\s*(?:The\s+most\s+relevant\s+passages|和这个问题最相关的资料段落|学生资料里最相关的段落)[^\n]*?-{3}\s*|^\s*(?:The\s+most\s+relevant\s+passages?\s+from\s+the\s+student's\s+materials(?:\s+(?:explains?|says?|states?)\s+that\s|[^:]*?:)|和这个问题最相关的资料段落[^：:]*[：:])\s*(?:[-•]\s*)?(?:The\s+material\s+says\s+this\s+in\s+its\s+own\s+words:\s*)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string Bare(string s) => Regex.Replace(s, @"[\W_]+", string.Empty).ToLowerInvariant();

    private static readonly Regex CopiedBlock = new(@"^\s*\[\d\]\s+\S[^:\n]{0,80}?\.(?:pdf|pptx?|docx?|txt|md)\b[^:\n]{0,16}:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The built-in 1.5B said the question back ("那B+树呢"), or copied the passage with its number: the program gives the page instead.</summary>
    private ChatReply WithoutEcho(string message, ChatReply reply, Trace trace)
    {
        if (reply.ByProgram || trace.Failed || trace.Staged.Count > 0) return reply;
        if (message.Trim() is { Length: > 2 } echoed && reply.Answer.TrimStart() is var start && start.StartsWith(echoed, StringComparison.OrdinalIgnoreCase) && start.Length > echoed.Length + 12)
            reply = reply with { Answer = start[echoed.Length..].TrimStart('?', '？', '。', '，', ',', ':', '：', ' ', '\n', '\r') };
        if (PromptEcho.WithoutKeepToIt(PromptEcho.WithoutCallBelow(reply.Answer)) is var above && above.Length < reply.Answer.Length) reply = reply with { Answer = above };
        // the refusal of a tool call is written for the model, and the 3B read it out
        foreach (var inner in ToolRefused)
            if (reply.Answer.Contains(inner, StringComparison.Ordinal)) reply = reply with { Answer = reply.Answer.Replace(inner, string.Empty, StringComparison.Ordinal).Trim() };
        if (RefusedAloud.IsMatch(reply.Answer)) reply = reply with { Answer = Regex.Replace(string.Concat(Regex.Split(reply.Answer, @"(?<=[。！？!?\n]|\.\s)").Where(s => !RefusedAloud.IsMatch(s))), @"^\s*请直接回答问题[^。\n]*。?\s*", string.Empty).Trim() };
        if (trace.Passages.Count > 0 && reply.Answer.Length < 60 && OnlyPromises.IsMatch(reply.Answer.Trim())) reply = reply with { Answer = string.Empty };
        if (NowAsked(message) is not null) reply = reply with { Answer = StudyTurn.Shortened(message, reply.Answer) };
        if (trace.Passages.Count > 0 && !CopiedBlock.IsMatch(reply.Answer)) reply = reply with { Answer = Regex.Replace(reply.Answer, @"^\s*\[\d\]\s+(?=\S)", string.Empty) };
        if (CopiedHeading.IsMatch(reply.Answer)) reply = reply with { Answer = CopiedHeading.Replace(reply.Answer, string.Empty) };
        // "Lecture 6 discusses the following points:" and no points
        if (trace.Passages.Count > 0 && reply.Answer.Trim() is { Length: < 200 } open && (open.EndsWith(':') || open.EndsWith('：')|| open.EndsWith(":**", StringComparison.Ordinal))) reply = reply with { Answer = string.Empty };
        // "p.2: 2. p.3: 3. p.4: 4.": page numbers and nothing on them
        if (trace.Passages.Count > 0 && reply.Answer.Length is > 0 and < 80 && Regex.IsMatch(reply.Answer, @"^(?:\W*(?:p\.?\s*\d+|第\s*\d+\s*页|\d+)\W*)+$", RegexOptions.IgnoreCase)) reply = reply with { Answer = string.Empty };
        // the passages copied out one after another are no answer
        if (CopiedBlock.IsMatch(reply.Answer) && Regex.IsMatch(reply.Answer, @"\[2\]\s+\S[^:\n]{0,80}?\.(?:pdf|pptx?|docx?|txt|md)\b", RegexOptions.IgnoreCase)) reply = reply with { Answer = string.Empty };
        if (CopiedBlock.IsMatch(reply.Answer)) reply = reply with { Answer = CopiedBlock.Replace(reply.Answer, string.Empty) };
        if (trace.Passages.Count > 0 && StudyTurn.Contradicted(reply.Answer, trace.Passages) is { } against)
            reply = reply with { Answer = PromptLanguage.A($"先看资料原话：「{against.Sentence}」（{At(against.Hit)}）下面有一句和它相反，以原话为准。", $"First the material's own words: \"{against.Sentence}\" ({At(against.Hit)}). One sentence below says the opposite; go by the material.",
                $"Mula-mula, ayat asal dalam bahan: \"{against.Sentence}\" ({At(against.Hit)}). Satu ayat di bawah bercanggah dengannya; rujuk bahan.") + "\n\n" + reply.Answer };
        // 「那短作业优先呢」: the 1.5B gave it the drawback of the one before, by name
        if (trace.Passages.Count > 0 && (NowAsked(message)?.Question ?? message) is { Length: < 80 } meant && StudyTurn.Pair(meant) is null && !StudyTurn.Compares(meant) && KnowledgeStore is { } store && StudySubject(meant) is { Length: > 1 } its
            && OtherThing.Find(its, meant, reply.Answer, Knowledge.Documents().Where(d => trace.Passages.Any(p => p.DocumentId == d.Id)).Take(3).SelectMany(d => PagesOf(d, store)).ToList()) is { } mixed)
        {
            Log?.Invoke($"the answer gives \"{its}\" what the page says of \"{mixed.Of}\"; the program quotes the page");
            return reply with { Answer = PromptLanguage.A($"资料里说的是：「{mixed.Quote}」（{At(mixed.Hit)}）\n「{mixed.Name}」在资料里说的是{mixed.Of}。", $"The material says: \"{mixed.Quote}\" ({At(mixed.Hit)})\nThe material uses \"{mixed.Name}\" for {mixed.Of}.",
                $"Bahan menyatakan: \"{mixed.Quote}\" ({At(mixed.Hit)})\nDalam bahan, \"{mixed.Name}\" merujuk kepada {mixed.Of}."), ByProgram = true, ServedBy = null };
        }

        if (trace.Passages.Count == 0 || Bare(reply.Answer) is var said && said.Length > 0 && said != Bare(message) && said != Bare(NowAsked(message)?.Question ?? message)) return reply;
        Log?.Invoke("the answer was the question again; the program quotes the page");
        var hit = trace.Passages[0];
        return reply with { Answer = PromptLanguage.A("模型没有答上来。资料里最相关的一段是：", "The model gave no answer. The passage nearest to your question says:", "Model tidak memberikan jawapan. Petikan yang paling dekat dengan soalan anda:") + "\n" + SensitiveContentChecker.ClipSafely(hit.Text ?? hit.Snippet, 400), ByProgram = true, ServedBy = null };
    }
}
