using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-27: something new to put down, as the trained reader wrote it. Of 2,481 orders with their right readings the program lost or spoilt 173, and a third of these were new things: the reading was
// thrown away ("it says everything itself", "told, not asked for"), or its day was taken out because the words name it by a holiday or by another thing, and the older rules then called the thing by
// the whole of the sentence (「新日程：去救助站做义工」, "sign me up in my calendar for boxing"). A new thing is a card that waits: what the reader wrote is seen before anything is written.
public sealed partial class CogniCustosRuntime
{
    private bool NwReader => ReadsBeside ?? TrainedReader;

    private static bool NwPutsDown(IReadOnlyList<string> say) => say.Count > 0 && say.All(x => VerbOf(x.Trim().TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk)) is "add" or "task");

    // "teachers' day", 「国庆节」, "christmas day": the day is said by its name
    private static readonly Regex NwFeast = new(@"[\u4e00-\u9fff]节(?!目|约|奏|课|点|能|省|日里)|圣诞|元旦|除夕|跨年|平安夜|冬至|中秋|端午|清明|重阳|\b(?:christmas|xmas|new\s+year\w*|valentine\w*|halloween|easter|good\s+friday|thanksgiving|deepavali|diwali|hari\s+raya|eid|vesak|wesak|thaipusam)\b"
            + @"|\b(?:teachers?|mothers?|fathers?|labou?r|national|womens?|childrens?|independence|merdeka|malaysia|boxing|singles?|may|new\s+years?)['’]?s?['’]?\s+(?:day|eve)\b", Loose),
        // "put the haircut there instead", 「那个时间放科目二考试」
        NwInItsPlace = new(@"\b(?:there|then|instead|that\s+(?:slot|time|hour)|its?\s+(?:slot|place)|same\s+(?:slot|time))\b|那(?:个)?(?:时间|时段|时候|会儿|里|儿)|空(?:出来|下来)|顶上|换成|改成|改为|原来的时间", Loose),
        NwSwaps = new(@"\b(?:swap|switch|trad(?:e|es|ing)\s+places?|the\s+other\s+way\s+(?:a?round)|vice\s+versa|(?:takes?|gets?)\s+(?:the\s+)?(?:slot|place|time)\s+of)\b|对[调换]|互换|调换|换个?位|换一?下(?:时间)?", Loose),
        // "the friday basketball they wanna do thurs instead": what the others would like (12-27: it was written at once). What the dentist, the manager or the coach wants is when it is: "dentist wants me to come at 9.45"
        NwOthersWant = new(@"\b(?:they|he|she|people|ppl|guys|everyone|everybody|folks|others|boys|girls|friends|(?:house|flat|room|class|team|group|course)mates)\s+(?:(?:now|also|really|just|kinda|all|both|would|might)\s+)*(?:wanna|wants?|prefers?|suggest(?:s|ed)?|reckon|hopes?|wish(?:es)?|like|asked\s+(?:for|if|to|whether))\b"
            + "|(?:组员|同学|朋友|他们?|她们?|大家|室友|舍友|队友|搭档|[老我]?[爸妈姐哥弟妹]|奶奶|爷爷|外婆|外公)(?:们|那边|家)?(?:都|也|说|好像|又|还|就)?(?:想|希望|建议|提议|问能不能|问可不可以)(?!着|起|到了|了想)", Loose),
        NwBareRange = new(@"(?<![\d:.])\d{1,2}\s*-\s*\d{1,2}(?![\d:.])(?!\s*[ap]\.?m)", Loose),
        NwVerbs = new(@"\b(?:move[ds]?|push(?:ed)?|shift(?:ed)?|change[ds]?|reschedule[ds]?|bring|brought|put|make|set|starts?|ends?|begins?|finish(?:es)?|extend|cut|delay(?:ed)?|postpone[ds]?|bump(?:ed)?|need|want|let|get|got|gonna|going|got\s+to)\b|[把将给帮我请挪推移换调放弄排定拖延提前早晚改]|这个?|那个|那场|那次|一下|麻烦|谢谢|拜托", Loose),
        NwTwoWays = new(@"\bnot\s+(?:at\s+)?(?:\d|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|noon|(?:mon|tue|wed|thu|fri|sat|sun))|\binstead\s+of\b|\brather\s+than\b|^\W*(?:so\s+)?no\s+(?!(?:need|worries|problem|idea|clue|way|one|more|longer|rush|it|that|the|i|we|he|she|they|wait|sorry|not|its|move|make|change|put|leave|keep|on|at|just)\b)[a-z]|其实是|而不是|不是[^，,。？?]{1,10}是|写[错的]|记错|算了|还是[下这上本]?个?(?:周|星期|礼拜|\d|[一二三四五六七八九十])|\bscrap\s+that\b|不要了|取消了?[，,]|\bcancell?ed\b|\b(?:both|all)\s+(?:on|to|at)\b", Loose);

    /// <summary>
    /// For the trained reader: a new thing, or a change whose words say more than the name of the thing, a day and an hour. "实习申请搞定，把下棋挪到7点" gave the application a new last day, "no planning
    /// on saturday" moved the planning to that Saturday: the rules wrote what they could follow of it (12-27, eleven of the 2,481).
    /// </summary>
    private bool NwSaysMore(string said, bool chinese, List<MeaningLine> lines) => NwSaysMore(said, chinese, lines.Where(l => l.Name.Length > 1 && SaidIn(said, l.Name)).Select(l => l.Name).Distinct().ToList());

    private bool NwSaysMore(string said, bool chinese, List<string> there)
    {
        if (NwTwoWays.IsMatch(said) || NwSwaps.IsMatch(said)) return true;
        if (NwStaysSo.IsMatch(said) && !NtEndWord.IsMatch(said)) return false;   // 「周日那场照旧」: the program knows it outright
        if (there.Count == 0) return true;
        var left = said;
        foreach (var name in there)
        {
            if (left.Contains(name, StringComparison.OrdinalIgnoreCase)) { left = left.Replace(name, " ", StringComparison.OrdinalIgnoreCase); continue; }
            foreach (Match w in Regex.Matches(name, "[A-Za-z]{2,}")) left = Regex.Replace(left, $@"\b{Regex.Escape(w.Value)}(?:['’]?s)?\b", " ", RegexOptions.IgnoreCase);
            for (var i = 0; i + 1 < name.Length; i++) if (SearchTerms.IsCjk(name[i]) && SearchTerms.IsCjk(name[i + 1])) left = left.Replace(name.Substring(i, 2), " ", StringComparison.Ordinal);
        }

        return NwVerbs.Replace(OwnWords(NwVerbs.Replace(left, " "), chinese), string.Empty).Length >= (chinese ? 2 : 4);
    }

    // 「弄实习申请」: time for a thing that is there
    private static readonly Regex NwWeekOnly = new(@"到(?:这个?|本|下个?)(?:周|星期|礼拜)(?<h>早上|上午|中午|下午|傍晚|晚上)?$|\s+to\s+(?:this|next)\s+week(?:\s+(?:in\s+the\s+)?(?<h>morning|afternoon|evening|night))?$", Loose);
    private static readonly Regex NwOnlyWork = new("^(?:弄|做|写|忙|搞|赶|改|看|处理|准备|复习)$", Loose);
    private static readonly Regex NwWorkOn = new(@"^(?:弄|做|写|忙|搞|赶|改|看|处理|准备|复习)(?=.{2,})|^(?:work\s+on|do|finish)\s+", Loose);

    /// <summary>A new thing with the name of one that is there: "打海报7月1号早上九点弄" is time for 打印海报, "to do registering" for "Register for next term". Some of the name was said.</summary>
    private static bool NwCalled(string called, string said) => called.Any(SearchTerms.IsCjk)
        ? called.Where(SearchTerms.IsCjk).Distinct().ToList() is { Count: > 1 } its && its.Count(said.Contains) * 2 >= its.Count
        : Regex.Matches(called, "[A-Za-z]{4,}").Any(w => Regex.IsMatch(said, @"\b" + Regex.Escape(w.Value.Length > 6 ? w.Value[..6] : w.Value), RegexOptions.IgnoreCase));

    // "add a task to buy detergent" was asked for its day, the dentist was moved in between, and "sunday" is the answer: the thing that was still asked about, as the reader writes it (12-27)
    private (string Title, bool Task, DateTime? Day, string? Start, string? End, int Turn)? _stillAsked;

    /// <summary>"Move the deadline of buy detergent to Sunday." of a thing that is nowhere, because its day was asked for and never given: it is put down now.</summary>
    private List<string> NwStillAsked(List<string> say, List<MeaningLine> lines)
    {
        if (_stillAsked is not { } it || _turnNo - it.Turn > 5 || CurrentFrame is { Waiting: not "none" } || lines.Any(l => l.Name.Equals(it.Title, StringComparison.OrdinalIgnoreCase))) return say;
        return [.. say.Select(raw =>
        {
            var one = raw.Trim().TrimEnd('.', '。', ' ');
            var zh = one.Any(SearchTerms.IsCjk);
            if (VerbOf(one, zh) is not "move" || Regex.Match(one, zh ? "^把(?<n>.+?)(?:的(?:截止日?期?|时间|日期))?(?:改|挪|移|推迟|换|调|定|放)(?:到|在|成)(?<w>.+)$" : @"^move\s+(?:the\s+(?:deadline|due\s+date|date)\s+of\s+)?(?<n>.+?)\s+to\s+(?<w>.+)$", NtLoose) is not { Success: true } m
                || !m.Groups["n"].Value.Trim().Equals(it.Title, StringComparison.OrdinalIgnoreCase)) return raw;
            var when = m.Groups["w"].Value.Trim();
            var made = it.Task ? zh ? $"加个任务：{it.Title}，{when}截止。" : $"Add a task: {it.Title}, due {when}." : zh ? $"加{it.Title}，{when}。" : $"Add {it.Title} {(Regex.IsMatch(when, @"^(?:at|on|today|tomorrow|tonight|this|next|\d{1,2}(?:[:.]\d{2})?\s*[ap]\.?m)\b", NtLoose) ? when : "on " + when)}.";
            NoteMeant("still asked about: " + made);
            return made;
        })];
    }

    private static readonly Regex NwNextWeek = new(@"下个?(?:周|星期|礼拜)(?![一二三四五六日天])|\bnext\s+week\b|\bweek\s+after\b", Loose);
    private int _itselfAt = -9;   // the turn whose words say everything themselves
    private static readonly Regex NwStaysSo = new(@"^[^，,。；;]{1,14}(?:照旧|照常|照样|不变)[吧啊哦了呀哈嘛]*[。！!]*$|^(?:the\s+|my\s+)?[\w'’ ]{2,30}\s+(?:stays?(?:\s+(?:as\s+it\s+is|the\s+same|put))?|as\s+usual|(?:is\s+)?(?:still\s+)?the\s+same)\W*$", Loose);

    private static readonly Regex NwAsksWhy = new("干嘛|干吗|啥事|什么事|为啥|为什么", RegexOptions.CultureInvariant),
        NwAllDone = new(@"(?:写|做|弄|交|搞|赶|看|背|改|画|剪|印|买|还|寄|付)(?:好|完|掉)了|交了|\b(?:is|are|it['’]?s|got|all|already|just)\s+(?:done|finished|submitted|sorted|handed\s+in)\b|^\W*(?:done|finished|submitted|handed\s+in)\b", Loose),
        NwILate = new(@"我.{0,6}(?:晚点儿?|迟点儿?|晚\S{1,5}(?:分钟|小时|钟头))(?:到|来|去)|\bi(?:['’]?ll|\s+will|\s+might|\s+may)?\s+(?:be|come|arrive)\s+(?:a\s+bit\s+|\d+\s*min\w*\s+)?late\b", Loose),
        NwDenied = new(@"(?:\b(?:not|instead\s+of|rather\s+than|no\s+longer)|n['’]t)\s+(?:on\s+|at\s+|the\s+)?(?<w>[^,.;!?]{2,20})|(?:不是|而不是|不在)(?<w>[^，。；！？,]{2,10})", Loose);

    /// <summary>"… is sunday not friday": the day or the hour that is denied is the one the thing has.</summary>
    private bool NwDenies(string said, string name, List<MeaningLine> lines)
    {
        var spelled = OneSpelling.Of(said);
        if (NwDenied.Match(spelled) is not { Success: true } m) return false;
        var w = m.Groups["w"].Value;
        var its = lines.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return its.Any(l => l.Day is { } day && AkDaysOf(w).Any(d => d.Date == day.Date || Regex.IsMatch(w, @"day\b|周|星期|礼拜", RegexOptions.IgnoreCase) && d.DayOfWeek == day.DayOfWeek)
            || l.Start is { } from && AkDaysOf(w).Count == 0 && NumbersIn(w).Any(h => h is >= 1 and <= 24 && h % 12 == from.Hour % 12));
    }

    private int _endPutRight;   // 「结束时间照旧」 right behind the student's own change of the beginning: its end, that had moved along, is put right (12-27)
    private static readonly Regex NwEndsAt = new(@"^(?:(?:please|pls|plz|and|also|then|so|ok(?:ay)?|can\s+(?:we|you|i)|let['’]?s)[,\s]+)*(?:finish|end|start|begin|wrap\s+up|stop)\b.{2,60}\b(?:at|by|until|till)\s+(?:about\s+|around\s+|like\s+)?(?:\d|half\b|(?:a\s+)?quarter\b|noon\b|(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\b)|(?:拉长|加长|拖长|压缩|拉)到", Loose);

    /// <summary>
    /// What the reader wrote against the student's own words, put right by them (12-27): "nan wants lunch a bit later like an hour", written as an hour long; 「今晚面试推到明晚了」, written as the
    /// interview that is on tomorrow evening already, with another one tonight; 「手工作业孩子他爸做好了」, written as a deletion.
    /// </summary>
    private List<string> NwByTheirWords(List<string> say, string said, List<MeaningLine> lines)
    {
        if (say.Count is 0 or > 3) return say;
        // one day for all of them, and no date beside it: "on sunday 11am, and am i free on 8 march" holds two
        var days = say.Count > 1 && !NtDateSaid.IsMatch(said) && NtWeekdaySaid.Matches(OneSpelling.Of(said)).Count == 1 ? AkDaysOf(said) : [];
        return [.. say.Select(raw =>
        {
            var one = raw.Trim().TrimEnd('.', '。', ' ');
            var zh = one.Any(SearchTerms.IsCjk);
            // "the two of them moved to the Monday after next", written as "Monday" twice: the one day that was said counts for each of them (12-27)
            if (say.Count > 1 && days is [var theDay] && VerbOf(one, zh) is "move" or "add" or "task" && MeantBareWeekday.IsMatch(one) && lines.Where(l => l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).Aggregate(one, (x, l) => x.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase)) is var without
                && AkDaysOf(without) is [var readAs] && readAs != theDay && readAs.DayOfWeek == theDay.DayOfWeek)
            {
                _countedDays.Add(theDay);
                var on = NtPutDay(raw.Trim(), theDay);
                NoteMeant("the day as it was said, for each of them: " + on);
                return on;
            }

            var bareOne = lines.Where(l => l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).Aggregate(one, (x, l) => x.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase));
            if (VerbOf(one, zh) is "move" or "add" or "task" && MeantBareWeekday.IsMatch(bareOne) && !Regex.IsMatch(bareOne, @"\bnext\b|下个?(?:周|星期|礼拜)", Loose) && !NtDateSaid.IsMatch(said) && AkDaysOf(bareOne) is [var read9])
            {
                // "the amendment had better stay on wednesday", right after it was put on a Monday: the Wednesday it was on (12-27)
                if (VerbOf(one, zh) == "move" && (zh ? TbStaysZh : TbStaysEn).IsMatch(said)
                    && _withLast.Select(w => (w.Title, w.Was)).Append(_lastAtOnce is { } last9 ? (last9.Title, last9.Was) : (string.Empty, string.Empty)).Where(w => BareName(w.Item1) is { Length: > 1 } of && one.Contains(of, StringComparison.OrdinalIgnoreCase))
                        .SelectMany(w => AkDaysOf(w.Item2)).Where(d => d.DayOfWeek == read9.DayOfWeek).Distinct().ToList() is [var old9])
                {
                    _countedDays.Add(old9);
                    var back9 = NtPutDay(raw.Trim(), old9);
                    NoteMeant("the day it was on: " + back9);
                    return back9;
                }

                // "phone shop say come next week", and then "tue 4": the Tuesday of that week, and not tomorrow (12-27)
                static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
                if (say.Count == 1 && VerbOf(one, zh) == "move" && _talkSoFar.LastOrDefault() is { Said: { Length: > 0 } before9 } t9 && _turnNo - t9.Turn <= 1 && NwNextWeek.IsMatch(before9) && MeantBareWeekday.IsMatch(said) && Monday(read9) == Monday(FrameClock().Date))
                {
                    _countedDays.Add(read9.AddDays(7));
                    var next9 = NtPutDay(raw.Trim(), read9.AddDays(7));
                    NoteMeant("next week was said before: " + next9);
                    return next9;
                }
            }

            if (Regex.Match(one, zh ? "^把(?<n>.+?)改成(?<l>[^，,点]*(?:小时|分钟|钟头|刻钟))$" : @"^make\s+(?<n>.+?)\s+(?<l>(?:\d|an?\s|half\b|one\b|two\b|three\b|ten\b|fifteen\b|twenty\b|thirty\b|forty|ninety)[^,]*?)\s+long$", NtLoose) is { Success: true } asLong
                && (zh ? NwShiftZh : NwShiftEn).Match(said) is { Success: true } shift && !(zh ? NwLongZh : NwLongEn).IsMatch(said) && SaidInFull.LengthsOf(asLong.Groups["l"].Value).ToList() is [var by] && SaidInFull.LengthsOf(OneSpelling.Of(said)).ToList() is [var typedBy] && by == typedBy)
            {
                var sooner = shift.Groups["s"].Success;
                var moved = zh ? $"把{asLong.Groups["n"].Value}{(sooner ? "提前" : "推迟")}{asLong.Groups["l"].Value}。" : $"Move {asLong.Groups["n"].Value} {asLong.Groups["l"].Value} {(sooner ? "earlier" : "later")}.";
                NoteMeant("a shift and no length: " + moved);
                return moved;
            }

            // 「复习会提早一个钟 结束也提早」, written as an hour shorter: both ends move (12-27)
            if (Regex.Match(one, zh ? "^把(?<n>.+?)(?:缩短|减少|的结束时间提前|的结束时间推迟)(?:了)?(?<l>[^，,]+)$" : @"^make\s+(?<n>.+?)\s+(?:end\s+)?(?<l>(?:\d|an?\s|half\b|one\b|two\b)[^,]*?)\s+(?:shorter|longer|earlier|later)$", NtLoose) is { Success: true } oneEnd && NtEndGoesToo.Match(OneSpelling.Of(said)) is { Success: true } both && SaidInFull.LengthsOf(oneEnd.Groups["l"].Value).Any())
            {
                var before = Regex.IsMatch(both.Groups["d"].Value, "提|早|earlier", NtLoose);
                var whole = zh ? $"把{oneEnd.Groups["n"].Value}{(before ? "提前" : "推迟")}{oneEnd.Groups["l"].Value}。" : $"Move {oneEnd.Groups["n"].Value} {oneEnd.Groups["l"].Value} {(before ? "earlier" : "later")}.";
                NoteMeant("its end goes along: " + whole);
                return whole;
            }

            var verb = VerbOf(one, zh);
            if (verb == "delete" && NwAllDone.IsMatch(said) && !MeantDropsIt.IsMatch(said) && lines.FirstOrDefault(l => MeantTaskLine(l) && l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) is { } task)
            {
                NoteMeant("it is done, and not to be deleted: " + task.Name);
                return zh ? $"{task.Name}做完了。" : $"Mark {task.Name} as done.";
            }

            // to the day it stands on already, and another thing of that word stands on the other day that was said
            if (verb == "move" && !HourSaid.IsMatch(one) && lines.Where(l => l.Day is not null && l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } stands } its] && AkDaysOf(one.Replace(its.Name, " ", StringComparison.OrdinalIgnoreCase)) is [var goes] && goes.Date == stands.Date
                && AkDaysOf(said).Where(d => d.Date != goes.Date).ToList() is { Count: > 0 } from
                && lines.Where(l => l.Day is { } on && from.Any(d => d.Date == on.Date) && !l.Name.Equals(its.Name, StringComparison.OrdinalIgnoreCase) && l.Name.Length > 1 && SharedWith(said, l.Name, zh).Length > (zh ? 1 : 3) && SharedWith(said, its.Name, zh).Length >= SharedWith(said, l.Name, zh).Length && !SaidWhole(said, its.Name)).DistinctBy(l => l.Name).ToList() is [var other])
            {
                NoteMeant($"it is on that day already, and {other.Name} is on the other: that one is meant");
                return one.Replace(its.Name, other.Name, StringComparison.OrdinalIgnoreCase) + (zh ? "。" : ".");
            }

            return raw;
        })];
    }

    private static readonly Regex
        NwShiftEn = new(@"\b(?:later|(?:push|move|put|bump|shift)\w*\s+(?:[\w'’]+\s+){0,3}back|(?<s>earlier|sooner|(?:bring|move|pull)\w*\s+(?:[\w'’]+\s+){0,3}forward))\b", Loose),
        NwLongEn = new(@"\b(?:long|longer|shorter|lasts?|takes?|for\s+(?:an?|half|one|two|three|\d)|only|just|instead\s+of|is\s+(?:an?|only|just)|extend\w*|cut)\b", Loose),
        NwShiftZh = new(@"推迟|往后|(?<![明今每昨前后当夜傍])晚(?=\s*(?:了|点(?!名|钟)|些|个|[一两二三四五六七八九十半\d]))|(?<s>提前|提早|往前|(?<![明今每昨大清一])早(?=\s*(?:了|点(?!名|钟)|些|个|[一两二三四五六七八九十半\d])))", RegexOptions.CultureInvariant),
        NwLongZh = new("长|改成|一共|只|用|开|上|持续|缩|延|到", RegexOptions.CultureInvariant);

    private int _oneMoreAt;   // "sis asked if i can do school run friday too": one more of it, and the one that stands stays

    /// <summary>The words of the name were said, a slip of the pen or two aside: "leos bithday" and "Leo's birthday".</summary>
    private static bool NwHeard(string name, string said)
    {
        static string Bare(string w) => w.Replace("'", string.Empty, StringComparison.Ordinal).Replace("’", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        var there = Regex.Matches(said, @"[A-Za-z]+(?:['’][A-Za-z]+)?").Select(m => Bare(m.Value)).Where(w => w.Length > 2).ToList();
        var its = Regex.Matches(name, @"[A-Za-z]+(?:['’][A-Za-z]+)?").Select(m => Bare(m.Value)).Where(w => w.Length > 2).ToList();
        return its.Count > 0 && its.All(w => there.Any(t => t == w || w.Length > 4 && Math.Abs(t.Length - w.Length) < 3 && Apart(t, w) <= (w.Length > 6 ? 2 : 1)));

        static int Apart(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (var i = 1; i <= a.Length; i++)
            {
                var corner = row[0];
                row[0] = i;
                for (var j = 1; j <= b.Length; j++) (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
            }

            return row[^1];
        }
    }

    private static readonly Regex NwBesideThing = new(@"\b(?:after|before)\s+(?:the|my|our|his|her|their)\s+[a-z]{3,}|[\u4e00-\u9fff](?:之前|之后|以前|以后|前|后)|完(?:了)?", Loose);

    /// <summary>The day the trained reader gave to a new thing may stand on its card: today, a holiday by its name, the day of the thing whose place it takes, or the weekday that was said.</summary>
    private bool NwDayStands(DateTime day, string said, IReadOnlyList<DateTime> typed, string leansOn, List<MeaningLine> lines) =>
        typed.Count == 0 && day == FrameClock().Date
        // "after the ice hockey i want eat something with boys. 6.30", and the calendar has the ice hockey under its Chinese name: the day of a thing it comes before or behind (12-27)
        || typed.Count == 0 && NwBesideThing.IsMatch(said) && lines.Any(l => l.Day?.Date == day && l.Start is not null)
        || NwFeast.IsMatch(said) && (typed.Count == 0 || typed.All(t => t.DayOfWeek == day.DayOfWeek))
        || typed.Count == 0 && lines.Any(l => l.Day?.Date == day && l.Name.Length > 1 && (l.Name.Equals(leansOn, StringComparison.OrdinalIgnoreCase) || SaidIn(said, l.Name) || _saysAll.Concat(_partSays).Any(x => x.Contains(l.Name, StringComparison.OrdinalIgnoreCase))));

    private static readonly Regex NwPlaceNumber = new(@"(?:街|路|巷|道|栋|幢|座|弄|苑|村)\s*\d{1,4}\s*号|(?:\d{1,3}|[一二三四五六七八九十]{1,3})\s*号(?:楼|线|院|门|教室|教学楼|实验室|房|馆|场|桌|球场|工作室|会议室|考场|厅|台|窗口|车|机|宿舍|公寓|店|仓)|\b\d{1,4}\s+[A-Za-z]+\s+(?:street|st|road|rd|avenue|ave|lane|drive|close)\b", Loose);

    /// <summary>The question that is open asks for something that stands in the sentence: which half of the day, which Friday.</summary>
    private bool NwAsksWhatWasSaid(string waiting, string one) => waiting switch
    {
        "title" or "none" => false,
        "time" => HourSaid.IsMatch(one) || BareHourIn(one) is not null,
        "date" or "due" => SaysDay(one),
        _ => true,
    };

    private static readonly Regex
        // two things in one breath, and no comma between them
        NwTwoSaid = new(@"还有|另外|顺便|然后|对了|\b(?:also|plus|and\s+(?:also|then)|oh\s+and|both)\b", Loose),
        NwRenamed = new(@"\bren+a?m\w*", Loose),
        NwJoins = new(@"也(?:来|去|参加|加入|在)|一起(?:来|去)|加入|\b(?:joins?|joining|tags?\s+along|(?:comes?|coming|goes|going)\s+(?:too|as\s+well|along|with\s+(?:us|me))|is\s+in\s+too)\b", Loose),
        // "question: council starts 15 minutes earlier", "quick one: ...": a word in front, and no text that was brought along
        NwLabel = new(@"^\W*(?:(?:quick|small|one|another)\s+)?(?:questions?|one|thing|update|news|reminder|note|btw|fyi|hi|hey|ok(?:ay)?|so|问题|问一下|说一下|更新|通知)\s*[:：]\s*", Loose),
        NwLabelToDo = new(@"\b(?:to-?\s?do|task|reminder|calendar|schedule|list)\b[^:]{0,24}:|(?:任务|待办|日历|日程|提醒|清单)[^:：]{0,8}[:：]", Loose),
        NwOkTag = new(@"[,\s](?:ok(?:ay)?|alright|pls|please|right|yeah|cool)\s*\?+\W*$|(?:好吗|行吗|可以吗|ok吗|好不好|行不行|可以不)[？?]?\W*$", Loose),
        NwAllOf = new(@"全部(?:的)?(?:安排|日程|事情?)|所有(?:的)?(?:安排|日程|事情?)|\b(?:everything|all\s+(?:of\s+)?(?:my\s+|the\s+)?(?:entries|events|plans|things))\b", Loose),
        NwFromNow = new(@"\bin\s+(?:about\s+)?(?:\d{1,3}|an?|half\s+an?|one|two|three|five|ten|fifteen|twenty|thirty|forty)\s*(?:minutes?|mins?|hours?|hrs?)\b|(?:\d{1,3}|[一两二三四五六七八九十半]{1,3})个?半?(?:分钟|小时|钟头|钟)(?:之?后|以后)", Loose);

    // "What is due before 17 September?", 「PHY115的成绩怎么算？」, 「遗传学期中考试的范围是什么？」, "Does the plan of NUR160 say anything about late work?"
    private static readonly Regex NwAskedPlain = new(@"\bdue\s+before\b|(?:之前|以前)要[交做]|\bgraded\s+on\b|成绩怎么算|\bgrade\b.*\bmade\s+up\b|范围是|\b(?:covers?|scope)\b|要考多少分|\bneed\s+in\b.*\b(?:final|exam|test)\b|\boverdue\b|逾期|过期|\blate\s+work\b|晚交|\bhow\s+many\s+marks\b|\bstill\s+get\b|还能[拿得]|\bin\s+my\s+calendar\b|\bhow\s+is\b.*\bgraded\b|还有(?:多久|(?:几|多少)天)|\bhow\s+(?:long|many\s+(?:more\s+)?days)\s+(?:is\s+it\s+|are\s+(?:there|left)\s+)?(?:until|till|to|before)\b|有没有写|\bwhen\s+was\b.*\blast\b|上次是", Loose),
        NwRange = new(@"范围|\b(?:covers?|scope)\b", Loose),
        NwPlanRule = new(@"补考|重考|缓考|迟交|晚交|延期|请假|缺席|缺考|能不能|可不可以|\b(?:late|resits?|retakes?|extensions?|absent\w*|absences?|missed|missing|make-?ups?)\b", Loose);

    /// <summary>A question about a thing that was called by half its name: 「去跳舞路上要15分钟，几点出门」 of 街舞课. A question changes nothing, and the trained reader wrote which thing it is about.</summary>
    private static bool NwTouches(string name, string said) => name.Any(SearchTerms.IsCjk)
        ? name.Any(ch => SearchTerms.IsCjk(ch) && "课会考试作业报告讨论小组上下学习的一二三四五六日天期中末练".IndexOf(ch) < 0 && said.Contains(ch))
        : Regex.Matches(name, "[A-Za-z]{4,}").Any(w => !Regex.IsMatch(w.Value, "^(?:class|meeting|lecture|exam|test|quiz|session|report|with|group|final)$", Loose) && Regex.IsMatch(said, @"\b" + Regex.Escape(w.Value[..4]), RegexOptions.IgnoreCase));

    /// <summary>
    /// A plain question that the program answers from the calendar or a course plan. "I'm away from next Tuesday on, what's due before then?" had been answered with that Tuesday alone, "my train goes
    /// at half past 7, can i stay till the end of the run?" with the calendar at half past seven, 「周日我十点得走，那时候游泳结束了吧」 with a new entry 「得走」: the rules took one piece of the sentence, and the
    /// question itself stands in the reading (12-27, 143 of 1,188 questions).
    /// </summary>
    private bool NwAsksMore(string asked, string said, List<string> names) =>
        NwAskedPlain.IsMatch(asked) || PlainRead.Of(asked) is { What: "after" or "clash" or "next" or "todo" } || AdShare.IsMatch(asked.Trim()) || AdWhichFirst.IsMatch(asked.Trim()) || QdKnows(asked, said, names) || DxAsksOf(asked, names) || AskForm.Knows(asked);

    /// <summary>
    /// The thing was not called by its name, and the trained reader means it: 「比赛提前半小时开始」 of 排球赛, "work trades places with tutoring" of a shift. For a new thing with the name of a task that is
    /// there ("give me 12.30 to 3.30 to do registering") it is a card that waits; a change is only shown, and only when no other thing is named in full (12-27).
    /// </summary>
    private bool NwMayMean(string s, bool chinese, bool noneNamed)
    {
        if (VerbOf(s, chinese) is "add" or "task") return true;
        if (!noneNamed || VerbOf(s, chinese) is not ("move" or "place" or "delete" or "done" or "note")) return false;
        NoteMeant("only shown: it was not called by its name");
        _onlyShown = true;
        return true;
    }

    /// <summary>The hour of the reading stands in the words, in figures or as it is spoken: 「一点三刻」 is 13:45. The number of a day is no hour.</summary>
    private static bool NwHourHeard(string clock, string said)
    {
        if (clock.Split(':') is not [var hh, var mm] || !int.TryParse(hh, out var h) || !int.TryParse(mm, out var m)) return false;
        var n = NumbersIn(Regex.Replace(said, @"\d{1,2}(?:st|nd|rd|th)\b|(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*[号日月]", " ", RegexOptions.IgnoreCase));
        bool Hour(int x) => n.Contains(x % 24) || n.Contains(x % 12 == 0 ? 12 : x % 12);
        return m switch
        {
            0 => Hour(h),
            15 => Hour(h) && (n.Contains(15) || Regex.IsMatch(said, @"一刻|\bquarter\s+past\b", Loose)),
            30 => Hour(h) && (n.Contains(30) || Regex.IsMatch(said, @"半|\bhalf\b|\bthirty\b", Loose)),
            45 => Hour(h) && (n.Contains(45) || said.Contains("三刻", StringComparison.Ordinal)) || Hour(h + 1) && Regex.IsMatch(said, @"\bquarter\s+to\b|差一刻", Loose),
            _ => Hour(h) && n.Contains(m) || Hour(h + 1) && n.Contains(60 - m),
        };
    }

    /// <summary>The first sentence of a talk names a thing of the calendar and says more of it than a day or an hour: "my spanish class is at 22 elm street now, 1 pm" lost its place, "no planning on saturday" moved it there.</summary>
    private async Task<bool> NwMoreAtHeadAsync(string said, CancellationToken ct)
    {
        if (AsksByForm(said) && !NwOkTag.IsMatch(said) || said.Length > 260 || NwAsksWhy.IsMatch(said)) return false;
        // 「演讲稿写好了刚念了三遍」, 「聚餐我可能晚点到 你别动它哈」: what the older rules know outright (12-27)
        if (NwAllDone.IsMatch(said) && !SaysWhen(said) || NwILate.IsMatch(said)) return false;
        var chinese = said.Any(SearchTerms.IsCjk);
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Where(n => n.Length > 1 && (chinese && n.Any(SearchTerms.IsCjk) ? SharedWith(said, n, true).Length > 1 : SaidIn(said, n))).Distinct().ToList();
        return names.Count > 0 && NwSaysMore(said, chinese, names);
    }

    /// <summary>The hours of the thing that goes, for the one that comes in its place; the day and the hours of each other, where two things trade places.</summary>
    private void NwTakenOver(string one, string said, List<MeaningLine> lines, HashSet<DateTime> known)
    {
        var others = _saysAll.Concat(_partSays).Where(x => !ReferenceEquals(x, one) && x != one).Distinct().ToList();
        if (others.Count == 0) return;
        var verb = VerbOf(one.Trim().TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk));
        var from = verb switch
        {
            "add" or "task" when NwInItsPlace.IsMatch(_ofWhole ?? said) => others.Where(x => VerbOf(x.Trim().TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk)) is "delete" or "drop" or "move").ToList(),
            "move" when NwSwaps.IsMatch(_ofWhole ?? said) => others.Where(x => VerbOf(x.Trim().TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk)) == "move").ToList(),
            _ => [],
        };
        foreach (var l in lines.Where(l => l.Name.Length > 1 && l.Start is not null && from.Any(x => x.Contains(l.Name, StringComparison.OrdinalIgnoreCase))))
        {
            if (l.Day is { } day) known.Add(day.Date);
            _workedHours.Add(l.Start!.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The wording is the student's own, with a thing called by its whole name: no plainer form, and nothing that is known of it (12-27: 「论文那个会跟跟导师打电话一起推到10月15号」 was not read for that).</summary>
    private bool NwOnlyNamed(string known, string said, IEnumerable<string> names)
    {
        var bare = known;
        foreach (var n in names.Where(n => n.Length > 1 && known.Contains(n, StringComparison.OrdinalIgnoreCase) && !said.Contains(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Length)) bare = bare.Replace(n, "\u0001", StringComparison.OrdinalIgnoreCase);
        if (!bare.Contains('\u0001')) return false;
        var form = string.Join("(.{1,14}?)", bare.Split('\u0001').Select(p => Regex.Escape(p.Trim()).Replace("\\ ", @"\s*", StringComparison.Ordinal)));
        return Regex.Match(said.Trim(), $"^{form.Replace("(.{1,14}?)", @"\s*(.{1,14}?)\s*", StringComparison.Ordinal)}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m && !m.Groups.Cast<Group>().Skip(1).Any(g => g.Value.Any(char.IsDigit));
    }
}
