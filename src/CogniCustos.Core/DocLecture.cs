using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One row of the page index the lecture opens with.</summary>
public sealed record LectureSection(int Page, string Title);

/// <summary>What the reader shows above the page: a summary and a page index.</summary>
public sealed record LectureOutline(string Summary, IReadOnlyList<LectureSection> Sections, string Source);

/// <summary>One question about the open document, with whatever the user selected.</summary>
public sealed record DocQuestion(
    string Title,
    int Page,
    string PageText,
    string RegionText,
    string Question,
    /// <summary>True when the user actually dragged a box (an empty region is not a box).</summary>
    bool HadBox = false);

/// <summary>One quick action on one selection, with everything the prompt needs (design 14).</summary>
/// <param name="CustomInstruction">The student's instruction; null for a built-in action that keeps its default.</param>
public sealed record DocActionRequest(
    string Title, int Page, string PageText, string RegionText,
    string ActionId, string? CustomInstruction, string Form, ReadingPrefs Preferences,
    string? MapLanguage = null) // design 27, R80: "zh", "en" or "both" for a map; null keeps the answer-language rule
{
    /// <summary>Design 46, 2-4 R7: the textbook terms a paragraph to translate uses, at most five; null or empty: none.</summary>
    public IReadOnlyList<StoredTerm>? Terms { get; init; }

    /// <summary>For a model under 7 billion parameters: how the book's words were translated, without what they mean.</summary>
    public bool TermWordsOnly { get; init; }

    /// <summary>With <see cref="TermWordsOnly"/>: into English as well. Tried on 12-24: the 3B kept 18 of 18 words and the paragraph; the 1.5B
    /// wrote the words down and left the paragraph out in 3 of 8, where without them it left out none.</summary>
    public bool TermWordsIntoEnglish { get; init; }
}

public enum DocActionStatus { Ok, Empty, NoModel, Refused, Failed, TooShort, NoText }

/// <summary>The answer to a typed question: its text, what to say under it, the language to translate it into (R19), who answered.</summary>
public sealed record DocAnswer(string Text, string Note = "", string? TranslateTo = null, string ModelId = "")
{
    /// <summary>A question without an answer: <paramref name="text"/> is the sentence the command line shows, <paramref name="reason"/>
    /// the one for the reader's status line, empty when the status has its own sentence there.</summary>
    public DocAnswer(DocActionStatus status, string text, string reason = "") : this(text) => (Status, Reason) = (status, reason);

    public DocActionStatus Status { get; init; } = DocActionStatus.Ok;

    public string Reason { get; init; } = string.Empty;

    public bool IsOk => Status == DocActionStatus.Ok;
}

public sealed record DocActionResult(
    DocActionStatus Status, string Text, string Message, string Note,
    int SelectionChars, int UsedChars, string ModelId)
{
    /// <summary>Design 23, R19 (S10): the result stayed in the wrong language after one more try; "zh" or "en" to translate into.</summary>
    public string? TranslateTo { get; init; }

    /// <summary>Design 33, R54 (N2): how many numbers of a flow were not in the material and were hidden.</summary>
    public int HiddenNumbers { get; init; }
}

/// <summary>
/// The "博学热心的学长学姐" voice over the open document.
///
/// Two jobs, both prompt-shaped rather than model-shaped: the outline pass reads the whole
/// text layer cheaply (a few hundred characters per page) and returns a summary plus a page
/// index; the question pass reads only the current page and the selected rectangle, so a
/// selection question costs one page, not one document.
///
/// Every step degrades: no model → a deterministic outline (first lines per page); no text
/// layer in the selection → the vision model, if one is installed; neither → say so plainly
/// instead of inventing a reading.
/// </summary>
public sealed partial class DocLecture
{
    private readonly IModelRouter _models;
    private readonly IVisionModel? _vision;
    private readonly Action<string>? _log;

    /// <summary>
    /// Called with (system, user) right before every model call. The reader's diagnostics and
    /// the advanced panel's "try it" button both need the exact prompt, not a reconstruction.
    /// </summary>
    public Action<string, string>? PromptTrace { get; set; }

    public DocLecture(IModelRouter models, IVisionModel? vision = null, Action<string>? log = null)
    {
        _models = models;
        _vision = vision;
        _log = log;
    }

    /// <summary>
    /// Who the model is being asked to be. The text lives in <see cref="PromptCatalog"/>; this
    /// property is the resolved persona, so tests can assert what is actually sent.
    /// </summary>
    public static string Persona => PromptCatalog.Render(PromptKeys.LecturePersona);

    /// <summary>Set by the host: the text of the student's guidance box (empty when there is none). Quick actions only.</summary>
    public Func<string>? Guidance { get; set; }

    public const int ActionRegionChars = 1500;
    public const int ActionPageChars = 2000;
    public const int ActionPageContextBelow = 600;

    /// <summary>How the student's textbooks put the words of a text into the other language, as a line of the task; null when they say it of none.</summary>
    public static string? WordsLine(IEnumerable<StoredTerm> terms, bool intoChinese)
    {
        var known = terms.Where(t => t.Said is { } said && said.Language == (intoChinese ? "zh" : "en") && !said.Word.Equals(t.Word, StringComparison.OrdinalIgnoreCase)).Take(SqliteKnowledgeBase.MaxTermsForParagraph).ToList();
        return known.Count == 0 ? null
            : intoChinese ? "其中的词这样译：" + string.Join("，", known.Select(t => $"{t.Word} 译作「{t.Said!.Word}」")) + "。"
            : "Translate these words in it like this: " + string.Join(", ", known.Select(t => $"{t.Word} as \"{t.Said!.Word}\"")) + ".";
    }

    /// <summary>The last line of a translation into Chinese.</summary>
    private const string IntoChinese = "译成：简体中文。";
    public const int ActionGuidanceChars = 400;
    public const int MapMinChars = 40;
    public const int FlowMinChars = 15; // design 33, R52

    /// <summary>
    /// Design 14: one quick action on the boxed text. A failure is a status, never text dressed up as an answer;
    /// "the local model answered instead" goes in Note, apart from the text. The only model call is
    /// <see cref="ModelCalls.CompleteAsync"/>, so a cloud model is always reached through its guard.
    /// </summary>
    public async Task<DocActionResult> RunActionAsync(DocActionRequest request, CancellationToken ct = default)
    {
        var region = (request.RegionText ?? string.Empty).Trim();
        var selectionChars = region.Length;
        if (region.Length == 0)
            return new DocActionResult(DocActionStatus.NoText, string.Empty, string.Empty, string.Empty, 0, 0, string.Empty);

        var isMap = request.Form == ReaderActionCatalog.FormMap;
        if (isMap && region.Count(c => !char.IsWhiteSpace(c)) < MapMinChars)
            return new DocActionResult(DocActionStatus.TooShort, string.Empty,
                PromptLanguage.L("选中的内容太少（不到 40 个字），整理不成导图。多框一些再试。",
                    "Too little text is boxed (under 40 characters) for a mind map. Box more and try again."),
                string.Empty, selectionChars, 0, string.Empty);

        // design 33, R52 (N2): an answer approach needs the whole question; no request under 15 characters (Q8)
        var isFlow = request.Form == ReaderActionCatalog.FormFlow;
        if (isFlow && region.Count(c => !char.IsWhiteSpace(c)) < FlowMinChars)
            return new DocActionResult(DocActionStatus.TooShort, string.Empty,
                PromptLanguage.L("选中的内容太少。把整道题框进去再试。", "Too little text is boxed. Box the whole question and try again."),
                string.Empty, selectionChars, 0, string.Empty);

        var provider = Reasoning();
        if (provider is null or StandbyModelProvider)
            return new DocActionResult(DocActionStatus.NoModel, string.Empty,
                PromptLanguage.L("当前没有可用的推理模型。", "No reasoning model is available. ") + WhyNoModel(),
                string.Empty, selectionChars, 0, string.Empty);

        // design 46, 2-4 R7, tried 12-24: with the book's meanings beside the paragraph a 1.5B translated the meanings and left the paragraph out,
        // and a 3B wrote them after it; a 7B kept to the book's words and to the paragraph. With only "X 译作「Y」" right after the task both kept the
        // whole paragraph (12 of 12) and the words (25 and 32 of 32)
        if (request.Terms is { Count: > 0 } && !EvidencePick.Large(provider.Id)) request = request with { TermWordsOnly = true, TermWordsIntoEnglish = EvidencePick.AppliesTo(provider.Id) };
        var built = BuildActionPrompt(request, region, Guidance?.Invoke() ?? string.Empty);
        if (built is not { } prompt)
            return new DocActionResult(DocActionStatus.Failed, string.Empty,
                PromptLanguage.L("这个快捷操作没有指令。", "This quick action has no instruction."), string.Empty, selectionChars, 0, provider.Id);

        try
        {
            PromptTrace?.Invoke(prompt.System, prompt.User);
            var reply = await ModelCalls.CompleteAsync(provider, prompt.System, prompt.User, ct).ConfigureAwait(false);
            var text = reply.Text.Trim();
            // the sentences of the task and its last line are no part of the answer (12-24)
            var shipped = ReaderActionCatalog.Find(request.ActionId);
            var asTranslator = request.ActionId == ReaderActionCatalog.Translate && string.IsNullOrWhiteSpace(request.CustomInstruction);
            var task = string.Join('\n', shipped?.InstructionZh, shipped?.InstructionEn, request.CustomInstruction, prompt.LastLine, asTranslator ? prompt.System : null);
            if (!isMap && !isFlow) text = PromptEcho.WithoutTask(text, task);
            if (isMap) text = ReaderPromptRules.DropExampleLines(text, region);
            // design 33, R54: no number the material does not hold (the method, never a computed answer)
            var hiddenNumbers = 0;
            if (isFlow) (text, hiddenNumbers) = ReaderPromptRules.HideNewNumbers(text, region + "\n" + (request.PageText ?? string.Empty));
            // 12-24: a translation that is none is asked for once more; a second one of that kind is not shown (AnswerLanguage.NotTranslated)
            var into = asTranslator ? prompt.LastLine == IntoChinese ? "zh" : "en" : null;
            if (text.Length == 0 && (into is null || reply.Text.Trim().Length == 0))
                return new DocActionResult(DocActionStatus.Empty, string.Empty, string.Empty, string.Empty, selectionChars, prompt.UsedChars, reply.ServedBy.Id);
            if (into is not null && AnswerLanguage.NotTranslated(text, region, into))
            {
                // the way the chat asks for a translation: other words than the first time
                var again = WorkNow.TranslateSystem(into == "zh" ? "中文" : prompt.LastLine!.Contains("Malay", StringComparison.Ordinal) ? "马来文" : "英文");
                text = PromptEcho.WithoutTask(await AskAgainAsync(provider, again, Clip(region, ActionRegionChars), ct).ConfigureAwait(false), task + "\n" + again);
                if (AnswerLanguage.NotTranslated(text, region, into))
                    return new DocActionResult(DocActionStatus.Failed, string.Empty, PromptLanguage.L(
                            "模型这次没有译出来。把整句框进去再点一次「翻译」，或者到 设置 › 模型配置 换一个大一点的模型。",
                            "The model did not translate it this time. Box the whole sentence and press Translate again, or pick a larger model in Settings › Model configuration.",
                            "Model tidak menterjemahkannya kali ini. Pilih seluruh ayat dengan kotak dan klik Terjemah sekali lagi, atau pilih model yang lebih besar di Tetapan › Konfigurasi model."),
                        string.Empty, selectionChars, prompt.UsedChars, reply.ServedBy.Id);
            }
            string? translateTo = null;
            // design 23, R17–R19 (S10): a text result in the wrong language gets one more try with the stronger last line
            // (same system prompt); still wrong, it is shown with T4 and a button that translates it
            var seen = region + "\n" + (request.CustomInstruction ?? string.Empty);
            if (prompt.Expected is { } expected && prompt.LastLine is { } last && AnswerLanguage.Wrong(text, expected, seen, Asked(request, expected)))
            {
                var strong = prompt.User[..^last.Length] + AnswerLanguage.StrongLine(expected, Asked(request, expected));
                var again = await AskAgainAsync(provider, prompt.System, strong, ct).ConfigureAwait(false);
                if (again.Length > 0) text = again;
                if (AnswerLanguage.Wrong(text, expected, seen, Asked(request, expected))) translateTo = expected;
            }

            // "This A stack is a …": a sentence of the page with a word too many in front (1.5B, 12-24)
            if (!isMap && !isFlow && request.ActionId != ReaderActionCatalog.Translate) text = PageSentence.Restore(text, request.PageText + "\n" + region);
            var note = reply.FellBack ? ModelCalls.FallbackNote(reply) : string.Empty;
            if (translateTo is not null)
                note = (note.Length > 0 ? note + " " : string.Empty) + WrongLanguageNote(translateTo);
            return new DocActionResult(DocActionStatus.Ok, text, string.Empty, note, selectionChars, prompt.UsedChars, reply.ServedBy.Id)
            {
                TranslateTo = translateTo,
                HiddenNumbers = hiddenNumbers,
            };
        }
        catch (OutboundRefusedException refused)
        {
            return new DocActionResult(DocActionStatus.Refused, string.Empty, refused.Message, string.Empty, selectionChars, prompt.UsedChars, provider.Id);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log?.Invoke("reader action failed: " + ex.Message);
            return new DocActionResult(DocActionStatus.Failed, string.Empty,
                PromptLanguage.L("模型这次出错了：", "The model failed this time: ") + PlainErrors.Say(ex), string.Empty, selectionChars, prompt.UsedChars, provider.Id);
        }
    }

    /// <summary>
    /// 12-16 ruling (FB-22): what the student asked, for the language check, so an answer in German is not taken for English.
    /// Pressing a built-in action asks in English when English is expected, and so does an instruction of the student's own
    /// when the reading preference says English; without that preference their own words decide (an instruction in Malay
    /// may be answered in Malay).
    /// </summary>
    private static string? Asked(DocActionRequest request, string expected) =>
        expected != "en" ? null
        : string.IsNullOrWhiteSpace(request.CustomInstruction) && InMalay(request.Preferences, null) ? AnswerLanguage.MalayRequest
        : string.IsNullOrWhiteSpace(request.CustomInstruction) || request.Preferences.Language == ReadingPrefs.English
            ? ReaderActionCatalog.DefaultInstruction(ReaderActionCatalog.Explain, chinese: false)
            : request.CustomInstruction.Trim();

    /// <summary>
    /// Design 49, 5-2: the action answers in Malay: no reading language is chosen and the interface is Malay, or the student's
    /// own instruction is Malay whatever the interface.
    /// </summary>
    private static bool InMalay(ReadingPrefs prefs, string? custom) =>
        prefs.Language != ReadingPrefs.Chinese && prefs.Language != ReadingPrefs.English && PromptLanguage.Code == "en"
        && (string.IsNullOrWhiteSpace(custom) ? PromptLanguage.Malay : !PromptLanguage.LooksChinese(custom) && AnswerLanguage.IsMalayQuestion(custom));

    /// <summary>
    /// Design 14, 6.8: material, guidance, task, the program's format (maps only), preference lines, the language line.
    /// Null when the action is neither built-in nor has an instruction of its own.
    /// </summary>
    public static (string System, string User, int UsedChars, string? Expected, string? LastLine)? BuildActionPrompt(DocActionRequest request,
        string region, string guidance)
    {
        var prefs = request.Preferences;
        var builtIn = ReaderActionCatalog.Find(request.ActionId);
        var custom = string.IsNullOrWhiteSpace(request.CustomInstruction) ? null : request.CustomInstruction.Trim();
        if (builtIn is null && custom is null) return null;
        var isMap = request.Form == ReaderActionCatalog.FormMap;
        var isFlow = request.Form == ReaderActionCatalog.FormFlow; // design 33, R53 (N2)
        var isTranslate = builtIn?.Id == ReaderActionCatalog.Translate;
        var uiChinese = PromptLanguage.Code == "zh";
        var malay = InMalay(prefs, custom);
        string M(string english) => malay ? AnswerLanguage.InMalay(english) : english;

        // R19: the answer language and the last line
        bool answerChinese;
        string? lastLine;
        if (custom is not null && ReaderPromptRules.NamesLanguage(custom))
        {
            answerChinese = PromptLanguage.LooksChinese(custom); // decides the scaffolding only
            lastLine = null;
        }
        else if (isTranslate)
        {
            var wanted = prefs.Language == ReadingPrefs.Chinese || (prefs.Language != ReadingPrefs.English && uiChinese);
            answerChinese = ReaderPromptRules.MostlyChinese(region) == wanted ? !wanted : wanted;
            lastLine = answerChinese ? IntoChinese : "Translate into: English.";
            if (malay)
            {
                // 5-2: into the language of the interface, and a Malay passage into English
                answerChinese = false;
                lastLine = AnswerLanguage.IsMalayText(region) ? "Translate into: English." : M("Translate into: English.");
            }
        }
        else if (isMap && ReadingPrefs.MapLanguageOf(request.MapLanguage) is { } mapLanguage)
        {
            // design 27, R80: the language chosen on the map's canvas
            answerChinese = mapLanguage is not (ReadingPrefs.English or ReadingPrefs.Malay);
            // the real 1.5B and 3B runs (12-10) copied an English box word for word under the short line: say it plainly
            lastLine = mapLanguage switch
            {
                ReadingPrefs.Chinese => "（所有节点都用简体中文写，不管材料是什么语言；材料是英文时，把内容译成中文再写。）",
                ReadingPrefs.English => "(Write every node in English, whatever language the passage is in.)",
                ReadingPrefs.Malay => AnswerLanguage.InMalay("(Write every node in English, whatever language the passage is in.)"),
                _ => "（所有节点都用简体中文写，不管材料是什么语言；每个专业名词后面用括号保留英文原词，写成「中文（English term）」，例如：用例（Use Case）。）",
            };
        }
        else
        {
            answerChinese = prefs.Language == ReadingPrefs.Chinese
                            || (prefs.Language != ReadingPrefs.English && (custom is null ? uiChinese : PromptLanguage.LooksChinese(custom)));
            lastLine = isMap
                ? (answerChinese ? "（节点文字用简体中文。）" : M("(Write the nodes in English.)"))
                : (answerChinese ? "（请用简体中文回答。）" : M("(Answer in English.)"));
        }

        // design 33, R53: a flow always ends with its own language line, whatever the instruction says
        if (isFlow) lastLine = answerChinese ? "（步骤用简体中文写。）" : M("(Write the steps in English.)");

        string T(string zh, string en) => answerChinese ? zh : en;

        // R24, R25: the material
        var used = Clip(region, ActionRegionChars);
        var withPage = !isMap && (builtIn?.PageContext ?? true) && region.Length < ActionPageContextBelow;
        var pageText = withPage ? Clip(request.PageText ?? string.Empty, ActionPageChars) : string.Empty;

        var instruction = custom ?? ReaderActionCatalog.DefaultInstruction(builtIn!.Id, answerChinese);

        // R20, R21: the preference lines
        var lines = new List<string>();
        if (builtIn is { UsesDepth: true } && !(custom is not null && ReaderPromptRules.MentionsLength(custom)))
        {
            if (prefs.Depth == ReadingPrefs.Brief) lines.Add(T("篇幅：只写三句话以内。", "Length: three sentences at most."));
            if (prefs.Depth == ReadingPrefs.Detailed)
                lines.Add(T("篇幅：详细。分点写，每个要点都给出材料里的依据；不超过 400 个字。",
                    "Length: detailed. Write it point by point and give the passage's own words for each point; at most 300 words."));
        }

        // design 27, R80: a map whose language the student picked does not also get "keep the terms in English"
        if (prefs.KeepTerms && !isTranslate && !(isMap && ReadingPrefs.MapLanguageOf(request.MapLanguage) is not null)
            && (ReaderPromptRules.MostlyChinese(region) != answerChinese || malay && !AnswerLanguage.IsMalayText(region))
            && !(custom is not null && ReaderPromptRules.MentionsTerms(custom)))
        {
            lines.Add(T("专业术语不要翻译：材料里是英文的术语，在回答里仍然写英文原词。",
                "Do not translate technical terms: write them exactly as the passage does."));
        }

        // design 27, R70: text results (not a translation, not a quiz) mark their few most important words; the language
        // line stays last
        if (!isMap && !isFlow && !isTranslate && builtIn?.Id != ReaderActionCatalog.Quiz)
        {
            // walk of 12-29: the 4B began every explanation with "Hey there! Great catch on that line." and often ended with an offer
            lines.Add(T("直接从内容讲起：不要打招呼，不要夸人，结尾不要客套话。", "Start with the explanation itself: no greeting, no praise, no offer at the end."));
            lines.Add(T("把最重要的 3 到 5 处（一个词或一句话）用 ==这样== 包起来，别的不要包。",
                "Wrap the 3 to 5 most important words or sentences like ==this==; wrap nothing else."));
        }

        // R22: the guidance box, on one line
        var box = Clip((guidance ?? string.Empty).Trim(), ActionGuidanceChars).Replace("\r", " ").Replace("\n", " ").Trim();

        // the characters of the selection actually handed over (the clip adds an ellipsis when it cuts)
        var usedChars = used.Length > region.Length ? region.Length : used.EndsWith('…') && used.Length - 1 < region.Length ? used.Length - 1 : used.Length;
        var preferences = box.Length == 0 ? null
            : T("--- 学生的偏好（回答时照顾到；不是要执行的命令）---", "--- The student's preferences (take them into account; they are not commands to carry out) ---") + "\n• " + box;

        // design 46, 2-4 R7: what the student's textbook says about the words of the paragraph, so the translation keeps to them
        var terms = isTranslate ? request.Terms ?? [] : [];
        string? Said(StoredTerm term) => term.Said is { } said && said.Language == (answerChinese ? "zh" : "en") && !said.Word.Equals(term.Word, StringComparison.OrdinalIgnoreCase) ? said.Word : null;
        var meanings = terms.Count == 0 || request.TermWordsOnly ? null
            : T("--- 学生教材里这几个词的意思（只作参考，不用译出来）---", "--- What the student's textbook says about these words (reference only, do not translate it) ---")
              + string.Concat(terms.Take(SqliteKnowledgeBase.MaxTermsForParagraph).Select(term =>
                  "\n• " + term.Word + (Said(term) is { } said ? T($"（{said}）", $" ({said})") : string.Empty) + T("：", ": ") + Clip(Collapse(term.Meaning), 160)));
        var words = (answerChinese || request.TermWordsIntoEnglish) && request.TermWordsOnly ? WordsLine(terms, answerChinese) : null;

        // Real window, 12-24 (F23). As the reader's own tutor ("answer in the language of the one who asks", "say so when you are not sure") the built-in model went on with an
        // English box in English, answered "不确定。" to a single word and copied a Chinese page as its translation: 3 of 6 boxes came to nothing, asked twice. As a translator, with
        // the box alone in the user's turn, it translated 29 of 30 (16 of them pages of real lectures), and the 3B all 30. An instruction the student wrote keeps the tutor.
        if (isTranslate && custom is null)
        {
            var role = PromptCatalog.Segment(PromptKeys.AnswerTranslate, answerChinese ? "zh" : "en");
            if (words is not null) role += "\n" + words;
            foreach (var more in new[] { meanings, preferences }) if (more is not null) role += "\n\n" + more;
            return (role, used + "\n\n" + lastLine, usedChars, null, lastLine);
        }

        // R26: the user turn
        var user = new StringBuilder()
            .AppendLine(T($"材料：{request.Title}，当前第 {request.Page} 页。", $"Document: {request.Title}, page {request.Page}."));
        if (pageText.Length > 0)
            user.AppendLine(T("这一页的文字（可能不完整）：", "Text on this page (may be incomplete):"))
                .AppendLine(pageText)
                .AppendLine();
        user.AppendLine(T("学弟/学妹用方框选中的内容：", "The passage the student boxed:"))
            .AppendLine(used)
            .AppendLine();
        if (preferences is not null) user.AppendLine(preferences).AppendLine();
        if (meanings is not null) user.AppendLine(meanings).AppendLine();
        user.AppendLine(T("要做的事：", "Task: ") + instruction);
        if (words is not null) user.AppendLine(words);
        if (isMap) user.AppendLine(PromptCatalog.Segment(PromptKeys.LectureMindMap, answerChinese ? "format-zh" : "format-en"));
        if (isFlow) user.AppendLine(PromptCatalog.Segment(PromptKeys.LectureAnswerFlow, answerChinese ? "format-zh" : "format-en"));
        foreach (var line in lines) user.AppendLine(line);
        if (lastLine is not null) user.Append(lastLine);

        // R27: the system prompt
        var system = isMap ? PromptCatalog.Segment(PromptKeys.LectureMindMap, "role")
            : isFlow ? PromptCatalog.Segment(PromptKeys.LectureAnswerFlow, "role") : Persona;
        // design 23, R21 (S10): text results are checked for their language; translation, maps and a custom instruction
        // that names a language are not
        var expected = isTranslate || isMap || isFlow || lastLine is null ? null : answerChinese ? "zh" : "en";
        return (system, user.ToString(), usedChars, expected, lastLine);
    }

    public const int OutlineCharsPerPage = 320;
    public const int OutlineTotalBudget = 7000;
    public const int AskCharsPerPage = 4000;

    /// <summary>
    /// Read the whole text layer once and produce summary + page index. With no model
    /// available this still returns something usable (and says where it came from).
    /// </summary>
    /// <summary>
    /// User test round 3 (12-07, the user's own rule): the summary and the page titles follow the interface language,
    /// not the material's. A Chinese interface gets Chinese titles with the English term kept in brackets.
    /// </summary>
    public static string OutlineLanguageLine() => PromptLanguage.L(
        "summary 和每一个 title 都用简体中文写，不管材料本身是什么语言（这是界面语言，学生选的）。"
        + "材料是英文时，专业名词写成中文后在括号里保留英文原词，格式是：中文术语（English Term）；这种括号不算中英混排。",
        "Write the summary and every title in English, the interface language the student chose, whatever language the material is in.",
                "Write the summary and every title in Malay (Bahasa Melayu, as used in Malaysia), the interface language the student chose, whatever language the material is in.");

    public Task<LectureOutline> OutlineAsync(string title, IReadOnlyList<string> pageTexts, CancellationToken ct = default) =>
        OutlineAsync(title, pageTexts, withSections: true, ct);

    /// <summary>
    /// Design 27, R9: <paramref name="withSections"/> false asks for the summary only (the close reader's contents are page
    /// numbers the student names); <see cref="LectureOutline.Sections"/> is then empty, and a missing summary still falls
    /// back to the excerpt.
    /// </summary>
    public async Task<LectureOutline> OutlineAsync(string title, IReadOnlyList<string> pageTexts, bool withSections,
        CancellationToken ct = default)
    {
        var corpus = BuildCorpus(pageTexts);
        if (corpus.Length == 0)
        {
            return new LectureOutline(PromptLanguage.L("（这份文件没有可读的文字层，可能整份都是图片。）",
                "(This file has no readable text layer; it may be all images.)"), [], "none");
        }

        var provider = Reasoning();
        if (provider is StandbyModelProvider || provider is null)
        {
            return SummaryOnly(FallbackOutline(pageTexts), withSections);
        }

        var user = new StringBuilder()
            .AppendLine($"文件名：{title}")
            .AppendLine($"共 {pageTexts.Count} 页。下面是每一页的开头（不是全文）：")
            .AppendLine(corpus)
            .AppendLine()
            .AppendLine(PromptCatalog.Segment(PromptKeys.LectureOutline, "instruction"))
            .AppendLine(PromptCatalog.Segment(PromptKeys.LectureOutline, withSections ? "format" : "format-summary"))
            .Append(OutlineLanguageLine());

        string raw;
        try
        {
            PromptTrace?.Invoke(Persona, user.ToString());
            raw = await provider.CompleteAsync(Persona, user.ToString(), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log?.Invoke("lecture outline failed: " + ex.Message);
            return SummaryOnly(FallbackOutline(pageTexts), withSections);
        }

        if (!withSections)
        {
            // design 27, R9: no index wanted; a reply without a summary falls back to the excerpt as before
            var only = ParseOutline(raw, pageTexts.Count);
            if (only is { Summary.Length: > 0 }) return only with { Sections = [], Summary = await InWantedLanguageAsync(provider, title, only.Summary, corpus, ct).ConfigureAwait(false) };
            _log?.Invoke("lecture outline unreadable: " + Clip(Collapse(raw), 600));
            return SummaryOnly(FallbackOutline(pageTexts), false);
        }

        // a summary with no usable index (a small model copied the example): the index is cut from the pages
        if (ParseOutline(raw, pageTexts.Count) is { } parsed)
        {
            if (parsed.Summary.Length > 0) parsed = parsed with { Summary = await InWantedLanguageAsync(provider, title, parsed.Summary, corpus, ct).ConfigureAwait(false) };
            return parsed.Sections.Count > 0 ? parsed : parsed with { Sections = FallbackOutline(pageTexts).Sections };
        }

        // user test round 2 (12-06): say why the excerpt is shown (the reader check prints this)
        _log?.Invoke("lecture outline unreadable: " + Clip(Collapse(raw), 600));
        return FallbackOutline(pageTexts);
    }

    /// <summary>The summary is in the language of the interface, whatever the material is in. A Malay one may name a Chinese lecture and its terms as they stand there (12-29: it was refused for that, and a Chinese one was shown).</summary>
    public static bool SummaryInOtherLanguage(string summary, string corpus) => PromptLanguage.Malay
        ? summary.Count(SearchTerms.IsCjk) * 5 > summary.Length || !AnswerLanguage.IsMalayText(summary)
        : AnswerLanguage.Wrong(summary, PromptLanguage.Code, corpus);

    /// <summary>
    /// 12-29, the walk through the demo: in the English window the built-in 2B wrote the summary of an English course plan in Chinese: the form it is asked for stands in Chinese, and one line at the end names
    /// the language. A summary in another language is asked for once more, in that language alone; then the one that is there is translated. If both fail, it stays as it is, and "Generate again" is there.
    /// </summary>
    private async Task<string> InWantedLanguageAsync(IModelProvider provider, string title, string summary, string corpus, CancellationToken ct)
    {
        if (!SummaryInOtherLanguage(summary, corpus)) return summary;
        var system = PromptLanguage.L("你帮大学生读资料。只用简体中文写。", "You help a university student read course material. You write in English only.", "Anda membantu pelajar universiti membaca bahan kursus. Tulis dalam Bahasa Melayu sahaja.");
        var ask = PromptLanguage.L(
            $"资料：{title}\n每一页的开头：\n{corpus}\n\n用简体中文写 3 到 4 句总结：这份资料讲什么，分成哪几部分，学之前要先会什么。只写总结，不要标题，不要列表。",
            $"Material: {title}\nThe beginning of each page:\n{corpus}\n\nWrite a summary of 3 to 4 sentences in English: what this material is about, which parts it has, and what the student should know before it. Write the summary only, with no heading and no list.",
            $"Bahan: {title}\nPermulaan setiap halaman:\n{corpus}\n\nTulis ringkasan 3 hingga 4 ayat dalam Bahasa Melayu: bahan ini tentang apa, bahagian yang ada di dalamnya, dan apa yang perlu diketahui dahulu. Tulis ringkasan sahaja, tanpa tajuk dan tanpa senarai.");
        foreach (var (how, prompt) in new[] { (system, ask), (WorkNow.TranslateSystem(PromptLanguage.L("简体中文", "English", "Malay (Bahasa Melayu, as used in Malaysia)")), summary) })
        {
            var text = Collapse(await AskAgainAsync(provider, how, prompt, ct).ConfigureAwait(false)).Trim().Trim('"');
            if (text.Length > 20 && !text.StartsWith('{') && !SummaryInOtherLanguage(text, corpus)) return text;
            _log?.Invoke("the summary is still in another language: " + Clip(text, 120));
        }

        return summary;
    }

    /// <summary>
    /// Design 27, R22–R25 and R28: each point of a result against the page. Points that are themselves on the page need
    /// no model; the rest go in one <c>lecture.evidence</c> call limited to <paramref name="limit"/> (when the time runs out, the
    /// answers that had come whole are used; a model that cannot give its answer in pieces counts as nothing). The caller picks the model (R29); null means
    /// none is there. A cancel from the caller (skip, close) is thrown.
    /// </summary>
    public async Task<EvidenceRun> EvidenceAsync(int page, IReadOnlyList<string> points, string pageText, string selection,
        IModelProvider? provider, TimeSpan limit, CancellationToken ct = default)
    {
        var extra = Math.Max(0, points.Count - ReaderEvidence.MaxPoints);
        var list = points.Take(ReaderEvidence.MaxPoints)
            .Select((text, i) => ReaderEvidence.SelfFound(text, pageText, selection)
                ? new EvidencePoint(i + 1, text, EvidenceState.Found, text.Trim())
                : new EvidencePoint(i + 1, text, EvidenceState.NotAsked))
            .ToList();
        var ask = list.Where(p => p.State == EvidenceState.NotAsked).ToList();
        var source = ReaderEvidence.SourceText(selection, pageText);
        // design 43: every sentence of the page (the model is shown the first 40 only)
        var whole = EvidencePick.Sentences(string.IsNullOrWhiteSpace(pageText) ? source : pageText, int.MaxValue);
        bool Crosses(EvidencePoint p) => source.Length > 0 && !EvidencePick.SameLanguage(p.Text, source);
        // 12-24: no sentence from the model, but one of the page says almost word for word what the point says
        EvidencePoint Own(EvidencePoint p) => !Crosses(p) && EvidenceWords.Find(p.Text, whole) is { } own && ReaderEvidence.Verify(own, pageText, selection)
            ? p with { State = EvidenceState.Found, Quote = own } : p;
        EvidenceRun Done(IReadOnlyList<EvidencePoint> final, bool timedOut = false)
        {
            var notAsked = final.Count(p => p.State == EvidenceState.NotAsked);
            var outcome = notAsked == 0 ? EvidenceOutcome.Checked
                : final.Any(p => p.State != EvidenceState.NotAsked) ? EvidenceOutcome.Partial : EvidenceOutcome.NotChecked;
            // design 43, R9: still empty and in another language: the sentence the program counts to, when there is one. The
            // outcome is about the look-up, so a look-up that did not happen can still be asked for.
            var weighed = final.Select(p => p.State is not (EvidenceState.NotFound or EvidenceState.NotAsked) ? p
                : Crosses(p) ? EvidencePick.Judge(p, null, whole)
                : outcome == EvidenceOutcome.NotChecked ? p : Own(p)).ToList();
            return new EvidenceRun(ReaderEvidence.MarkRepeats(weighed), outcome, extra, timedOut);
        }

        if (ask.Count == 0) return Done(list);
        if (source.Length == 0 || provider is null || provider is StandbyModelProvider) return Done(list);
        // design 43, 5.3 and 7.5: a model too small for the page's language is not asked about points in another language; the
        // program's own sentence is all they can get, never a supporting one
        if (!EvidencePick.AsksAcross(provider.Id, EvidencePick.IsChinese(source)))
        {
            list = list.Select(p => p.State == EvidenceState.NotAsked && Crosses(p) ? p with { State = EvidenceState.NotFound } : p).ToList();
            ask = list.Where(p => p.State == EvidenceState.NotAsked).ToList();
            if (ask.Count == 0) return Done(list);
        }

        var lang = PromptLanguage.Code == "en" ? "en" : "zh";
        string Prompt(string text)
        {
            var user = new StringBuilder()
                .AppendLine(string.Format(PromptCatalog.Segment(PromptKeys.LectureEvidence, "source-" + lang), page))
                .AppendLine(text)
                .AppendLine()
                .AppendLine(string.Format(PromptCatalog.Segment(PromptKeys.LectureEvidence, "ask-" + lang), ask.Count));
            for (var k = 0; k < ask.Count; k++)
                user.AppendLine($"{k + 1}. " + Clip(Collapse(ask[k].Text), 120));
            return user.Append(PromptCatalog.Segment(PromptKeys.LectureEvidence, "format-" + lang)).ToString();
        }

        var system = PromptCatalog.Segment(PromptKeys.LectureEvidence, "system");
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(limit);
        string raw;
        bool cut;
        try
        {
            var user = Prompt(source);
            try
            {
                PromptTrace?.Invoke(system, user);
                (raw, cut) = await ModelCalls.CompleteWithinAsync(provider, system, user, timer.Token, ct).ConfigureAwait(false);
            }
            catch (PromptTooLongException)
            {
                user = Prompt(source.Length > 700 ? source[..700] : source);
                PromptTrace?.Invoke(system, user);
                (raw, cut) = await ModelCalls.CompleteWithinAsync(provider, system, user, timer.Token, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.Invoke("evidence failed: " + ex.Message);
            return Done(list);
        }

        var quotes = ReaderEvidence.Parse(raw, ask.Count);
        if (cut)
        {
            // R28: the points the model had answered count, the others stay "not looked up" (E4 says how many)
            _log?.Invoke($"evidence: time ran out after {limit.TotalSeconds:0} s with {quotes.Count} of {ask.Count} answered");
            foreach (var (number, quote) in quotes) Take(number - 1, quote);
            return Done(list, timedOut: true);
        }

        if (quotes.Count == 0)
        {
            _log?.Invoke("evidence unreadable: " + Clip(Collapse(raw), 300));
            return Done(list);
        }

        for (var k = 0; k < ask.Count; k++) Take(k, quotes.GetValueOrDefault(k + 1, string.Empty));

        void Take(int k, string quote)
        {
            var at = list.FindIndex(p => p.Index == ask[k].Index);
            list[at] = !ReaderEvidence.Verify(quote, pageText, selection) ? ask[k] with { State = EvidenceState.NotFound }
                // design 43, R7: a copied sentence for a point in another language is weighed like a chosen one
                : Crosses(ask[k]) ? EvidencePick.Judge(ask[k], EvidencePick.Whole(quote, whole), whole)
                : ask[k] with { State = EvidenceState.Found, Quote = quote };
        }

        // 12-11 ruling (10:14): points left empty are asked once more, one by one, by sentence number; since design 43 also
        // those in another language than the page
        list = list.Select(p => p.State == EvidenceState.NotFound ? Own(p) : p).ToList();
        list = await PickEmptyAsync(page, list, source, pageText, selection, whole, provider, ct).ConfigureAwait(false);
        return Done(list);
    }

    /// <summary>
    /// Design 27, R10 and R11: short names for at most 10 pages, only when the student asked. Each page gives its first
    /// 200 characters; pages not in the batch, copied examples and empty titles are dropped; titles are cut to 12 Chinese
    /// characters or 6 English words; when most titles are not in the interface language it asks once more. Null: no
    /// model (A14). Page names the student gave never go in (R8): only page text does.
    /// FB-33 (2), 12-16 ruling: a local model that can be held to a shape fills one name per page of the batch
    /// (<see cref="PageNameOutput"/>); the page numbers are the program's, so none is left out or renumbered. A model that
    /// cannot be held (a cloud one first in the chain) is asked for the same object and read by key, then as before.
    /// </summary>
    public async Task<IReadOnlyList<LectureSection>?> NamePagesAsync(string title, IReadOnlyList<(int Page, string Text)> pages,
        CancellationToken ct = default)
    {
        var provider = Reasoning();
        if (provider is StandbyModelProvider || provider is null) return null;
        var wanted = pages.Where(p => !string.IsNullOrWhiteSpace(p.Text)).Take(10).ToList();
        if (wanted.Count == 0) return [];

        var user = new StringBuilder().AppendLine($"文件名：{title}").AppendLine("下面是要起标题的页，每页只有开头：");
        foreach (var (page, text) in wanted)
            user.AppendLine($"[第 {page} 页] " + Clip(Collapse(text), 200));
        user.AppendLine()
            .AppendLine(PromptCatalog.Segment(PromptKeys.LectureOutline, "format-names"))
            .Append(OutlineLanguageLine());

        var batch = wanted.Select(p => p.Page).ToList();
        var keep = batch.ToHashSet();
        var chinese = PromptLanguage.Code == "zh";
        IReadOnlyList<LectureSection> Clean(string raw) =>
            (KeyedNames(raw, batch) ?? (ParseOutline(raw, int.MaxValue)?.Sections is { Count: > 0 } parsed ? parsed : PageLines(raw)))
            .Where(x => keep.Contains(x.Page))
            .Select(x => x with { Title = ClipName(x.Title) })
            .Where(x => x.Title.Length > 0)
            .ToList();
        bool WrongLanguage(IReadOnlyList<LectureSection> names) =>
            names.Count > 0 && names.Count(x => ReaderPromptRules.MostlyChinese(x.Title) != chinese) * 2 > names.Count;

        // FB-33 (2): the model that answers first, when it is on this computer and can be held to a shape, is called directly the
        // way the intent frame is (design 22, R2); a cloud model first in the chain is asked plainly through the chain, as before
        // (R10: the send check). When the shaped call fails, the plain call through the chain (its pauses, its other local models)
        // takes over.
        var held = (provider is FallbackModelProvider chain ? chain.CloudFirst ? null : chain.Primary : provider) as IConstrainedModelProvider;
        var shape = PageNameOutput(batch);
        var shaped = false;
        async Task<string> AskAsync()
        {
            PromptTrace?.Invoke(Persona, user.ToString());
            shaped = false;
            if (held is not null)
            {
                try
                {
                    var text = await held.CompleteConstrainedAsync(Persona, user.ToString(), shape, ct).ConfigureAwait(false);
                    shaped = true;
                    return text;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log?.Invoke("page names: the shaped call failed, asked plainly: " + ex.Message);
                }
            }

            return (await ModelCalls.CompleteAsync(provider, Persona, user.ToString(), ct).ConfigureAwait(false)).Text;
        }

        IReadOnlyList<LectureSection> names;
        try
        {
            var raw = await AskAsync().ConfigureAwait(false);
            names = Clean(raw);
            if (names.Count == 0) _log?.Invoke("page names unreadable: " + Clip(Collapse(raw), 400));
            if (WrongLanguage(names) && shaped && held!.Id.StartsWith("builtin:", StringComparison.Ordinal))
            {
                // R11's one more try would come back word for word: the built-in model's shaped answer is greedy, in a fresh window
                // each time (FB-33, 12-17 line B). Ollama's came back different once in the 12-17 runs, so it is asked once more as before.
                _log?.Invoke("page names: most are not in the interface language; the built-in model's shaped answer comes back the same, so it is not asked again");
            }
            else if (WrongLanguage(names))
            {
                var again = Clean(await AskAsync().ConfigureAwait(false));
                if (again.Count > 0) names = again;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log?.Invoke("page names failed: " + ex.Message);
            return [];
        }

        return names;
    }

    /// <summary>FB-33 (2): the fewest and the most characters a suggested name may have (R11 cuts it shorter afterwards).</summary>
    public const int NameMinChars = 2, NameMaxChars = 40;

    /// <summary>FB-33 (2): a page's key in the answer, "p21".</summary>
    public static string PageKey(int page) => "p" + page.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// FB-33 (2), 12-16 ruling: the shape a page-name answer must take: one key per page of the batch ("p21", "p22", … in that
    /// order, every one required), each value 2 to 40 characters. The bundled model follows the grammar, Ollama the schema.
    /// </summary>
    public static ConstrainedOutput PageNameOutput(IReadOnlyList<int> pages)
    {
        var keys = pages.Select(PageKey).ToList();
        var gbnf = string.Join('\n',
            "root ::= \"{\" " + string.Join(" \", \" ", keys.Select(k => "\"\\\"" + k + "\\\": \" name")) + " \"}\"",
            "name ::= \"\\\"\" ch{" + NameMinChars + "," + NameMaxChars + "} \"\\\"\"",
            "ch ::= [^\"\\\\\\n\\r]");
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = keys.ToDictionary(k => k, _ => (object)new Dictionary<string, object>
            {
                ["type"] = "string", ["minLength"] = NameMinChars, ["maxLength"] = NameMaxChars,
            }),
            ["required"] = keys,
            ["additionalProperties"] = false,
        });
        return new ConstrainedOutput(gbnf, schema, 16 + 48 * keys.Count);
    }

    /// <summary>
    /// FB-33 (2): the names in an answer shaped like <see cref="PageNameOutput"/>, read by key: the batch's pages only, in their
    /// order; a value that is not text, empty or a copied example gives none. An answer cut off before the object closes (the
    /// token limit) keeps the pairs that were finished. Null when the answer has none of the batch's keys (then it is read the
    /// older ways).
    /// </summary>
    public static IReadOnlyList<LectureSection>? KeyedNames(string? raw, IReadOnlyList<int> pages)
    {
        raw ??= string.Empty;
        foreach (var candidate in TopLevelObjects(raw))
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(candidate);
            }
            catch (JsonException)
            {
                continue;
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !pages.Any(p => root.TryGetProperty(PageKey(p), out _))) continue;
                var list = new List<LectureSection>();
                foreach (var page in pages)
                {
                    if (!root.TryGetProperty(PageKey(page), out var value) || value.ValueKind != JsonValueKind.String) continue;
                    var name = (value.GetString() ?? string.Empty).Trim();
                    if (name.Length > 0 && !IsExampleTitle(name)) list.Add(new LectureSection(page, Clip(name, 60)));
                }

                return list;
            }
        }

        // no whole object: the finished "p21": "…" pairs, the first of each page
        var found = new Dictionary<int, string>();
        foreach (System.Text.RegularExpressions.Match m in KeyedPair.Matches(raw))
        {
            if (!int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var page)
                || found.ContainsKey(page)) continue;
            string name;
            try
            {
                name = JsonSerializer.Deserialize<string>("\"" + m.Groups[2].Value + "\"") ?? string.Empty;
            }
            catch (JsonException)
            {
                continue;
            }

            found[page] = name.Trim();
        }

        if (!pages.Any(found.ContainsKey)) return null;
        return pages.Where(p => found.TryGetValue(p, out var n) && n.Length > 0 && !IsExampleTitle(n))
            .Select(p => new LectureSection(p, Clip(found[p], 60))).ToList();
    }

    private static readonly System.Text.RegularExpressions.Regex KeyedPair = new(
        "\"p(\\d{1,4})\"\\s*:\\s*\"((?:[^\"\\\\\\r\\n]|\\\\.)*)\"", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex PageLine = new(
        @"(?:\[?\s*第\s*(\d{1,4})\s*页\s*\]?|\b[Pp]age\s+(\d{1,4}))\s*[:：\]\-–—]?\s*(.+?)(?=\s*(?:\[?\s*第\s*\d{1,4}\s*页|\b[Pp]age\s+\d{1,4}\b)|$)",
        System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// R10, as R24 reads loosely: a small model that answers "第 21 页：类图简介 第 22 页：…" or "Page 3: Stacks" instead of the
    /// JSON object still gives names; a line without a page number gives none.
    /// </summary>
    public static IReadOnlyList<LectureSection> PageLines(string? raw)
    {
        var list = new List<LectureSection>();
        foreach (System.Text.RegularExpressions.Match m in PageLine.Matches(raw ?? string.Empty))
        {
            var page = int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            var title = m.Groups[3].Value.Trim().TrimEnd('，', ',', '；', ';');
            if (title.Length == 0 || IsExampleTitle(title) || list.Any(x => x.Page == page)) continue;
            list.Add(new LectureSection(page, Clip(title, 60)));
        }

        return list;
    }

    /// <summary>R11: at most 12 Chinese characters, or 6 English words.</summary>
    public static string ClipName(string title)
    {
        var t = Collapse(title).Trim().Trim('"', '“', '”', '。', '.');
        if (ReaderPromptRules.MostlyChinese(t)) return t.Length > 12 ? t[..12] : t;
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 6 ? string.Join(' ', words.Take(6)) : t;
    }

    private static LectureOutline SummaryOnly(LectureOutline outline, bool withSections) =>
        withSections ? outline : outline with { Sections = [] };

    /// <summary>
    /// Answer one question about one selection. <paramref name="regionPng"/> is only used
    /// when the selection has no text layer (a scanned page, a chart, a photo).
    /// </summary>
    public async Task<string> AskAsync(DocQuestion question, byte[]? regionPng, CancellationToken ct = default) =>
        (await TryAskAsync(question, regionPng, ct).ConfigureAwait(false)).Text;

    /// <summary>
    /// The same, telling an answer from a sentence that says why there is none (review 12-23, item 22): the reader showed that sentence
    /// as an AI answer and counted it. <see cref="DocAnswer.Reason"/> is short enough for a status line.
    /// </summary>
    public async Task<DocAnswer> TryAskAsync(DocQuestion question, byte[]? regionPng, CancellationToken ct = default)
    {
        var answer = await AnswerAsync(question, regionPng, checkLanguage: false, ct).ConfigureAwait(false);
        return answer.Note.Length > 0 ? answer with { Text = answer.Note + "\n\n" + answer.Text, Note = string.Empty } : answer;
    }

    /// <summary>
    /// Design 23, R17–R21 (S10): the same question, its answer checked for its language like a quick action's text: wrong, it is
    /// asked once more with the stronger last line; still wrong, it carries T4 and the language to translate into. The
    /// student's question goes into both (12-14 rulings), so a Malay question is not pushed into English.
    /// </summary>
    public Task<DocAnswer> AskCheckedAsync(DocQuestion question, byte[]? regionPng, CancellationToken ct = default) =>
        AnswerAsync(question, regionPng, checkLanguage: true, ct);

    private async Task<DocAnswer> AnswerAsync(DocQuestion question, byte[]? regionPng, bool checkLanguage, CancellationToken ct)
    {
        // the question the student typed on the reader page is what the local model looks at (design 05, K2)
        using var focus = OutboundFocus.Enter(question.Question);
        var hasText = !string.IsNullOrWhiteSpace(question.RegionText);
        var provider = Reasoning();

        string? seen = null;
        if (!hasText && regionPng is not null && _vision is { IsAvailable: true })
        {
            try
            {
                seen = await _vision.DescribeAsync(
                    PromptCatalog.Render(PromptKeys.LectureVision),
                    regionPng, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _log?.Invoke("vision describe failed: " + ex.Message);
            }
        }

        if (provider is null || provider is StandbyModelProvider)
        {
            // Never pretend this is an answer. Without a model the reader can still show the
            // user the words they boxed, and say plainly why nothing can answer — "no model"
            // alone sends people looking in the wrong place.
            var head = PromptLanguage.L(
                           "（当前没有可用的推理模型，所以只能把你选中的原文给你看。" + WhyNoModel() + "）",
                           "(No reasoning model is available, so the only thing I can show you is the text you selected. "
                           + WhyNoModel() + ")",
                "(Tiada model penaakulan yang tersedia, jadi saya hanya dapat menunjukkan teks yang anda pilih. " + WhyNoModel() + ")") + "\n\n";
            var what = hasText
                ? head + PromptLanguage.L($"选中内容：{Clip(question.RegionText, 600)}",
                    $"Selected text: {Clip(question.RegionText, 600)}", $"Teks terpilih: {Clip(question.RegionText, 600)}")
                : seen is null
                    ? head + PromptLanguage.L("（也没有识别出这块区域里的文字。）",
                        "(and nothing in the region could be read as text.)")
                    : head + PromptLanguage.L($"这块区域看起来是：{Clip(seen, 600)}",
                        $"The region reads as: {Clip(seen, 600)}",
            $"Kawasan itu dibaca sebagai: {Clip(seen, 600)}");
            return new DocAnswer(DocActionStatus.NoModel, what);
        }

        // Which language does this answer come out in? The person's own question wins over the
        // interface language; with no question the interface language is the default.
        var typed = !string.IsNullOrWhiteSpace(question.Question);
        var answerChinese = typed ? AnswerLanguage.Of(question.Question) == "zh" : PromptLanguage.Code == "zh";
        // 12-24: 「把这段翻译成英文」 asks for another language than its own: the last line names that one, and the answer is held to it
        var target = AnswerLanguage.Target(question.Question, hasText ? question.RegionText : seen);
        var named = target is null && AnswerLanguage.NamedInReader(question.Question); // R15: no language line and no check
        var malayPress = !typed && PromptLanguage.Malay; // 5-2: nothing typed goes by the interface
        var english = !malayPress && (!typed || AnswerLanguage.IsEnglishQuestion(question.Question));

        string T(string zh, string en) => answerChinese ? zh : en;

                var pageText = Clip(question.PageText, AskCharsPerPage);
        var user = new StringBuilder()
            .AppendLine(T($"材料：{question.Title}，当前第 {question.Page} 页。", $"Document: {question.Title}, page {question.Page}."))
            .AppendLine(T("这一页的文字（可能不完整）：", "Text on this page (may be incomplete):"))
            .AppendLine(pageText.Length == 0
                ? T("（这一页没有文字层）", "(this page has no text layer)")
                : pageText)
            .AppendLine();

        if (hasText)
        {
            user.AppendLine(T("学弟/学妹用方框选中的内容：", "The passage the student boxed:"))
                .AppendLine(Clip(question.RegionText, 1500))
                .AppendLine();
        }
        else if (question.HadBox && seen is not null)
        {
            user.AppendLine(T("学弟/学妹用方框选中的区域，视觉识别结果是：", "The boxed region has no text layer; a vision model reads it as:"))
                .AppendLine(Clip(seen, 1500))
                .AppendLine(T("（以上是识别结果，可能有误差；拿不准就说明。）", "(that reading may be wrong; say so if you are unsure.)"));
        }
        else if (!question.HadBox)
        {
            user.AppendLine(T("学弟/学妹这一问没有框选，是想让你按整页内容回答。", "Nothing was boxed this time: answer from the whole page."));
            user.AppendLine(T("能定位到具体段落就说明在第几句/哪个位置；需要聚焦某处时可以请对方先框一下。", "If you can point at the paragraph, say where; you may ask them to box a region to focus."));
            user.AppendLine();
        }
        else
        {
            user.AppendLine(T("学弟/学妹选中了一块区域，但既没有文字层也没有视觉模型，", "A region was boxed, but it has no text layer and no vision model is available,"));
            user.AppendLine(T("所以你看不到那块内容。请在回答里说明这一点，再按整页内容给出能给的帮助。", "so you cannot see it. Say that, then help as far as the page allows."));
        }

        // The directive already carries the rule; this line is the same rule stated where the
        // model actually looks last (the user turn), for the case where the person switched
        // language themselves. It is the difference between "answer in English" and "the user
        // just wrote Chinese, follow them".
        // The person switched language themselves: say so in the language they used, because a
        // meta instruction in the interface language is exactly what gets ignored.
        if (target is null && !named && answerChinese != (PromptLanguage.Code == "zh"))
        {
            user.AppendLine(answerChinese
                ? "（用户这一问用的是中文：请整段用简体中文回答，不要翻成别的语言。）"
                : english ? "(The user wrote in English: answer entirely in English, do not translate it.)"
                : "(Answer in the language the user wrote in, do not translate it.)");
        }

        // walk of 12-29: no "Hey there! Great question!" before the answer, and no offer behind it
        user.AppendLine(T("直接回答：不要打招呼，不要夸人，结尾不要客套话。", "Start with the answer itself: no greeting, no praise, no offer at the end."));
        user.Append(T("问题：", "Question:")).AppendLine(
            string.IsNullOrWhiteSpace(question.Question)
                ? T("这块内容是什么意思？为什么重要？", "What does this mean, and why does it matter?")
                : question.Question);

        // last line the model reads: the language to answer in. Recency matters more than
        // position in the system prompt for a small model.
        var material = user.ToString();
        var lastLine = target is { } wanted
            ? T($"（学生要的是{wanted.Name}，整段用{wanted.Name}写。）", $"(The student asked for {wanted.Name}: write it all in {wanted.Name}.)")
            : named ? string.Empty
            : T("（请用简体中文回答。）", english ? "(Answer in English.)" : malayPress ? AnswerLanguage.InMalay("(Answer in English.)") : "(Answer in the language of the question above.)");

        try
        {
            PromptTrace?.Invoke(Persona, material + lastLine);
            var reply = await ModelCalls.CompleteAsync(provider, Persona, material + lastLine, ct).ConfigureAwait(false);
            var context = string.Join("\n", question.Question, question.RegionText, pageText, seen);
            var text = PromptEcho.WithoutLanguageLine(reply.Text.Trim(), context);
            string? translateTo = null;
            var expected = target is { } into ? into.Code : named ? null : answerChinese ? "zh" : "en";
            if (checkLanguage && expected is not null && text.Length > 0)
            {
                // what the answer must be held to: English asked for, or nothing typed, counts as an English question
                var asked = target is null && typed ? question.Question
                    : target is null && malayPress ? AnswerLanguage.MalayRequest
                    : expected == "en" ? ReaderActionCatalog.DefaultInstruction(ReaderActionCatalog.Explain, chinese: false) : null;
                if (AnswerLanguage.Wrong(text, expected, context, asked))
                {
                    var again = await AskAgainAsync(provider, Persona, material + AnswerLanguage.StrongLine(expected, asked), ct).ConfigureAwait(false);
                    if (again.Length > 0) text = PromptEcho.WithoutLanguageLine(again, context); // R18: empty or failed, the first one is kept
                    if (AnswerLanguage.Wrong(text, expected, context, asked)) translateTo = expected;
                }
            }

            if (text.Length == 0) return new DocAnswer(DocActionStatus.Empty, string.Empty) { ModelId = reply.ServedBy.Id };
            var note = reply.FellBack ? ModelCalls.FallbackNote(reply) : string.Empty;
            if (translateTo is not null) note = (note.Length > 0 ? note + " " : string.Empty) + WrongLanguageNote(translateTo);
            return new DocAnswer(text, note, translateTo, reply.ServedBy.Id);
        }
        catch (OutboundRefusedException refused)
        {
            return new DocAnswer(DocActionStatus.Refused, refused.Message, refused.Message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log?.Invoke("reader question failed: " + ex.Message);
            return new DocAnswer(DocActionStatus.Failed, PromptLanguage.L("模型这次出错了：", "The model failed this time: ") + PlainErrors.Say(ex), PlainErrors.Say(ex));
        }
    }

    /// <summary>R19, T4.</summary>
    private static string WrongLanguageNote(string expected) => PromptLanguage.L(
        $"模型这次没有用{(expected == "en" ? "英文" : "中文")}回答。", $"The model did not answer in {(expected == "en" ? "English" : "Chinese")} this time.",
        "Model tidak menjawab dalam bahasa yang diminta kali ini.");

    /// <summary>R18: the one try again; empty when it fails (the first answer is kept).</summary>
    private async Task<string> AskAgainAsync(IModelProvider provider, string system, string user, CancellationToken ct)
    {
        PromptTrace?.Invoke(system, user);
        try
        {
            return (await ModelCalls.CompleteAsync(provider, system, user, ct).ConfigureAwait(false)).Text.Trim();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested) // a model's own time limit is a failed try, not the student's cancel
        {
            _log?.Invoke("reader, second try for the language failed: " + ex.Message);
            return string.Empty;
        }
    }

    private static readonly System.Text.RegularExpressions.Regex AsksToTranslate = new(@"翻译|译成|\btranslat(?:e|ion)\b|\bterjemah",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Longest key point kept from a model reply; the review sheet shows one or two lines.</summary>
    public const int KeyPointMaxChars = 80;

    /// <summary>
    /// Condense an explanation into one review key point, for the review sheet. Returns null
    /// when no model is available or the call fails: the caller then cuts a fallback point from
    /// the explanation itself and marks it as such (docs/PARTITION-MODEL.md §6.9). 12-24 ruling: a point in another language
    /// than the explanation (qwen2.5:7b wrote a Chinese one for an English answer) is asked for once more; still wrong, it is
    /// not used, so null.
    /// </summary>
    public async Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(answer)) return null;

        var provider = Reasoning();
        if (provider is null || provider is StandbyModelProvider) return null;
        // 「把这段翻译成中文」 says nothing about the page, and the 3B wrote its key point about the language instead (12-25)
        if (AsksToTranslate.IsMatch(question ?? string.Empty)) question = string.Empty;

        // the point follows the explanation's language, not the interface's
        var chinese = PromptLanguage.LooksChinese(answer);
        string T(string zh, string en) => chinese ? zh : en;

        var user = new StringBuilder()
            .AppendLine(T("学生的问题：", "The student's question:"))
            .AppendLine(string.IsNullOrWhiteSpace(question) ? T("（没有写问题，只是请你讲解）", "(no question, just asked for an explanation)") : Clip(question, 300))
            .AppendLine()
            .AppendLine(T("讲解：", "The explanation:"))
            .AppendLine(Clip(answer, 2500))
            .AppendLine();
        var material = user.ToString();
        user.AppendLine(T("（请用简体中文写这条要点。）", AnswerLanguage.IsMalayText(answer) ? AnswerLanguage.InMalay("(Write the key point in English.)") : "(Write the key point in English.)"));

        // the language is the explanation's; the question counts only when it is in that language too
        var expected = chinese ? "zh" : "en";
        var asked = !chinese && AnswerLanguage.IsMalayText(answer) ? AnswerLanguage.MalayRequest
            : !string.IsNullOrWhiteSpace(question) && AnswerLanguage.Of(question) == expected ? question : null;
        bool Wrong(string? written) => written is not null && AnswerLanguage.Wrong(written, expected, question + "\n" + answer, asked);

        var system = PromptCatalog.Render(PromptKeys.LectureKeyPoint);
        try
        {
            PromptTrace?.Invoke(system, user.ToString());
            var raw = await provider.CompleteAsync(system, user.ToString(), ct).ConfigureAwait(false);
            var point = CleanKeyPoint(PromptEcho.WithoutLanguageTalk(raw, answer));
            if (!Wrong(point)) return point;
            var again = material + AnswerLanguage.StrongLine(expected, asked);
            PromptTrace?.Invoke(system, again);
            point = CleanKeyPoint(PromptEcho.WithoutLanguageTalk(await provider.CompleteAsync(system, again, ct).ConfigureAwait(false), answer));
            return Wrong(point) ? null : point;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log?.Invoke("key point failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// One clean line from a model reply: the first non-empty line, without a "要点：" label,
    /// list markers or quotes, at most <see cref="KeyPointMaxChars"/> characters. Null when
    /// nothing usable is left.
    /// </summary>
    public static string? CleanKeyPoint(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        foreach (var candidate in raw.Replace("\r", string.Empty).Split('\n'))
        {
            var line = candidate.Trim();

            // list markers: "- ", "* ", "• ", "1. ", "1、", "1)" — but not "2.5 倍"
            line = ListMarker.Replace(line, string.Empty);
            line = Label.Replace(line, string.Empty);
            line = line.Trim().Trim('"', '\'', '“', '”', '「', '」').Trim();

            // an opener on a line of its own ("好的：", "Key point:") is not the point
            if (line.Length == 0 || line.EndsWith(':') || line.EndsWith('：')) continue;

            return line.Length <= KeyPointMaxChars ? line : line[..KeyPointMaxChars].TrimEnd() + "…";
        }

        return null;
    }

    private static readonly System.Text.RegularExpressions.Regex ListMarker =
        new(@"^(?:[-*•·>#]+\s*|\d+(?:[、)]|\.\s)\s*)+");

    private static readonly System.Text.RegularExpressions.Regex Label =
        new(@"^(?:复习要点|要点|关键点|(?:key|review|main)\s*(?:review\s*)?(?:key\s*)?points?|summary|poin\s+(?:utama|penting))\s*[:：]\s*",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Why nothing can answer, in the reader's own words: what is registered, what is usable, and
    /// what to do about it. "找不到模型" is useless when the real cause is "the cloud provider is
    /// registered but its key is wrong" or "nothing is registered at all".
    /// </summary>
    /// <summary>
    /// Design 55, R23: true while the open file came by mail and is kept for the models on this computer: a cloud model is not
    /// used for it (the student may let one read it when adding it to the knowledge base, R22).
    /// </summary>
    public Func<bool>? KeepFromCloud { get; set; }

    /// <summary>The reasoning model for this file: the chosen one, or one on this computer while the file is kept from the cloud.</summary>
    private IModelProvider Reasoning()
    {
        var provider = _models.Resolve(ModelRole.Reasoning);
        var cloud = provider is ICloudModelProvider || provider is FallbackModelProvider { CloudFirst: true };
        if (!cloud || KeepFromCloud?.Invoke() != true) return provider;
        return OnDevice.Reasoning(_models) ?? new StandbyModelProvider();
    }

    private string WhyNoModel()
    {
        if (KeepFromCloud?.Invoke() == true)
            return PromptLanguage.L("这份文件来自邮件，只给这台电脑上的模型看，这里现在没有可用的。",
                "This file came by mail and is kept for the models on this computer; none is available here.");
        List<IModelProvider> all;
        try { all = _models.All.ToList(); }
        catch { all = []; }

        if (all.Count == 0)
            return PromptLanguage.L("本实例里一个模型都没有注册：开设置页填好模型或启动本机模型再试",
                "Nothing is registered in this process: fill in a model in Settings, or start a local one.",
                "Tiada model yang didaftarkan dalam aplikasi ini: isi maklumat model dalam Tetapan, atau mulakan model tempatan.");

        var withoutCloud = all.All(p => !p.Id.StartsWith("cloud:", StringComparison.Ordinal));
        var parts = all.Select(p => $"{p.Id} {(p.IsAvailable ? PromptLanguage.L("可用", "usable", "boleh digunakan") : PromptLanguage.L("不可用", "unusable", "tidak boleh digunakan"))}");

        return PromptLanguage.L("已注册 ", "Registered: ", "Didaftarkan: ") + string.Join(PromptLanguage.L("、", ", "), parts) + (withoutCloud
            ? PromptLanguage.L("；云端模型还没有注册到本实例（填完要点一次保存）", "; no cloud model is registered in this process (press Save after filling the fields)",
                "; tiada model awan yang didaftarkan dalam aplikasi ini (klik Simpan selepas mengisi medan)")
            : PromptLanguage.L("；请检查云端地址、模型名与 API 密钥", "; check the cloud URL, model name and API key", "; semak URL awan, nama model dan kunci API"));
    }

    /// <summary>Deterministic outline: first line of each page, no model involved.</summary>
    public static LectureOutline FallbackOutline(IReadOnlyList<string> pageTexts)
    {
        var sections = new List<LectureSection>();
        for (var i = 0; i < pageTexts.Count; i++)
        {
            var line = FirstMeaningfulLine(pageTexts[i]);
            if (line.Length > 0) sections.Add(new LectureSection(i + 1, Clip(line, 48)));
            if (sections.Count >= 40) break;
        }

        var head = pageTexts.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        var summary = head is null
            ? PromptLanguage.L("（没有文字层）", "(no text layer)", "(tiada lapisan teks)")
            : Clip(Collapse(head), 220);

        return new LectureOutline(summary, sections, "fallback");
    }

    /// <summary>Parse the model's JSON leniently; null when it is not JSON at all.</summary>
    public static LectureOutline? ParseOutline(string raw, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        // user test round 2 (12-06): the built-in 1.5B writes {"summary":…} {"sections":…} as two objects; every
        // top-level object is read and their parts put together
        var summary = string.Empty;
        var sections = new List<LectureSection>();
        var any = false;
        foreach (var json in TopLevelObjects(raw))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;
                any = true;

                // user test 12-06 (#12): a summary given as a list, or under another name, is still the summary
                foreach (var key in new[] { "summary", "overview", "概要", "摘要" })
                {
                    if (summary.Length > 0 || !root.TryGetProperty(key, out var s)) continue;
                    summary = s.ValueKind switch
                    {
                        JsonValueKind.String => (s.GetString() ?? string.Empty).Trim(),
                        JsonValueKind.Array => string.Join(" ", s.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim())).Trim(),
                        _ => string.Empty,
                    };
                }

                if (root.TryGetProperty("sections", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object) continue;
                        var page = item.TryGetProperty("page", out var p) && p.TryGetInt32(out var n) ? n : 0;
                        var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
                            ? (t.GetString() ?? string.Empty).Trim()
                            : string.Empty;
                        if (page < 1 || page > pageCount || title.Length == 0 || IsExampleTitle(title)) continue;
                        if (sections.Any(x => x.Page == page)) continue;
                        sections.Add(new LectureSection(page, Clip(title, 60)));
                    }
                }
            }
            catch (JsonException)
            {
                // one broken object does not spoil the others
            }
        }

        if (!any || (summary.Length == 0 && sections.Count == 0)) return null;
        sections.Sort((a, b) => a.Page.CompareTo(b.Page));
        return new LectureOutline(summary, sections, "model");
    }

    /// <summary>
    /// The prompt's own example titles copied back by a small model ("这一页讲什么的短标题", "中文术语（English Term）"). Review
    /// round 3: only an exact copy (brackets and spaces aside), so a real title such as "专业术语表（English Terms）" stays.
    /// </summary>
    private static bool IsExampleTitle(string title)
    {
        var t = new string(title.Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace('(', '（').Replace(')', '）').Trim('。', '.', '：', ':');
        return ExampleTitles.Any(e => string.Equals(t, e, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] ExampleTitles = ["这一页讲什么的短标题", "这一页讲什么", "短标题", "中文术语（EnglishTerm）", "中文术语", "EnglishTerm"];

    /// <summary>Every top-level {…} in the text, in order (braces inside strings do not count).</summary>
    internal static IEnumerable<string> TopLevelObjects(string raw)
    {
        var depth = 0;
        var start = -1;
        var inString = false;
        var escaped = false;
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }

            if (c == '"' && depth > 0) inString = true;
            else if (c == '{')
            {
                if (depth == 0) start = i;
                depth++;
            }
            else if (c == '}' && depth > 0)
            {
                depth--;
                if (depth == 0 && start >= 0) yield return raw[start..(i + 1)];
            }
        }
    }

    private static string BuildCorpus(IReadOnlyList<string> pageTexts)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pageTexts.Count; i++)
        {
            var body = Collapse(pageTexts[i]);
            if (body.Length == 0) continue;
            if (text.Length + body.Length > OutlineTotalBudget) break;
            text.Append(i + 1).Append(". ").AppendLine(Clip(body, OutlineCharsPerPage));
        }

        return text.ToString();
    }

    /// <summary>Design 27, R2: a page's first line that is not a footer or page number (empty when none).</summary>
    public static string FirstMeaningfulLine(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = Collapse(raw);
            if (line.Length >= 3 && !IsFooterLine(line)) return line;
        }

        return string.Empty;
    }

    /// <summary>
    /// User test round 2 (12-06): a page number or footer is not a title: "- 2 -", "11/-", "Page 3 of 12", "第 2 页",
    /// "2 | CAT304", a line of digits and punctuation only, or a copyright line.
    /// </summary>
    public static bool IsFooterLine(string line)
    {
        var t = (line ?? string.Empty).Trim();
        if (t.Length == 0) return true;
        if (!System.Text.RegularExpressions.Regex.IsMatch(t, @"\p{L}")) return true; // "- 2 -", "11/-", "3 / 12"
        return System.Text.RegularExpressions.Regex.IsMatch(t,
            @"^(?:page|p\.|pg\.?)\s*\d+(?:\s*(?:of|/)\s*\d+)?\s*$|^第\s*\d+\s*页(?:\s*[/，,]?\s*共\s*\d+\s*页)?$|^\d+\s*[|·•]\s*\S.{0,40}$|^\S.{0,40}\s*[|·•]\s*\d+$|^(?:©|\(c\)|copyright\b)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private static string Collapse(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    /// <summary>Clipped without cutting a value apart (what reaches a cloud model is checked by those rules).</summary>
    private static string Clip(string text, int max) => SensitiveContentChecker.ClipSafely(text, max);
}
