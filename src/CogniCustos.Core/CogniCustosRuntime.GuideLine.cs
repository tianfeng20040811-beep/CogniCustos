using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-28: the one sentence of a guide page that answers the question, above the page. To "will it make a sound" the page as it is written was the whole answer, and the student had to find the line
/// in it. The model on this computer only gives the number of the sentence (0: none of them), and the engine says how sure it was; below that share the page stands alone as before. Tried on 31
/// questions: the 4B had 18 of 18 right above the share, the 2B 12 of 13. By the words that are shared the program itself had found the wrong sentence in half of them.
/// </summary>
internal static class GuideLine
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>From here on the sentence is shown; what a bigger model says of there being none is believed from <see cref="SureOfNone"/> on.</summary>
    public const double SureSmall = 0.45, Sure = 0.6, SureOfNone = 0.8;

    /// <summary>Without the page, which was shown just before, only a sentence it is surer of.</summary>
    public const double AloneSmall = 0.7, Alone = 0.8;

    /// <summary>"How do I …" is answered by the steps of the page, and one of them alone is no answer.</summary>
    public static readonly Regex AsksHow = new(@"^\W*(?:(?:so|and|ok|okay|hey|pls|please)\W+)*how\s+(?:do|can|should|would|to)\b|怎么(?!没|不|会|样)|如何|咋(?!没|不)|\bbagaimana\b", Loose);

    /// <summary>「会不会乱加」, "will it change my calendar by itself": what is found is put under To confirm first, and the page on confirming says so.</summary>
    public static readonly Regex AsksItself = new(@"(?:会不会|会|是不是会|不会)[^，,。？?]{0,6}(?:自己|直接|擅自|乱|随便|偷偷)[^，,。？?]{0,8}(?:加|写|记|改)[^，,。？?]{0,10}(?:吗|么|吧|[？?])?$|(?:会不会|会|能|是不是|可以)(?:自动|自己)(?:把|将)?[^，,。？?]{0,14}(?:加|写|记|放|存|录|导)(?:进|到|入)?[^，,。？?]{0,4}(?:日历|任务|日程)(?:里)?(?:吗|么|吧|嘛|[？?])*$|(?:邮件|邮箱|门户|图片|照片)[^，,。？?]{0,10}(?:会|能)(?:自动|自己)?(?:加|写|记|放|存)(?:进|到|入)[^，,。？?]{0,4}(?:日历|任务|日程)(?:里)?(?:吗|么|吧|嘛|[？?])*$|\b(?:will|do|does|can|could|would)\s+(?:you|u|it|the\s+(?:app|program|assistant))\s+(?:automatically|auto)\s+(?:add|put|save|import|write)\b[^?]{0,50}\b(?:calendar|schedule|tasks?)\b|会不会(?:乱|随便)?(?:加错|写错|记错|改错)|(?:加|写|记|改)之前会(?:先)?问|\b(?:will|does|would|can|could)\s+(?:it|the\s+(?:app|program|assistant))\s+(?:just\s+)?(?:add|put|write|change|move|mess)\b[^?]{0,40}\b(?:by\s+itself|on\s+its\s+own|without\s+(?:asking|my)|up\s+my\s+(?:calendar|schedule))\b|\b(?:does|will)\s+it\s+ask\s+(?:me\s+)?(?:first|before)\b", Loose);

    /// <summary>The sentences of a page, without its list numbers, headings and tables.</summary>
    public static IReadOnlyList<string> Sentences(string body) =>
        body.Replace("\r", string.Empty).Split('\n').Select(l => Regex.Replace(l.Trim(), @"^(?:\d+\.|[-*])\s+", string.Empty)).Where(l => l.Length > 0 && l[0] is not ('#' or '|'))
            .SelectMany(l => Regex.Split(l, @"(?<=[。！？])|(?<=[.!?])\s+(?=[A-Z""“*])")).Select(s => s.Trim()).Where(s => s.Length > 3).ToList();

    public static string System(bool chinese) => chinese
        ? "你把关于一个程序的问题和说明书里能回答它的那一句对上。写出能回答的那一句的编号。没有一句能回答，就写 0。"
        : "You match a question about a program with the sentence of its guide that answers it. Give the number of the one sentence that answers it. If no sentence answers it, give 0.";

    public static string User(string title, IReadOnlyList<string> lines, string question, bool chinese) =>
        (chinese ? $"说明书《{title}》：\n" : $"The guide page \"{title}\":\n") + string.Join("\n", lines.Select((l, i) => $"{i + 1}. {l}")) + (chinese ? "\n\n问题：" : "\n\nQuestion: ") + question.Trim();

    /// <summary>The number and the share it had; null when the answer is not of the form, or came without a share.</summary>
    public static (int N, double Sure)? Of(string? raw, int count) =>
        raw?.Split('\t') is [var said, var share] && Regex.Match(said, @"\d+") is { Success: true } n && int.Parse(n.Value, CultureInfo.InvariantCulture) is var at && at <= count
        && double.TryParse(share, NumberStyles.Float, CultureInfo.InvariantCulture, out var sure) ? (at, sure) : null;
}

public sealed partial class CogniCustosRuntime
{
    /// <summary>The sentence of the page that answers the question, and how sure the model is of it; no sentence when it says that none does. Null when it was not asked.</summary>
    private async Task<(string? Line, double Sure)?> PageLineAsync(string question, GuideHit topic, CancellationToken ct)
    {
        if (question.Trim().Length > GuidePick.MaxChars || topic.Language is not ("zh" or "en") || OnDevice.Reasoning(Models) is not IConstrainedModelProvider { HasReader: true }) return null;
        var lines = GuideLine.Sentences(topic.Body);
        if (lines.Count is < 2 or > 26) return null;
        var chinese = topic.Language == "zh";
        var raw = await SmallAsync("guide line", GuideLine.System(chinese), GuideLine.User(topic.Title, lines, question, chinese), PlanFacts.Form(lines.Count) with { TellsShare = true }, ct, TimeSpan.FromSeconds(12), counts: false).ConfigureAwait(false);
        return GuideLine.Of(raw, lines.Count) is var (n, sure) ? (n == 0 ? null : lines[n - 1], sure) : null;
    }

    /// <summary>
    /// 「能自己往里加词不」 right behind the page on quick cards: by its words it was the page on adding an entry. A short question that does not name the program again is asked of the page that was just shown as well,
    /// and that page stays when it has the sentence for it and the other has none, or is less sure of its own (12-28). Null: the page that was named is the one.
    /// </summary>
    private async Task<GuideHit?> LastPageAsync(string question, GuideHit named, CancellationToken ct)
    {
        if (_guidePage is not { } last || last.Id == named.Id || _turnNo - last.Turn > 1 || question.Trim().Length > (named.Language == "zh" ? 16 : 48) || NamesTheApp.IsMatch(question) || named.Id == GuidePick.NoPageId) return null;
        if (Manual.Topics(named.Language).FirstOrDefault(t => t.Id == last.Id) is not { } topic) return null;
        var stays = new GuideHit(topic.Id, topic.Language, topic.Title, topic.Body, named.Score, 0);
        if (await PageLineAsync(question, stays, ct).ConfigureAwait(false) is not ({ Length: > 0 }, >= 0.3 and var here)) return null;
        var there = await PageLineAsync(question, named, ct).ConfigureAwait(false);
        if (there is ({ Length: > 0 }, var sure) && sure >= here) return null;
        Log?.Invoke($"guide: {named.Id} was named, and the last page has the sentence: {stays.Id}");
        return stays;
    }
}

public static partial class FrameMessages
{
    /// <summary>The page was shown just before: only its sentence now.</summary>
    /// <summary>「会不会自己往日历里乱加」, "does it ask first": what waits, and what is done at once.</summary>
    public static string T443() => PromptLanguage.A(
        $"没有你点「{InterfaceNames.Confirm}」，新的东西不会写进日历。助手要加的，还有从邮件、图片里读到的，都先放在「待确认」。你自己说要改时间的，当场就改，可以撤销。",
        $"Nothing new goes into your calendar until you press \"{InterfaceNames.Confirm}\". What the assistant wants to add, and what it finds in mail or pictures, waits under To confirm. When you ask to move something yourself, it is moved at once, and you can undo it.",
        $"Tiada entri baharu ditulis ke dalam kalendar selagi anda belum menekan \"{InterfaceNames.Confirm}\". Perkara yang mahu ditambah oleh pembantu, serta yang ditemukan dalam e-mel atau gambar, menunggu pengesahan anda dahulu. Jika anda sendiri minta masa diubah, ia diubah serta-merta dan boleh dibuat asal.");

    public static string T442(string title, string line) => PromptLanguage.A($"使用说明《{title}》里有这一句：{line}", $"The guide topic \"{title}\" says: {line}", $"Topik panduan \"{title}\" menyatakan: {line}");
}
