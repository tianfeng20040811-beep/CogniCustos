using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-26, from a tenth lot of long everyday talks: a list of things to do, a waiting card dropped by its name, whose e-mail address it is, the move that a text for the others spoke of,
/// and what is said right after an answer. A list of three tasks with "ask Dr Tan about week 9" in it had become a letter to him.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>Tasks named in one sentence without a last day; the next sentence gives it.</summary>
    private (List<string> Items, int Turn)? _taskList;

    /// <summary>The thing that "what comes after it?" was asked of: "how long between them" is of that one and the next.</summary>
    private (string Line, int Turn)? _afterOf;

    /// <summary>Several waiting cards of the name that was called off; the next sentence says which.</summary>
    private (List<(string Id, string Title, string Line)> Cards, int Turn)? _dropAsked;

    /// <summary>The task cards of one sentence, in the order they were said.</summary>
    private (List<string> Ids, int Turn)? _taskCards;

    /// <summary>The last sentences of the student with their turns, whoever answered them (the kept turns hold only some of those the program answered).</summary>
    private readonly List<(string Text, int Turn)> _saidSoFar = [];

    private void NoteSaid(string message)
    {
        if (_saidSoFar is [.., var last] && last.Turn == _turnNo) _saidSoFar.RemoveAt(_saidSoFar.Count - 1);   // the same turn, begun again after the rules left it over
        _saidSoFar.Add((message.Length > 200 ? message[..200] : message, _turnNo));
        if (_saidSoFar.Count > 10) _saidSoFar.RemoveAt(0);
    }

    /// <summary>What the student said in the <paramref name="turns"/> before this one, the latest first.</summary>
    private IEnumerable<string> SaidBefore(int turns) => _saidSoFar.Where(s => s.Turn < _turnNo && s.Turn >= _turnNo - turns).Reverse().Select(s => s.Text);

    private void ForgetTalkPlain()
    {
        (_taskList, _afterOf, _dropAsked, _taskCards, _takenBack) = (null, null, null, null, null);
        _saidSoFar.Clear();
    }

    private const string TpLeadEn = @"^\s*(?:(?:hi|hey|hello|oh|ok(?:ay)?|so|well|and|also|now|then|actually|please|pls|btw|alright|right|no|just)\b[,!.\s]*)*",
        TpLeadZh = @"^(?:那么?|好的?|嗯|哦|对了|还有|然后|请|麻烦你?|帮我|你|现在|就|也|[，,。\s])*",
        TpNumEn = @"(?:\d{1,2}|two|three|four|five|six|seven|a\s+few|some|several|a\s+couple\s+of|a\s+lot\s+of|many)";

    private static readonly Regex
        // "I have 3 things to do before the final: …", "add these tasks, due 7 January: …", "my to-do list for tomorrow: …"
        TpListEn = new(TpLeadEn + @"(?:(?:can|could)\s+you\s+)?(?<lead>(?:i(?:['’]?ve)?\s+(?:still\s+)?(?:have|got|need|must)?\s*(?:got\s+)?(?:to\s+do\s+)?(?:these|the\s+following|" + TpNumEn + @")(?:\s+more)?\s+(?:things|tasks|jobs|chores|errands|to-?dos?)|there\s+are\s+" + TpNumEn + @"\s+(?:things|tasks)\s+(?:i|to)\b"
            + @"|(?:add|put|create|make|note(?:\s+down)?|write\s+down|save|set\s+up)\s+(?:me\s+)?(?:(?:these|those|the\s+following|my|" + TpNumEn + @")\s+)?(?:new\s+)?(?:things\s+to\s+do|tasks|to-?dos?|chores|errands|jobs)|(?:put|add)\s+(?:these|this|those|the\s+following)(?:\s+(?:things|stuff))?\s+(?:in|on|to|into)\s+my\s+(?:tasks?|to-?dos?)(?:\s+list)?"
            + @"|(?:my\s+)?(?:to-?dos?(?:\s+list)?|todo(?:\s+list)?|task\s+list|tasks|things\s+(?:i\s+(?:need|have)\s+)?to\s+do))\b[^:?\n]{0,48}?)\s*[:：]\s*(?<list>\S.+)$", Loose | RegexOptions.Singleline),
        // 「期末前我要做三件事：…」, 「加三个任务：…」, 「明天的待办：…」
        TpListZh = new(TpLeadZh + @"(?<lead>[^：:？?\n]{0,28}?(?:[几两二三四五六七\d]\s*(?:件|样)事情?|(?:[几两二三四五六七\d]|这|这些|这几|以下|一些|新)\s*个?(?:新)?任务|(?:的|我的|今天|明天|本周|这周)?(?:待办|任务清单|任务列表|要做的(?:事情?|有)?|要做(?=\s*[：:]))|作业清单)[^：:？?\n]{0,20}?)\s*[：:]\s*(?<list>\S.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline),
        TpAllDue = new(@"^(?:(?:and\s+)?(?:all|both|everything|they)\s*(?:of\s+them\s+)?(?:are\s+|is\s+)?)?(?:due|by|before)\s+(?<d>[^,;]{3,30})$|^(?:这些?|都|全部|全|统一)+(?:是|要|得)?(?<d>[^，,；;]{2,16}?)(?:之前|以前|前)?(?:截止|交|完成|做完|弄完)?$", Loose),
        TpBefore = new(@"\b(?:before|by|until|for)\s+(?<x>(?:the|my|our)\s+[^,.:;]{3,30}?)\s*$|(?<x>[^，,：:]{2,12}?)(?:之前|以前|前)", Loose),
        TpBullet = new(@"^\s*(?:\d{1,2}[.)、．]|[-–•*·]|[（(]\d{1,2}[）)]|[①-⑩]|第[一二三四五六七]个?是?[，,：:]?|(?:first|second|third|fourth|fifth|last)(?:ly)?[,:]\s|(?:and|then|also)\s)\s*", Loose),
        // "my tasks: what are they", "things to do in Penang: any ideas"
        TpNoTask = new(@"^(?:what|when|where|which|who|how|why|is|are|does|did|can|could|any|anything|none|nothing)\b|^(?:什么|哪些|怎么|有没有|没有|无)|(?:吗|呢|么)$", Loose),
        // 「加个任务，小组会之前打印幻灯片」
        TpTaskBeforeZh = new(TpLeadZh + @"(?:加|新建|添加|记|建)(?:一?个|一?条)?(?:新)?任务[，,：:\s]*(?:在)?(?<x>[^，,。：:\n]{2,12}?)(?:之前|以前|前)(?:要|得|把)?[，,\s]*(?<t>[^，,。？?！!\n]{2,20})[。！!\s]*$", RegexOptions.CultureInvariant),
        TpNoDue = new(@"^\W*(?:(?:there(?:['’]?s|\s+is)\s+)?(?:no|without\s+(?:a|any)?)\s*(?:(?:particular|specific|fixed|set|certain|real)\s+)?(?:deadline|due\s+date|date|day|rush)|none|no|not?\s+(?:yet|really)|any\s*time|whenever|(?:都)?(?:不设截止|没有?截止(?:日期)?|没有|不急|不着急|随便|都行|无所谓|不用(?:设)?(?:截止)?|没有?日期))\W*$", Loose),
        TpNthEn = new(TpLeadEn + @"(?:the\s+)?(?<n>first|second|third|fourth|fifth|last|other|1st|2nd|3rd)(?:\s+(?:one|task))?\s*(?:is\s+|should\s+be\s+|has\s+to\s+be\s+(?:done\s+)?)?(?:due\s+)?(?:by|on|before|for)?\s*(?<d>[^,.?!]{3,24}?)\s*[.!]*\s*$", Loose),
        TpNthZh = new(TpLeadZh + @"(?:第(?<n>[一二三四五])|(?<n>最后一|另一|另外一))(?:个|件|项|样)(?:是|要|得|在)?(?<d>[^，,。？?！!\n]{2,12}?)(?:之前|以前|前|截止|交|做完|完成|弄完)*[。！!\s]*$", RegexOptions.CultureInvariant),
        TpThisWeek = new(@"\bthis\s+week(?:end)?\b|\bend\s+of\s+(?:the|this)\s+week\b|(?:这|本)(?:个)?(?:周|星期|礼拜)(?:末|内|之内|里)?(?![一二三四五六日天])", Loose),
        TpNextWeek = new(@"\bnext\s+week(?:end)?\b|下(?:个)?(?:周|星期|礼拜)(?:末|内|之内|里)?(?![一二三四五六日天])", Loose);

    /// <summary>The things of a list, without their numbers and signs.</summary>
    private static List<string> TpItems(string list)
    {
        var parts = Regex.IsMatch(list, @"[\n;；]") ? Regex.Split(list, @"\s*[\n;；]+\s*")
            : list.Contains('、') ? Regex.Split(list, @"\s*、\s*|\s*[，,]?\s*(?:还有|以及)\s*")
            : list.Any(SearchTerms.IsCjk) ? Regex.Split(list, @"\s*[，,]\s*(?:还有|以及)?\s*")
            : Regex.Split(list, @"\s*,\s*(?:and\s+)?");
        var items = parts.Select(p => TpBullet.Replace(p.Trim(), string.Empty).Trim(' ', '.', '。', ',', '，', '!', '！')).Where(p => p.Length > 1).ToList();
        // "read chapter 5, do past papers and ask Dr Tan", "wash clothes and buy milk"
        if (items.Count > 0 && !items[^1].Any(SearchTerms.IsCjk) && Regex.Match(items[^1], @"^(?<a>\S+\s+\S.*?)\s+and\s+(?<b>\S+\s+\S.*)$", Loose) is { Success: true } two) items = [.. items[..^1], two.Groups["a"].Value.Trim(), two.Groups["b"].Value.Trim()];
        return items;
    }

    /// <summary>The answer already is the last one said once more.</summary>
    private static bool SaidAgain(string answer) => answer.StartsWith("我刚才说的是：", StringComparison.Ordinal) || answer.StartsWith("I said this:", StringComparison.Ordinal) || answer.StartsWith("Saya kata tadi:", StringComparison.Ordinal);

    /// <summary>The one day that words name, or the day before the thing they name ("before the final").</summary>
    private async Task<DateTime?> TpDayAsync(string words, CancellationToken ct)
    {
        var today = FrameClock().Date;
        if (ImageEvents.DatesIn(RelativeDates.SpelledOut(words, today), today).Select(d => d.Date.Date).Distinct().ToList() is [var day]) return day;
        if (TpBefore.Match(words) is { Success: true } before && await SlOneAsync(before.Groups["x"].Value, ct).ConfigureAwait(false) is { } name && await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) is { } it && it.Day.Date > today) return it.Day.Date.AddDays(-1);
        var sunday = today.AddDays((7 - (int)today.DayOfWeek) % 7);
        return TpNextWeek.IsMatch(words) ? sunday.AddDays(7) : TpThisWeek.IsMatch(words) ? sunday : null;
    }

    /// <summary>
    /// "three things to do before the final: read chapter 5, do past papers, ask Dr Tan about week 9": a task card for each. Without a day it is asked once for all of them; "the first one by Monday"
    /// gives one its own.
    /// </summary>
    private async Task<ChatReply?> TaskListAsync(string message, CancellationToken ct)
    {
        var english = !message.Any(SearchTerms.IsCjk);
        if (_taskList is var (waiting, at))
        {
            _taskList = null;
            if (_turnNo - at is >= 1 and <= 2 && message.Length <= 60 && CurrentFrame is not { Waiting: not "none" })
            {
                if (await TaskListDueAsync(message.Trim(), waiting, english, ct).ConfigureAwait(false) is { } given) return given;
                // a question in between: the day may still come
                if (_turnNo - at == 1) _taskList = (waiting, at);
            }
        }

        if (await NthCardAsync(message, english, ct).ConfigureAwait(false) is { } nthCard) return nthCard;
        if (!english && CurrentFrame is not { Waiting: not "none" } && TpTaskBeforeZh.Match(message) is { Success: true } eve && await TpDayAsync(eve.Groups["x"].Value + "之前", ct).ConfigureAwait(false) is { } eveDay)
            return await TaskCardsAsync(message, [(eve.Groups["t"].Value.Trim(), eveDay)], false, ct).ConfigureAwait(false);
        if (message.Length > 400 || CurrentFrame is { Waiting: not "none" } || (english ? TpListEn : TpListZh).Match(message) is not { Success: true } m || WorkNow.WantsText(m.Groups["lead"].Value)) return null;
        var items = TpItems(m.Groups["list"].Value);
        DateTime? all = null;
        // 「待办加一个：给导师发初稿，下周五」: the day belongs to the thing in front of it
        var joined = items.Count > 1 && SaysDay(items[^1]) && OwnWords(items[^1], !english).Length == 0 && !HourSaid.IsMatch(items[^1]);
        if (joined) items = [.. items.Take(items.Count - 2), items[^2] + (english ? " by " + Regex.Replace(items[^1], @"^(?:by|on|before|due)\s+", string.Empty, Loose) : "，" + items[^1])];
        if (items.Count > 2 && TpAllDue.Match(items[^1]) is { Success: true } tail && await TpDayAsync(tail.Groups["d"].Value, ct).ConfigureAwait(false) is { } ofAll) (all, items) = (ofAll, items[..^1]);
        if (Regex.IsMatch(m.Groups["lead"].Value, @"\bthings\s+to\s+do\s+(?:in|at)\b", Loose) || items.Any(i => TpNoTask.IsMatch(i))) return null;
        if (items.Count > 7 || items.Count == 0 || items.Count == 1 && !joined && !Regex.IsMatch(m.Groups["lead"].Value, @"^\W*(?:my\s+)?(?:to-?dos?|todo|task\s+list|tasks?)(?:\s+list)?\s*$", Loose) || items.Any(i => i.Length > 70 || i.Contains('?') || i.Contains('？') || HourSaid.IsMatch(i))) return null;
        all ??= await TpDayAsync(m.Groups["lead"].Value, ct).ConfigureAwait(false);
        Log?.Invoke($"a list of {items.Count} things to do");
        var today = FrameClock().Date;
        var each = new List<(string Title, DateTime? Day)>();
        foreach (var item in items)
        {
            var own = ImageEvents.DatesIn(RelativeDates.SpelledOut(item, today), today).Select(d => d.Date.Date).Distinct().ToList();
            var title = own.Count == 1 ? TaskTitle(TitleFromSentence(item), today) : item;
            each.Add((title.Length > 1 ? title : item, own.Count == 1 ? own[0] : all));
        }

        if (each.All(e => e.Day is not null)) return await TaskCardsAsync(message, each, false, ct).ConfigureAwait(false);
        if (each.Any(e => e.Day is not null))
        {
            var first = await TaskCardsAsync(message, [.. each.Where(e => e.Day is not null)], false, ct).ConfigureAwait(false);
            _taskList = ([.. each.Where(e => e.Day is null).Select(e => e.Title)], _turnNo);
            return first with { Answer = first.Answer + "\n" + FrameMessages.T296(_taskList.Value.Items) };
        }

        _taskList = ([.. each.Select(e => e.Title)], _turnNo);
        return Program(message, FrameReply(FrameMessages.T296(_taskList.Value.Items)), "frame-task");
    }

    /// <summary>The answer to "when are they due?": one day for all, "no deadline", or a day for one of them.</summary>
    private async Task<ChatReply?> TaskListDueAsync(string said, List<string> items, bool english, CancellationToken ct)
    {
        // 「垃圾袋算了，家里还有」, "skip the bin bags": that one is not put down, and the others are still asked about
        if (said.Length <= 60 && !AsksByForm(said) && (english ? TpNotThatEn : TpNotThatZh).IsMatch(said) && items.Where(i => TpNamedIn(i, said, english)).ToList() is [var off])
        {
            var rest = items.Where(i => i != off).ToList();
            _taskList = rest.Count > 0 ? (rest, _turnNo) : null;
            return Program(said, FrameReply(FrameMessages.T419(off) + (rest.Count > 0 ? "\n" + FrameMessages.T296(rest) : string.Empty)), "frame-cancel");
        }

        if (TpNoDue.IsMatch(said) && !(english && said.Trim(' ', '.', '!').Equals("no", StringComparison.OrdinalIgnoreCase))) return await TaskCardsAsync(said, [.. items.Select(i => (i, (DateTime?)null))], true, ct).ConfigureAwait(false);
        if (RefusesOnly(said)) return Program(said, FrameReply(FrameMessages.T16()), "frame-cancel");
        // 「洗衣液周日前」, "detergent by sunday", also as the model writes it ("Move the deadline of buy detergent to Sunday."): the day of that one
        if (!AsksByForm(said) && items.Where(i => TpNamedIn(i, said, english)).ToList() is [var named] && await TpDayAsync(said, ct).ConfigureAwait(false) is { } itsDay && itsDay >= FrameClock().Date
            && ContentOf(TpDueWords.Replace(IntentFrame.WithoutDatesAndTimes(Regex.Replace(said, Regex.Escape(named), " ", Loose)), " ")) is var over && over.Where(c => !named.Contains(c, StringComparison.OrdinalIgnoreCase)).Count() <= 3)
        {
            var card = await TaskCardsAsync(said, [(named, itsDay)], false, ct).ConfigureAwait(false);
            if (items.Count == 1) return card;
            _taskList = ([.. items.Where(i => i != named)], _turnNo);
            return card with { Answer = card.Answer + "\n" + FrameMessages.T296(_taskList.Value.Items) };
        }

        if ((english ? TpNthEn : TpNthZh).Match(said) is { Success: true } nth && await TpDayAsync(nth.Groups["d"].Value, ct).ConfigureAwait(false) is { } its)
        {
            if (NthOfList(nth.Groups["n"].Value, items.Count) is not { } which) return null;
            var one = await TaskCardsAsync(said, [(items[which], its)], false, ct).ConfigureAwait(false);
            if (items.Count == 1) return one;
            _taskList = ([.. items.Where((_, i) => i != which)], _turnNo);
            return one with { Answer = one.Answer + "\n" + FrameMessages.T296(_taskList.Value.Items) };
        }

        if (AsksByForm(said) || ContentOf(IntentFrame.WithoutDatesAndTimes(Regex.Replace(said, @"\b(?:all|both|everything|of|them|are|is|due|by|before|on|for|the|same|day|let['’]?s|say|make|it|end|this|next|week|weekend)\b|都|全部|统一|截止|就|吧|之?前|以前|周|内|末|本|这|下", " ", Loose))).Length > 6) return null;
        return await TpDayAsync(said, ct).ConfigureAwait(false) is { } day && day >= FrameClock().Date ? await TaskCardsAsync(said, [.. items.Select(i => (i, (DateTime?)day))], false, ct).ConfigureAwait(false) : null;
    }

    /// <summary>One of the things asked about, by its own word: 「垃圾袋」 of 「买垃圾袋」, "bin bags" of "buy bin bags".</summary>
    private static bool TpNamedIn(string item, string said, bool english) => said.Contains(item, StringComparison.OrdinalIgnoreCase)
        || (english ? WordsOf(item, false).Where(w => w.Length > 3).ToList() is { Count: > 0 } words && words.Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase))
            : Regex.Replace(item, "^(?:去)?[买交写做还拿取看洗修寄打回问找带订办填改](?=.{2})", string.Empty) is { Length: > 1 } thing && said.Contains(thing, StringComparison.Ordinal));

    /// <summary>From nought; null when the list is shorter.</summary>
    private static int? NthOfList(string word, int count) => (word.ToLowerInvariant() switch { "first" or "1st" or "一" => 0, "second" or "2nd" or "二" => 1, "third" or "3rd" or "三" => 2, "fourth" or "四" => 3, "fifth" or "五" => 4, _ => count - 1 }) is var at && at < count ? at : null;

    /// <summary>A task card for each of them, and one answer about them all.</summary>
    private async Task<ChatReply> TaskCardsAsync(string message, List<(string Title, DateTime? Day)> tasks, bool noDue, CancellationToken ct)
    {
        var f = NewFrame("typed", message);
        var (made, other) = (new List<(string Title, DateTime? Day)>(), new List<string>());
        foreach (var (title, day) in tasks)
        {
            (f.IsTask, f.Title, f.Date, f.DateWords, f.Start, f.End, f.TimeWords, f.Waiting, f.NoDue, f.Said) = (true, title, day, day is { } d ? DayText(d, !title.Any(SearchTerms.IsCjk)) : null, null, null, null, "none", noDue, title);
            var before = f.StagedIds.Count;
            var step = await TaskStepAsync(f, string.Empty, ct).ConfigureAwait(false);
            if (f.StagedIds.Count > before) made.Add((title, day));
            else if (step.Answer.Length > 0) other.Add(step.Answer);
            f.Waiting = "none";
        }

        _frame = f;
        var pending = PendingStaged(f).Count;
        _taskCards = pending > 1 ? ([.. PendingStaged(f).Select(p => p.Id)], _turnNo) : null;
        if (made.Count > 0) other.Insert(0, FrameMessages.T297(made));
        return Program(message, FrameReply(string.Join("\n", other), pending > 0 ? ConfirmActions(f, pending) : null), "frame-task");
    }

    // what is said right after an answer ----------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        TpNotThatEn = new(@"\b(?:skip|forget|scrap|drop|never\s*mind|nvm|leave\s+(?:out|off)|no\s+need|not\s+need(?:ed)?|don['’]?t\s+(?:need|add|bother)|cancel|remove|delete|without|already\s+(?:have|got|bought|did)|still\s+have)\b", Loose),
        TpDueWords = new(@"\b(?:move|set|make|change|put|the|deadline|due|date|of|for|to|by|before|on|is|are|it|task|a|add|and)\b|把|将|的|截止|日期|时间|改到|改成|定在|定到|设在|是|要|得|就|吧|之?前|以前|加个任务|任务|[：:，,。.]", Loose),
        TpNotThatZh = new("算了|不用了?|不要了?|不买|不加|不需要|不必|跳过|取消|划掉|去掉|删掉|删了|免了|已经(?:买|交|做|有|写|还)", RegexOptions.CultureInvariant),
        // "cancel the lunch", 「打球取消吧」, of a card that waits
        TpDropEn = new(TpLeadEn + @"(?:(?:can|could)\s+(?:you|we)\s+|i\s+want\s+to\s+|let['’]?s\s+)?(?:cancel|drop|remove|delete|scrap|forget|skip)\s+(?:the\s+|my\s+|that\s+|our\s+)(?<x>[^,.?!\n]{3,40}?)(?:\s+(?:card|one|please|pls|then|instead|thing))*\s*[.!?]*\s*$", Loose),
        TpDropZh = new(TpLeadZh + @"(?:把|将)?(?<x>[^，,。？?！!\n]{2,14}?)(?:那条|那个|这条)?(?:取消|去掉|删掉|删了|撤掉|不要)(?:了|吧|掉|一下)*[。！!\s]*$|" + TpLeadZh + @"(?:取消|去掉|删掉|撤掉|不要)(?<x>[^，,。？?！!\n]{2,14}?)(?:那条|那个|这条)?(?:了|吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "no, the time, not the day"
        TpTimeNotDay = new(@"^\W*(?:(?:no|wait|oh|sorry|i\s+(?:mean|meant|said))[,\s]+)*(?:the\s+)?(?:time|hour|day|date)[,\s]+not\s+(?:the\s+)?(?:time|hour|day|date)\W*$|^(?:不对?|哎|我(?:是)?(?:说的?是?|指的?是?|要改的?是)|[，,\s])*(?:是)?(?:时间|钟点|几点|日期|日子|哪天)[，,]?(?:不是|而不是)(?:时间|钟点|几点|日期|日子|哪天)[。！!\s]*$", Loose),
        // "whats his email", 「谭老师的邮箱是多少」, 「怎么联系老师」
        TpContactEn = new(TpLeadEn + @"(?:(?:what(?:['’]?s|\s+is|\s+are)|do\s+(?:you|we)\s+(?:know|have)|(?:can|could)\s+(?:you|i)\s+(?:give|get|have|tell|find)(?:\s+me)?|give\s+me|tell\s+me|i\s+need|where\s+(?:is|can\s+i\s+find)|find)\s+(?<w>(?:his|her|their|the\s+[a-z]+(?:['’]?s)?|my\s+[a-z]+(?:['’]?s)?|(?:dr|mr|ms|mrs|prof|madam|sir)\.?\s+[a-z]+(?:['’]?s)?|[a-z]+['’]s))\s+(?:e-?mail(?:\s+(?:address|id))?|(?:phone|mobile|contact|whatsapp|office)\s*(?:number|no\.?|info(?:rmation)?|details)?|number|contacts?)|how\s+(?:do|can|should)\s+i\s+(?:contact|reach|get\s+(?:in\s+touch\s+with|hold\s+of))\s+(?<w>[^,.?!\n]{2,30}?))\s*[?.!]*\s*$", Loose),
        TpContactZh = new(TpLeadZh + @"(?:(?:你)?(?:知道|有|有没有|给我|告诉我|查一?下)?(?<w>[他她](?:们)?|(?!怎么|如何|添加|换|改|设)[^，,。？?！!\s的]{0,6}?(?:老师|教授|博士|讲师|导员|助教|同学|组员|组长|学长|学姐|队友)|(?!我|自己|这|那|哪|怎么|如何)[^，,。？?！!\s的]{2,8}?(?=的))的?(?:邮箱(?:地址)?|电子?邮[箱件](?:地址)?|邮件地址|电邮|电话(?:号码?)?|手机(?:号码?)?|微信号?|联系方式|email)(?:是)?(?:多少|什么|几号|哪个|吗|有吗|呢|给我)?|(?:怎么|如何|怎样)(?:才能)?(?:联系|找)(?:到|上)?(?<w>[他她](?:们)?|[^，,。？?！!\s]{0,6}?(?:老师|教授|博士|讲师|导员|助教|同学|组员|组长|学长|学姐|队友)))[？?。！!\s]*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        TpAddress = new(@"(?:e-?mail|电子?邮[箱件]|邮箱|电邮)?\s*[:：]?\s*(?<v>[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,})", Loose),
        TpPhone = new(@"(?:phone|tel(?:ephone)?|mobile|contact(?:\s+(?:no|number))?|whatsapp|电话|手机|联系方式)\s*(?:no\.?|number|号码?)?\s*[:：]\s*(?<v>\+?\d[\d\s-]{6,18}\d)", Loose),
        // "till week 14" behind "tutorial every Monday"
        TpTillWeek = new(TpLeadEn + @"(?:(?:it['’]?s\s+)?(?:only\s+)?)(?:until|till|til|up\s+to|for|from\s+week\s+\d+\s+to)\s+(?:week\s+\d{1,2}|\d{1,2}\s+weeks|the\s+end\s+of\s+(?:the\s+)?(?:semester|term|month|year))\s*[.!]*\s*$|^(?:一直)?(?:到|上到|开到|排到)第?(?:\d{1,2}|[一二三四五六七八九十]{1,3})周(?:为止|结束)?[。！!\s]*$|^(?:一直)?(?:到|上到|开到|排到)(?:学期末|期末|月底|年底)(?:为止)?[。！!\s]*$", Loose),
        // "I need to return that book", 「我要还书」: of a task that is there
        TpHaveToEn = new(TpLeadEn + @"(?:i|we)\s+(?:still\s+|also\s+|really\s+|just\s+)*(?:need\s+to|have\s+to|have\s+got\s+to|got\s+to|must|should|ought\s+to)\s+(?<x>(?!remember\b|know\b|think\b|be\b|go\s+now)[^,.?!\n]{4,50}?)(?:\s+(?:too|as\s+well|soon|some\s*time))?\s*[.!]*\s*$", Loose),
        TpHaveToZh = new(@"^(?:对了|哦|我们?|还|好像|记得|也|[，,\s])*(?:要|得|应该|需要|必须|该)(?<x>[^，,。？?！!\n]{2,16}?)(?:了|的)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TpDoing = new(@"\b(?:the|an?|my|our|that|this|these|those|it|to|of|for|in|on|at|and|some|up|back|his|her|their|do|finish|complete|submit|hand|turn|write|work|start|go|get|see|attend|visit)\b", Loose),
        TpDoingZh = new("^(?:去|把|先|再|赶紧|交|写|做|弄|完成|搞定|搞|准备)+|[的了把那个本这些]", RegexOptions.CultureInvariant);

    /// <summary>All the words of <paramref name="said"/> that say something stand in the title, in their order: "return that book" of "Return library book", 「还书」 of 「还图书馆的书」.</summary>
    private static bool TpHolds(string said, string title)
    {
        if (said.Any(SearchTerms.IsCjk))
        {
            var core = TpDoingZh.Replace(said.Trim(), string.Empty);
            if (core.Length < 2) return false;
            var at = 0;
            foreach (var c in core)
            {
                at = title.IndexOf(c, at) + 1;
                if (at == 0) return false;
            }

            return true;
        }

        var words = Regex.Matches(TpDoing.Replace(said, " "), @"[A-Za-z0-9]+").Select(w => w.Value.ToLowerInvariant()).ToList();
        var there = Regex.Matches(title, @"[A-Za-z0-9]+").Select(w => w.Value.ToLowerInvariant()).ToList();
        return words.Any(w => w.Length >= 4) && words.All(w => there.Any(t => t == w || w.Length >= 4 && (t.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(t, StringComparison.Ordinal) && t.Length >= 4)));
    }

    private static readonly Regex
        // "can you move the Tuesday one", 「周二那个会」: the one thing of that day
        TpDropDayEn = new(@"^\W*(?:(?:ok(?:ay)?|and|actually|but|then|just|please|pls|can\s+you|could\s+you|let['’]?s|wait)[,\s]+)*(?:(?:drop|cancel|remove|delete|skip|scrap|forget|not|lose|leave\s+out|take\s+(?:out|off))\s+(?:the\s+|that\s+|my\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)(?:['’]?s)?(?:\s+(?:one|card|session|class|time))?|(?:the\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]?s)?\s+(?:one|card|session)\s+(?:is\s+(?:off|not\s+needed|out)|isn['’]?t\s+needed|can\s+go))(?:\s+(?:please|pls|then|though|tho|thanks|out))*\W*$", Loose),
        TpDropDayZh = new(@"^\W*(?:(?:那|算了|嗯|好|把|将|帮我|请|不过|还是)[，,\s]*)*(?:(?<d>(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|(?:\d{1,2}月)?\d{1,2}[号日])(?:的)?(?:那|这)?(?:一)?(?:次|个|张|条|场|节|天)?(?:的)?(?:就|可以|先|还是|也)*(?:不要|不用|取消|去掉|删掉|删|撤掉|撤|别要|算|不去)|(?:取消|去掉|删掉|撤掉|不要|不去)(?<d>(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|(?:\d{1,2}月)?\d{1,2}[号日])(?:的)?(?:那|这)?(?:一)?(?:次|个|张|条|场|节|天)?)(?:了|吧|掉|啦)*\W*$", RegexOptions.CultureInvariant),
        TpDayOneEn = new(@"\b(?:the|my|our)\s+(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]?s)?\s+(?<k>one|thing|meeting|class|exam|entry|event|appointment)\b|\b(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)['’]s\s+(?<k>one|thing|meeting|class|exam|entry|event|appointment)\b", Loose),
        TpDayOneZh = new(@"(?<d>(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|(?:\d{1,2}月)?\d{1,2}[号日])(?:的)?(?:那个|那场|那次|那节|那件)(?<k>会|课|考试|安排|事情?|活动|日程)?", RegexOptions.CultureInvariant),
        TpWaitNo = new(@"^\s*(?:(?:wait|oh|hold\s+on|hang\s+on|hmm+|ah|argh|no)[,.\s]+)+(?=i(?:['’]ve)?\s+(?:already\s+|also\s+)?(?:have|got|['’]ve)\b)", Loose),
        TpIsThe = new(TpLeadEn + @"(?<d>(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)\s+is\s+(?:the|my|our)\s+(?<x>[^,.?!\n]{3,40}?)(?:[,\s]+(?:right|yeah|yes|no|correct|isn['’]?t\s+it))?\s*\??\s*$", Loose),
        // "did you really move it?", 「日历里改了吗」
        TpReally = new(@"^\s*(?:(?:ok(?:ay)?|so|wait|and|but|hey)[,\s]+)*(?:did\s+(?:you|it|that)\s+(?:(?:really|actually|even|already)\s+)?(?:move|change|update|shift|do|mark|tick|add|save|put|work|go\s+through|get\s+(?:moved|changed|updated|saved))(?:\s+(?:it|that|the\s+(?:meeting|entry|calendar|time|date|day)))?(?:\s+(?:in|on)\s+(?:my|the)\s+calendar)?|(?:is|was|has)\s+(?:it|that)\s+(?:been\s+)?(?:(?:really|actually|already)\s+)?(?:moved|changed|updated|done)(?:\s+(?:in|on)\s+(?:my|the)\s+calendar)?|have\s+you\s+(?:(?:really|actually|already)\s+)?(?:moved|changed|updated|done)(?:\s+(?:it|that|the\s+(?:meeting|entry|calendar)))?(?:\s+(?:yet|already|in\s+(?:my|the)\s+calendar))?)\s*\?*\s*$"
            + @"|^(?:那么?|所以|你|日历里?|日程里?|真的?|确定|[，,\s])*(?:都|已经|到底)?(?:帮我)?(?:改|挪|动|换|标|加|记|写|放|存)(?:好|过|成功|过去|掉|上|进去|(?:进|到)(?:日历|任务)(?:里)?(?:去)?|进)?(?:了)?(?:吗|没有?|么)[？?。\s]*$", Loose),
        TpSameOn = new(@"^\s*(?:(?:and|also|then|ok(?:ay)?)[,\s]+)*(?:the\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s+(?:the\s+)?same(?:\s+(?:too|please|as\s+well))*\s*[.!]*\s*$", Loose),
        TpRoomOnly = new(@"^\s*(?:(?:it['’]?s|that['’]?s|and|oh)\s+)*(?:(?:in|at)\s+)?(?<p>(?:his|her|their|my|our)\s+(?:office|room|place|lab|house|home|cubicle|classroom))\s*[.!]*\s*$", Loose),
        // "ok now actually move it", 「那现在真改吧」: after a text for the others that told of a move
        TpDoIt = new(@"^\s*(?:(?:ok(?:ay)?|now|so|then|and|please|can\s+you|you\s+can)[,\s]+)*(?:(?:actually|really|also|just)\s+(?:move|change|do|shift|make)\s+(?:it|that|the\s+(?:change|move)|the\s+(?:meeting|entry)(?:\s+itself)?)(?:\s+(?:too|as\s+well|now|for\s+real|there|please))*|(?:move|change|shift)\s+(?:it|that)\s+(?:for\s+real|too|as\s+well|in\s+(?:my|the)\s+calendar)(?:\s+(?:too|now|please))*)\s*[.!]*\s*$"
            + @"|^(?:那么?|好的?|现在|你|就|帮我|把它?|日历里?|日程|[，,\s])*(?:真的?|真正|实际|也)(?:帮我)?(?:改|挪|动)(?:一下|过去|过来|掉)?(?:吧|了|啊)*[。！!\s]*$", Loose),
        TpTextMoveEn = new(@"\b(?:the|our|my)\s+(?<x>[a-z][^,.:!?\n]{2,38}?)\s+(?:is|has\s+been|was|will\s+be|got)\s+(?:now\s+)?(?:(?:moved|changed|pushed|shifted|postponed|rescheduled)\s+(?:back\s+)?)?(?:to|at|on)\s+(?<w>[^,.!?\n]{1,40}?)\s*[.!]*\s*$", Loose),
        TpTextMoveZh = new(@"(?:说|告诉[^，,：:。\n]{0,8}|通知[^，,：:。\n]{0,8}|[：:，,])(?<r>[^，,。：:说\n]{2,12}?(?:改|挪|推迟|提前)(?:到|成|在|至)?[^，,。\n]{1,14}?)(?:了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TpAfterIt = new(@"^\s*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what(?:['’]?s|\s+is|\s+comes)\s+(?:next\s+)?(?:right\s+)?after(?:\s+(?:it|that|this|them))?|what\s+about\s+after(?:wards|\s+(?:it|that))?|(?:and\s+)?after\s+(?:it|that)\s*(?=\?))\s*\?*\s*$|^(?:那么?|[，,\s])*(?:它|这个|那个|这条|那条)?(?:的)?(?:后面|之后|以后|接着|下一个)(?:呢|(?:是|有|还有)?什么(?:事|安排)?(?:呢|吗)?)[？?。\s]*$", Loose);

    /// <summary>"It is nowhere. Add it as a new entry?" and then a question of its own: the offer is over, and the question is answered.</summary>
    private void OfferOver(string message)
    {
        if (_changeAsk is { Targets.Count: 0, Past: false } offered && offered.Turn == _turnNo - 1 && CurrentFrame?.Id == offered.FrameId && AsksByForm(message) && !SaysWhen(message)) (_frame, _changeAsk) = (null, null);
    }

    /// <summary>What was said in the shortest way, in words that are known.</summary>
    private async Task<string?> TpPlainerAsync(string text, bool english, int before, CancellationToken ct)
    {
        if (english && TpWaitNo.Match(text) is { Success: true, Length: > 0 } wait) return text[wait.Length..];
        // "can you move the Tuesday one to Friday", 「周二那个会能不能往后挪一天」
        // (not when the program has just asked which of two is meant: then the day is the answer)
        if (!(_changeAsk is { Targets.Count: > 0 } which && which.Turn == _turnNo - 1) && (english ? TpDayOneEn : TpDayOneZh).Match(text) is { Success: true } dayOne && await TpDayAsync((english ? "on " : string.Empty) + dayOne.Groups["d"].Value, ct).ConfigureAwait(false) is { } on)
        {
            // two cards of one name wait: the day says which of them it is, and stays in the sentence
            if (_cardsOf is not null && CurrentFrame is { StagedIds.Count: > 1 } several && PendingStaged(several) is { Count: > 1 } cards9 && cards9.Count(c => Field(c.Proposal.Payload, "date") == on.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) == 1)
                return english ? null : Regex.Replace(text.Remove(dayOne.Index, dayOne.Length).Insert(dayOne.Index, dayOne.Groups["d"].Value), "^(?:把|将)", string.Empty) is var short9 && short9 != text ? short9 : null;
            var kind = dayOne.Groups["k"].Value.ToLowerInvariant() switch { "meeting" or "会" => TitleMeet, "class" or "课" => TitleClass, "exam" or "考试" => TitleExam, _ => null };
            var ahead9 = await AheadAsync(ct).ConfigureAwait(false);
            // two of that name: the day says which, so it stays in the sentence and the older rules read it
            if (ahead9.Where(a => !a.Task && a.Day.Date == on && kind?.IsMatch(a.Title) != false).ToList() is [var only] && ahead9.Count(a => !a.Task && a.Title.Equals(only.Title, StringComparison.OrdinalIgnoreCase)) == 1)
            {
                var name = PlannerTools.SplitPlace(only.Title).Title.Trim();
                return text.Remove(dayOne.Index, dayOne.Length).Insert(dayOne.Index, english ? "the " + name : name).Trim();
            }
        }

        // "ok so Tuesday is the group thing, right?"
        if (english && TpIsThe.Match(text) is { Success: true } isThe && await SlOneAsync(isThe.Groups["x"].Value, ct).ConfigureAwait(false) is { } named) return $"is the {named} on {isThe.Groups["d"].Value}?";
        if (english && TpSameOn.Match(text) is { Success: true } sameOn) return $"{sameOn.Groups["d"].Value} too";
        if (english && TpRoomOnly.Match(text) is { Success: true } room && await FocusAsync(1, ct).ConfigureAwait(false) is { Task: false }) return "at " + room.Groups["p"].Value.Trim();
        // the move the text told of is made now
        if (_turnNo > 1 && TpDoIt.IsMatch(text) && SaidBefore(4).Select(t => (english ? TpTextMoveEn : TpTextMoveZh).Match(t)).FirstOrDefault(m => m.Success) is { } told)
            return english ? $"move the {told.Groups["x"].Value.Trim()} to {told.Groups["w"].Value.Trim()}" : told.Groups["r"].Value.Trim();
        if (TpAfterIt.IsMatch(text) && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } it)
        {
            _afterOf = ((await AheadAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Day.Date == it.Day.Date && PlannerTools.SplitPlace(a.Title).Title.Trim().Equals(it.Name, StringComparison.OrdinalIgnoreCase)) is { Line.Length: > 0 } nowOf ? nowOf.Line : it.Line, _turnNo);
            return it is { Card: not null, Task: false, End: { } itsEnd } ? english ? $"What is on {DayText(it.Day, true)} after {itsEnd:HH:mm}?" : $"{DayText(it.Day, false)}{itsEnd:HH:mm}以后有什么安排？"
                : english ? $"what is after the {it.Name}?" : $"{it.Name}之后还有什么安排";
        }

        // "how long between them" of the thing and the one after it
        if (_afterOf is var (first, at) && at == before && (english ? LtBetweenEn : LtBetweenZh).IsMatch(text) && _dayListed is [var next] && next != first) _twoTold = (first, next, before);
        return null;
    }

    private async Task<ChatReply?> PlainToldAsync(string message, string text, bool english, CancellationToken ct)
    {
        var before = _turnNo - 1;
        // "no the time not the day" right after a change: what was changed
        if (_turnNo > 1 && TpTimeNotDay.IsMatch(text) && _lastAtOnce is { } done && _turnNo - done.Turn <= 2) return Listed(message, FrameMessages.T237(done.Title, done.Was, done.Now), [$"{done.Now} {done.Title}"]);
        // whose address it is: read from a course plan that gives it, and never made up
        if ((english ? TpContactEn : TpContactZh).Match(text) is { Success: true } contact) return await ContactAsync(message, contact.Groups["w"].Value, ct).ConfigureAwait(false);
        // "the one with Ben", 「周日的」 to "which of the two cards?"
        if (_dropAsked is var (cards, dropAt) && _turnNo - dropAt is 1 or 2 && text.Length <= 40)
        {
            var today = FrameClock().Date;
            var days = ImageEvents.DatesIn(RelativeDates.SpelledOut(text, today), today).Select(d => DayText(d.Date.Date, english)).ToList();
            var which = Regex.Match(text, @"\b(first|second|third|last)\b|第([一二三])|最后", Loose) is { Success: true } n ? NthOfList(n.Groups[2].Success ? n.Groups[2].Value : n.Groups[1].Value, cards.Count) : null;
            var meant = which is { } i ? [cards[i]] : days.Count == 1 ? [.. cards.Where(c => c.Line.Contains(days[0], StringComparison.Ordinal))] : cards.Where(c => TpHolds(Regex.Replace(text, @"\b(?:the|one|with|that|please|cancel|drop|remove)\b|那个|那条|的|吧|和|跟", " ", Loose).Trim(), c.Title)).ToList();
            if (meant is [var chosen] && Gate.Get(chosen.Id) is { Status: ProposalStatus.Pending } still) return WaitingCard(chosen.Id, still.Changes.First(c => c.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd), message);
        }

        // "did you really move it?", 「真的改了吗」
        if (_turnNo > 1 && TpReally.IsMatch(text) && CurrentFrame is { Waiting: "none", StagedIds.Count: > 0 } card9 && PendingStaged(card9) is { Count: > 0 } waiting9 && !(_lastAtOnce is { } sure && sure.Turn == before)) return FrameReply(FrameMessages.T19(waiting9[^1].Proposal.Target != PlannerTools.TargetScheduleAdd));
        if (_turnNo > 1 && TpReally.IsMatch(text)) return _lastAtOnce is { } moved && _turnNo - moved.Turn <= 4 ? Listed(message, FrameMessages.T237(moved.Title, moved.Was, moved.Now), [$"{moved.Now} {moved.Title}"]) : FrameReply(FrameMessages.T238(true));
        // "till week 14" behind a weekly thing: only the next one is put down
        if (_turnNo > 1 && TpTillWeek.IsMatch(text) && _weeklyAt == before) return FrameReply(FrameMessages.T276Ok());
        // "cancel the lunch" while the card "lunch with Mia" waits
        if (CurrentFrame is not { Waiting: not "none" } && (english ? TpDropEn : TpDropZh).Match(text) is { Success: true } drop && drop.Groups["x"].Value.Trim() is { Length: > 1 } off
            && Gate.Pending().Select(p => (p.Id, Card: p.Changes.FirstOrDefault(c => c.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd))).Where(c => c.Card is not null && TpHolds(off, Field(c.Card.Payload, "title"))).ToList() is { Count: > 0 } dropped
            && !(await AheadAsync(ct).ConfigureAwait(false)).Any(a => TpHolds(off, a.Title) && dropped.All(d => !a.Title.Equals(Field(d.Card!.Payload, "title"), StringComparison.OrdinalIgnoreCase))))
        {
            if (dropped is [var card]) return WaitingCard(card.Id, card.Card!, message);
            // two cards of that name: which of them
            var two = NewFrame("typed", message);
            var lines = new List<(string Id, string Title, string Line)>();
            foreach (var (id, change) in dropped.Take(6))
            {
                var (name, task) = (Field(change!.Payload, "title"), change.Target == BuiltinTools.TargetTasksAdd);
                if (!DateTime.TryParse(Field(change.Payload, task ? "due" : "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)) continue;
                two.StagedIds.Add(id);
                lines.Add((id, name, FrameMessages.CardLabel(name, FrameMessages.When(on, Field(change.Payload, "start") is { Length: > 0 } start ? start : null, Field(change.Payload, "end") is { Length: > 0 } end ? end : null, Field(change.Payload, "start").Length == 0))));
            }

            if (lines.Count > 1)
            {
                _dropAsked = (lines, _turnNo);
                return FrameReply(FrameMessages.T298([.. lines.Select(l => l.Line)]), DropActions(two, lines.Count));
            }
        }

        // "I need to return that book": it is there already
        if (text.Length <= 60 && (english ? TpHaveToEn : TpHaveToZh).Match(text) is { Success: true } have && have.Groups["x"].Value is var x && !SaysDay(x) && !HourSaid.IsMatch(x) && BareHourIn(x) is null
            && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => TpHolds(x, a.Title)).ToList() is [var its] && (its.Task || x.Trim().Length >= (english ? 6 : 3))) return Listed(message, its.Task ? FrameMessages.T268(its.Line) : FrameMessages.T88Line(its.Line), [its.Line]);
        return null;
    }

    /// <summary>"The first one by Monday", "the third tomorrow" of the task cards just put down.</summary>
    private async Task<ChatReply?> NthCardAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 60 || _taskCards is not var (ids, madeAt) || _turnNo - madeAt is not (>= 1 and <= 4) || (english ? TpNthEn : TpNthZh).Match(message) is not { Success: true } nth || HourSaid.IsMatch(nth.Groups["d"].Value)) return null;
        if (await TpDayAsync(nth.Groups["d"].Value, ct).ConfigureAwait(false) is not { } day || NthOfList(nth.Groups["n"].Value, ids.Count) is not { } at || Gate.Get(ids[at]) is not { Status: ProposalStatus.Pending } card) return null;
        _taskCards = (ids, _turnNo);   // "the second one …" may come next
        return ReviseTaskCard(card, new PendingRevision(message, day, null, null, null, false, null));
    }

    /// <summary>The address or the number of somebody, when exactly one stands in the course plans; else where it is usually found.</summary>
    private async Task<ChatReply> ContactAsync(string message, string who, CancellationToken ct)
    {
        if (KnowledgeStore is { } kb)
        {
            var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
            var phone = Regex.IsMatch(message, @"phone|mobile|number|whatsapp|电话|手机", Loose);
            var name = Regex.Replace(who, @"['’]?s$|^(?:dr|mr|ms|mrs|prof|madam|sir|the|my)\.?\s+|老师|教授|博士|讲师", string.Empty, Loose).Trim();
            var found = await Task.Run(() => plans.SelectMany(p => p.Pages).SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty).Split('\n').Where(l => l.Length < 300).SelectMany(l => (phone ? TpPhone : TpAddress).Matches(l).Select(v => new PlanFact.Fact(v.Groups["v"].Value.Trim(), l.Trim(), h))))
                .DistinctBy(f => f.Value, StringComparer.OrdinalIgnoreCase).ToList(), ct).ConfigureAwait(false);
            if (found.Count > 1 && name.Length > 1 && found.Where(f => f.Line.Contains(name, StringComparison.OrdinalIgnoreCase) || f.Value.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: 1 } one) found = one;
            if (found is [var only]) return ChatReply.Of(PlanFact.Answer(only)) with { ByProgram = true, Sources = SourcesOf([only.Hit]), Retrieval = PlanTrace(1) };
        }

        return FrameReply(FrameMessages.T259(LiveAsk.Topic.Contact, FrameClock()));
    }
}

public static partial class FrameMessages
{
    /// <summary>Several cards under To confirm go by the name that was called off.</summary>
    public static string T298(IReadOnlyList<string> lines)
    {
        var list = string.Join("\n", lines.Select(l => "- " + l));
        return PromptLanguage.A($"待确认里有 {lines.Count} 条对得上，都还没有进日历：\n{list}\n要撤掉哪一条？说是哪一天的就行。", $"{lines.Count} cards under To confirm match; none of them is in your calendar yet:\n{list}\nWhich one should go? The day is enough.", $"{lines.Count} kad di Pengesahan sepadan; belum ada dalam kalendar anda:\n{list}\nYang mana satu perlu dibuang? Nyatakan harinya sahaja.");
    }

    /// <summary>Tasks of one sentence without a last day.</summary>
    public static string T419(string item) => PromptLanguage.A($"好，「{item}」不加了。", $"OK, \"{item}\" is left out.", $"Baik, \"{item}\" tidak ditambah.");

    /// <summary>12-27: "cancel it" right after a change that was written: the change is taken back with a word, the entry is deleted on the Calendar page.</summary>
    public static string T420(string name, string now, string was) => PromptLanguage.A($"「{Bare(name)}」现在是 {now}（原来是 {was}）。要撤回这次改动，说「撤销」；要删掉这件事，请在「日历」页点它。",
        $"\"{Bare(name)}\" is now on {now} (it was {was}). To take this change back, say \"undo\"; to delete the entry, click it on the Calendar page.",
        $"\"{Bare(name)}\" kini pada {now} (asalnya {was}). Untuk membatalkan perubahan ini, taip \"undo\"; untuk memadam entri itu, klik padanya di halaman Kalendar.");

    /// <summary>A text was asked for, and what the model wrote left out something that was said, twice.</summary>
    public static string T422() => PromptLanguage.A("这段话没写好：你说的内容它漏了，所以没给你看。请再说一次，写明给谁、写什么。",
        "I could not write this text properly: it left out something you said, so I am not showing it. Please say it once more, with who it is for and what it should say.",
        "Teks ini tidak dapat ditulis dengan betul: ada yang anda sebut tertinggal, jadi saya tidak memaparkannya. Sila nyatakan sekali lagi untuk siapa teks itu dan apa isinya.");

    /// <summary>12-27: "cancel it" while a change waits.</summary>
    public static string T421(string name, string to) => PromptLanguage.A($"「{Bare(name)}」改到 {to} 这件事还在待确认里。不改了，就点卡片上的「{InterfaceNames.Ignore}」；要删掉这件事，请在「日历」页点它。",
        $"The change of \"{Bare(name)}\" to {to} still waits. To drop the change, press \"{InterfaceNames.Ignore}\" on its card; to delete the entry, click it on the Calendar page.",
        $"Perubahan \"{Bare(name)}\" kepada {to} masih menunggu. Untuk membuang perubahan itu, klik \"{InterfaceNames.Ignore}\" pada kadnya; untuk memadam entri itu, klik padanya di halaman Kalendar.");

    public static string T296(IReadOnlyList<string> items) => items.Count == 1
        ? PromptLanguage.A($"「{items[0]}」什么时候截止？没有截止就说「不设截止」。", $"When is \"{items[0]}\" due? Say \"no deadline\" if there is none.", $"Bilakah tarikh akhir \"{items[0]}\"? Taip \"no deadline\" jika tiada.")
        : PromptLanguage.A($"{items.Count} 个任务：{string.Join("；", items)}。什么时候截止？说一个日子就都按它，也可以一个一个说，比如「第一个周一前」；没有截止就说「不设截止」。",
            $"{items.Count} tasks: {string.Join("; ", items)}. When are they due? One day is enough for all, or go one by one, for example \"the first one by Monday\". Say \"no deadline\" if there is none.",
            $"{items.Count} tugas: {string.Join("; ", items)}. Bilakah tarikh akhirnya? Satu hari sudah cukup untuk semua, atau nyatakan satu demi satu, contohnya \"the first one by Monday\". Taip \"no deadline\" jika tiada.");

    /// <summary>Several task cards of one sentence.</summary>
    public static string T297(IReadOnlyList<(string Title, DateTime? Day)> made)
    {
        var same = made.Select(m => m.Day).Distinct().ToList() is [var one] ? one : null;
        var alone = made.Count == 1;
        string Due(DateTime? d) => d is { } day ? PromptLanguage.A($"截止 {PlainDay(day)}", $"due {PlainDay(day)}", $"tarikh akhir {PlainDay(day)}") : PromptLanguage.A("不设截止", "no deadline", "tiada tarikh akhir");
        if (alone) return PromptLanguage.A($"已放进待确认：新任务「{made[0].Title}」，{Due(made[0].Day)}。确认后才会加进任务。", $"Put under To confirm: new task \"{made[0].Title}\", {Due(made[0].Day)}. It is added to your tasks only after you confirm it.", $"Diletakkan di Pengesahan: tugas baharu \"{made[0].Title}\", {Due(made[0].Day)}. Tugas ini ditambah hanya selepas anda mengesahkannya.");
        var allSame = made.Select(m => m.Day).Distinct().Count() == 1;
        var list = string.Join("\n", made.Select(m => "- " + m.Title + (allSame ? string.Empty : PromptLanguage.A($"（{Due(m.Day)}）", $" ({Due(m.Day)})", $" ({Due(m.Day)})"))));
        var head = allSame ? PromptLanguage.A("，都是" + Due(same), ", all " + Due(same), ", semuanya " + Due(same)) : string.Empty;
        return PromptLanguage.A($"已放进待确认：{made.Count} 个新任务{head}。确认后才会加进任务。\n{list}", $"Put under To confirm: {made.Count} new tasks{head}. They are added to your tasks only after you confirm them.\n{list}", $"Diletakkan di Pengesahan: {made.Count} tugas baharu{head}. Tugas ini ditambah hanya selepas anda mengesahkannya.\n{list}");
    }
}
