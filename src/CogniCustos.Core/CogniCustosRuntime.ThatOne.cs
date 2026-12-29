using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, harder conversations: a question about one entry and then an order without its name ("小组会什么时候？" "改到周五吧"; "When is the dentist?" "push it back an hour"). The one
/// the program has just named is meant, so the order is read with its name in it. And the same question about another one ("那小组会呢", "and the group meeting?").
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private IReadOnlyList<string>? _listedLines;

    private DateTime? _listedOn;

    /// <summary>The one day the last list was about: its lines have the hours only.</summary>
    private DateTime? _listedDay
    {
        get => _listedOn;
        set
        {
            _listedOn = value;
            if (value is not null && _listedLines is { Count: > 1 } many) _manyListed = (many, value, _turnNo);
            if (value is not null && _listedLines is [var only]) _toldOne = (only, value, _turnNo);
        }
    }

    private int _listedTurn;

    /// <summary>The entries the last answer about the student's days named, line by line; the turn it was given is kept with them.</summary>
    private IReadOnlyList<string>? _dayListed
    {
        get => _listedLines;
        set
        {
            _listedLines = value;
            _listedDay = null;
            if (value is not null) _listedTurn = _turnNo;
            if (value is { Count: > 1 } many) _manyListed = (many, null, _turnNo);
            if (value is not null) _toldOne = value is [var one] ? (one, null, _turnNo) : null;
        }
    }

    private const string ThatZhWords = "(?:它|这个|那个|刚才那个|这一?[条件场节]|那一?[条件场节]|第(?<n>[一二三四五])(?:个|条|件|场|节))(?:事|安排|课|会)?";

    private static readonly Regex ThatZh = new(@"^\s*(?:那么?|就|请|帮我|麻烦你?|能不能|能否|可不可以|可以|能|给我|直接|好的?|行|嗯|[，,\s])*(?:把|将)?\s*(?:" + ThatZhWords + @"\s*)?(?:给我|帮我)?\s*"
            + @"(?<verb>改到|改成|改在|挪到|移到|换到|换成|调到|调成|推到|推后到|延到|延后到|放到|推迟到|推迟|延后|推后|往后推|往后挪|往后延|提前到|提前|往前挪|往前提|(?<off>取消|删掉|删了|删除|去掉|不去了|不用了|不要了))(?<rest>[^，,。；;？?\n]{0,24}?)(?:吗|么|呢|行吗|好吗|可以吗)?[。！!？?\s]*$", Loose),
        ThatEn = new(@"^\s*(?:(?:ok(?:ay)?|so|then|please|can\s+you|could\s+you|and|well|just|yes|yeah|right|cool|great|thanks?)[,.!\s]+)*(?:(?<verb>move|push|shift|bring|put|change|reschedule|postpone|delay|make|set|switch|(?<off>cancel|delete|remove|drop|scrap))\s+"
            + @"(?:it|that(?:\s+one)?|this(?:\s+one)?|the\s+(?<n>first|second|third|fourth|last)(?:\s+one)?)\b(?<rest>[^?\n]{0,60}?)|(?<amount>(?:an?|half\s+an|one|two|three|\d+)\s*(?:hours?|minutes?|mins?|days?|weeks?)\s+(?:later|earlier)))[\s.!]*$", Loose),
        AlsoThat = new(@"^\s*(?:那么?|还有)?\s*(?<n>[^，,。？?\n]{2,20}?)\s*(?:呢|又是?什么时候|是?什么时候)\s*[？?]*\s*$|^\s*(?:and|what\s+about|how\s+about|and\s+what\s+about)\s+(?:the\s+|my\s+|our\s+)?(?<n>[^,?\n]{3,40}?)\s*\??\s*$", Loose);

    /// <summary>"Could it go to Thursday?": asked for, as "move it to Thursday" is.</summary>
    private static readonly Regex MayItGo = new(@"^\s*(?:(?:and|so|then|if\s+so|well)[,\s]+)*(?:can|could|may|would)\s+(?:it|that|this)(?:\s+one)?\s+(?:be\s+(?:moved|pushed|shifted|changed)|go|move|be)\s+(?<rest>(?:to\s+|by\s+)?[^?\n]{3,40}?)(?:\s+(?:instead|please))*\s*\?*\s*$", Loose);

    // "I can't make it at 7, can we do 8 instead", 「七点我去不了，能不能改八点」: the entry just told of, at the other hour
    private static readonly Regex OtherHourEn = new(@"^\s*(?:(?:oh|sorry|hm+|ah|well|but|actually)[,\s]+)*(?:(?:i|we)\s+(?:can(?:['’]?t|not|\s+not)|won['’]?t\s+be\s+able\s+to)\s+(?:make|do|come|attend)(?:\s+it)?(?:\s+(?:at|for|by))?(?:\s+(?:that\s+time|then|\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?))?|(?:\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|that)\s+(?:is|does(?:n['’]?t|\s+not))\s+(?:too\s+(?:early|late)|work(?:\s+for\s+me)?|not\s+possible))[,;.!\s]+(?:(?:so|but|and)\s+)?(?:(?:can|could|shall|may|should)\s+(?:we|you|i|it)\s+(?:please\s+)?(?:do|make\s+it|have\s+it|move\s+it\s+to|change\s+(?:it\s+)?to|push\s+it\s+to|be|go\s+(?:for|with))|how\s+about|what\s+about|let['’]?s\s+(?:do|make\s+it)|make\s+it)\s+(?:at\s+|to\s+)?(?<new>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)(?:\s+instead)?[\s?.!]*$", Loose),
        OtherHourZh = new(@"^\s*(?:(?:但是?|不过|可是|哎|唉|啊)[，,\s]*)*(?:(?:那?[个]?时间|(?:[上下]午|早上|晚上|中午)?[\d一二两三四五六七八九十]{1,3}(?:点半?|[:：]\d{2}))\s*(?:我)?|我(?:那?[个]?时间|(?:[上下]午|早上|晚上|中午)?[\d一二两三四五六七八九十]{1,3}(?:点半?|[:：]\d{2}))?\s*)(?:去不了|来不了|没空|不行|不方便|赶不上|来不及|有事|不得空)[了啊]?[，,。；;\s]+(?:能不能|可不可以|可以|能否|能|要不|不如|还是)?(?:帮我)?(?:改(?:到|成|在)?|换(?:到|成)?|挪(?:到)?|推(?:到|迟到))\s*(?<new>(?:[上下]午|早上|晚上|中午|傍晚)?[\d一二两三四五六七八九十]{1,3}(?:点半?|[:：]\d{2}))(?:吗|呢|吧|行吗|好吗)?[\s？?。！!]*$", Loose);

    private static readonly Regex AskedNicely = new(@"^\s*(?:(?:ok(?:ay)?|so|then|and|well|great|cool|thanks?)[,.!\s]+)*(?:can|could|would|will)\s+(?:you|we)\s+(?:(?:please|maybe|also|just|kindly)\s+)*(?<do>(?:move|push|shift|bring|put|change|reschedule|postpone|delay|make|set|switch)\s+(?:it|that|this)\b[^?\n]{0,60}?)(?:\s*,?\s*(?:please|for\s+me|thanks?))*\s*\?*\s*$", Loose);

    /// <summary>The order with the name of the entry the program has just told of; null when it names one itself, or when that is not one entry.</summary>
    private async Task<string?> ThatOneAsync(string message, CancellationToken ct)
    {
        var listedDay = _listedDay;
        if (_dayListed is not { Count: > 0 } listed || _turnNo - _listedTurn > 1 || message.Length > 80 || CurrentFrame is { Waiting: not "none" } || _changeWhen is not null || _changeAsk is not null) return null;
        if (AsksForOldTime(message)) return null;   // "put it back to where it was" takes the last change back (12-25)
        var english = !message.Any(SearchTerms.IsCjk);
        if (english && MayItGo.Match(message) is { Success: true } may) message = $"move it {may.Groups["rest"].Value}";
        // "can you push it back by an hour?" (12-25: the built-in model said it had, and nothing was changed)
        if (english && AskedNicely.Match(message) is { Success: true } nice) message = nice.Groups["do"].Value;
        if ((english ? OtherHourEn : OtherHourZh).Match(message) is { Success: true } other && other.Groups["new"].Value is var to)
            message = english ? $"move it to {to}" : $"把它改到{to}";
        if ((english ? ThatEn : ThatZh).Match(message) is not { Success: true } m) return null;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        if (SaidWhole(message, names) is { Count: > 0 }) return null;
        var at = m.Groups["n"] is { Success: true } n ? Array.IndexOf(english ? ["first", "second", "third", "fourth"] : new[] { "一", "二", "三", "四", "五" }, n.Value.ToLowerInvariant()) is var i and >= 0 ? i : listed.Count - 1
            // "Do I have something on Wednesday at 3? Could it go to Thursday?": the entry with an hour, not what is due that day
            : listed.Count == 1 ? 0 : Enumerable.Range(0, listed.Count).Where(k => Regex.IsMatch(listed[k], @"\d{1,2}:\d{2}")).ToList() is { Count: > 0 } timed ? timed.Count == 1 ? timed[0] : _edgeAsked is var (asked, end) && asked == _listedTurn ? end ? timed[^1] : timed[0] : -1 : -1;
        if (at < 0 || at >= listed.Count || SaidWhole(listed[at], names) is not { Count: 1 } its) return null;
        var name = its.First();
        // two of the same name: the day of the one that was told of goes with it
        var day = (await EntriesNamedAsync(name, ct).ConfigureAwait(false)).Count > 1 && ImageEvents.DatesIn(listed[at], FrameClock().Date) is [var on, ..] ? on.Date : listedDay;
        var rest = m.Groups["rest"].Value;
        if (!english)
        {
            var called = (day is { } d ? $"{d.Month}月{d.Day}日的" : string.Empty) + name;
            return m.Groups["off"].Success ? m.Groups["off"].Value.EndsWith("去了", StringComparison.Ordinal) ? $"{called}不去了" : $"把{called}删了" : $"把{called}{m.Groups["verb"].Value}{rest}";
        }

        var thing = "the " + name + (day is { } e ? " on " + e.ToString("d MMMM", CultureInfo.InvariantCulture) : string.Empty);
        if (m.Groups["amount"].Success) return $"move {thing} {m.Groups["amount"].Value}";
        if (m.Groups["off"].Success) return $"cancel {thing}";
        var verb = m.Groups["verb"].Value.ToLowerInvariant();
        return verb is not ("make" or "set" or "put") ? $"{verb} {thing}{rest}"
            : $"move {thing} {(Regex.IsMatch(rest, @"^\s*(?:to|on|at)\b", Loose) || Regex.IsMatch(rest, @"\b(?:later|earlier|longer|shorter)\b", Loose) ? string.Empty : "to ")}{Regex.Replace(rest.Trim(), @"^(?:on|at)\s+", "to ", Loose)}";
    }

    /// <summary>"那小组会呢" and "and the group meeting?" right after something of the student's days was told: when that one is.</summary>
    private async Task<string> AlsoThatAsync(string message, CancellationToken ct)
    {
        var ownDays = _dayListed is not null && _turnNo - _listedTurn <= 2 || _lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 || CurrentFrame is { StagedIds.Count: > 0 } || _study is { } course && _turnNo - course.Turn <= 1;
        if (!ownDays || message.Length > 50 || AlsoThat.Match(message) is not { Success: true } m || m.Groups["n"].Value is var said && (SaysDay(said) || SaysWhen(said))) return message;
        if (!(await NamesThereAsync(ct).ConfigureAwait(false)).Any(t => NamesTitle(m.Groups["n"].Value, t))) return message;
        return message.Any(SearchTerms.IsCjk) ? $"{m.Groups["n"].Value.Trim()}是什么时候？" : $"When is the {m.Groups["n"].Value.Trim()}?";
    }

    /// <summary>"加一个：1月3号晚上7点跟导师视频", "new one: 3 Jan, 7pm, video call".</summary>
    private static readonly Regex NewOne = new(@"^\s*(?:再|帮我|请|\s)*(?:加|记|添|新增|新建|排)(?:一?个|一?条|一下|上)?(?:日程|安排|事)?\s*[：:]\s*|^\s*(?:please\s+)?(?:a\s+)?(?:new(?:\s+(?:one|event|entry|thing))?|add(?:\s+this)?|one\s+more|another(?:\s+one)?)\s*:\s*", Loose);

    private static readonly Regex NoteColon = new(@"^\s*(?<w>[^\n]{2,30}?)\s*(?:[:：](?!\d)|\s[–—-]\s)\s*(?<what>[^\n]{2,80})$", RegexOptions.CultureInvariant);

    /// <summary>"Friday 5pm: submit the essay", 「周五下午五点：交作文」: a note with the time in front of a colon; read as one sentence.</summary>
    private string WithoutNoteColon(string message)
    {
        if (NewOne.Match(message) is { Success: true, Length: > 0 } lead && SaysWhen(message[lead.Length..]))
            message = HourSaid.IsMatch(message[lead.Length..]) ? message[lead.Length..] : (message.Any(SearchTerms.IsCjk) ? "加个日程，" : "add ") + message[lead.Length..];   // with no hour the order itself says that it is to be put down
        if (NoteColon.Match(message) is not { Success: true } m || m.Groups["w"].Value is var w && (!SaysWhen(w) || ContentOf(IntentFrame.WithoutDatesAndTimes(w)).Length > 0)) return message;
        return message.Any(SearchTerms.IsCjk) ? m.Groups["w"].Value + m.Groups["what"].Value : m.Groups["w"].Value + " " + m.Groups["what"].Value;
    }
}
