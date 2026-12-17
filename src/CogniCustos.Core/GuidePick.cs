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
    /// R5 when the rules and the words put the same topic first (12-17 ruling, coordinator): a topic is named under the answer only with
    /// at least this share of the first one's score by words, and with none the line is left out. Named regardless, the next two were mostly
    /// unrelated: of 300 guide questions whose own topic came first, the second reached half the first's score in 98 and the third in 25,
    /// and "提醒怎么关掉" named the check before the cloud and the notices from mail. In English, where scores are lower and closer, the share
    /// still names some unrelated ones ("how do I turn off reminders": the same two, through "turn" and "off"); a floor of 6 took away as many
    /// useful ones ("how do I add an event": from a picture, by chatting) and was withdrawn (12-17, line C; left to Fable).
    /// </summary>
    public const double NearShare = 0.5;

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
        if (answer == "depends") return chinese ? "要看情况。" : "It depends.";
        if (answer != "yes") return string.Empty;
        if (!chinese) return "Yes.";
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
        "If that is not what you meant, see " + string.Join(" and ", titles.Select(t => $"\"{t}\"")) + " under Help at the bottom left.");

    /// <summary>R6: the small line with an answer nobody checked against the guide; it claims nothing about the question.</summary>
    public static string MaybeLine(IReadOnlyList<string> titles) => PromptLanguage.A(
        "要是在问这个程序怎么用，以使用说明为准：" + string.Concat(titles.Select(t => $"《{t}》")) + "，在左下角的「帮助」里。",
        "If this is about how to use the app, go by the guide: " + string.Join(", ", titles.Select(t => $"\"{t}\"")) + ", under Help at the bottom left.");

    /// <summary>Null when the answer is not of that shape or names a topic that was not offered (read strictly).</summary>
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
