using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>12-24, the sixth set of conversations: answers the program reads out of a plan or a lecture by itself, after what <see cref="StudyTurnAsync"/> has settled of the question.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The answer the plan or a page gives; null when none of these is asked, or nothing is written.</summary>
    private ChatReply? ReadOut(string message, string spoken, string question, StudyThread? thread, IReadOnlyList<KnowledgeDocument> files, IReadOnlyList<KnowledgeDocument> documents, IReadOnlyList<KnowledgeHit> lectured, SqliteKnowledgeBase kb)
    {
        // 「这个词英文是啥」
        if (StudyTurn.OtherName(message) is { } named && new[] { named.Length > 1 ? StudyTurn.Tidy(named) : thread?.Subject, named.Length > 1 || thread is null ? null : StudyTurn.TermIn(thread.Question, lectured, string.Empty) }.FirstOrDefault(t => t is { Length: > 1 } && StudyGlossary.NamesOf(t) is not null) is { } term)
        {
            var names = StudyGlossary.NamesOf(term)!.Value;
            if (thread is not null) Keep(thread.Question, thread.Documents.Select(d => (long?)d), thread.About);
            var (from, to) = term.Any(SearchTerms.IsCjk) ? (term, names.English) : (term, names.Chinese);
            return Read(PromptLanguage.A($"「{from}」的{(term.Any(SearchTerms.IsCjk) ? "英文" : "中文")}是 {to}。", $"\"{from}\" is {(term.Any(SearchTerms.IsCjk) ? "" : "\"")}{to}{(term.Any(SearchTerms.IsCjk) ? " in English" : "\" in Chinese")}.", $"\"{from}\" ialah {to}."), []);
        }

        var plans = Plans(files, kb);
        if (thread is not null && StudyTurn.AsksMineThatWeek(message) && WeekAsked.WeekOf(thread.Question) is not null | PlanClause.In(thread.Question).Clauses.Any(c => c.Kind == PlanClause.Want.Week) | StudyTurn.WeeksAsked(thread.Question) is not null)
        {
            Keep(thread.Question, thread.Documents.Select(d => (long?)d), thread.About);
            return Read(PromptLanguage.A("课程计划只写了第几周，没有写日期，所以我对不上你日历里的哪几天。告诉我那一周从哪天开始，我就能查。", "The course plan gives the number of the week and no date, so I can't tell which days of your calendar that is. Tell me the day that week starts and I can look.",
                "Pelan kursus hanya memberikan nombor minggu, tanpa tarikh, jadi saya tidak dapat menentukan harinya dalam kalendar anda. Beritahu saya tarikh minggu itu bermula, dan saya akan menyemaknya."), []);
        }

        if ((StudyTurn.WeeksAsked(spoken) ?? StudyTurn.WeeksAsked(question)) is { } weeks && plans.Select(p => (p.Pages, Fact: WeekFact(new PlanClause(PlanClause.Want.Week, weeks.Thing), p.Document, p.Pages, documents, kb))).Where(p => p.Fact is not null).ToList() is [var its] && int.TryParse(its.Fact!.Value, out var week))
        {
            var (lines, hits, at) = (new List<string>(), new List<KnowledgeHit> { its.Fact.Hit }, week);
            foreach (var (step, next, to) in weeks.Asked)
            {
                if (to is not null)
                {
                    if (FactOf(new PlanClause(PlanClause.Want.Week, to), its.Pages, string.Empty) is not { } goal || !int.TryParse(goal.Value, out var there)) return null;
                    lines.Add(PromptLanguage.A($"从第 {week} 周到「{goal.Line.Trim()}」是 {Math.Abs(there - week)} 周。", $"From week {week} to \"{goal.Line.Trim()}\" it is {Math.Abs(there - week)} weeks.", $"Dari minggu {week} hingga \"{goal.Line.Trim()}\": {Math.Abs(there - week)} minggu."));
                    hits.Add(goal.Hit);
                    continue;
                }

                at = next ? Enumerable.Range(1, 20).Select(i => week + Math.Sign(step) * i).FirstOrDefault(w => w > 0 && WeekAsked.In(w, its.Pages).Count > 0) : at + step;
                if (at <= 0) return null;
                var rows = WeekAsked.In(at, its.Pages);
                lines.Add(rows.Count > 0 ? WeekAsked.Contents(at, rows) : PromptLanguage.A($"第 {at} 周，课程计划里没有写。", $"The course plan has nothing for week {at}.", $"Tiada apa-apa untuk minggu {at} dalam pelan kursus."));
                hits.AddRange(rows.Select(r => r.Hit));
            }

            Keep(question, hits.Select(h => h.DocumentId));
            return Read(string.Join('\n', lines), hits);
        }

        // "which of my courses drops late work sooner": the 3B told of one
        if (StudyTurn.AsksWhichLate(question) && Rows(Plans(documents, kb), (h, _) => OriginalWords.Sentences(h.Text ?? h.Snippet).Where(s => StudyTurn.LateRuleIn(s, string.Empty) is not null)) is { Count: > 1 } late)
        {
            var most = late.Select(r => (r.Code, StudyTurn.LateRuleIn(r.Line, string.Empty)!.Value.Most)).Where(r => r.Most is not null).OrderBy(r => r.Most).ToList();
            var head = most.Count == 2 && most[0].Most != most[1].Most ? PromptLanguage.A($"{most[0].Code} 更早就不收了：最多晚 {most[0].Most} 天，{most[1].Code} 是 {most[1].Most} 天。", $"{most[0].Code} stops taking late work sooner: after {most[0].Most} days, and {most[1].Code} after {most[1].Most}. ", $"{most[0].Code} berhenti menerima tugasan lewat lebih awal: selepas {most[0].Most} hari, manakala {most[1].Code} selepas {most[1].Most} hari. ") : string.Empty;
            Keep(question, late.Select(r => r.Hit.DocumentId));
            return Listed(head, late);
        }

        if (StudyTurn.AsksExamsBeside(question) && Rows(Plans(documents, kb), (h, p) => (FactOf(new PlanClause(PlanClause.Want.Share, "期末"), [h], string.Empty) ?? FactOf(new PlanClause(PlanClause.Want.Share, "final"), [h], string.Empty)) is { } share
                ? OriginalWords.Sentences(h.Text ?? h.Snippet).Where(s => ExamRule.IsMatch(s)).Prepend(share.Line) : []) is { Count: > 2 } exams && exams.Select(e => e.Code).Distinct().Count() > 1)
        {
            Keep(question, exams.Select(r => r.Hit.DocumentId));
            return Listed(string.Empty, exams);
        }

        // 「第三部分讲什么」 of the lecture talked of
        if (thread is not null && StudyTurn.PartAsked(message) is > 0 and var part && (FileAsked.Of(thread.Question, documents)?.Document ?? (thread.Documents.Count == 1 ? documents.FirstOrDefault(d => d.Id == thread.Documents[0]) : null)) is { } lecture
            && StudyTurn.Section(part, PagesOf(lecture, kb)) is { } section)
        {
            Keep(thread.Question, [lecture.Id], section.Text.Split('\n')[0]);
            return Read(PromptLanguage.A($"{At(section.Hit)}，第 {part} 部分写的是：", $"{At(section.Hit)}, part {part} says:", $"{At(section.Hit)}, bahagian {part} menyatakan:") + "\n" + section.Text, [section.Hit]);
        }

        // "lecture 9 of operating systems": the 3B took week 9 of the plan for it
        if (StudyTurn.LectureNumber(question) is > 0 and var number && StudyTurn.AsksLecture(question) && FileAsked.Of(question, files) is null && files.Where(d => plans.All(p => p.Document.Id != d.Id)).Select(d => (d.Name, At: StudyTurn.LectureNumber(d.Name))).Where(d => d.At > 0).ToList() is { Count: > 0 } there2 && there2.All(d => d.At != number))
        {
            Keep(question, []);
            return Read(PromptLanguage.A($"导入的资料里没有第 {number} 讲。现在有：", $"Lecture {number} is not in your materials. These are:", $"Kuliah {number} tiada dalam bahan anda. Yang ada:") + string.Concat(there2.OrderBy(d => d.At).Take(8).Select(d => "\n- " + d.Name)), []);
        }

        return null;

        ChatReply Read(string text, IReadOnlyList<KnowledgeHit> from) => ChatReply.Of(text) with { ByProgram = true, Sources = from.Count == 0 ? [] : SourcesOf(from.Distinct().ToList()) };
        ChatReply Listed(string head, IReadOnlyList<(string Code, string Line, KnowledgeHit Hit)> rows) =>
            Read(head + PromptLanguage.A("资料里写的是：", "The materials say:", "Bahan anda menyatakan:") + string.Concat(rows.Take(8).Select(r => $"\n- {(r.Code.Length > 0 ? r.Code + PromptLanguage.A("：", ": ") : string.Empty)}{r.Line}")), rows.Select(r => r.Hit).ToList());
        static List<(string Code, string Line, KnowledgeHit Hit)> Rows(IReadOnlyList<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)> from, Func<KnowledgeHit, KnowledgeDocument, IEnumerable<string>> read) =>
            from.SelectMany(p => p.Pages.SelectMany(h => read(h, p.Document).Select(l => (CodeOf(p.Document.Name), l.Trim(), h)))).Distinct().ToList();
    }

    /// <summary>「实验报告晚交五天还收不收，数据库作业呢」: each thing with the rule of its own course. Null when it is not two things.</summary>
    private ChatReply? LateEach(string question, IReadOnlyList<KnowledgeDocument> documents, SqliteKnowledgeBase kb)
    {
        if (StudyTurn.LateDays(question) is not { } late || PlanClause.Pieces(question) is not { Count: 2 } pieces || pieces.Any(p => !LateThing.IsMatch(p) && StudyTurn.Course(StudyTurn.WithoutThen(p)) is null)) return null;
        var (lines, hits, first) = (new List<string>(), new List<KnowledgeHit>(), string.Empty);
        foreach (var piece in pieces)
        {
            var thing = LateThing.Match(piece) is { Success: true } m ? m.Value : first;
            first = thing;
            var plans = Plans(OfCourseAsked(piece, documents, kb), kb);
            var rules = plans.SelectMany(p => p.Pages.Select(h => (Hit: h, Rule: StudyTurn.LateRuleIn(h.Text ?? h.Snippet, thing)))).Where(r => r.Rule is not null).ToList();
            if (rules is not [var one]) return null;
            var (per, _, most, line) = one.Rule!.Value;
            if (most is < 0 && late.Days > -most) return null;
            var sum = most is > 0 && late.Days > most ? PromptLanguage.A($"晚 {late.Days} 天不收，最多晚 {most} 天", $"{late.Days} days late is too late, the limit is {most} days", $"lewat {late.Days} hari tidak diterima, hadnya {most} hari") : PromptLanguage.A($"晚 {late.Days} 天扣 {per * late.Days} 分", $"{late.Days} days late costs {per * late.Days} marks", $"lewat {late.Days} hari: ditolak {per * late.Days} markah");
            lines.Add($"\n- {CodeOf(one.Hit.Source)} {thing}{PromptLanguage.A("：", ": ", ": ")}{sum}{PromptLanguage.A($"。资料里写的是「{line}」。", $". The material says: \"{line}\".", $". Bahan menyatakan: \"{line}\".")}");
            hits.Add(one.Hit);
        }

        Keep(question, hits.Select(h => h.DocumentId));
        return ChatReply.Of(PromptLanguage.A("两样分开看：", "Each by its own rule:", "Setiap satu mengikut peraturannya sendiri:") + string.Concat(lines)) with { ByProgram = true, Sources = SourcesOf(hits.Distinct().ToList()) };
    }
}
