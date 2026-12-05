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
public sealed class DocLecture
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

    public const int OutlineCharsPerPage = 320;
    public const int OutlineTotalBudget = 7000;
    public const int AskCharsPerPage = 4000;

    /// <summary>
    /// Read the whole text layer once and produce summary + page index. With no model
    /// available this still returns something usable (and says where it came from).
    /// </summary>
    public async Task<LectureOutline> OutlineAsync(string title, IReadOnlyList<string> pageTexts,
        CancellationToken ct = default)
    {
        var corpus = BuildCorpus(pageTexts);
        if (corpus.Length == 0)
        {
            return new LectureOutline(PromptLanguage.L("（这份文件没有可读的文字层，可能整份都是图片。）",
                "(This file has no readable text layer; it may be all images.)"), [], "none");
        }

        var provider = _models.Resolve(ModelRole.Reasoning);
        if (provider is StandbyModelProvider || provider is null)
        {
            return FallbackOutline(pageTexts);
        }

        var user = new StringBuilder()
            .AppendLine($"文件名：{title}")
            .AppendLine($"共 {pageTexts.Count} 页。下面是每一页的开头（不是全文）：")
            .AppendLine(corpus)
            .AppendLine()
            .Append(PromptCatalog.Render(PromptKeys.LectureOutline));

        string raw;
        try
        {
            PromptTrace?.Invoke(Persona, user.ToString());
            raw = await provider.CompleteAsync(Persona, user.ToString(), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log?.Invoke("lecture outline failed: " + ex.Message);
            return FallbackOutline(pageTexts);
        }

        return ParseOutline(raw, pageTexts.Count) ?? FallbackOutline(pageTexts);
    }

    /// <summary>
    /// Answer one question about one selection. <paramref name="regionPng"/> is only used
    /// when the selection has no text layer (a scanned page, a chart, a photo).
    /// </summary>
    public async Task<string> AskAsync(DocQuestion question, byte[]? regionPng, CancellationToken ct = default)
    {
        // the question the student typed on the reader page is what the local model looks at (design 05, K2)
        using var focus = OutboundFocus.Enter(question.Question);
        var hasText = !string.IsNullOrWhiteSpace(question.RegionText);
        var provider = _models.Resolve(ModelRole.Reasoning);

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
                           + WhyNoModel() + ")") + "\n\n";
            var what = hasText
                ? head + PromptLanguage.L($"选中内容：{Clip(question.RegionText, 600)}",
                    $"Selected text: {Clip(question.RegionText, 600)}")
                : seen is null
                    ? head + PromptLanguage.L("（也没有识别出这块区域里的文字。）",
                        "(and nothing in the region could be read as text.)")
                    : head + PromptLanguage.L($"这块区域看起来是：{Clip(seen, 600)}",
                        $"The region reads as: {Clip(seen, 600)}");
            return what;
        }

        // Which language does this answer come out in? The person's own question wins over the
        // interface language; with no question the interface language is the default.
        var answerChinese = string.IsNullOrWhiteSpace(question.Question)
            ? PromptLanguage.Code == "zh"
            : PromptLanguage.LooksChinese(question.Question);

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
        if (PromptLanguage.LooksChinese(question.Question) != (PromptLanguage.Code == "zh"))
        {
            user.AppendLine(PromptLanguage.LooksChinese(question.Question)
                ? "（用户这一问用的是中文：请整段用简体中文回答，不要翻成别的语言。）"
                : "(The user wrote in English: answer entirely in English, do not translate it.)");
        }

        user.Append(T("问题：", "Question:")).AppendLine(
            string.IsNullOrWhiteSpace(question.Question)
                ? T("这块内容是什么意思？为什么重要？", "What does this mean, and why does it matter?")
                : question.Question);

        // last line the model reads: the language to answer in. Recency matters more than
        // position in the system prompt for a small model.
        user.AppendLine(T("（请用简体中文回答。）", "(Answer in English.)"));

        try
        {
            PromptTrace?.Invoke(Persona, user.ToString());
            var reply = await ModelCalls.CompleteAsync(provider, Persona, user.ToString(), ct).ConfigureAwait(false);
            return reply.FellBack ? ModelCalls.FallbackNote(reply) + "\n\n" + reply.Text.Trim() : reply.Text.Trim();
        }
        catch (OutboundRefusedException refused)
        {
            return refused.Message;
        }
        catch (Exception ex)
        {
            return PromptLanguage.L("模型调用失败：", "The model call failed: ") + ex.Message;
        }
    }

    /// <summary>Longest key point kept from a model reply; the review sheet shows one or two lines.</summary>
    public const int KeyPointMaxChars = 80;

    /// <summary>
    /// Condense an explanation into one review key point, for the review sheet. Returns null
    /// when no model is available or the call fails: the caller then cuts a fallback point from
    /// the explanation itself and marks it as such (docs/PARTITION-MODEL.md §6.9).
    /// </summary>
    public async Task<string?> KeyPointAsync(string question, string answer, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(answer)) return null;

        var provider = _models.Resolve(ModelRole.Reasoning);
        if (provider is null || provider is StandbyModelProvider) return null;

        // the point follows the explanation's language, not the interface's
        var chinese = PromptLanguage.LooksChinese(answer);
        string T(string zh, string en) => chinese ? zh : en;

        var user = new StringBuilder()
            .AppendLine(T("学生的问题：", "The student's question:"))
            .AppendLine(string.IsNullOrWhiteSpace(question) ? T("（没有写问题，只是请你讲解）", "(no question, just asked for an explanation)") : Clip(question, 300))
            .AppendLine()
            .AppendLine(T("讲解：", "The explanation:"))
            .AppendLine(Clip(answer, 2500))
            .AppendLine()
            .AppendLine(T("（请用简体中文写这条要点。）", "(Write the key point in English.)"));

        var system = PromptCatalog.Render(PromptKeys.LectureKeyPoint);
        try
        {
            PromptTrace?.Invoke(system, user.ToString());
            var raw = await provider.CompleteAsync(system, user.ToString(), ct).ConfigureAwait(false);
            return CleanKeyPoint(raw);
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
        new(@"^(?:复习要点|要点|关键点|key\s*point|summary)\s*[:：]\s*",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Why nothing can answer, in the reader's own words: what is registered, what is usable, and
    /// what to do about it. "找不到模型" is useless when the real cause is "the cloud provider is
    /// registered but its key is wrong" or "nothing is registered at all".
    /// </summary>
    private string WhyNoModel()
    {
        List<IModelProvider> all;
        try { all = _models.All.ToList(); }
        catch { all = []; }

        var english = PromptLanguage.Code == "en";

        if (all.Count == 0)
            return english
                ? "Nothing is registered in this process: fill in a model in Settings, or start a local one."
                : "本实例里一个模型都没有注册：开设置页填好模型或启动本地模型再试";

        var withoutCloud = all.All(p => !p.Id.StartsWith("cloud:", StringComparison.Ordinal));
        var parts = all.Select(p => english
            ? $"{p.Id} {(p.IsAvailable ? "usable" : "unusable")}"
            : $"{p.Id} {(p.IsAvailable ? "可用" : "不可用")}");

        var list = string.Join(english ? ", " : "、", parts);
        return english
            ? "Registered: " + list + (withoutCloud
                ? "; no cloud model is registered in this process (press Save after filling the fields)"
                : "; check the cloud URL, model name and API key")
            : "已注册 " + list + (withoutCloud
                ? "；云端模型还没有注册到本实例（填完要点一次保存）"
                : "；请检查云端地址、模型名与 API 密钥");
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
            ? PromptLanguage.L("（没有文字层）", "(no text layer)")
            : Clip(Collapse(head), 220);

        return new LectureOutline(summary, sections, "fallback");
    }

    /// <summary>Parse the model's JSON leniently; null when it is not JSON at all.</summary>
    public static LectureOutline? ParseOutline(string raw, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start < 0 || end <= start) return null;

        try
        {
            using var doc = JsonDocument.Parse(raw[start..(end + 1)]);
            var root = doc.RootElement;

            var summary = root.TryGetProperty("summary", out var s) && s.ValueKind == JsonValueKind.String
                ? (s.GetString() ?? string.Empty).Trim()
                : string.Empty;

            var sections = new List<LectureSection>();
            if (root.TryGetProperty("sections", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var page = item.TryGetProperty("page", out var p) && p.TryGetInt32(out var n) ? n : 0;
                    var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
                        ? (t.GetString() ?? string.Empty).Trim()
                        : string.Empty;
                    if (page < 1 || page > pageCount || title.Length == 0) continue;
                    sections.Add(new LectureSection(page, Clip(title, 60)));
                }
            }

            if (summary.Length == 0 && sections.Count == 0) return null;
            sections.Sort((a, b) => a.Page.CompareTo(b.Page));
            return new LectureOutline(summary, sections, "model");
        }
        catch (JsonException)
        {
            return null;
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

    private static string FirstMeaningfulLine(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = Collapse(raw);
            if (line.Length >= 3) return line;
        }

        return string.Empty;
    }

    private static string Collapse(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    /// <summary>Clipped without cutting a value apart (what reaches a cloud model is checked by those rules).</summary>
    private static string Clip(string text, int max) => SensitiveContentChecker.ClipSafely(text, max);
}
