using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 56, R3: the model on this computer reads the sentence and the nearest guide topics, and says whether the sentence is about
/// this program and which topic helps. It only copies a title that is there, so it cannot make anything up; the cloud is never asked.
/// </summary>
public static class GuidePick
{
    /// <summary>How many of the nearest topics the model chooses from.</summary>
    public const int Nearest = 6;

    /// <summary>A longer message is a pasted text or a task, not a question about a button.</summary>
    public const int MaxChars = 200;

    public const int MaxTokens = 60;

    /// <summary>
    /// R6, when no model says whether it is about the app: from this score up the nearest topics are worth a small line under the answer.
    /// The words alone never send a sentence to the guide: "帮我看看资料里参与者那一部分" scores 12 and is about the student's materials.
    /// </summary>
    public const double WorthNaming = 10;

    /// <summary>
    /// "解释一下 …", "explain …" at the start: what is to be explained says what it is about, not the asking word. Once a topic was written on how the
    /// textbook explains a word, "解释一下 SDLC" was near it by "解释" alone (full self-test, 12-24). Null when it does not open that way.
    /// </summary>
    public static string? ToExplain(string message) => ExplainOpening.Match(message ?? string.Empty) is { Success: true } opening
        ? message![opening.Length..] : null;

    private static readonly Regex ExplainOpening = new(
        @"^\s*(?:请你?|麻烦你?|能不能|可以)?\s*(?:帮我|给我|跟我|和我)?\s*(?:解释|讲解|讲讲|讲一?下|介绍|说明)(?:一下|下)?(?:什么是|什么叫)?|^\s*(?:please\s+|(?:can|could)\s+you\s+)*(?:explain|define|describe)\b(?:\s+to\s+me)?",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>
    /// R6, when a model too small to pick a topic says it is about the app: from <see cref="NearEnough"/> up the first topic by words is the
    /// answer, from <see cref="WorthAsking"/> up the nearest ones are named under the answer; below that the model is not asked. Measured on
    /// the 1.5B (12-17): of 93 sentences about the app 34 got the right topic, 6 a neighbour and 4 a wrong one, and none of 60 about the
    /// student's materials was taken.
    /// </summary>
    public const double NearEnough = 6, WorthAsking = 4;

    /// <summary>
    /// R3: from this size up (in billions of parameters) the model's own topic counts.
    /// Measured on 45 sentences kept aside: the 7B's own pick was right 34 times and the words' first 28; the 3B's 23 and 28, and 30
    /// with <see cref="ClearLead"/>. A name that shows no size counts as large.
    /// </summary>
    public const double Trusted = 7.0;

    /// <summary>R3: below <see cref="Trusted"/> the first topic by words counts when it is this far ahead of the second, else the model's pick.</summary>
    public const double ClearLead = 1.5;

    /// <summary>
    /// 12-17: from this score up, and this far ahead of the second, the sentence is nearly one of the topic's own questions ("通知能少一点吗", 17.4
    /// and 13.7 ahead, of which the 3B said that it is not about the app before it made up what to change). Sentences about the student's own
    /// things reach it as well ("这周的学习计划排得满不满", 27.1), so the model is asked what kind of sentence it is, and only "usage" counts.
    /// </summary>
    public const double NearlyItsOwn = 15, FarAhead = 8;

    /// <summary>
    /// R5 when the rules and the words put the same topic first (12-17 ruling, coordinator): a topic is named under the answer only with
    /// at least this share of the first one's score by words, and with none the line is left out. Named regardless, the next two were mostly
    /// unrelated: of 300 guide questions whose own topic came first, the second reached half the first's score in 98 and the third in 25,
    /// and "提醒怎么关掉" named the check before the cloud and the notices from mail. In English, where scores are lower and closer, the share
    /// still names some unrelated ones ("how do I turn off reminders": the same two, through "turn" and "off"); a floor of 6 took away as many
    /// useful ones ("how do I add an event": from a picture, by chatting) and was withdrawn (12-17, line C; left to Fable).
    /// </summary>
    public const double NearShare = 0.5;

    /// <summary>
    /// 待定 1457: what no topic of the guide covers and the assistant cannot do, offered to the model beside the nearest topics. "我把设置弄乱了，
    /// 能恢复成昨天那样吗" was not taken for a question about the program by the 3B, and the chat model answered "好的，我们可以回到昨天的状态…"
    /// (12-23, nothing changed); once it counted as one, the words opened 《页码目录：改名和插小旗》 for it. Picked, the program says what is true
    /// (<see cref="NoPageLine"/>) and no model writes. It is not a guide file, so the scores by words stay as they were measured.
    /// </summary>
    public const string NoPageId = "no-undo";

    public static GuideTopic NoPage(bool chinese) => new(NoPageId, chinese ? "zh" : "en",
        chinese ? "把东西恢复、撤销、退回以前的样子" : "Restore or undo something, put it back the way it was", [], string.Empty, int.MaxValue)
    {
        About = chinese ? "想把笔记、资料、设置或记录变回以前的样子，或者撤销刚才做的事；别的篇都不讲这个"
            : "wants notes, materials, settings or records back the way they were, or what was just done undone; no other topic covers this",
    };

    /// <summary>T82: said by the program when that is what the student asked for. Every clause is something the interface shows (12-23); what was confirmed can be undone since 4-3.</summary>
    public static string NoPageLine() => PromptLanguage.A(
        "这一步我做不了，什么都没有动。我不能替你把东西恢复、撤销或退回以前的样子。你自己能放回的，主要是这些：刚确认的日程和任务，在「待确认」页最下面展开最近确认的那几组，点「撤销这一组」；「AI 笔记」里的几栏可以从「历史版本」里挑一版，以前的对话可以从助手的「历史」里打开，门户里没采用的可以「放回待确认」，「设置」里有几项可以点「恢复默认」；别的改了、删了，大多要自己再改回去。",
        "I can't do this, and nothing was changed. I can't restore or undo things for you, or put them back the way they were. What you can put back yourself is mainly this: calendar entries and tasks you just confirmed have Undo this group, under the recently confirmed ones at the bottom of To confirm; the sections of AI notes have Version history, earlier conversations open from History in the assistant, portal items you set aside have Put back, and a few settings have Restore default. Most other things you changed or deleted, you change back yourself.");

    /// <summary>
    /// The same asked of the AI notes or the guidance ("我的笔记乱了，帮我变回原来那样"): every save of them keeps a version (design 53), so the student
    /// can put them back; "you change back yourself" would not be true.
    /// </summary>
    public static string NotesBackLine() => PromptLanguage.A(
        "这一步我做不了，什么都没有动。你自己可以找回来：打开「AI 笔记」，简报、笔记、输出草稿和给助手的指导旁边都有「历史版本」，挑一版，点「用这一版」。",
        "I can't do this, and nothing was changed. You can bring it back yourself: open AI notes; the brief, the notes, the draft output and the guidance each have Version history. Pick a version and press Use this version.");

    /// <summary>What the model said: about this program or not, and the title it copied.</summary>
    public sealed record Choice(bool AboutApp, string Title);

    /// <summary>The prompt in the sentence's language: one line per topic, title and summary.</summary>
    public static string System(IReadOnlyList<GuideTopic> topics, bool chinese) =>
        Plain(PromptCatalog.Segment(PromptKeys.GuidePick, chinese ? "instruction" : "instruction-en", new Dictionary<string, string>
        {
            ["topics"] = string.Join("\n", topics.Select(t => "- " + t.Title + (t.About.Length == 0 ? "" : (chinese ? "：" : ": ") + t.About))),
        }));

    /// <summary>
    /// The prompts stand in a source file that has Windows line endings on Windows, and so did what was sent. With those the 3B took
    /// "怎么写邮件跟老师请假", "链接器是做什么的" and "日历软件是怎么实现提醒的" for questions about the app; with plain line feeds, none (12-17).
    /// </summary>
    private static string Plain(string text) => text.Replace("\r\n", "\n");

    public static string User(string sentence, bool chinese) => (chinese ? "学生的话：" : "The student's sentence: ") + sentence.Trim();

    /// <summary>Held to the titles given; the bundled model stops at "false", Ollama always names a topic and it is ignored.</summary>
    public static ConstrainedOutput Output(IReadOnlyList<GuideTopic> topics)
    {
        var titles = topics.Select(t => t.Title).ToList();
        static string Quoted(string title) => "\"" + title.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        var gbnf = "root ::= \"{\\\"about_app\\\": false}\" | \"{\\\"about_app\\\": true, \\\"topic\\\": \\\"\" title \"\\\"}\"\n"
                   + "title ::= " + string.Join(" | ", titles.Select(Quoted));
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>
            {
                ["about_app"] = new Dictionary<string, object> { ["type"] = "boolean" },
                ["topic"] = new Dictionary<string, object> { ["type"] = "string", ["enum"] = titles },
            },
            ["required"] = new[] { "about_app", "topic" },
        });
        return new ConstrainedOutput(gbnf, schema, MaxTokens);
    }

    /// <summary>R6: one word for a model too small to pick a topic from a list; examples in the user's part, as in the question below.</summary>
    public static string AboutSystem(bool chinese) => Plain(PromptCatalog.Segment(PromptKeys.GuideAbout, chinese ? "instruction" : "instruction-en"));

    public static string AboutUser(string sentence, bool chinese) =>
        Plain(PromptCatalog.Segment(PromptKeys.GuideAbout, chinese ? "examples" : "examples-en", new Dictionary<string, string> { ["sentence"] = sentence.Trim() }));

    public static readonly ConstrainedOutput AboutOutput = new(
        "root ::= \"{\\\"about\\\": \\\"\" (\"app\" | \"other\") \"\\\"}\"",
        """{"type":"object","properties":{"about":{"type":"string","enum":["app","other"]}},"required":["about"]}""", 14);

    public static bool IsAbout(string? raw) => OneOf(raw, "about", "app", "other") == "app";

    /// <summary>
    /// R3, the second question, asked only after the first one says yes: next to a list of topics a small model also takes "这周还有哪些作业
    /// 没交" and "帮我总结一下这份资料" for questions about the app (16 of 30 and 9 of 30 such sentences on the 3B). The examples stand in
    /// the user's part as a short script, sentence and answer by turns; the same examples in the instruction found fewer.
    /// </summary>
    public static string KindSystem(bool chinese) => Plain(PromptCatalog.Segment(PromptKeys.GuideKind, chinese ? "instruction" : "instruction-en"));

    public static string KindUser(string sentence, bool chinese) =>
        Plain(PromptCatalog.Segment(PromptKeys.GuideKind, chinese ? "examples" : "examples-en", new Dictionary<string, string> { ["sentence"] = sentence.Trim() }));

    public static readonly ConstrainedOutput KindOutput = new(
        "root ::= \"{\\\"kind\\\": \\\"\" (\"usage\" | \"mine\" | \"content\" | \"do\" | \"other\") \"\\\"}\"",
        """{"type":"object","properties":{"kind":{"type":"string","enum":["usage","mine","content","do","other"]}},"required":["kind"]}""", 14);

    /// <summary>
    /// R3: whether the second answer still leaves the sentence to the guide: "usage" does, and "do", which the models say of "在第 12 页做个
    /// 记号" and other things the app is asked to do. The student's plans and records ("mine"), what is in their materials ("content"),
    /// anything else ("other") and an answer not of that shape do not. Nor does "do" when the sentence brings the text it is about
    /// ("把这段话翻译成英文：…") or the model has said that the result is wanted in the answer and the words
    /// do not name the same topic (design 57, R1): that is work for the assistant.
    /// </summary>
    public static bool ForTheGuide(string? kind, bool workForAnswer = false) => kind == "usage" || kind == "do" && !workForAnswer;

    /// <summary>The kind the model wrote; null when the answer is not of that shape.</summary>
    public static string? KindOf(string? raw) => OneOf(raw, "kind", "usage", "mine", "content", "do", "other");

    /// <summary>R9: what the one topic says about a question answered by yes or no.</summary>
    public static string CanSystem(bool chinese) => Plain(PromptCatalog.Segment(PromptKeys.GuideCan, chinese ? "instruction" : "instruction-en"));

    public static string CanUser(GuideHit topic, string sentence) => topic.Language == "zh"
        ? $"使用说明《{topic.Title}》：\n{Plain(topic.Body).Trim()}\n\n学生的话：{sentence.Trim()}"
        : $"The topic \"{topic.Title}\":\n{Plain(topic.Body).Trim()}\n\nThe student's question: {sentence.Trim()}";

    public static readonly ConstrainedOutput CanOutput = new(
        "root ::= \"{\\\"answer\\\": \\\"\" (\"yes\" | \"no\" | \"depends\" | \"unsaid\") \"\\\"}\"",
        """{"type":"object","properties":{"answer":{"type":"string","enum":["yes","no","depends","unsaid"]}},"required":["answer"]}""", 14);

    /// <summary>The answer the model chose; null when it is not of that shape.</summary>
    public static string? CanOf(string? raw) => OneOf(raw, "answer", "yes", "no", "depends", "unsaid");

    /// <summary>
    /// R9: the line above the topic, worded by the program with the question's own word: 能不能 gets 能, "… 会 … 吗" gets 会. Only for "yes" and
    /// "depends" (12-17, 39 questions with the right topic and 14 with a wrong one): "yes" was right 17 times of 17 on the 3B and 18 of 18 on
    /// the 7B, "no" 6 of 15 on the 7B ("can it nudge me before class starts"); the topic under it says what cannot be done.
    /// </summary>
    public static string FirstLine(string question, string? answer, bool chinese)
    {
        if (answer == "depends") return chinese ? "要看情况。" : PromptLanguage.AnswerMalay ? "Bergantung pada keadaan." : "It depends.";
        if (answer != "yes") return string.Empty;
        if (!chinese) return PromptLanguage.AnswerMalay ? "Ya." : "Yes.";
        var pair = Regex.Match(question ?? string.Empty, @"(\p{IsCJKUnifiedIdeographs})不\1|能否|有没有");
        var word = pair.Success ? pair.Value[..1] : Regex.Matches(question ?? string.Empty, "能|会|可以|行|是|有").LastOrDefault()?.Value ?? "可以";
        return (word == "可" ? "可以" : word) + "。";
    }

    private static string? OneOf(string? raw, string field, params string[] words)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var json = JsonDocument.Parse(raw.Trim());
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(field, out var value)
                   && value.ValueKind == JsonValueKind.String && words.Contains(value.GetString()) ? value.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>R5: whether the text already points to the topic, the way the guide and <see cref="NearLine"/> write a title (《…》, "…").</summary>
    public static bool PointsTo(string text, string title) =>
        text.Contains("《" + title + "》", StringComparison.Ordinal) || text.Contains("\"" + title + "\"", StringComparison.Ordinal);

    /// <summary>R5: the pick may be off by one; the next nearest topics are named so the student is one click away from the right one.</summary>
    public static string NearLine(IReadOnlyList<string> titles) => titles.Count == 0 ? string.Empty : PromptLanguage.A(
        "要是问的不是这个，还有" + string.Concat(titles.Select(t => $"《{t}》")) + "，在左下角的「帮助」里。",
        "If that is not what you meant, see " + string.Join(" and ", titles.Select(t => $"\"{t}\"")) + " under Help at the bottom left.",
        "Jika bukan itu maksud anda, lihat " + string.Join(" dan ", titles.Select(t => $"\"{t}\"")) + " dalam Bantuan di kiri bawah.");

    /// <summary>Asked for a feature, and no page is surely the one: the closest ones by words, in place of nothing at all.</summary>
    public static string OnlyCloseLine(string asked, IReadOnlyList<string> titles) => PromptLanguage.A(
        $"使用说明里没有一篇正好写「{asked}」，所以我不编步骤。最接近的是" + string.Concat(titles.Select(t => $"《{t}》")) + "，在左下角的「帮助」里。",
        $"No page of the guide is exactly about \"{asked}\", so I will not make up steps. The closest are " + string.Join(", ", titles.Select(t => $"\"{t}\"")) + ", under Help at the bottom left.",
        $"Tiada topik panduan yang tepat tentang \"{asked}\", jadi saya tidak akan mereka-reka langkah. Yang paling hampir ialah " + string.Join(", ", titles.Select(t => $"\"{t}\"")) + ", dalam Bantuan di kiri bawah.");

    /// <summary>R6: the small line with an answer nobody checked against the guide; it claims nothing about the question.</summary>
    public static string MaybeLine(IReadOnlyList<string> titles) => PromptLanguage.A(
        "要是在问这个程序怎么用，以使用说明为准：" + string.Concat(titles.Select(t => $"《{t}》")) + "，在左下角的「帮助」里。",
        "If this is about how to use the app, go by the guide: " + string.Join(", ", titles.Select(t => $"\"{t}\"")) + ", under Help at the bottom left.",
        "Jika ini tentang cara menggunakan aplikasi, rujuk panduan: " + string.Join(", ", titles.Select(t => $"\"{t}\"")) + ", dalam Bantuan di kiri bawah.");

    /// <summary>Null when the answer is not of that shape or names a topic that was not offered (read strictly).</summary>
    // ---- out of all the topics (12-26)

    /// <summary>What stands for "no topic answers it" in the list of all of them.</summary>
    public static string NoTopic(bool chinese) => chinese ? "无" : "none";

    /// <summary>
    /// 12-26: a model that understands a sentence well enough picks out of all the topics by title and summary. In the students' own words ("so i can use it without wifi", 「点错了确认怎么办」)
    /// the topic was right 29 times in 32; out of the six nearest by words the right one was often not among them.
    /// </summary>
    public static string AllSystem(IReadOnlyList<GuideTopic> topics, bool chinese) => Plain((chinese
        ? "学生在自己的电脑上用一个学习程序，问的是这个程序本身。下面是使用说明的各篇，后面写了讲什么。挑出能回答这句话的那一篇。看学生想做什么、想知道什么，不要只看个别的词。都不合适就选「无」。\n\n{0}\n- 无：哪一篇都不回答它\n\n写成 JSON：{\"topic\": \"<照抄标题>\"}"
        : "A student uses a study program on their own computer and asks about the program itself. Below are the topics of its user guide, each with what it covers. Pick the one topic whose text answers the question. Think of what the student wants to do or know, not of single words. When none fits, pick \"none\".\n\n{0}\n- none: no topic answers it\n\nWrite JSON: {\"topic\": \"<the title just as it stands>\"}")
        .Replace("{0}", string.Join("\n", topics.Select(t => "- " + t.Title + (t.About.Length == 0 ? string.Empty : (chinese ? "：" : ": ") + t.About))), StringComparison.Ordinal));

    public static ConstrainedOutput AllOutput(IReadOnlyList<GuideTopic> topics, bool chinese)
    {
        var titles = topics.Select(t => t.Title).Append(NoTopic(chinese)).ToList();
        var gbnf = "root ::= \"{\\\"topic\\\": \\\"\" title \"\\\"}\"\ntitle ::= " + string.Join(" | ", titles.Select(t => "\"" + t.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\""));
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object> { ["topic"] = new Dictionary<string, object> { ["type"] = "string", ["enum"] = titles } },
            ["required"] = new[] { "topic" },
        });
        return new ConstrainedOutput(gbnf, schema, MaxTokens);
    }

    /// <summary>The title that was picked, "none" for no topic, null when it is not of the form.</summary>
    public static string? AllParse(string? raw, IReadOnlyList<GuideTopic> topics, bool chinese)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var json = JsonDocument.Parse(raw.Trim());
            var title = json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("topic", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            return title is not null && (title == NoTopic(chinese) || topics.Any(x => x.Title == title)) ? title : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static Choice? Parse(string? raw, IReadOnlyList<GuideTopic> topics)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var json = JsonDocument.Parse(raw.Trim());
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("about_app", out var about)) return null;
            if (about.ValueKind == JsonValueKind.False) return new Choice(false, string.Empty);
            if (about.ValueKind != JsonValueKind.True || !json.RootElement.TryGetProperty("topic", out var topic)
                || topic.ValueKind != JsonValueKind.String) return null;
            var title = topic.GetString() ?? string.Empty;
            return topics.Any(t => t.Title == title) ? new Choice(true, title) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
