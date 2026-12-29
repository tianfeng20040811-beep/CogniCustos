using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, from unseen conversations: English as it is spoken on a Malaysian campus. "tmr got class or not" opened a guide page and "my quiz when ah" got "I don't have any information about your quiz"
/// with the quiz in the calendar. The sentence is put into the words the calendar rules read; anything else stays as it was typed. Also here: an hour with a dot and no am or pm ("move it to 4.30").
/// </summary>
internal static class LocalEnglish
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Day = @"(?:today|tdy|tonight|tomorrow|tmrw?|tmw|2moro|(?:on\s+)?(?:(?:this|next|coming)\s+)?(?:week(?:end)?|mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:r(?:s(?:day)?)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)|(?:on\s+)?(?:the\s+)?\d{1,2}(?:st|nd|rd|th))";

    private static readonly Regex
        Head = new(@"^\s*(?:(?:eh|oi|wah|walao|walau|aiyo|aiya|haiya|alamak|bro|sis|boss|weh|wei)\b[,!.\s]*)+", Loose),
        Particles = new(@"(?:[\s,]*(?<!\b(?:in|at|to|from|la)\s)\b(?:ah|ar|arh|eh|huh|leh|lah|la|lor|meh|hor|wor|mah)\b)+[\s?!.~]*$", Loose),
        // these ask ("moved to Friday ah?" = has it been moved?); lah, lor, leh, wor, mah do not
        Asking = new(@"[\s,]*(?<!\b(?:in|at|to|from|la)\s)\b(?:ah|ar|arh|huh|meh|hor)\b(?:[\s,]*\b(?:lah|la|lor|leh|wor|mah)\b)*[\s?!.~]*$", Loose),
        OrNot = new(@"[\s,]*\b(?:or\s+not|anot|or\s+no)\b[\s?!.~]*$", Loose),
        Got = new(@"^\s*(?:(?<d>" + Day + @")\s+)?(?:(?:do\s+)?(?:i|we)\s+)?(?:(?<d>" + Day + @")\s+)?(?:got|have)\s+(?:any\s+)?(?!to\b)(?<x>[^,?\n]{2,40}?)\s*$", Loose),
        When = new(@"^\s*(?<x>[^,?\n]{2,40}?)\s+(?:is\s+|will\s+be\s+)?(?<q>when|what\s+time|which\s+day|what\s+day|where)(?:\s+(?<due>due|is\s+it|starts?|starting|is))?\s*$", Loose),
        Left = new(@"^\s*(?<x>[^,?\n]{2,40}?)\s+(?:(?:still|got|have)\s+)*how\s+many\s+(?:more\s+)?days(?:\s+(?:left|more|to\s+go|again))?\s*$", Loose),
        Mine = new(@"^(?:my|our|the)\s", Loose),
        Later = new(@"(?<!\b(?:hours?|minutes?|mins?|days?|weeks?|bit|little|much|sometime|or)\s)\blater\s+(?:at\s+)?(?=(?:\d{1,2}(?:[:.]\d{2})?\s*[ap]\.?m|\d{1,2}[:.]\d{2})\b)", Loose),
        SaysDay = new(@"\b" + Day + @"\b", Loose),
        HasOne = new(@"(?<=(?:\d\s*[ap]\.?m\.?|\d[:.]\d{2}|\b" + Day + @"))\s+(?:(?:i|we)\s+)?got\s+(?:an?\s+)?(?!to\b)(?=[a-z])", Loose),
        Moves = new(@"\b(?:move|push|shift|bring|postpone|delay|reschedule|change|swap|switch|make|put\s+(?:it|the|my)|do\s+(?:it|the|my))\b", Loose),
        Dot = new(@"(?<=\b(?:to|at|from|until|till|by|around|about)\s)(?<h>1[0-2]|[1-9])\.(?<m>[0-5][05])(?![\d.]|\s*(?:[ap]\.?m\b|%|/|(?:hours?|hrs?|marks?|points?|credits?|pages?|km|kg|out)\b))", Loose),
        NoClock = new(@"\b(?:room|venue|place\s+of|c?gpa|grades?|scores?|marks?|version|ver|chapter|section|figure|fig|table|price|rate|average|mean|ringgit|rm)\b", Loose);

    /// <summary>"eh the midterm count how much ah" without the small words in front and behind.</summary>
    public static string Bare(string message) => message.Length > 140 || message.Contains('\n') || message.Any(SearchTerms.IsCjk) ? message
        : Particles.Replace(Head.Replace(message, string.Empty), string.Empty) is { Length: > 2 } bare && bare.Length < message.Length ? bare.Trim() : message;

    public static string Plainly(string message, IReadOnlyList<string> known)
    {
        if (message.Length > 90 || message.Contains('\n') || message.Any(SearchTerms.IsCjk)) return message;
        var said = NoClock.IsMatch(message) ? message : Dot.Replace(message, m => $"{m.Groups["h"].Value}:{m.Groups["m"].Value}");
        var body = Head.Replace(said, string.Empty);
        var orNot = OrNot.IsMatch(body);
        var plain = Particles.Replace(OrNot.Replace(body, string.Empty), string.Empty).TrimEnd(' ', '?', '!', '.', '~');
        var spoken = orNot || Particles.IsMatch(body);
        if (spoken || said.TrimEnd().EndsWith('?'))
        {
            if (Got.Match(plain) is { Success: true } got) return $"do I have {got.Groups["x"].Value}{(got.Groups["d"].Success ? " " + got.Groups["d"].Value : string.Empty)}?";
            if (Left.Match(plain) is { Success: true } left) return $"how many days left for {left.Groups["x"].Value}?";
        }

        if (When.Match(plain) is { Success: true } when && when.Groups["x"].Value is var thing && (Mine.IsMatch(thing) || known.Any(k => k.Contains(thing, StringComparison.OrdinalIgnoreCase))))
        {
            var name = Mine.IsMatch(thing) ? thing : "the " + thing;
            var word = when.Groups["q"].Value.ToLowerInvariant();
            return word == "where" ? $"where is {name}?" : word.StartsWith("what t", StringComparison.Ordinal) ? $"what time is {name}?" : $"when is {name}{(when.Groups["due"].Value.StartsWith("due", StringComparison.OrdinalIgnoreCase) ? " due" : string.Empty)}?";
        }

        // "eh later 6pm got dinner with Miro lah": the day and the hour are read without the small words
        var rest = orNot ? said : HasOne.Replace(Particles.Replace(body, string.Empty), " ");
        if (!SaysDay.IsMatch(rest) && !Moves.IsMatch(rest)) rest = Later.Replace(rest, "today at ");
        if (!orNot && Asking.IsMatch(body) && !MoveAsked.Orders(body)) rest = rest.TrimEnd(' ', '?', '!', '.', '~') + ", right?";
        return rest != said && (SaysDay.IsMatch(rest) || rest.Any(char.IsAsciiDigit)) ? rest.Trim() : said;
    }
}
