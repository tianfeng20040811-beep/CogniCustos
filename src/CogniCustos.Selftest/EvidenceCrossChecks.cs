using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Sample;

namespace CogniCustos.Selftest;

/// <summary>Design 43: a point in another language than the page, and the sentence of the page it may be from.</summary>
internal static partial class Program
{
    private static string S(int number) => EvidenceCrossPages.E.Sentences[number - 1];

    /// <summary>One point against a page, the first look-up empty, then this answer to the question by number.</summary>
    private static async Task<EvidencePoint> Weighed(EvidenceCrossPages.Page page, string point, string answer)
    {
        var model = new PickModel([EmptyFirst(1), answer]);
        var run = await new DocLecture(new ModelRouter()).EvidenceAsync(2, [point], page.Text, "", model, TimeSpan.FromSeconds(15));
        return run.Points[0];
    }

    private static async Task EvidenceCrossChecks()
    {
        var lecture = new DocLecture(new ModelRouter());
        var limit = TimeSpan.FromSeconds(15);
        var e = EvidenceCrossPages.E;
        var z = EvidenceCrossPages.Z;
        const string mixed = "交付之后再用 UML 改需求错误，代价最多是 100 倍。"; // 100 and 需求 are in sentence 11, UML in none

        await Check("evidence across languages: numbers go by value, so 40%, 40 percent and 百分之 40 agree, and a thousands comma does not count (design 43, R1)", () =>
        {
            const string rate = "The response rate is often below 40 percent.";
            var ok = EvidenceAnchors.Holds("回收率常常不到 40%。", rate) && EvidenceAnchors.Holds("回收率常常不到百分之 40。", rate)
                     && EvidenceAnchors.Holds("回收率常常不到 40％。", rate) && !EvidenceAnchors.Holds("回收率常常不到 14%。", rate)
                     && !EvidenceAnchors.Holds("回收率在 40% 到 75% 之间。", rate) // one number agrees, the other is not on the page (R4)
                     && EvidenceAnchors.Holds("样本有 12000 人。", "The sample had 12,000 people.")
                     && EvidenceAnchors.Holds("样本有 1.2 万人。", "The sample had 12,000 people.")
                     && !EvidenceAnchors.Holds("样本有 12 人。", "The sample had 12,000 people.")
                     && EvidenceAnchors.Of("第 1 步和第 2 步").Numbers.Count == 0;
            return Task.FromResult(ok);
        });

        await Check("evidence across languages: a number said twice is one anchor, so it alone names no sentence (design 43, R5)", () =>
        {
            const string point = "40 就是 40，不是别的。";
            var ok = EvidenceAnchors.Of(point).Numbers.Count == 1 && EvidenceAnchors.Best(point, e.Sentences) is null
                     && EvidenceAnchors.Best("一个用例（quiz），quiz 就是小测（quiz）。", ["The quiz is on Friday.", "Bring a pen."]) is null;
            return Task.FromResult(ok);
        });

        await Check("evidence across languages: a word the point keeps in English must be in the sentence: UML is not (design 43, R2 and R4)", () =>
        {
            var ok = !EvidenceAnchors.Holds("用例图要用 UML 工具来画。", S(7)) && EvidenceAnchors.Holds("每个 use case 都要有主流程。", S(8))
                     && EvidenceAnchors.Holds("要写清楚 API。", "All APIs are documented.") && EvidenceAnchors.Holds("它写作 nonfunctional。", S(9))
                     && EvidenceAnchors.Holds("它写作 colour。", "The color is set once.") && !EvidenceAnchors.Holds("观察法是看用户平时怎么干活。", S(5))
                     && EvidenceAnchors.Of("它和 the 以及 of 没有关系，A 也不算。").Words.Count == 0;
            return Task.FromResult(ok);
        });

        await Check("evidence across languages: the study glossary's word in the sentence is an anchor; missing takes nothing away (design 43, R3)", () =>
        {
            var ok = EvidenceAnchors.Count("需求获取就是弄清楚各方到底要系统做什么。", S(1)) == 1 && EvidenceAnchors.Holds("需求获取就是弄清楚各方到底要系统做什么。", S(1))
                     && EvidenceAnchors.Count("需求获取就是弄清楚各方到底要系统做什么。", S(12)) == 0
                     && EvidenceAnchors.Holds("需求获取里回收率不到 40%。", S(4));
            return Task.FromResult(ok);
        });

        await Check("evidence across languages: the program names a sentence with two anchors or more and no other level with it (design 43, R5)", () =>
        {
            var ok = EvidenceAnchors.Best("交付之后再改需求错误，代价最多是评审时改的 100 倍。", e.Sentences) == S(11)
                     && EvidenceAnchors.Best("每个 use case 都要有主流程。", e.Sentences) is null // sentences 7 and 8 both have use and case
                     && EvidenceAnchors.Best("问卷的回收率常常不到 40%。", e.Sentences) is null   // one anchor only
                     && EvidenceAnchors.Best("观察法是看用户平时怎么干活。", e.Sentences) is null && EvidenceAnchors.Best("", e.Sentences) is null;
            return Task.FromResult(ok);
        });

        // R9, one row of the table each
        await Check("evidence across languages, R9 row 1: chosen and everything the program can compare agrees: the source, counted", async () =>
        {
            var p = await Weighed(e, "问卷能用很低的成本问到很多人，但回收率常常不到 40%。", "4");
            return p.State == EvidenceState.Found && p.Quote == S(4);
        });

        await Check("evidence across languages, R9 row 2: chosen, not everything agrees, no other candidate or the same one: possible, that sentence", async () =>
        {
            var none = await Weighed(e, "访谈最好控制在 30 分钟以内。", "2");
            var same = await Weighed(e, mixed, "11");
            return none.State == EvidenceState.Possible && none.Quote == S(2) && same.State == EvidenceState.Possible && same.Quote == S(11);
        });

        await Check("evidence across languages, R9 row 3: chosen with nothing in common, and another sentence the program names: possible, the program's", async () =>
        {
            var p = await Weighed(e, mixed, "12");
            return p.State == EvidenceState.Possible && p.Quote == S(11);
        });

        await Check("evidence across languages, R9 row 4: chosen with something in common though not all: possible, the chosen one", async () =>
        {
            var p = await Weighed(e, mixed, "1");
            return p.State == EvidenceState.Possible && p.Quote == S(1);
        });

        await Check("evidence across languages, R9 row 5: on a Chinese page a chosen sentence is only possible, whatever agrees", async () =>
        {
            var agrees = EvidenceAnchors.Holds("The primary key.", z.Sentences[5]);
            var p = await Weighed(z, "The primary key.", "6");
            var other = await Weighed(z, "A primary key must be unique and cannot be null.", "1");
            return agrees && p.State == EvidenceState.Possible && p.Quote == z.Sentences[5] && other.State == EvidenceState.Possible && other.Quote == z.Sentences[0];
        });

        await Check("evidence across languages, R9 row 6: none named, a small model, or no time left: possible, the sentence the program names", async () =>
        {
            const string point = "交付之后再改需求错误，代价最多是评审时改的 100 倍。";
            var refused = await Weighed(e, point, "无");
            var small = new PickModel(["{}"]) { Id = "builtin:qwen2.5-1.5b-instruct-q4_k_m" };
            var alone = await lecture.EvidenceAsync(2, [point], e.Text, "", small, limit);
            var late = await lecture.EvidenceAsync(2, [point], e.Text, "", new SlowEvidenceModel(), TimeSpan.FromMilliseconds(300));
            return refused.State == EvidenceState.Possible && refused.Quote == S(11)
                   && small.Calls == 0 && alone.Points[0].State == EvidenceState.Possible && alone.Points[0].Quote == S(11) && alone.Outcome == EvidenceOutcome.Checked
                   && late.TimedOut && late.Points[0].State == EvidenceState.Possible && late.Points[0].Quote == S(11) && late.Outcome == EvidenceOutcome.NotChecked;
        });

        await Check("evidence across languages, R9 row 7: none named and nothing the program can name: not found, as before", async () =>
        {
            var p = await Weighed(e, "敏捷开发不需要写需求文档。", "无");
            var small = new PickModel(["{}"]) { Id = "ollama:qwen2.5:1.5b" };
            var alone = await lecture.EvidenceAsync(2, ["观察法是看用户平时怎么干活。"], e.Text, "", small, limit);
            return p.State == EvidenceState.NotFound && p.Quote.Length == 0 && alone.Points[0].State == EvidenceState.NotFound && alone.Points[0].Quote.Length == 0;
        });

        await Check("evidence across languages: a sentence copied in the first look-up is weighed the same way, and shown whole (design 43, R7)", async () =>
        {
            const string half = "the response rate is often below 40 percent";
            string First(string quote) => "{\"evidence\":[{\"i\":1,\"quote\":\"" + quote + "\"}]}";
            async Task<EvidencePoint> Run(string point) => (await lecture.EvidenceAsync(2, [point], e.Text, "", new PickModel([First(half), "无"]), limit)).Points[0];
            var agrees = await Run("问卷的回收率常常不到 40%。");
            var opposite = await Run("问卷的回收率一般高于 60%。");
            return agrees.State == EvidenceState.Found && agrees.Quote == S(4) && opposite.State == EvidenceState.Possible && opposite.Quote == S(4);
        });

        await Check("evidence across languages: those in the page's language are asked first, then all six of the others, with their own question (design 43, R8)", async () =>
        {
            async Task<List<string>> Later(int chinese, int english)
            {
                var points = Enumerable.Range(1, chinese).Select(i => $"第 {i} 条讲的是别的事情，页上没有。")
                    .Concat(Enumerable.Range(1, english).Select(i => $"Point {i} is about something else.")).ToList();
                var model = new PickModel([EmptyFirst(points.Count), "无"]);
                await lecture.EvidenceAsync(2, points, e.Text, "", model, limit);
                return model.Users.Skip(1).ToList();
            }

            var cross = PromptCatalog.Segment(PromptKeys.LectureEvidencePick, "question-cross-en").Trim();
            var plain = PromptCatalog.Segment(PromptKeys.LectureEvidencePick, "question-en").Trim();
            var both = await Later(3, 3);
            var six = await Later(6, 0);
            return cross.Length > 0 && cross != plain && both.Count == 6 && six.Count == 6
                   && both.Take(3).All(u => u.Contains("is about something else", StringComparison.Ordinal) && u.Contains(plain, StringComparison.Ordinal))
                   && both.Skip(3).Concat(six).All(u => u.Contains("讲的是别的事情", StringComparison.Ordinal) && u.Contains(cross, StringComparison.Ordinal));
        });

        await Check("evidence: a point in the page's language is judged as before: the chosen sentence is the source, a refusal leaves it empty (design 43, R6)", async () =>
        {
            var chosen = await Weighed(e, "Surveys get answers from fewer than 60 percent of people.", "4");
            var refused = await Weighed(e, "Changing requirements late costs 100 times more after delivery.", "无");
            return chosen.State == EvidenceState.Found && chosen.Quote == S(4) && refused.State == EvidenceState.NotFound && refused.Quote.Length == 0;
        });

        await Check("evidence: on a page in two languages the sentence in the point's own language is judged as before (design 43, R6)", async () =>
        {
            var page = new EvidenceCrossPages.Page("two", [.. e.Sentences, "访谈时间应控制在半小时左右，太长受访者会累。"], []);
            var p = await Weighed(page, "访谈最好控制在 30 分钟以内。", "13");
            return !EvidencePick.IsChinese(page.Text) && p.State == EvidenceState.Found && p.Quote == page.Sentences[12];
        });

        await Check("evidence: a sentence of 120 characters keeps its semicolon, one of 260 is cut there; 60 characters is the Chinese line (design 43, R17)", () =>
        {
            string English(int length) => "A stack takes the newest item first; a queue takes the oldest item first" + string.Concat(Enumerable.Repeat(" of all", 60))[..(length - 73)] + ".";
            var shortOne = English(120);
            var longOne = English(260);
            const string chinese = "栈先取最新放进去的那一项；队列先取最早放进去的那一项。";
            var longChinese = "栈先取最新放进去的那一项，" + string.Concat(Enumerable.Repeat("也就是说", 10)) + "；队列先取最早放进去的那一项。";
            var ok = shortOne.Length == 120 && longOne.Length == 260 && EvidencePick.Sentences(shortOne).SequenceEqual([shortOne])
                     && EvidencePick.Sentences(longOne) is { Count: 2 } two && two[0] == "A stack takes the newest item first;"
                     && EvidencePick.Sentences(chinese).SequenceEqual([chinese]) && longChinese.Length > 60 && EvidencePick.Sentences(longChinese).Count == 2
                     && EvidencePick.Sentences(e.Text).SequenceEqual(e.Sentences) && EvidencePick.Sentences(z.Text).SequenceEqual(z.Sentences);
            return Task.FromResult(ok);
        });

        await Check("evidence across languages: a possible sentence shown for the third time is a repeat, but never takes a source out of the count (design 43, R10)", () =>
        {
            EvidencePoint P(int i, EvidenceState state, string quote) => new(i, "p" + i, state, quote);
            string States(params EvidencePoint[] points) => string.Join(",", ReaderEvidence.MarkRepeats(points).Select(p => p.State));
            var ok = States(P(1, EvidenceState.Possible, S(4)), P(2, EvidenceState.Possible, S(4)), P(3, EvidenceState.Possible, S(4)), P(4, EvidenceState.Found, S(4))) == "Possible,Possible,Repeated,Found"
                     && States(P(1, EvidenceState.Found, S(4)), P(2, EvidenceState.Found, S(4)), P(3, EvidenceState.Possible, S(4)), P(4, EvidenceState.Found, S(4))) == "Found,Found,Repeated,Repeated"
                     && States(P(1, EvidenceState.NotFound, ""), P(2, EvidenceState.NotFound, ""), P(3, EvidenceState.NotFound, "")) == "NotFound,NotFound,NotFound";
            return Task.FromResult(ok);
        });

        await Check("evidence across languages: the program alone, on the three made-up pages: two thirds of what it shows is right, none called a source (design 43, 7.5)", async () =>
        {
            var small = new PickModel(["{}"]) { Id = "builtin:qwen2.5-1.5b-instruct-q4_k_m" };
            var sum = new EvidenceCrossPages.Score(0, 0, 0, 0);
            foreach (var page in new[] { e, EvidenceCrossPages.F, z })
                foreach (var batch in EvidenceCrossPages.Batches(page))
                    sum = EvidenceCrossPages.Sum(sum, EvidenceCrossPages.Of(page, batch,
                        (await lecture.EvidenceAsync(2, batch.Select(p => p.Text).ToList(), page.Text, "", small, limit)).Points));
            return small.Calls == 0 && sum.Shown > 0 && EvidenceCrossPages.Passes(e, sum, asked: false);
        });

        await Check("evidence across languages: a 3B is asked on an English page and not on a Chinese one, a 7B on both, the built-in one on neither (ruling of 12-24)", async () =>
        {
            async Task<(int Calls, EvidenceState State)> Asked(string id, EvidenceCrossPages.Page page, string point)
            {
                var model = new PickModel(["{}", "3"]) { Id = id };
                var run = await new DocLecture(new ModelRouter()).EvidenceAsync(2, [point], page.Text, "", model, limit);
                return (model.Calls, run.Points[0].State);
            }

            const string zh = "人们说的往往是工作应该怎么做，不是实际怎么做。", en = "Denormalization is required in every database.";
            var (three, seven, built) = ("ollama:qwen2.5:3b", "ollama:qwen2.5:7b", "builtin:qwen2.5-1.5b-instruct-q4_k_m");
            var got = new[] { await Asked(three, e, zh), await Asked(three, z, en), await Asked(seven, e, zh), await Asked(seven, z, en), await Asked(built, e, zh), await Asked(built, z, en) };
            var own = await Asked(three, z, "索引能让所有操作都变快。"); // in the page's own language: asked as before
            Console.WriteLine("      " + string.Join(" | ", got.Select(g => $"{g.Calls} {g.State}")) + $"; own language {own.Calls}");
            return got[0].Calls > 0 && got[1] == (0, EvidenceState.NotFound) && got[2].Calls > 0 && got[3].Calls > 0 && got[4].Calls == 0 && got[5].Calls == 0
                   && own.Calls > 0 && EvidencePick.AsksAcross("cloud:some-model", true);
        });

        await Check("a map's short term on the page: the English in brackets, word by word in order and side by side, endings and spelling aside (design 43, R13)", () =>
        {
            const string page = "Every table has a primary key.\nNon-functional requirements are tested too. The key is primary.\nThe colour model is fixed, and the foreign\nkeys follow.";
            bool Is(string node, bool check, string? here) => EvidenceAnchors.Term(node, page) == new TermOnPage(check, here);
            var ok = Is("主键（primary key）", true, "primary key") && Is("主键(Primary Keys)", true, "primary key") && Is("外键（foreign key）", true, "foreign keys")
                     && Is("候选键（candidate key）", true, null) && Is("（key primary）", true, null) && Is("nonfunctional", true, "Non-functional")
                     && Is("color model", true, "colour model") && Is("key table", true, null) && Is("主键", true, "primary key") && Is("候选键", false, null) && Is("", false, null)
                     && EvidenceAnchors.Term("主键（primary key）", "") == new TermOnPage(false, null);
            return Task.FromResult(ok);
        });

        await Check("a map's short term on the page: Chinese on a Chinese page by its characters, the other language through the glossary (design 43, R13)", () =>
        {
            var ok = EvidenceAnchors.Term("第二范式", z.Text) == new TermOnPage(true, "第二范式") && EvidenceAnchors.Term("第四范式", z.Text) == new TermOnPage(true, null)
                     && EvidenceAnchors.Term("需求获取", e.Text) is { Checked: true, Here: "Requirements elicitation" }
                     && EvidenceAnchors.Term("需求获取", "Prototypes help users.") == new TermOnPage(true, null)
                     && EvidenceAnchors.Term("观察法", e.Text) == new TermOnPage(false, null);
            return Task.FromResult(ok);
        });
    }

    /// <summary>A model that takes far longer than the look-up has.</summary>
    private sealed class SlowEvidenceModel : IModelProvider
    {
        public string Id => "ollama:qwen2.5:7b";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);
            return "{}";
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }
}
