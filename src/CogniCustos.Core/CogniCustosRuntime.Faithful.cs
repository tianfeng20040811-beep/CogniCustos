using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27, the first two packs nobody had seen, by writers who know none of the rules: of nineteen everyday sentences that came out wrong, thirteen had been read rightly by the reader we trained. What spoiled
// them were the program's own checks and rewritings, written for models that were not trained: "takes off 11.30" was turned into an end, "Delete School placement on Wednesday." was refused for want of a word
// of calling off, 「啊不是 十点半」 became a new entry 「啊不」. So a plain sentence of the trained reader about ONE thing that is there, in one of the forms it was taught, whose day, hours and lengths were
// said, is carried out as it stands. Whether it is written at once or shown first is decided as before (AtOnce.cs, SaidInFull.cs).
public sealed partial class CogniCustosRuntime
{
    /// <summary>For comparison only: false switches the straight way off.</summary>
    public bool ReadsAsItStands { get; set; } = true;

    private bool _asItStands;   // the reading in hand is carried out as it stands

    private static readonly Regex FaToo = new(
        @"^(?:delete|cancel|remove)\s+(?:the\s+)?\u0001(?:\s+(?:on\s+)?(?<d>[^\u0001]{2,30}?))?\s*[.!]*$|^(?:删掉|删除|取消)(?:(?<d>[^\u0001]{1,14}?)的?)?\u0001\s*[。！!]*$"
        + @"|^mark\s+(?:the\s+)?\u0001\s+as\s+done\s*[.!]*$|^\u0001(?:已经)?(?:做完|完成|交|弄完|搞定)了?\s*[。！!]*$|^rename\s+\u0001\s+to\s+[^\u0001]{2,40}?\s*\.?$|^把\u0001的?名字改(?:成|为|叫)[^\u0001]{1,24}?\s*。?$"
        + @"|^(?:move|push|shift|bring)\s+\u0001(?:\s+on\s+(?<d>[^\u0001]{2,30}?))?\s+(?<n>[^\u0001]{1,28}?)\s+(?:later|earlier)\s*[.!]*$|^把(?:(?<d>[^\u0001]{1,14}?)的?)?\u0001(?:推迟|提前|提早|延后|往后推|往前提)(?<n>[^到成为，,\u0001]{1,10}?)\s*[。！!]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex FaMoves = new(@"^(?<a>move\s+(?:(?:the|my|our)\s+)?\u0001(?:,?\s+(?:on\s+)?[^?\u0001]{2,30}?)?\s+to\s+)(?<h>.+?)\s*[.!]*$|^(?<a>把(?:[^\u0001，,？?]{1,14}?的?\s*)?\u0001(?:改|挪|调|换|移|推迟|提前)(?:到|至|成))(?<h>.+?)\s*[。！!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        FaEnds = new(@"^(?:make|let|have)\s+(?:(?:the|my|our)\s+)?\u0001(?:,?\s+(?:on\s+)?[^?\u0001]{2,30}?)?\s+end\s+at\s+(?<h>.+?)\s*[.!]*$|^把(?:[^\u0001，,？?]{1,14}?的?\s*)?\u0001的?结束时间(?:改|调|挪|提前|延长|推迟|换|定)*(?:到|成|为|在)(?<h>.+?)\s*[。！!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        FaBareHour = new(@"^(?:at\s+)?(?<h>1[0-2]|[1-9])(?:[:.](?<m>[0-5]\d))?$|^(?<h>1[0-2]|[1-9]|十[一二]?|[一二两三四五六七八九])点(?:(?<m>[0-5]\d)分?|(?<half>半)|(?<q>一刻)|(?<q3>三刻))?钟?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        FaSameDayNext = new(@"(?:下一?个?(?:周|星期|礼拜)(?![一二三四五六日天](?!样))|\bnext\s+week\b).{0,8}?(?:同一?天|同样的?(?:日子|时间)|这一?天|老时间|\bsame\s+(?:day|time|slot)\b)|\bsame\s+(?:day|time|slot)(?:\s+and\s+time)?,?\s+next\s+week\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The reading as it stands, when every sentence of it is a plain one about one thing that is there and says nothing that was not said; null: it goes the way it always went.</summary>
    private async Task<Meaning?> AsItStandsAsync(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before, CancellationToken ct)
    {
        _asItStands = false;
        if (!ReadsAsItStands || !(ReadsBeside ?? TrainedReader) || read.Kind != MeaningReader.Order || read.Say.Count is 0 or > 3 || OrdersNothing(said)) return null;
        // 「山上冷，要到十一点半」, read as a new start: the words that say an end are looked at first
        if (ChangesInUsualForm(read, said, lines) is var usual && !FaSame(usual.Say, read.Say) && await AsItStandsAsync(usual, said, before, ct).ConfigureAwait(false) is { } inUsual) return inUsual;
        return await AsItStandsAsync(read, said, before, ct).ConfigureAwait(false);
    }

    private async Task<Meaning?> AsItStandsAsync(Meaning read, string said, List<(string Said, string Answer)> before, CancellationToken ct)
    {
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        var names = all.SelectMany(a => new[] { a.Name, a.At.Title }).ToList();
        var say = new List<string>();
        var (left, spoken) = (0, true);
        var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
        foreach (var one in read.Say.Select(s => s.Trim()))
        {
            var plain = FaDayOfNextWeek(one, said, names, all) ?? one;
            if (DxMasked(plain, names) is not (var name, var bare)) return null;
            var its = all.Where(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || a.At.Title.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (DxOrders.FirstOrDefault(f => f.Form.IsMatch(bare)).What is not { } what) what = FaToo.IsMatch(bare) ? "too" : string.Empty;
            // "Set the dress code of End of sem dinner to batik.", beside "Move End of sem dinner to 7pm.": nothing the program can put down, and the change beside it stands
            if (what.Length == 0 && read.Say.Count > 1 && Regex.IsMatch(bare, @"^set\s+the\s+[^\u0001]+?\s+of\s+\u0001\s+to\b|^\u0001的[^\u0001]{1,8}(?:是|改成|定为|写)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) { left++; continue; }
            if (what.Length == 0 || its.Count == 0) return null;
            if (what is not ("place" or "note" or "rename") && Regex.IsMatch(plain, @"(?<![\d.])\d{1,2}\.[0-5]\d(?![\d.])")) (plain, bare) = (Regex.Replace(plain, @"(?<![\d.])(?<h>\d{1,2})\.(?<m>[0-5]\d)(?![\d.])", "${h}:${m}"), Regex.Replace(bare, @"(?<![\d.])(?<h>\d{1,2})\.(?<m>[0-5]\d)(?![\d.])", "${h}:${m}"));   // "to Thursday at 3.30"
            if (what is "move" or "end" && FaWithHalf(plain, bare, name, said, before) is { } withHalf) plain = withHalf;
            if (FaWhichDay(plain, name, said, its) is { } ofDay) plain = ofDay;
            if (!FaSaid(plain, name, what, said, before, its)) { NoteMeant("not as it stands, something in it was not said: " + plain); return null; }
            // named neither here nor in the two sentences before ("the jab" of the vaccination, 「篮球训练」 of "basketball"): it is shown, and not written
            spoken &= SaidIn(said, name) || told.Contains(name, StringComparison.OrdinalIgnoreCase) || _leanedOn is { } leaned && _turnNo - leaned.Turn <= 2 && leaned.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
            say.Add(plain);
        }

        if (say.Count == 0) return null;
        if (left > 0) NoteMeant("only told, left out: " + left);
        say = FaJoined(say, names, all);
        (_asItStands, _onlyShown) = (true, !spoken);
        NoteMeant("as it stands: " + string.Join(" // ", say));
        return read with { Say = say };
    }

    /// <summary>All of it was counted by the program: nothing puts it back into the words it was counted from.</summary>
    private bool FaCounted(Meaning read) => read.Kind == MeaningReader.Order && read.Say.Count > 0 && read.Say.All(s => VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk) && !s.StartsWith("Move", StringComparison.OrdinalIgnoreCase)) is "move" && NtCounted(s));

    /// <summary>
    /// The reading as it stands against what the checks made of it: null, the checked one is taken; else the one as it stands, and whether it is only shown. The checks know a few turns of speech that
    /// are read wrongly again and again ("till ten" as a new start, 「早到半小时」 as a move of the whole), and they spoil others.
    /// </summary>
    private bool? RatherAsItStands(Meaning stands, Meaning? kept, string said)
    {
        var names = _meantNames.ToList();
        var way = kept is null ? "refused" : kept.Kind != MeaningReader.Order ? "no order" : FaSame(stands.Say, kept.Say) ? "same" : FaHolds(stands.Say, kept.Say, names) is { } how ? how : "turned";
        NoteMeant($"two ways, {way}: {string.Join(" // ", stands.Say)} | {(kept is null ? "-" : string.Join(" // ", kept.Say))}");
        // two entries fit and nothing tells which: it is asked, and the reading is not shown in its place (12-29, OwnQuestions.cs)
        if (way is "refused" && _oqTwo == _sentenceFrom) return null;
        // the hours of it were counted by the program (「早半小时开始，结束不变」, "right before the lecture"): the older ways would make "half an hour earlier" of it again (12-27)
        if (way is not ("same" or "fuller") && FaCounted(stands)) return false;
        // the words say everything themselves, and the reading says the same: nothing is doubtful in it (12-27: "debate 今天晚半小时开始" was only shown)
        if (way is "refused" && _itselfAt == _turnNo && NwReader) return false;
        // "to 7:00 am to 5:00 pm" holds more than "to 7-5", whose second hour was lost on the way (12-27)
        if (way is "fuller" && kept is not null && kept.Say.Any(s => NwBareRange.Match(s) is { Success: true } r && r.Value.Split('-') is [var r1, var r2] && r1.Trim() != r2.Trim()) && !stands.Say.Any(s => NwBareRange.IsMatch(s))) return false;
        return way is "refused" || way == "another thing" && _oneMoreAt != _turnNo && kept!.Say.All(s => VerbOf(s.TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "add" or "task") ? true : null;
    }

    /// <summary>What the program has worked out itself (the half of the day said one sentence before, the same day a week later) goes into the reading before it is checked; all else is left as the model wrote it.</summary>
    private static List<string> FaBefore(IReadOnlyList<string> read, IReadOnlyList<string> stands) =>
        read.Count == stands.Count ? [.. read.Zip(stands).Select(p => FaWorked(p.Second, p.First) ? p.Second : p.First)] : [.. read];

    private static bool FaWorked(string stands, string read) => !FaSame([stands], [read]) && Regex.IsMatch(stands, @"\d:\d{2}\s*(?:am|pm)\b|(?:上午|下午|晚上)\d{1,2}:\d{2}|\d{1,2}月\d{1,2}日|\b\d{1,2}\s+[A-Z][a-z]{2}", RegexOptions.CultureInvariant) && !read.Contains(':');

    private static bool FaSame(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        static string Bare(string s) => Regex.Replace(s.ToLowerInvariant(), @"[\s\p{P}]+|\b(?:the|my|at|on)\b", string.Empty);
        return a.Count == b.Count && a.Zip(b).All(p => Bare(p.First) == Bare(p.Second));
    }

    // "fuller": the checked one is about the same thing and has every day, hour and length of the other; "another thing": its name is another, or it is something new
    private string? FaHolds(IReadOnlyList<string> stands, IReadOnlyList<string> kept, List<string> names)
    {
        string? NameIn(IReadOnlyList<string> say) => say.Select(s => DxMasked(s, names) is (var n, _) ? n : null).FirstOrDefault(n => n is not null);
        if (NameIn(stands) is not { } one || NameIn(kept) is not { } other || !one.Equals(other, StringComparison.OrdinalIgnoreCase) || kept.All(s => VerbOf(s.TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is "add" or "task")) return "another thing";
        string Values(IReadOnlyList<string> say) => string.Join("\n", say).Replace(one, " ", StringComparison.OrdinalIgnoreCase);
        var (a, b) = (Values(stands), Values(kept));
        var hoursB = NumbersIn(b);
        return AkDaysOf(a).All(AkDaysOf(b).Contains) && IntentFrame.AllTimes(RelativeDates.SpelledOut(a, FrameClock().Date)).All(t => TimeOnly.TryParse(t.Start, CultureInfo.InvariantCulture, out var at) && hoursB.Any(h => h % 12 == at.Hour % 12))
            && SaidInFull.LengthsOf(a).All(SaidInFull.LengthsOf(b).Contains) && DxWhat(stands) == DxWhat(kept) ? "fuller" : null;
        string DxWhat(IReadOnlyList<string> say) => string.Join(",", say.Select(s => DxMasked(s, names) is (_, var bare) ? DxOrders.FirstOrDefault(f => f.Form.IsMatch(bare)).What ?? "?" : "?"));
    }

    // 「改下礼拜同一天」, "same day next week": the program counts it from the day the thing is on
    private string? FaDayOfNextWeek(string one, string said, List<string> names, List<PaThing> all)
    {
        if (!FaSameDayNext.IsMatch(said) || DxMasked(one, names) is not (var name, var bare) || FaMoves.Match(bare) is not { Success: true } m) return null;
        if (all.Where(a => !a.Waits && a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(a => a.At.Date.Date).Distinct().ToList() is not [var day] || day == DateTime.MaxValue.Date) return null;
        var chinese = one.Any(SearchTerms.IsCjk);
        var hour = Regex.Match(m.Groups["h"].Value, @"\b(?:at|from)\s+.+$|(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Value;
        return (m.Groups["a"].Value.Replace("\u0001", name) + DayText(day.AddDays(7), !chinese) + (hour.Length > 0 ? (chinese ? string.Empty : " ") + hour : string.Empty)).Trim();
    }

    /// <summary>"boss wants me till 7 tmr", with three shifts of that name: the one of the day that was said and is not the new one.</summary>
    private string? FaWhichDay(string plain, string name, string said, List<PaThing> its)
    {
        if (its.Count < 2 || its.Select(i => i.At.Date.Date).Distinct().Count() < 2) return null;
        var values = AkDaysOf(plain.Replace(name, " ", StringComparison.OrdinalIgnoreCase));
        if (values.Any(d => its.Any(i => i.At.Date.Date == d)) && !Regex.IsMatch(plain, @"\bto\s|(?:改|挪|调|换|移|推迟|提前)(?:到|至|成)", RegexOptions.IgnoreCase)) return null;
        var of = AkDaysOf(said).Where(d => !values.Contains(d) && its.Count(i => i.At.Date.Date == d) == 1).Distinct().ToList();
        if (of.Count != 1 || plain.IndexOf(name, StringComparison.OrdinalIgnoreCase) is not (>= 0 and var at)) return null;
        // the day stands with it already: "Move X on Monday to Tuesday"
        if (Regex.IsMatch(plain[(at + name.Length)..], @"^\s+on\s+", RegexOptions.IgnoreCase) || plain.Any(SearchTerms.IsCjk) && AkDaysOf(plain[..at]).Count > 0) return null;
        return plain.Any(SearchTerms.IsCjk) ? plain.Insert(at, DayText(of[0], false) + "的") : plain.Insert(at + name.Length, " on " + DayText(of[0], true));
    }

    /// <summary>"car boot starts at 7am??", then "fine 7 it is": the half of the day that was said with this very hour in one of the two sentences before.</summary>
    private static string? FaWithHalf(string plain, string bare, string name, string said, List<(string Said, string Answer)> before)
    {
        var form = FaMoves.Match(bare) is { Success: true } moves ? moves : FaEnds.Match(bare);
        if (!form.Success || IntentFrame.SaysHalfOfDay(said) || FaBareHour.Match(form.Groups["h"].Value.Trim()) is not { Success: true } hour) return null;
        var (h, m) = FaClock(hour);
        foreach (var earlier in before.AsEnumerable().Reverse().Select(b => b.Said))
            foreach (var time in IntentFrame.AllTimes(RelativeDates.SpelledOut(earlier, DateTime.Today)))
                if (!time.AmPmUnclear && IntentFrame.SaysHalfOfDay(earlier) && TimeOnly.TryParse(time.Start, CultureInfo.InvariantCulture, out var at) && at.Hour % 12 == h % 12 && at.Minute == m)
                    return (bare[..form.Groups["h"].Index] + (plain.Any(SearchTerms.IsCjk) ? FaZh(at) : FaEn(at)) + bare[(form.Groups["h"].Index + form.Groups["h"].Length)..]).Replace("\u0001", name);
        return null;
    }

    private static (int Hour, int Minute) FaClock(Match hour)
    {
        var words = hour.Groups["h"].Value;
        var h = int.TryParse(words, out var n) ? n : words switch { "十" => 10, "十一" => 11, "十二" => 12, "两" or "二" => 2, _ => "零一二三四五六七八九".IndexOf(words[0]) };
        return (h, hour.Groups["m"].Success ? int.Parse(hour.Groups["m"].Value, CultureInfo.InvariantCulture) : hour.Groups["half"].Success ? 30 : hour.Groups["q"].Success ? 15 : hour.Groups["q3"].Success ? 45 : 0);
    }

    private static string FaEn(TimeOnly t) => t.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant();

    private static string FaZh(TimeOnly t) => (t.Hour < 12 ? "上午" : t.Hour < 18 ? "下午" : "晚上") + $"{(t.Hour > 12 ? t.Hour - 12 : t.Hour)}:{t.Minute:00}";

    /// <summary>"Move X to 7. // Make X end at 5.": one change, with both hours in the half of the day that lies nearest to the hours the thing has.</summary>
    private static List<string> FaJoined(List<string> say, List<string> names, List<PaThing> all)
    {
        for (var i = 0; i + 1 < say.Count; i++)
        {
            if (DxMasked(say[i], names) is not (var name, var first) || DxMasked(say[i + 1], names) is not (var other, var second) || !name.Equals(other, StringComparison.OrdinalIgnoreCase)) continue;
            if (FaMoves.Match(first) is not { Success: true } moves || FaEnds.Match(second) is not { Success: true } ends) continue;
            var to = moves.Groups["h"].Value.Trim();
            // the day of it stands before its hour: "to Saturday at 4", 「周六下午四点」
            var cut = Regex.Match(to, @"(?:^|\s)(?:at\s+)?(?<c>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)$|(?<c>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|\d{1,2}分?)?钟?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!cut.Success || FaHours(cut.Groups["c"].Value) is not { Count: > 0 } froms || FaHours(ends.Groups["h"].Value) is not { Count: > 0 } untils) continue;
            if (all.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && TimeOnly.TryParse(a.At.Start, CultureInfo.InvariantCulture, out _)) is not { } its || !TimeOnly.TryParse(its.At.Start, CultureInfo.InvariantCulture, out var s0)) continue;
            var e0 = TimeOnly.TryParse(its.At.End, CultureInfo.InvariantCulture, out var end0) ? end0 : s0.AddHours(1);
            static int Apart(TimeOnly a, TimeOnly b) => (int)Math.Abs((a.ToTimeSpan() - b.ToTimeSpan()).TotalMinutes);
            // "1 till 9", "3 to 11" of a shift from seven to three: nobody starts in the middle of the night, unless the thing does
            var ways = froms.SelectMany(f => untils.Select(u => (From: f, Until: u))).Where(w => w.Until > w.From).OrderBy(w => Apart(w.From, s0) + Apart(w.Until, e0) + (w.From.Hour < 6 && s0.Hour >= 6 ? 1440 : 0)).ToList();
            if (ways.Count == 0) continue;
            var chinese = say[i].Any(SearchTerms.IsCjk);
            var day = to[..cut.Index].Trim();
            var hours = chinese ? $"{FaZh(ways[0].From)}到{FaZh(ways[0].Until)}" : $"{(day.Length > 0 ? "from " : string.Empty)}{FaEn(ways[0].From)} to {FaEn(ways[0].Until)}";
            say[i] = (moves.Groups["a"].Value + day + (day.Length > 0 && !chinese ? " " : string.Empty) + hours).Replace("\u0001", name);
            say.RemoveAt(i + 1);
        }

        return say;
    }

    // the clocks an hour can stand for: "7" is 07:00 or 19:00, "7 pm" one of them
    private static List<TimeOnly> FaHours(string words)
    {
        words = Regex.Replace(words.Trim(), @"^at\s+", string.Empty, RegexOptions.IgnoreCase);
        if (Regex.IsMatch(words, @"^noon$|^中午$", RegexOptions.IgnoreCase)) return [new TimeOnly(12, 0)];
        if (FaBareHour.Match(words) is { Success: true } bare)
        {
            var (h, m) = FaClock(bare);
            return h == 12 ? [new TimeOnly(12, m)] : [new TimeOnly(h, m), new TimeOnly(h + 12, m)];
        }

        return IntentFrame.AllTimes(words.Any(SearchTerms.IsCjk) ? words : "at " + words) is [var one] && !one.AmPmUnclear && TimeOnly.TryParse(one.Start, CultureInfo.InvariantCulture, out var at) ? [at] : [];
    }

    /// <summary>Every day, hour, length, place and new name of the sentence was said, now or in the two sentences before.</summary>
    private bool FaSaid(string plain, string name, string what, string said, List<(string Said, string Answer)> before, List<PaThing> its)
    {
        if (what is "keep" or "to when" or "either" or "repeat") return true;
        var talk = said + "\n" + string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
        var values = plain.Replace(name, " ", StringComparison.OrdinalIgnoreCase);
        var chinese = plain.Any(SearchTerms.IsCjk);
        if (what is "place" or "note" && (DxMasked(plain, [name]) is (_, var bare0) ? DxOrders.Where(o => o.What == what).Select(o => o.Form.Match(bare0)).FirstOrDefault(m => m.Success)?.Groups["t"].Value : null) is { Length: > 0 } text)
            return text.Any(SearchTerms.IsCjk) ? Enumerable.Range(0, Math.Max(1, text.Length - 1)).Count(i => talk.Contains(text.Substring(i, Math.Min(2, text.Length)), StringComparison.Ordinal)) * 2 >= Math.Max(1, text.Length - 1)
                : Regex.Matches(text, @"[A-Za-z0-9]{2,}").Select(m => m.Value).Where(w => w.Length > 2 || w.Any(char.IsDigit)).ToList() is var words && (words.Count == 0 || words.Count(w => talk.Contains(w, StringComparison.OrdinalIgnoreCase)) * 2 >= words.Count);
        // a new name: a word of it was said
        if (Regex.Match(values, @"^\s*rename\s+to\s+(?<n>.+?)\s*\.?$|名字改(?:成|为|叫)(?<n>.+?)\s*。?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } newName) return WordsOf(newName.Groups["n"].Value, chinese).Any(w => talk.Contains(w, StringComparison.OrdinalIgnoreCase));
        // the day: said in these words, or in the talk just before, or the one the thing has
        foreach (var day in AkDaysOf(values))
            if (!AkDaysOf(said).Contains(day) && _workedDay != day && !_countedDays.Contains(day) && !its.Any(i => i.At.Date.Date == day || NowOf(i).Day == day) && !before.Any(b => AkDaysOf(b.Said).Contains(day) || AkDaysOf(b.Answer).Contains(day)) && !(FaSameDayNext.IsMatch(said) && its.Any(i => i.At.Date.Date.AddDays(7) == day))) return false;
        // the hours: as numbers, for the half of the day may have been worked out; and those the thing has ("finish time's the same")
        var numbers = NumbersIn(said + "\n" + string.Join("\n", before.Select(b => b.Said)));
        foreach (Match clock in Regex.Matches(string.Join("\n", before.Select(b => b.Answer)), @"(?<!\d)\d{1,2}(?=:\d{2})")) numbers.Add(int.Parse(clock.Value, CultureInfo.InvariantCulture));
        foreach (var i in its) foreach (var clock in new[] { i.At.Start, i.At.End }) if (TimeOnly.TryParse(clock, CultureInfo.InvariantCulture, out var own)) numbers.Add(own.Hour);
        foreach (var time in IntentFrame.AllTimes(RelativeDates.SpelledOut(values, FrameClock().Date)))
            if (!_workedHours.Contains(time.Start) && TimeOnly.TryParse(time.Start, CultureInfo.InvariantCulture, out var at) && !numbers.Any(n => n % 12 == at.Hour % 12) && !(at.Hour == 12 && Regex.IsMatch(talk, @"\bnoon\b|\blunch|中午", RegexOptions.IgnoreCase))) return false;
        if (what is "length" or "longer" or "too" && SaidInFull.LengthsOf(values).ToList() is { Count: > 0 } lengths)
        {
            var known = SaidInFull.LengthsOf(talk).ToHashSet();
            if (MinutesSaid(said) is { } own1) known.Add((int)own1.TotalMinutes);
            if (ShiftSaid(said) is { } shift && shift.Time != TimeSpan.Zero) known.Add((int)shift.Time.Duration().TotalMinutes);
            if (lengths.Any(l => !known.Contains(l))) return false;
        }

        return true;
    }
}
