using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-27: 「小组会提前一小时开始，提前半小时结束」, "starts an hour earlier and ends half an hour later": the start and the end each move by a length of their own. Read by the program from the
/// words as they were typed, since both the rules and the small model kept one of the two lengths and lost the other.
/// </summary>
internal static class BothEnds
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Zh = @"(?<d>提前|提早|往前[提挪]?|早|推迟|推后|延后|延迟|往后[推挪延]?|晚)(?:了)?(?<n>(?:半|[一两二三四五六]|\d+(?:\.\d+)?)个?半?(?:小时|钟头|钟(?![点表头]))|(?:\d+|[一二三四五十]{1,3})分钟|一刻钟|[一三]刻)";
    private const string En = @"(?:by\s+)?(?<n>(?:an?|one|two|three|\d+(?:\.\d+)?)\s*(?:-\s*)?(?:hours?|hrs?|h|minutes?|mins?)(?:\s+and\s+a\s+half)?|half\s+an?\s+hour|half\s+hour)\s+(?<d>earlier|sooner|early|later|late)\b";
    private const string ZhBegins = "(?:集合|开始|开工|开场|开门|上课|上班|到岗|到场|报到|入场|出发)", ZhEnds = "(?:结束|收工|下课|下班|散场|放学|散会|打烊|关门|收摊)", ZhLink = @"(?:时间)?(?:也|都|就|要|得|会|是|跟着)*";

    private static readonly Regex
        Begins = new(ZhBegins + ZhLink + Zh + "|" + Zh + "(?:就|再|才)?" + ZhBegins + @"|\b(?:start(?:s|ing)?|begin(?:s|ning)?|open(?:s|ing)?|meet(?:s|ing)?(?:\s+up)?)\s+(?:(?:is|are|at|also|too|now)\s+)*" + En, Loose),
        Finishes = new(ZhEnds + ZhLink + Zh + "|" + Zh + "(?:就|再|才)?" + ZhEnds + @"|\b(?:end(?:s|ing)?|finish(?:es|ing)?|done|over|wrap(?:s|ping)?(?:\s+up)?|clos(?:e|es|ing))\s+(?:(?:is|are|also|too|now|up)\s+)*" + En, Loose),
        Alone = new(Zh + "|" + En, Loose), Back = new("^(?:提前|提早|往前.?|早|earlier|sooner|early)$", Loose);

    /// <summary>By how many minutes the start and the end move; null when the words do not say both.</summary>
    public static (int Start, int End)? Of(string? said)
    {
        if (said is not { Length: > 6 and <= 160 }) return null;
        // the start first: 「开始提前一小时结束提前半小时」
        var begins = Begins.Match(said);
        var rest = begins.Success ? said.Remove(begins.Index, begins.Length).Insert(begins.Index, "，") : said;
        if (Finishes.Match(rest) is not { Success: true } ends) return null;
        if (!begins.Success)
        {
            // "move it an hour earlier, it also finishes half an hour earlier": the first length is of the start
            rest = rest.Remove(ends.Index, ends.Length).Insert(ends.Index, "，");
            begins = Alone.Match(rest);
            if (!begins.Success || Alone.Matches(rest).Count > 1) return null;
        }
        else if (Alone.Matches(rest).Count > 1) return null;

        return By(begins) is { } a && By(ends) is { } b ? (a, b) : null;
    }

    private static int? By(Match m) => SaidInFull.LengthsOf(Regex.Replace(m.Groups["n"].Value, "([一三])刻(?!钟)", x => x.Groups[1].Value == "一" ? "15分钟" : "45分钟")).ToList() is [> 0 and < 600 and var minutes] ? Back.IsMatch(m.Groups["d"].Value) ? -minutes : minutes : null;
}
