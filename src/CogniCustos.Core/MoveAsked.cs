using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 63, A1 (12-25): a sentence that speaks of a move and ends as a question, and is no order. 「小组会改到周六了吧」 and "group meeting moved to Friday ah?" ask whether it was moved;
/// the calendar was changed by them. Asking whether it may be moved (「改到周五好吗」, "can we move it to Friday?") is another thing and goes on as before.
/// </summary>
public static class MoveAsked
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex
        Moves = new(@"[改换挪推延调移]|提前|\b(?:mov(?:e[ds]?|ing)|chang(?:e[ds]?|ing)|push(?:e[ds])?|shift(?:ed|s)?|resched\w+|postpon\w+|delay(?:ed|s)?|switch(?:ed|es)?|bump(?:ed)?|swapp?(?:ed)?|brought)\b", Loose),
        // ", right?", 「，对吧」 behind the clause it is about
        Tag = new(@"[，,]\s*(?:(?:right|correct|is\s+it|isn['’]?t\s+it|izzit|hor|ah|huh)\s*[?!.~]*|(?:yes|no|yeah)\s*\?+|(?:对吧|是吧|对不对|对吗|是吗|没错吧|是不是)\s*[?？。]*)\s*$", Loose),
        EndsAsked = new(@"[?？]\s*$|(?:了吧|对吧|是吧|对不对|对吗|是吗|没错吧|了没有?|吗|么)\s*[?？。!！]*\s*$|\b(?:right|isn['’]?t\s+it|is\s+it|izzit|correct|or\s+not|anot|ah|ar|arh|meh|hor|huh|kah|ke|kan)\s*[?!.~]*\s*$", Loose),
        // 「请问…」, 「我想问…」, 「帮我确认…」 order nothing (A4): a verb of moving has to go with the word
        OrderZh = new(@"把|将(?!来|近|要)|(?:帮我?|请|麻烦你?|劳烦|给我|替我)\s*(?:把|将|改|挪|换|调|推|延|移|提前)|要不|不如|干脆|就改|改成吧|我(?:想|要)(?:把|改|挪|换|调|推|延)", RegexOptions.CultureInvariant),
        // "change to Friday already ah?" asks whether it was; "so the quiz will be moved to next week ah?" whether it will be
        Already = new(@"\b(?:already|liao|dy|edi)\b", Loose), MayBeMoved = new(@"\b(?:will|would|might|may)\s+(?:be|get)\b", Loose),
        OrderEn = new(@"^\W*(?:(?:eh|ok(?:ay)?|so|and|hey|hi|then|no|nah|nope|sorry|wait|actually|also|btw|just|oh|bro|alright|well|hmm+)\b[\s,.!]*)*(?:move|push|shift|change|postpone|reschedule|bring|swap|switch|make|delay|put|set|let['’]?s|extend|shorten|bump)\b"
            + @"|\b(?:please|pls|plz|help\s+me|why\s+don['’]?t|let['’]?s|i\s+(?:want|need|would\s+like)|i['’]d\s+like|tolong|boleh)\b", Loose),
        // whether it may be, or when, how, what: not whether it was
        MayZh = new("能|可以|可不可|行吗|行不行|好吗|好不好|怎么|如何|要不要|该不该|会不会|合适|方便|几点|几号|哪天|哪一天|什么|多少|多久|为什么|谁|成吗", RegexOptions.CultureInvariant),
        MayEn = new(@"\b(?:can|could|may|might|shall|should|will|would|ok(?:ay)?|possible|how|what|when|which|why|who|where|if|good|fine|alright|better)\b", Loose),
        // 「小组会改到周六吧？」 is nearer to a wish, and still not said for certain
        WishAsked = new(@"吧\s*[?？]\s*$", RegexOptions.CultureInvariant),
        ToZh = new(@"(?:改|换|挪|移|推|调|延|迟|提前|拖)(?:期|动)?(?:到|成|在|去|至)\s*(?<w>[^，,。；;？?！!\n]{1,16}?)(?:了|吧|吗|么|对吧|是吧|对不对|对吗|是吗|没错吧|没有?|啊|呀|的)*\s*(?:[，,]\s*(?:对吧|是吧|对不对|对吗|是吗|没错吧|是不是)\s*)?[?？。!！]*\s*$", RegexOptions.CultureInvariant),
        ToEn = new(@"\bto\s+(?<w>[^,;?!\n]{2,30}?)(?:[\s,]+(?:already|now|liao|dy|edi|right|is\s+it|izzit|isn['’]?t\s+it|correct|or\s+not|anot|ah|ar|arh|meh|hor|huh|kah|ke|kan|lah|la|lor))*\s*[?!.~]*\s*$", Loose);

    /// <summary>It asks whether something was moved: nothing is changed, and the program says how it stands.</summary>
    public static bool Whether(string? text)
    {
        var said = (text ?? string.Empty).Trim();
        if (said.Length is < 4 or > 100 || said.Contains('\n')) return false;
        var tag = Tag.Match(said);
        if (!tag.Success && !EndsAsked.IsMatch(said) || !tag.Success && WishAsked.IsMatch(said) && !EndsAsked.IsMatch(said.TrimEnd('?', '？', ' '))) return false;
        var body = tag.Success ? said[..tag.Index] : said;
        // the move and the question stand in one clause: 「小组会改到四点，来得及打球吗？」 orders the first
        var clause = body[(body.LastIndexOfAny(['，', ',', '。', '；', ';', '!', '！']) + 1)..];
        return Moves.IsMatch(clause) && !Orders(body) && !(clause.Any(SearchTerms.IsCjk) ? MayZh : MayEn).IsMatch(clause);
    }

    /// <summary>Nothing is written at once for it: it asks, or it is a wish with a question mark.</summary>
    public static bool Doubtful(string? text) => Whether(text) || WhetherWill(text) || WishAsked.IsMatch((text ?? string.Empty).Trim()) && !Orders(text!);

    /// <summary>"so the quiz will be moved to next week ah?": whether it will be, which nothing here can tell.</summary>
    public static bool WhetherWill(string? text) => (text ?? string.Empty).Trim() is { Length: > 4 and <= 100 } said && !said.Contains('\n') && MayBeMoved.IsMatch(said) && Moves.IsMatch(said) && (Tag.IsMatch(said) || EndsAsked.IsMatch(said));

    /// <summary>「帮我把…」, "move the …", "please …": ordered, whatever the sentence ends with.</summary>
    public static bool Orders(string text) => text.Any(SearchTerms.IsCjk) ? OrderZh.IsMatch(text) : OrderEn.IsMatch(text) && !Already.IsMatch(text);

    /// <summary>The day or hour the sentence speaks of, in the words typed ("Friday", 「四点」); null when it says none.</summary>
    public static string? ToWhen(string text) => (text.Any(SearchTerms.IsCjk) ? ToZh : ToEn).Match(text.Trim()) is { Success: true } m ? m.Groups["w"].Value.Trim() : null;
}
