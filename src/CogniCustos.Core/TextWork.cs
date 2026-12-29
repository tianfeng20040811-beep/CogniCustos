using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 57, R4 and R12: what the program does itself with a text the student wants back in another form. Words put in place of others (a date beside a
/// weekday goes with it), and a sentence or an item of a list left out, need no model: on 12-17 the 3B and the 7B changed 周六 to 周日 and left 2026-12-19
/// beside it, and gave a letter back whole when its last sentence was to go. And which language a translation goes into.
/// </summary>
public static class TextWork
{
    private const RegexOptions Plain = RegexOptions.CultureInvariant, NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // ---- which language -------------------------------------------------------------------------------------------------------------------------

    private static readonly (Regex Named, string Name)[] Languages =
    [
        (new(@"英文|英语|译英|\benglish\b|\binggeris\b", NoCase), "英文"),
        (new(@"中文|汉语|华语|简体|译中(?!文)|\b(?:chinese|mandarin)\b|\bbahasa\s+cina\b", NoCase), "中文"),
        (new(@"马来[文语]|\b(?:malay|melayu)\b", NoCase), "马来文"),
        (new(@"日[文语]|\bjapanese\b", NoCase), "日文"),
        (new(@"韩[文语]|\bkorean\b", NoCase), "韩文"),
        (new(@"法[文语]|\bfrench\b", NoCase), "法文"),
        (new(@"德[文语]|\bgerman\b", NoCase), "德文"),
        (new(@"西班牙[文语]|\bspanish\b", NoCase), "西班牙文"),
        (new(@"阿拉伯[文语]|\barabic\b", NoCase), "阿拉伯文"),
        (new(@"[泰淡]米尔[文语]|\btamil\b", NoCase), "泰米尔文"),
    ];

    /// <summary>The language a request names for what comes back ("用中文", "in Malay"), the last one when there are more; null when it names none.</summary>
    public static string? LanguageNamed(string request) =>
        Languages.SelectMany(l => l.Named.Matches(request).Select(m => (l.Name, m.Index))).Where(m => Towards.IsMatch(request[..m.Index])).OrderBy(m => m.Index).Select(m => m.Name).LastOrDefault();

    /// <summary>The name of a language as an English sentence has it.</summary>
    public static string InEnglish(string language) => language switch
    {
        "英文" => "English", "中文" => "Chinese", "马来文" => "Malay", "日文" => "Japanese", "韩文" => "Korean", "法文" => "French", "德文" => "German",
        "西班牙文" => "Spanish", "阿拉伯文" => "Arabic", "泰米尔文" => "Tamil", _ => language,
    };

    private static readonly Regex Towards = new(@"(?:成|为|到|用|以|译)\s*(?:正式|简单|地道)?的?\s*$|\b(?:into|to|in|ke|dalam)(?:\s+\w+){0,2}\s*$", NoCase);
    private static readonly Regex AsksTranslation = new(@"译|翻成|\btranslat\w*|\bterjemah\w*", NoCase);

    /// <summary>What else is asked for with the translation: "语气客气一点", "shorter".</summary>
    private static readonly Regex OtherWish = new(
        @"(?<w>短|简短|简单|简洁|客气|礼貌|正式|书面|口语|委婉|随意|亲切|温和)(?=一?[点些]|化|的[英中马日韩法德华]|\s*$)|(?:要|得|更)(?<w>短|简短|简单|简洁|客气|礼貌|正式|书面|口语|委婉|随意|亲切|温和)"
        + @"|(?<w>大意|要点|概括)|\b(?:make|keep)\s+it\s+(?:more\s+)?(?<w>\w+)|\b(?:into|in)\s+(?<w>formal|simple|polite|casual|plain)\s+\w+"
        + @"|\b(?<w>shorter|briefer|simpler|politely|formally|briefly|casually|warmer|friendlier)\b", NoCase);

    /// <summary>Most of the letters are Chinese characters.</summary>
    public static bool MostlyChinese(string text) => text.Count(SearchTerms.IsCjk) * 6 > text.Count(char.IsAsciiLetter);

    /// <summary>
    /// The language the request wants the text in, in the words of the prompt, and what else it asks for (a request of its own, for a second step). Null when
    /// the text is in that language already ("turn this into formal English" of an English line) or no translation is asked for. A translation with no
    /// language named goes into English from Chinese and into Chinese, or the language of the request, from anything else.
    /// </summary>
    public static (string Language, string? Also)? TranslateInto(string request, string text)
    {
        var named = Languages.SelectMany(l => l.Named.Matches(request).Select(m => (l.Name, m.Index))).OrderBy(m => m.Index).ToList();
        var chinese = WorkNow.InChinese(request);
        var from = MostlyChinese(text) ? "中文" : AnswerLanguage.IsEnglish(text) ? "英文" : null;
        string into;
        if (named.Count > 0) into = named.Where(m => Towards.IsMatch(request[..m.Index])).Select(m => m.Name).LastOrDefault() ?? named[^1].Name;
        else if (AsksTranslation.IsMatch(request)) into = from == "中文" ? "英文" : chinese || from == "英文" ? "中文" : "英文";
        else return null;
        if (into == from) return null;
        if (OtherWish.Match(request) is not { Success: true } wish) return (into, null);
        var clause = Regex.Split(request, @"[，,。;；]|\s+and\s+|\s+but\s+", NoCase).Select(c => c.Trim())
            .FirstOrDefault(c => OtherWish.IsMatch(c) && !AsksTranslation.IsMatch(c) && !Languages.Any(l => l.Named.IsMatch(c)));
        return (into, clause ?? (chinese ? wish.Groups["w"].Value + "一点" : "make it " + wish.Groups["w"].Value));
    }

    private static readonly Regex OnlyTranslation = new(
        @"^\s*(?:(?:请|麻烦|帮我|你|能不能|可以|再)\s*)*(?:(?:把|将)\s*)?(?:它|这个?|这段(?:话|文字)?|这句(?:话)?|(?:上面|刚才|前面)(?:的|那段|这段|那句)?(?:话|文字|内容)?|整段|全文)?\s*(?:都|再)?\s*"
        + @"(?:翻译?|译|改|换|说|写)(?:成|为|到)\s*(?:正式的?|简体)?[\u4e00-\u9fff]{1,4}[文语]的?(?:吧|吗|好吗)?\s*[。.!！?？]?\s*$|^\s*(?:请|帮我)?\s*翻译(?:一下)?(?:它|这个|这段(?:话|文字)?)?\s*[。.!！]?\s*$"
        + @"|^\s*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:(?:translate|put|turn|say|write)\s+(?:it|this|that|the\s+(?:above|text|message))?\s*)?(?:in|into|to)\s+(?:formal\s+|simplified\s+)?"
        + @"(?:english|chinese|mandarin|malay|bahasa(?:\s+\w+)?|japanese|korean|french|german|spanish|arabic|tamil)(?:,?\s*please)?\s*[.!?]?\s*$|^\s*(?:please\s+)?translate\s+(?:it|this|that)\s*[.!]?\s*$"
        + @"|^\s*(?:tolong\s+)?terjemah\w*\s+(?:ini\s+)?(?:ke|dalam)\s+bahasa\s+\w+\s*[.!]?\s*$", NoCase);

    /// <summary>The whole sentence asks for a translation and brings no text: "翻译成中文", "into Malay please".</summary>
    public static bool OnlyTranslates(string message) => OnlyTranslation.IsMatch(message);

    private static readonly Regex Requests = new(
        @"^\s*(?:请|帮我|给我|麻烦|解释|讲|说|介绍|列|比较|总结|告诉|怎么|为什么|什么是)|^\s*(?:explain|tell|give|list|compare|describe|summari[sz]e|show|help|write|draft|make|find|what|how|why|can|could|please)\b", NoCase);

    /// <summary>A message that is a text the student pasted or wrote out, not something asked of the assistant: fifteen letters or more, no request in front.</summary>
    public static bool IsAText(string message) => message.Count(char.IsLetter) >= 15 && !Requests.IsMatch(message);

    private static readonly Regex Address = new(@"\S*[@/\\]\S*|\S+\.\w{2,4}\b", Plain);

    /// <summary>What stayed in the old language: characters in a text for another script, an everyday word of the English in a Chinese one. Null when nothing did.</summary>
    public static string? LeftOver(string language, string source, string result)
    {
        if (language == "日文" || Regex.IsMatch(source, @"[{};=<>]|\(\)")) return null;   // Japanese is written with the same characters; program code stays as it is
        if (language != "中文") return Regex.Match(result, @"[一-鿿]{2,}") is { Success: true } run ? run.Value : null;
        var own = Regex.Matches(Address.Replace(source, " "), @"(?<![A-Za-z'])[a-z]{3,}(?![A-Za-z'])").Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        return Regex.Matches(Address.Replace(result, " "), @"(?<![A-Za-z'])[a-z]{3,}(?![A-Za-z'])").Select(m => m.Value).FirstOrDefault(own.Contains);
    }

    // ---- changes the program makes itself ------------------------------------------------------------------------------------------------------

    /// <summary>The text with exactly that change made; null when the change is not one of these, and a model has to make it.</summary>
    public static string? ByHand(string request, string text, DateTime today) => Changed(request, text, today)?.Text;

    /// <summary>
    /// The text with the words swapped, and what is still asked for behind it. Real window, 12-24 (W11): "把周六改成周日，再短一点，我要发群里" put everything behind
    /// 改成 into the notice ("……改在周日，再短一点，我要发群里下午三点进行"). The new words end at the first comma, semicolon or full stop, or at "and make it …"; another swap
    /// behind it is made as well, a wish is left to a model, and what the text is for or a word of thanks is no wish.
    /// </summary>
    public static (string Text, string? More)? Changed(string request, string text, DateTime today)
    {
        if (LeftOut(request, text) is { } cut) return (cut, null);
        var (rest, made, wishes) = (request, (string?)null, new List<string>());
        for (var i = 0; i < 6 && rest.Length > 0; i++)
        {
            var (head, tail) = SplitWish(rest);
            if (Swapped(SwapNoLead.IsMatch(head) && (i > 0 || SameKind(head)) ? "把" + head : head, made ?? text, today) is { } next) made = next;
            else if (NoWish.IsMatch(head)) { }
            else if (made is not null || WorkNow.RewordsByForm(head) is not null) wishes.Add(head);   // "再短一点，把周六改成周日"
            else return null;   // what comes first is no change of the text's words
            rest = tail;
        }

        return made is null ? null : (made, wishes.Count == 0 ? null : string.Join(wishes[0].Any(c => c >= 0x3400) ? "，" : ", ", wishes));
    }

    /// <summary>The first thing asked for and the rest; a comma inside quotation marks parts nothing.</summary>
    private static (string Head, string Tail) SplitWish(string request) =>
        WishBreak.Match(request) is { Success: true, Index: > 0 } m ? (request[..m.Index].Trim(), request[(m.Index + m.Length)..].Trim()) : (request.Trim(), string.Empty);

    private static readonly Regex WishBreak = new(
        @"(?:[，,；;。！!\n]|\.(?=\s|$)|(?:然后|并且|而且|同时)(?=[再把改写要])|\s+(?:and|then|but)\s+(?=(?:then\s+|also\s+|please\s+)*(?:make|keep|shorten|change|replace|swap|cut|add|remove|say|put|use|write|translate|post|send|i\b|a\s+bit|shorter|more|less)))+\s*(?![^「『“""]*[」』”])", NoCase);

    /// <summary>A word of days: "下周", "明天", "12月3日", "next week"; "讨论" is none.</summary>
    private static readonly Regex OfDays = new(@"[周天日号月年晚]|星期|礼拜|\d|\b(?:mon|tues|wednes|thurs|fri|satur|sun|to|yester)day\b|\b(?:tomorrow|tonight|weekend|week|month|day)\b", NoCase);

    /// <summary>"三点改成四点" behind another swap: 把 is said once.</summary>
    private static readonly Regex SwapNoLead = new(@"^(?!\s*(?:把|将)).{1,20}(?:改成|改为|换成|换为|写成)", Plain);

    /// <summary>"周六改成周日", "三点改成四点" right after a text: a day for a day, an hour for an hour.</summary>
    private static bool SameKind(string head)
    {
        var sides = Regex.Split(head, "改成|改为|换成|换为|写成");
        return sides.Length == 2 && (RelativeDates.WeekdayNamed(sides[0]) is not null && RelativeDates.WeekdayNamed(sides[1]) is not null && sides[0].Trim().Length <= 3
                                     || ImageEvents.TimeOf(sides[0]) is { Text: var a } && a == sides[0].Trim() && ImageEvents.TimeOf(sides[1]) is not null);
    }

    /// <summary>What a model made of the text with the words swapped still has the new words, and not the old ones again.</summary>
    public static bool KeepsSwap(string request, string made, string swapped)
    {
        for (var rest = request; rest.Length > 0;)
        {
            var (head, tail) = SplitWish(rest);
            if (Swap.Match(SwapNoLead.IsMatch(head) ? "把" + head : head) is { Success: true } m && Unquoted(m.Groups["a"].Value) is { Length: > 0 } old && Unquoted(m.Groups["b"].Value) is { Length: > 0 } put
                && (!swapped.Contains(old, StringComparison.OrdinalIgnoreCase) && made.Contains(old, StringComparison.OrdinalIgnoreCase)
                    || swapped.Contains(put, StringComparison.OrdinalIgnoreCase) && !made.Contains(put, StringComparison.OrdinalIgnoreCase))) return false;
            rest = tail;
        }

        return true;
    }

    /// <summary>What it is for, thanks, or that the rest stays: nothing more to change.</summary>
    private static readonly Regex NoWish = new(
        @"^(?:我(?:要|想|得|准备|等下|待会儿?|马上|一会儿?)?\s*(?:拿去|用来)?\s*(?:发|贴|寄|转|用|交)[^，,]{0,12}|(?:要|准备)?发(?:到|给|在)?(?:群里?|班群|大家|老师|组里?|组员|同学)[^，,]{0,6}|谢谢.{0,4}|多谢|麻烦(?:你)?了?|辛苦了|就(?:行|好|这样)了?|好[了吗]?|行吗|可以吗|"
        + @"(?:其他|其它|别的|其余|剩下)的?(?:地方|内容)?(?:都|就)?(?:不变|不动|不用[改动]|别[改动]|一样|照旧|保持不变|不要[改动])|(?:地点|时间|日期|内容)(?:都|还是)?(?:不变|一样|照旧)|"
        + @"thanks?(?:\s+you)?|thx|please|that'?s\s+(?:it|all)|(?:the\s+)?(?:rest|others?|everything\s+else)\s+(?:stays?|is|are|remains?)\b.*|(?:keep|leave)\s+(?:the\s+)?(?:rest|others?|everything\s+else)\b.*|"
        + @"(?:because\s+|so\s+)?i(?:['’]m|\s+am|['’]ll|\s+will|\s+want|\s+need)?\s+(?:going\s+)?(?:to\s+)?(?:post|send|share|shar|post|send)(?:ing)?\b.*|(?:post|send)\s+(?:it\s+)?(?:to|in)\s+(?:the|my|our)\b.*)\s*[。.!！]?$", NoCase);

    private static readonly Regex Swap = new(
        @"^\s*(?:(?:请|麻烦|帮我)\s*)*(?:把|将)\s*(?<a>.{1,20}?)\s*(?:都|全部?)?(?:改成|改为|换成|换为|写成)\s*(?<b>.{1,20}?)\s*(?:吧|好吗|可以吗|行吗)?\s*[。.!！?？]?\s*$"
        + @"|^\s*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:change|replace|swap)\s+(?<a>.{1,40}?)\s+(?:to|with|for|by)\s+(?<b>.{1,40}?)(?:,?\s*please)?\s*[.!?]?\s*$"
        + @"|^\s*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:say|use|write|put)\s+(?<b>.{1,40}?)\s+instead\s+of\s+(?<a>.{1,40}?)(?:,?\s*please)?\s*[.!?]?\s*$", NoCase);

    private static readonly Regex InQuotes = new(
        @"^\s*(?:(?:请|麻烦|帮我)\s*)*(?:把|将)\s*[「『“""](?<t>[^」』”""]{4,})[」』”""]\s*(?:这[句段]话?)?\s*(?:里面?|中)?的?\s*(?<r>[^「」『』“”""]{1,20}?(?:改成|改为|换成|换为|写成).{1,20})$"
        + @"|^\s*(?:please\s+)?in\s+[“""](?<t>[^”""]{4,})[”""],?\s*(?<r>(?:change|replace|swap|say|use|write|put)\s+.{3,80})$"
        + @"|^\s*(?:please\s+)?(?<r>(?:change|replace|swap)\s+.{3,80}?)\s+in\s+[“""](?<t>[^”""]{4,})[”""]\s*[.!]?$", NoCase);

    /// <summary>The text stands in the sentence, in quotation marks, with what to change in it: "把「下午三点在图书馆见」里的三点改成四点" (read as a change of the calendar, 3B).</summary>
    public static (string Request, string Text)? Quoted(string message) => InQuotes.Match(message) is { Success: true } m
        ? ((m.Groups["r"].Value[0] > 0x7F || Regex.IsMatch(m.Groups["r"].Value, "改成|改为|换成|换为|写成") ? "把" : "") + m.Groups["r"].Value, m.Groups["t"].Value) : null;

    /// <summary>What is to stand there is told, not written out: "把老师换成更正式的称呼", "change the greeting to something warmer".</summary>
    private static readonly Regex Told = new(
        @"(?:说法|称呼|词语?|语气|口吻|句子|格式|形式|表达|样子|题)$|(?<![\d一二三四五六七八九十两])点儿?$|[^\s上下午早晚中]一点儿?$|些$|更|别的|其他|其它|另[一外]|[英法德日韩][文语]|中文|马来"
        + @"|\b(?:something|someone|another|other|else|more|less|better|nicer|warmer|shorter|longer|polite\w*|formal\w*|casual\w*|english|chinese|malay|one|it)\b", NoCase);

    /// <summary>The words name a part of the text and do not stand for themselves: "把时间改成周五", "change it to Monday".</summary>
    private static readonly Regex NamesAPart = new(
        @"^(?:它|他|她|这个?|那个?|时间|日期|地点|地方|名字|姓名|称呼|语气|标题|题目|开头|结尾|内容|语言|.{0,4}时间|最后.*|第.+[句条个点题项行]"
        + @"|it|this|that|these|those|them|(?:the\s+)?(?:time|date|day|place|name|title|greeting|opening|ending|tone|language|text|(?:first|last|second|third)\b.*))$", NoCase);

    private static string Unquoted(string words) => words.Trim().Trim('「', '」', '『', '』', '“', '”', '"', '\'', '‘', '’').Trim();

    private static string? Swapped(string request, string text, DateTime today)
    {
        if (Swap.Match(request) is not { Success: true } m || Unquoted(m.Groups["a"].Value) is not { Length: > 0 } old || Unquoted(m.Groups["b"].Value) is not { Length: > 0 } put
            || Told.IsMatch(put) || NamesAPart.IsMatch(old)) return null;
        var stands = new Regex((char.IsAsciiLetterOrDigit(old[0]) ? "(?<![A-Za-z0-9])" : "") + Regex.Escape(old) + (char.IsAsciiLetterOrDigit(old[^1]) ? "(?![A-Za-z0-9])" : ""), NoCase);
        // 周一 is 星期一 where the text says it so ("把周一改成周二" of a translation, real window 12-23)
        if (!stands.IsMatch(text) && ZhDay.Match(old) is { Success: true } was && ZhDay.Match(put) is { Success: true } now
            && Regex.Match(text, "(?:周|星期|礼拜)" + was.Groups["d"].Value) is { Success: true } there)
            (old, put, stands) = (there.Value, there.Value[..^1] + now.Groups["d"].Value, new Regex(Regex.Escape(there.Value), NoCase));
        if (!stands.IsMatch(text)) return null;
        // "把讨论改成周日" gives the discussion another day; the word itself stays
        if (RelativeDates.WeekdayNamed(put) is not null && !OfDays.IsMatch(old)) return null;
        if (RelativeDates.WeekdayNamed(old) is { } from && RelativeDates.WeekdayNamed(put) is { } to)
        {
            // within the week, Monday first; from a Sunday on to the days that follow it, and never back before today
            var days = (((int)to + 6) % 7) - (((int)from + 6) % 7);
            if (from == DayOfWeek.Sunday && days <= -4) days += 7;
            var moved = Dated.Replace(text, d => DayOf(d, from, today) is { } day
                ? Written(d, day.AddDays(days + (day >= today && day.AddDays(days) < today ? 7 : 0))) : d.Value);
            // a date in words on that weekday ("Saturday, 19 December"): the program does not write those, so the model has the whole change to make
            if (ImageEvents.DatesIn(Dated.Replace(text, " "), today).Any(d => d.Text.Any(char.IsDigit) && d.Date.DayOfWeek == from)) return null;
            text = moved;
        }

        // "change tuesday to monday" of "… on Tuesday?": the new word keeps the capital of the old one
        return stands.Replace(text, was => was.Value.Length > 0 && char.IsAsciiLetterUpper(was.Value[0]) && char.IsAsciiLetterLower(put[0]) ? char.ToUpperInvariant(put[0]) + put[1..] : put);
    }

    private static readonly Regex ZhDay = new(@"^(?:周|星期|礼拜)(?<d>[一二三四五六日天])$", Plain);

    private static readonly Regex Dated = new(@"(?<!\d)(?<y>\d{4})-(?<m>\d{1,2})-(?<d>\d{1,2})(?!\d)|(?<!\d)(?:(?<y>\d{4})\s*年\s*)?(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*(?=[日号])", Plain);

    private static DateTime? DayOf(Match d, DayOfWeek on, DateTime today)
    {
        int N(string part) => int.Parse(d.Groups[part].Value, CultureInfo.InvariantCulture);
        foreach (var year in d.Groups["y"].Success ? new[] { N("y") } : [today.Year, today.Year + 1])
            if (N("m") is >= 1 and <= 12 && N("d") >= 1 && N("d") <= DateTime.DaysInMonth(year, N("m")) && new DateTime(year, N("m"), N("d")) is var day && day.DayOfWeek == on) return day;
        return null;
    }

    /// <summary>The new day in the form the old one was written in.</summary>
    private static string Written(Match old, DateTime day)
    {
        var text = old.Value;
        foreach (var (part, value) in new[] { ("d", day.Day), ("m", day.Month), ("y", day.Year) })   // from the back, so the places before stay where they are
            if (old.Groups[part] is { Success: true } g)
                text = text[..(g.Index - old.Index)] + value.ToString(new string('0', g.Length), CultureInfo.InvariantCulture) + text[(g.Index - old.Index + g.Length)..];
        return text;
    }

    private static readonly Regex Out = new(
        @"^\s*(?:(?:请|麻烦|帮我|再)\s*)*(?:把|将)?\s*(?:(?<x>去掉|删掉|删除|删去|拿掉|不要)\s*)?(?<n>最后|第\s*[一二三四五六七八九十\d]+)\s*一?(?<u>句话?|条|个|点|题|项|行)\s*(?:(?<x>去掉|删掉|删除|删去|拿掉|删了|去了|不要)(?:了|吧)?)?\s*[。.!！]?\s*$"
        + @"|^\s*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?<x>delete|remove|drop|cut|leave\s+out|take\s+out|get\s+rid\s+of)\s+the\s+(?<n>last|final|first|second|third|fourth|fifth|1st|2nd|3rd|4th|5th)\s+(?<u>sentence|line|one|item|point|question|title)(?:,?\s*please)?\s*[.!?]?\s*$", NoCase);

    private static readonly string[] Counted = ["一", "二", "三", "四", "五", "六", "七", "八", "九", "十"];
    private static readonly string[] Ordinals = ["first", "second", "third", "fourth", "fifth"];

    /// <summary>The place asked for, from 1; 0 for the last.</summary>
    private static int? Place(string n)
    {
        n = n.Replace("第", "").Trim().ToLowerInvariant();
        if (n is "最后" or "last" or "final") return 0;
        if (int.TryParse(Regex.Match(n, @"^\d+").Value, out var number)) return number;
        var at = Array.IndexOf(Counted, n);
        if (at < 0) at = Array.IndexOf(Ordinals, n);
        return at < 0 ? null : at + 1;
    }

    private static readonly Regex Item = new(@"^\s*(?:(?<k>\d{1,2})\s*[.、)）．](?!\d)|[-•*]\s)\s*\S", Plain);
    private static readonly Regex SentenceEnd = new(@"[。！？!?…]+[”」』""）)]*|(?<!\b(?:Mr|Mrs|Ms|Dr|Prof|No|vs|etc|e\.g|i\.e)|^\s*\d{1,2}|\b[A-Z])\.[”""]?(?=\s|$)", Plain);

    private static string? LeftOut(string request, string text)
    {
        if (Out.Match(request) is not { Success: true } m || !m.Groups["x"].Success || Place(m.Groups["n"].Value) is not { } place) return null;
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var items = Enumerable.Range(0, lines.Count).Where(i => Item.IsMatch(lines[i])).ToList();
        var ofList = !Regex.IsMatch(m.Groups["u"].Value, @"^(?:句|行|sentence|line)", NoCase);
        // the units in the order they stand: an item of a list with the lines under it, a sentence of any other line
        var units = new List<(int Line, int To, int Start, int Length, bool Item)>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (items.Contains(i))
            {
                var to = i;
                while (to + 1 < lines.Count && lines[to + 1].Trim().Length > 0 && !items.Contains(to + 1)) to++;
                units.Add((i, to, 0, 0, true));
                i = to;
                continue;
            }

            var start = 0;
            foreach (Match end in SentenceEnd.Matches(lines[i]))
            {
                units.Add((i, i, start, end.Index + end.Length - start, false));
                start = end.Index + end.Length;
            }
        }

        if (items.Count >= 2 && (ofList || place > 0)) units = units.Where(u => u.Item).ToList();
        else if (ofList) return null;
        // lines with no full stop at all ("秋风轻拂，落叶纷飞") count as sentences
        if (units.Count == 0) units = Enumerable.Range(0, lines.Count).Where(i => lines[i].Trim().Length > 0).Select(i => (i, i, 0, lines[i].Length, false)).ToList();
        if (units.Count < 2 || place > units.Count) return null;
        var gone = units[place == 0 ? ^1 : place - 1];
        if (gone.Item)
        {
            for (var i = gone.To + 1; i < lines.Count; i++)
                if (Item.Match(lines[i]) is { Success: true } later && later.Groups["k"] is { Success: true } k)
                    lines[i] = lines[i][..k.Index] + (int.Parse(k.Value, CultureInfo.InvariantCulture) - 1) + lines[i][(k.Index + k.Length)..];
            lines.RemoveRange(gone.Line, gone.To - gone.Line + 1);
        }
        else
        {
            lines[gone.Line] = (lines[gone.Line][..gone.Start].TrimEnd() + lines[gone.Line][(gone.Start + gone.Length)..]).Trim();
            if (lines[gone.Line].Length == 0) lines.RemoveAt(gone.Line);
        }

        var left = Regex.Replace(string.Join("\n", lines), @"\n{3,}", "\n\n").Trim();
        return left.Length == 0 ? null : left;
    }

    // ---- what a model puts around a text ---------------------------------------------------------------------------------------------------------

    private static readonly Regex LeadIn = new(
        @"^\s*(?:sure|certainly|of\s+course|ok(?:ay)?|here(?:'s|\s+is|\s+are)|好的?|当然(?:可以)?|没问题|可以|以下是|这是|已拟好)(?![A-Za-z])[^\n。！？]{0,60}[:：]\s*\n+", NoCase);

    /// <summary>The text itself, for the next change to it: no "Sure, here is the message:" above it, no rule above or under it.</summary>
    public static string Itself(string answer)
    {
        var text = LeadIn.Replace(answer.Replace("\r\n", "\n"), string.Empty, 1);
        text = Regex.Replace(text, @"^\s*-{3,}\s*\n+|\n+\s*-{3,}\s*$", string.Empty).Trim();
        return text.Length == 0 ? answer : text;
    }

    private static readonly Regex NotToSay = new(
        @"^\s*(?:(?:请|麻烦|帮我)\s*)*(?:不要|别|不用)再?(?:提到?|说|写|出现)\s*(?<a>.{1,20}?)(?:这个词|这几个字|的事|了)?\s*[。.!！]?\s*$"
        + @"|\b(?:don'?t|do\s+not|without)\s+(?:mention(?:ing)?|say(?:ing)?|includ(?:e|ing))\s+(?:the\s+)?(?<a>.{1,40}?)\s*[.!]?\s*$", NoCase);

    /// <summary>"不要提到签证", and the word still stands in the result (the 3B, 12-17).</summary>
    public static bool StillSaid(string request, string result) =>
        NotToSay.Match(request) is { Success: true } m && Unquoted(m.Groups["a"].Value) is { Length: > 1 } word && result.Contains(word, StringComparison.OrdinalIgnoreCase);
}
