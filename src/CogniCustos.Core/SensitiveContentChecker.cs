using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One detected value: its kind, where it is, and the value itself (the part that is secret).</summary>
public sealed record SensitiveSpan(string Kind, int Start, int Length, string Value);

/// <summary>
/// The local gatekeeper. Runs entirely on the device: deterministic rules first,
/// then (optionally) a local model for a second opinion. Nothing it sees leaves the
/// machine, and it never rewrites the text silently — it reports and lets the human
/// decide.
/// </summary>
public sealed class SensitiveContentChecker : ISensitiveContentChecker
{
    /// <summary>How much of the text the model sees (the rules above see all of it).</summary>
    public const int MaxCheckedChars = 4000;

    private static readonly (string Name, Regex Pattern)[] Rules =
    {
        ("email", new Regex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.Compiled)),
        // 12-25: "+60 12-345 6789" and "139 0000 0000" are written as often as the numbers without a space
        ("phone", new Regex(@"(?<!\d)(?:\+?60[-\s]?|0)1[0-9][-\s]?\d{3,4}[-\s]?\d{4}(?!\d)", RegexOptions.Compiled)),
        ("phone_cn", new Regex(@"(?<!\d)(?:\+?86[-\s]?)?1[3-9]\d[-\s]?\d{4}[-\s]?\d{4}(?!\d)", RegexOptions.Compiled)),
        // No leading \b here: CJK characters are word characters in .NET, so \b before
        // 学号 never matches ("…的学号…" has a word char on both sides).
        // 12-25: "my matric number is 123456", "student number: 123456", "nombor matrik saya ialah 123456" have more words in between than 学号 has
        ("student_id", new Regex(@"(?i)(?:matric(?:ulation)?(?![a-z])|matrik(?![a-z])|student\s*(?:id|number|no)(?![a-z])|学号|學號)(?:[\s.:：=#]*(?:number|num|no|card|id|nombor|saya|号码?|is|was|ialah|adalah|是|为|為)(?![a-z]))*\D{0,6}(?<v>\d{6,10})(?!\d)", RegexOptions.Compiled)),
        ("api_key", new Regex(@"(?i)\b(?:sk-[A-Za-z0-9]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|AKIA[0-9A-Z]{16})\b", RegexOptions.Compiled)),
        ("private_key", new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY-----|$)", RegexOptions.Compiled)),
        // A label, then a separator, then a credential-looking token. The old rule put \b around
        // 密码, which never matches inside a Chinese sentence ("我的密码是 abcd1234": 的 and 密 are
        // both word characters). English needs ":"/"=" or "is", so "password policy" is not a hit;
        // Chinese needs an ASCII-looking token, so "密码学是一门学科" is not one either.
        // Design 26, R25: a meeting's "Passcode: 482913" is one too ("meeting password" already was); "passcode policy" is not.
        ("password", new Regex(@"(?i)(?:(?<![A-Za-z])(?:password|passwd|pwd|passcode)(?:\s*[:=：]\s*|\s+(?:is|was)\s+)|(?:密码|口令|密碼)\s*(?:是|为|為|:|：|=)?\s*)(?<v>[A-Za-z0-9!@#$%^&*._+\-=]{4,})", RegexOptions.Compiled)),
        ("otp", new Regex(@"(?i)(?:(?<![A-Za-z])otp\s*[:=：]?\s*|(?:验证码|驗證碼)\s*(?:是|为|為|:|：)?\s*)(?<v>\d{4,8})(?!\d)", RegexOptions.Compiled)),
        ("card", new Regex(@"(?<!\d)(?:\d[ -]?){15,19}(?!\d)", RegexOptions.Compiled)),
        ("ic_number", new Regex(@"(?<!\d)\d{6}[- ]?\d{2}[- ]?\d{4}(?!\d)", RegexOptions.Compiled)),
    };

    private readonly IModelRouter _models;
    private readonly Func<bool> _useModel;
    private DateTimeOffset? _warmAt;

    /// <summary>The local model looks at most this much of what the student typed (design 05, K2).</summary>
    public const int ScreenChars = 400;
    public static readonly TimeSpan ScreenLimitWarm = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan ScreenLimitCold = TimeSpan.FromSeconds(25);
    public static readonly TimeSpan WarmWindow = TimeSpan.FromMinutes(4);

    public SensitiveContentChecker(IModelRouter models, bool useModel = false) : this(models, () => useModel) { }

    public SensitiveContentChecker(IModelRouter models, Func<bool> useModel)
    {
        _models = models;
        _useModel = useModel;
    }

    public TimeSpan WarmLimit { get; set; } = ScreenLimitWarm;
    public TimeSpan ColdLimit { get; set; } = ScreenLimitCold;
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    private static readonly string[] Categories = ["password", "id_number", "contact", "bank", "health", "other"];

    /// <summary>K4: one line, NO or YES:category; anything else is null (not done). Read strictly.</summary>
    public static (bool Flagged, string? Category)? ParseVerdict(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply)) return null;
        var line = reply.Replace("\r", "").Split('\n')[0].Trim().TrimStart('"', '\'', '*', '`', ' ', '“').Trim();
        var upper = line.ToUpperInvariant();
        if (upper.StartsWith("NO") && (upper.Length == 2 || !char.IsLetter(upper[2]))) return (false, null);
        if (upper.StartsWith("YES") && (upper.Length == 3 || !char.IsLetter(upper[3])))
        {
            var lower = line.ToLowerInvariant();
            var found = Categories.Select(c => (c, At: lower.IndexOf(c, StringComparison.Ordinal))).Where(x => x.At >= 0)
                .OrderBy(x => x.At).Select(x => x.c).FirstOrDefault();
            if (found is null && lower.Contains("bank")) found = "bank";
            return (true, found ?? "other");
        }
        if (line.StartsWith("否") || line.StartsWith("没有")) return (false, null);
        if (line.StartsWith("是")) return (true, "other");
        return null;
    }

    /// <summary>
    /// K2–K5: the model on this computer looks at the first 400 characters of what the student typed,
    /// within 8 seconds when it ran lately and 25 otherwise. Never a cloud model, a hosted name or another computer.
    /// </summary>
    public async Task<ScreenOutcome> ScreenAsync(string text, CancellationToken ct = default)
    {
        var model = OnDevice.Reasoning(_models);
        if (model is null) return new ScreenOutcome(ScreenKind.NoLocalModel, null, null, 0, 0);
        text ??= string.Empty;
        var part = text.Length <= ScreenChars ? text : ClipSafely(text, ScreenChars);
        var warm = _warmAt is { } at && Clock() - at <= WarmWindow;
        var limit = warm ? WarmLimit : ColdLimit;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(limit);
        try
        {
            var reply = await model.CompleteAsync(PromptCatalog.Segment(PromptKeys.GuardPrivacy, "system"),
                PromptCatalog.Segment(PromptKeys.GuardPrivacy, "question") + "\n" + part, stop.Token)
                .WaitAsync(limit, ct).ConfigureAwait(false);
            var ms = (int)clock.ElapsedMilliseconds;
            if (ParseVerdict(reply) is not { } verdict) return new ScreenOutcome(ScreenKind.Failed, null, model.Id, ms, part.Length);
            _warmAt = Clock();
            if (verdict.Flagged) return new ScreenOutcome(ScreenKind.Flagged, verdict.Category, model.Id, ms, part.Length);
            return new ScreenOutcome(part.Length < text.Length ? ScreenKind.TooLong : ScreenKind.Clean, null, model.Id, ms, part.Length);
        }
        catch (Exception) when (!ct.IsCancellationRequested && (clock.Elapsed >= limit || stop.IsCancellationRequested))
        {
            stop.Cancel(); // nothing keeps running in the background
            return new ScreenOutcome(ScreenKind.TimedOut, null, model.Id, (int)clock.ElapsedMilliseconds, part.Length);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return new ScreenOutcome(ScreenKind.Failed, null, model.Id, (int)clock.ElapsedMilliseconds, part.Length);
        }
    }

    /// <summary>The fixed sentence used to load the local model (design 05, K13). It holds nothing the student wrote.</summary>
    public const string WarmUpText = "The weather is nice today.";

    /// <summary>
    /// Design 05, K13: let the local model answer one fixed sentence so the first real check is warm.
    /// True when it gave a verdict (the warm clock then starts); false with no local model, a timeout or a failure.
    /// </summary>
    public async Task<bool> WarmUpAsync(CancellationToken ct = default)
    {
        var outcome = await ScreenAsync(WarmUpText, ct).ConfigureAwait(false);
        return outcome.Kind is ScreenKind.Clean or ScreenKind.Flagged or ScreenKind.TooLong;
    }

    /// <summary>The rules alone: no model is asked (the gateway's preview, design 05 K2).</summary>
    public static SensitiveCheckResult CheckRules(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return SensitiveCheckResult.Clean(text ?? "");
        var reasons = RuleReasons(text);
        return new SensitiveCheckResult(reasons.Count > 0, reasons, Redact(text));
    }

    private static List<string> RuleReasons(string text)
    {
        var reasons = new List<string>();
        foreach (var (name, pattern) in Rules)
        {
            var m = pattern.Match(text);
            if (m.Success) reasons.Add($"{name}: {Mask(m.Value)}");
        }
        return reasons;
    }

    public async Task<SensitiveCheckResult> CheckAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return SensitiveCheckResult.Clean(text ?? "");

        var reasons = RuleReasons(text);
        var looked = false;

        // the second opinion stays on the device and runs only when the rules found nothing (K1, K3)
        if (reasons.Count == 0 && _useModel())
        {
            var outcome = await ScreenAsync(text, ct).ConfigureAwait(false);
            if (outcome.Kind == ScreenKind.Flagged) reasons.Add("local-model: " + outcome.Category);
            looked = outcome.Kind is ScreenKind.Flagged or ScreenKind.Clean or ScreenKind.TooLong;
        }

        var redacted = Redact(text);
        return new SensitiveCheckResult(reasons.Count > 0, reasons, redacted) { ModelLooked = looked };
    }

    /// <summary>
    /// Where each match begins and its value ends: a cut between "学号" and the number would leave a
    /// number the rules no longer recognise.
    /// </summary>
    public static IReadOnlyList<(int Start, int End)> Ranges(string text)
    {
        var ranges = new List<(int, int)>();
        foreach (var (_, pattern) in Rules)
        {
            foreach (Match match in pattern.Matches(text))
            {
                var value = match.Groups["v"];
                ranges.Add((match.Index, value.Success ? value.Index + value.Length : match.Index + match.Length));
            }
        }

        return ranges;
    }

    /// <summary>
    /// The first <paramref name="length"/> characters, never cutting through a labelled value: half a
    /// value would slip past the rules and leave the device without a question.
    /// </summary>
    public static string ClipSafely(string text, int length)
    {
        if (text.Length <= length) return text;
        var cut = length;
        var ranges = Ranges(text);
        for (var moved = true; moved;)
        {
            moved = false;
            foreach (var (start, end) in ranges)
                if (start < cut && end > cut) (cut, moved) = (start, true);
        }

        return text[..cut] + "…";
    }

    /// <summary>
    /// Every detected value, in text order, without overlaps (when two rules hit the same
    /// characters, the earlier and then the longer match wins). Where a rule has a label (学号,
    /// 密码), only the value after the label counts, so redaction keeps the label readable.
    /// </summary>
    public static IReadOnlyList<SensitiveSpan> Find(string text)
    {
        if (string.IsNullOrEmpty(text)) return [];

        var all = new List<SensitiveSpan>();
        foreach (var (name, pattern) in Rules)
        {
            foreach (Match m in pattern.Matches(text))
            {
                var v = m.Groups["v"];
                var (start, length) = v.Success ? (v.Index, v.Length) : (m.Index, m.Length);
                if (length > 0) all.Add(new SensitiveSpan(name, start, length, text.Substring(start, length)));
            }
        }

        var kept = new List<SensitiveSpan>();
        var end = -1;
        foreach (var span in all.OrderBy(s => s.Start).ThenByDescending(s => s.Length))
        {
            if (span.Start < end) continue;
            kept.Add(span);
            end = span.Start + span.Length;
        }

        return kept;
    }

    /// <summary>What a detected value becomes in the redacted text. Plain words a model understands.</summary>
    public static string Placeholder(string kind) => kind switch
    {
        "student_id" => "[STUDENT_ID]",
        "email" => "[EMAIL]",
        "phone" or "phone_cn" => "[PHONE]",
        "api_key" => "[API_KEY]",
        "private_key" => "[PRIVATE_KEY]",
        "password" => "[PASSWORD]",
        "otp" => "[CODE]",
        "card" => "[CARD_NUMBER]",
        "ic_number" => "[ID_NUMBER]",
        _ => "[REDACTED]",
    };

    /// <summary>
    /// The text that goes out when the user chooses "send redacted": every detected value is
    /// replaced by its placeholder, nothing of it is kept (the preview mask keeps two characters
    /// at each end, which is fine on screen but would still leak part of a number). Not truncated.
    /// </summary>
    public static string RedactForSending(string text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;

        var result = new System.Text.StringBuilder(text);
        foreach (var span in Find(text).OrderByDescending(s => s.Start))
        {
            result.Remove(span.Start, span.Length);
            result.Insert(span.Start, Placeholder(span.Kind));
        }

        return result.ToString();
    }

    /// <summary>What the text would look like with the detected spans masked. Shown to the user, never sent silently.</summary>
    public static string Redact(string text)
    {
        var result = text;
        foreach (var (_, pattern) in Rules)
            result = pattern.Replace(result, m => Mask(m.Value));
        return result.Length <= 600 ? result : result[..600] + "…";
    }

    /// <summary>
    /// Only the last two characters stay visible ("******32"). The masked form can travel on —
    /// a tool result the chat loop resends to the model, the outbound audit — and keeping the
    /// first two as well would leave half of an eight-digit student number readable.
    /// </summary>
    private static string Mask(string value)
    {
        if (value.Length <= 4) return new string('*', value.Length);
        return new string('*', Math.Min(10, value.Length - 2)) + value[^2..];
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
