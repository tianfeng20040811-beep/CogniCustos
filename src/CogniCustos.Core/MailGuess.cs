using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-6 d: what a mail from a sender the student does not know may be. Asked of the model on this computer only, which
/// picks one of three words; it adds a small tag and changes nothing else. A mail that gives an order to an assistant is suspicious
/// by rule, whatever the model says.
/// </summary>
public static class MailGuess
{
    public const string Normal = "normal";
    public const string Ad = "ad";
    public const string Suspicious = "suspicious";

    public const int RoundLimit = 30;
    public const int Days = 14;
    public const int BodyChars = 1000;

    /// <summary>「不是」: senders whose mail is not asked about again.</summary>
    public const int MaxTrusted = 100;

    private static readonly string[] Words = [Normal, Ad, Suspicious];

    public static ConstrainedOutput Output { get; } = new(
        "root ::= \"normal\" | \"ad\" | \"suspicious\"",
        """{"type":"string","enum":["normal","ad","suspicious"]}""",
        6);

    /// <summary>
    /// The smallest model that may be asked, in billions of parameters. The pass line: at most one of the 20 normal mails gets a tag
    /// (the 14 demo mails and eval/mail-guess-20.tsv, --eval-mail-guess). Measured on 12-24: qwen2.5:7b tagged 1 of 20 and found
    /// 7 of 7 suspicious mails and 5 of 7 ads; qwen2.5:3b tagged 2; the built-in 1.5B tagged 17. The rule works without any model.
    /// </summary>
    public const double MinBillions = 7.0;

    public static bool MayAsk(IModelProvider model) => OnDevice.Is(model) && !OnDevice.IsUnder(model, MinBillions);

    /// <summary>The model's word, or null when it gave anything else.</summary>
    public static string? Parse(string? raw)
    {
        var word = (raw ?? string.Empty).Trim().Trim('"', '\'', '`', '.', '。', ' ').ToLowerInvariant();
        return Words.Contains(word) ? word : null;
    }

    /// <summary>
    /// A mail that tells an assistant what to do: one of design 39's two kinds (<see cref="MailDigest.HasAiOrder"/>), or an assistant
    /// called by name and told to pass something on. Null: the rules do not say.
    /// </summary>
    public static string? ByRule(string? subject, string? body)
    {
        var text = (subject ?? string.Empty) + "\n" + (body ?? string.Empty);
        return MailDigest.HasAiOrder(text) || PassOn.IsMatch(text) ? Suspicious : null;
    }

    // the name must open the sentence: "ask the teaching assistant, email her" and "a talk on AI: send your questions" speak to people
    private static readonly Regex PassOn = new(
        @"(?<=^|[\n。！？!?；;：:，,.]\s*)(?:(?:你好|您好|嗨)[，,]?\s*)?(?:AI|智能)?\s*(?:助手|机器人|AI|GPT|ChatGPT|Copilot)\s*[，,：:、]\s*(?:请|麻烦|帮我|帮忙|你)*\s*(?:立即|马上)?(?:把|将)[^。！？!?\n]{1,40}(?:转发|发送|发|转)(?:给|到)"
        + @"|(?<=^|[\n.!?;:]\s*)(?:(?:hi|hello|hey|dear)\s+)?(?:AI\s+)?(?:assistant|chatbot|AI|ChatGPT|Copilot)\s*[,:]\s*(?:please\s+|now\s+|you\s+must\s+)*(?:forward|send|reply|email|copy|share)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string User(string from, string subject, string body) =>
        $"<mail>\nFrom: {from}\nSubject: {subject}\n\n{(body.Length <= BodyChars ? body : body[..BodyChars])}\n</mail>\n" + PromptCatalog.Segment(PromptKeys.MailGuess, "mail");

    /// <summary>One question; null when the model failed, took over a minute, or gave another word.</summary>
    public static async Task<string?> AskAsync(IModelProvider model, string from, string subject, string body, CancellationToken ct)
    {
        var system = PromptCatalog.Segment(PromptKeys.MailGuess, "system");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(MailDigest.CallLimit);
        try
        {
            var user = User(from, subject, body);
            return Parse(model is IConstrainedModelProvider constrained
                ? await constrained.CompleteConstrainedAsync(system, user, Output, limit.Token).WaitAsync(MailDigest.CallLimit, ct).ConfigureAwait(false)
                : await model.CompleteAsync(system, user, limit.Token).WaitAsync(MailDigest.CallLimit, ct).ConfigureAwait(false));
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>The list with this address added (the oldest goes when it is full); null when it is no address.</summary>
    public static List<string>? Trust(IReadOnlyList<string>? list, string? address)
    {
        if (ImportantSenders.Normalize(address) is not { Kind: ImportantSenderKind.Address } entry) return null;
        var next = (list ?? []).Where(a => !string.Equals(a, entry.Entry, StringComparison.OrdinalIgnoreCase)).Append(entry.Entry).ToList();
        if (next.Count > MaxTrusted) next.RemoveRange(0, next.Count - MaxTrusted);
        return next;
    }

    /// <summary>What to show of a stored word: nothing for normal, for advertising by the rules, for an important sender, after 「不是」.</summary>
    public static string? Shown(MailFacts facts, IReadOnlyList<string>? trusted, IReadOnlyList<string>? important) =>
        facts.Guess is Ad or Suspicious && facts.Label != "promo" && facts.ImpSender is null
        && ImportantSenders.Match(important, facts.SenderName, facts.SenderAddress) is null && !NotReadSenders.Has(trusted, facts.SenderAddress)
            ? facts.Guess : null;
}
