using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 33, 7.1 items 2 and 3: the answer-approach action (N2) in Core, with a made-up model.</summary>
internal static partial class Program
{
    private static async Task FlowChecks()
    {
        var languageBefore = PromptLanguage.Code;
        PromptLanguage.Set("zh");
        try
        {
            await FlowChecksCoreAsync();
        }
        finally
        {
            PromptLanguage.Set(languageBefore);
        }
    }

    private static async Task FlowChecksCoreAsync()
    {
        const string Question = "Q1. A stack holds 3 items. Two pops and one push follow. How many items remain? Explain each step. (4 marks)";

        static DocActionRequest Flow(string region, string? custom = null, string page = "") =>
            new("ABC123_Q.pdf", 1, page, region, ReaderActionCatalog.Approach, custom, ReaderActionCatalog.FormFlow,
                new ReadingPrefs("auto", "standard", true));

        static (DocLecture Lecture, NodeModel Model, List<string> Systems) With(string reply)
        {
            var model = new NodeModel(reply);
            var router = new ModelRouter();
            router.Add(model);
            var lecture = new DocLecture(router);
            var systems = new List<string>();
            lecture.PromptTrace = (system, _) => systems.Add(system);
            return (lecture, model, systems);
        }

        await Check("flow: a list with only the six old built-ins gets approach; twelve old actions all stay (design 33, R50/R51)", () =>
        {
            var six = ReaderActionCatalog.BuiltIns.Where(b => b.Id != ReaderActionCatalog.Approach)
                .Select(b => new ReaderActionEntry { Id = b.Id }).ToList();
            var fromSix = ReaderActionRules.Normalize(six);
            var twelve = six.Concat(Enumerable.Range(0, 6).Select(i => new ReaderActionEntry { Id = $"c-2000000{i:x}", Name = $"Mine {i}", Instruction = "do it" })).ToList();
            var fromTwelve = ReaderActionRules.Normalize(twelve);
            var flowCustom = ReaderActionRules.Normalize([new ReaderActionEntry { Id = "c-3000000a", Name = "x", Instruction = "y", Form = "flow" }]);
            Console.WriteLine($"      {string.Join(",", fromSix.Select(e => e.Id))}; twelve -> {fromTwelve.Count}");
            return Task.FromResult(fromSix.Count == 7 && fromSix[^1].Id == ReaderActionCatalog.Approach
                                   && fromTwelve.Count == 13 && twelve.All(t => fromTwelve.Any(e => e.Id == t.Id))
                                   && flowCustom.First(e => e.Id == "c-3000000a").Form == ReaderActionCatalog.FormText
                                   && ReaderActionRules.Validate([.. fromTwelve]) is null
                                   && ReaderActionRules.Validate([.. ReaderActionRules.Normalize(null), new ReaderActionEntry { Id = "c-3000000b", Name = "z", Instruction = "y", Form = "flow" }]) is not null);
        });

        await Check("flow: 14 characters are too short and call nothing; 15 call once (design 33, R52)", async () =>
        {
            var (lecture, model, _) = With("1. 审题\n2. 写过程\n3. 写结论");
            var fourteen = await lecture.RunActionAsync(Flow("abcdefghij klmn"));
            var callsAfterShort = model.Calls;
            var fifteen = await lecture.RunActionAsync(Flow("abcdefghij klmno"));
            return fourteen.Status == DocActionStatus.TooShort && fourteen.Message.Contains("整道题") && callsAfterShort == 0
                   && fifteen.Status == DocActionStatus.Ok && model.Calls == 1;
        });

        await Check("flow: own system line, locked format and language line, also with the student's instruction (design 33, R53)", async () =>
        {
            var (lecture, model, systems) = With("1. 审题\n2. 写过程\n3. 写结论");
            await lecture.RunActionAsync(Flow(Question));
            var plain = model.LastUser;
            await lecture.RunActionAsync(Flow(Question, custom: "按老师的格式写答题步骤。"));
            var custom = model.LastUser;
            var format = PromptCatalog.Segment(PromptKeys.LectureAnswerFlow, "format-zh");
            return systems.Count == 2 && systems.All(s => s == PromptCatalog.Segment(PromptKeys.LectureAnswerFlow, "role"))
                   && plain.Contains(format) && custom.Contains(format) && custom.Contains("按老师的格式")
                   && plain.TrimEnd().EndsWith("（步骤用简体中文写。）") && custom.TrimEnd().EndsWith("（步骤用简体中文写。）")
                   && !plain.Contains("==");
        });

        await Check("flow: numbers not in the material become ＿＿ and are counted (design 33, R54)", async () =>
        {
            var (hidden, count) = ReaderPromptRules.HideNewNumbers("1. 先写起始状态：3 个元素\n2. 答案是 2\n3. 这题 4 分，Q1 要写过程", Question);
            var (wide, wideCount) = ReaderPromptRules.HideNewNumbers("1. 有 ３ 个，最后剩 ２ 个", Question);
            var (named, namedCount) = ReaderPromptRules.HideNewNumbers("1. 看 Q2 和 1 的区别", Question);
            var (lecture, _, _) = With("1. 写出开始时有 3 个\n2. 一步一行写 pop、push\n3. 最后剩 2 个");
            var run = await lecture.RunActionAsync(Flow(Question));
            Console.WriteLine($"      '{hidden.Replace("\n", " / ")}' ({count}); '{wide}' ({wideCount}); '{named}' ({namedCount}); run {run.HiddenNumbers}");
            return hidden == "1. 先写起始状态：3 个元素\n2. 答案是 ＿＿\n3. 这题 4 分，Q1 要写过程" && count == 1
                   && wide == "1. 有 ３ 个，最后剩 ＿＿ 个" && wideCount == 1
                   && named == "1. 看 Q＿＿ 和 ＿＿ 的区别" && namedCount == 2
                   && run.HiddenNumbers == 1 && run.Text.Contains("剩 ＿＿ 个") && run.Text.StartsWith("1. 写出开始时有 3 个");
        });

        await Check("flow: the numbering at the start of a line stays, a bare number there does not (design 33, R54)", () =>
        {
            var (text, count) = ReaderPromptRules.HideNewNumbers("步骤 7：审题\n第 8 步：作答\n9) 检查\n2 items remain", "nothing here");
            return Task.FromResult(text == "步骤 7：审题\n第 8 步：作答\n9) 检查\n＿＿ items remain" && count == 1);
        });

        await Check("prompts: the answer-approach entry is in the catalogue with its format locked (design 33, 4.3)", () =>
        {
            var spec = PromptCatalog.All.Single(s => s.Key == PromptKeys.LectureAnswerFlow);
            var kinds = spec.Segments.ToDictionary(s => s.Id, s => s.Kind);
            return Task.FromResult(kinds["role"] == PromptSegmentKind.Editable && kinds["format-zh"] == PromptSegmentKind.Locked
                                   && kinds["format-en"] == PromptSegmentKind.Locked && !spec.WantsLanguage
                                   && ReaderActionCatalog.Find(ReaderActionCatalog.Approach) is { Form: ReaderActionCatalog.FormFlow, PageContext: true });
        });
    }
}
