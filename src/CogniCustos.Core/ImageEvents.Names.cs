using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// F19 (real window, 12-24): the names in a notice that says several things. "The ABC123 tutorial … is cancelled. The replacement is on Saturday …
/// Please also hand in Exercise 4 by 5 Jan" gave an entry called "The replacement" and a task called "tutorial"; 「辅导课取消，改到…」 stood on the new day
/// as 「辅导课取消」. What takes the place of a class has the class's name, what is handed in has its own, and that the old time is off is no part of either.
/// </summary>
public static partial class ImageEvents
{
    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>The day of the make-up class, in the sentence that calls the old one off: 「…停上一次，补课时间是1月3日」, "… and we will meet instead on Monday".</summary>
    private static readonly Regex MakeUpOn = new(
        @"(?:补课(?:时间|日期)?|补上|新(?:的)?时间|另)\s*(?:[是为:：]|定?[在于]|安排在)\s*(?=.{0,12}(?:\d|周|星期|明|后天))|\binstead\s+on\b|\breplaced\s+(?:by|with)\b|\breplacement\b[^.;\n]{0,30}?\b(?:is|will\s+be|held)\b", Plain);

    private static readonly Regex HandsIn = new(
        @"交(?!流|通|换|友|往|响|谊|叉|易)|上传|截止|截至|前\s*(?:发[给到送]|完成)|\b(?:hand(?:ed)?|turn(?:ed)?)\b[^.;\n]{0,40}\bin\b|\bsubmi(?:t|tted|ssion)\b|\bdue\b|\bdeadline\b|\bupload(?:ed)?\b", Plain);

    private const string Until = @"(?=\s+(?:by|before|on|at|no\s+later|not\s+later|to|via|until|through|in|this|next|today|tonight|tomorrow)\b|\s*[,.;(]|\s*$)";

    // what is handed in, in English: "Exercise 4 is now due on", "the deadline for Assignment 2 is", "hand in Exercise 4 by", "hand your essay in"
    private static readonly Regex[] HandedEn =
    [
        new(@"^(?:(?:also|and|but|please|note|remember|reminder|that)\b\s*[:,]?\s*)*(?:(?:your|the|all|a|an)\s+)?(?<o>[A-Za-z][^,.;:]*?)\s+(?:(?:is|are|was|(?:will|must|should|shall|can|has\s+to|have\s+to|needs?\s+to)\s+be)\s+(?:(?:now|also|still|then)\s+)?(?:due|handed\s+in|turned\s+in|submitted|uploaded)\b|due\b)", Plain),
        new(@"\b(?:deadline|due\s+date)\s+(?:for|of)\s+(?:(?:your|the|all)\s+)?(?<o>[A-Za-z][^,.;:]*?)\s+(?:is|was|has|will)\b", Plain),
        new(@"\b(?:hand|turn)\s+in\s+(?:(?:your|the|all)\s+)?(?<o>[A-Za-z][^,.;:()]*?)" + Until + @"|\b(?:submit|upload)\s+(?:(?:your|the|all)\s+)?(?<o>[A-Za-z][^,.;:()]*?)" + Until, Plain),
        new(@"\b(?:hand|turn)\s+(?:(?:your|the|all)\s+)?(?<o>[A-Za-z][^,.;:()]*?)\s+in\b", Plain),
    ];

    private static readonly Regex NoObject = new(@"^(?:it|them|this|that|these|those|everything|one|both|works?|what|who|which|you|we|i|they|submission|deadline)\b|作业本身", Plain);

    // 「把练习四交到…」, 「…前交练习四」
    private static readonly Regex HandedZh = new(@"[把将](?<o>[^，,。；;]{2,24}?)(?:上?交|提交|上传|发[给到送])", RegexOptions.CultureInvariant);
    private static readonly Regex HandedZhAfter = new(@"(?:提交|上交|交上?|上传|完成)\s*(?<o>(?![到至给在于前了完齐清])[^，,。；;\s]{2,24}?)(?=[到给至，,。；;\s]|$)", RegexOptions.CultureInvariant);
    private static readonly Regex Besides = new(@"^(?:(?:另外|此外|还有|同时|最后|对了|注意|提醒(?:大家)?|顺便)\s*[，,:：]?\s*)+", RegexOptions.CultureInvariant);

    // 「练习四请在」, 「练习册第五章记得在」, 「请各位同学于」: what leads to the day, behind the thing or with none before it; not 申请, 摘要, 反应
    private static readonly Regex LeadsToDay = new(
        @"\s*(?:(?<![申邀])请|必?须|需要?(?=[在于])|应该|应(?=[在于])|(?<![摘概纪提主综重])要|务必|记得|最迟|最晚|统一|大家|各位|同学们?|都|的?(?:提交)?(?:截止|截至)(?:时间|日期)?[是为]?)*\s*(?:[在于]|[:：])?\s*$", RegexOptions.CultureInvariant);

    // the same at the end of any name: only the whole phrase, for 签到 and 报名截止 are names
    private static readonly Regex AsksOnDay = new(@"\s*(?:(?<![申邀])请|必?须|需要?|应该?|(?<![摘概纪提主综重])要|务必|记得|最迟|最晚)(?:大家|各位|同学们?)?\s*[在于]\s*$", RegexOptions.CultureInvariant);

    // 「辅导课取消」, 「数据结构课因放假停上一次」, 「期中测验时间不变」: what happened to it, behind its name
    private static readonly Regex HappenedTo = new(
        @"(?<=\S{2})\s*(?:因[^，,。]{1,10}?)?(?:临时|已经?|将?被|全部|要|也)?(?<![没不未问请办求量])(?<!没有|申请)(?:取消|停课|停上|停(?=一次)|延期|改期|顺延|推迟|调课|不上)(?:一次|了)?\s*[，,。]?\s*$", RegexOptions.CultureInvariant);

    // 「期中测验时间不变，还是」
    private static readonly Regex WhenStays = new(
        @"(?<=\S{2})\s*(?:上课)?(?:时间|地点|日期)(?:和(?:时间|地点))?(?:都|也)?(?:不变|有变|变更|变动|有?调整|更改|改了)\s*[，,。]?\s*(?:还是|仍是|仍然?)?$", RegexOptions.CultureInvariant);

    // "The replacement", "The new date", 「补课」: it stands for something named before
    private static readonly Regex StandsFor = new(
        @"^(?:(?:the|a|an|our|its)\s+)?(?:replacement|make-?up|substitute|rescheduled|new)(?:\s+(?:one|date|time|slot|day))?(?:\s+(?:is|will|has)\b.*)?$|^(?:补课|补上|补考?|新的?时间|改期|调课|上课)(?:时间|日期|安排)?$", Plain);

    // "We will meet instead on …", 「改到1月4日…」: the sentence does not say what it is about
    private static readonly Regex NoNameYet = new(@"^(?:we|you|it|this|that|they|there|i|everyone)\b|^(?:改|调|换|补|挪|推迟|延期|顺延|提前|新)[到至在为成]?", Plain);

    private static readonly Regex Work = new(
        @"assignment|homework|report|project|essay|exercise|worksheet|coursework|proposal|\bpaper\b|draft|problem\s+set|\blab\b|作业|报告|练习|论文|习题|项目|初稿|课设|课程设计|问卷|申请", Plain);

    private static readonly Regex NotHeld = new(@"\bno\s+(?:(?!(?:in|at|on|for|to|of|during|before|after|need)\b)[\w'’-]+\s+){0,3}?(?:class|lecture|tutorial|lab|session|meeting|seminar|workshop)\b|\b(?:will|does|is)\s+not\s+(?:be\s+)?(?:held|take\s+place|meet|taking\s+place)\b|停上|停(?=一次)|不上课", Plain);

    // "The venue … has been changed from DK A to Exam Hall C", 「教室由主楼201改为主楼305」
    private static readonly Regex RoomNow = new(
        @"(?:教室|地点|考场|课室|地址)[^，,。；;]{0,16}?(?:改|换|调|移)(?:为|到|至|成|在)\s*(?<p>(?![上下]午|周|星期|\d)[^，,。；;]{2,20})|\b(?:venue|room|location)\b[^.;\n]*?\b(?:changed|moved)\b[^.;\n]*?\bto\s+(?<p>(?:[A-Z][A-Za-z]*|[A-Z]?\d+[A-Z]?)(?:\s(?:[A-Z][A-Za-z]*|[A-Z]?\d[\d.\-]*[A-Z]?))*)", RegexOptions.CultureInvariant);

    /// <summary>The item with the name of the thing it is about, where the finder took a word of another sentence or what happened to it for the name.</summary>
    private static ImageEventCandidate Named(ImageEventCandidate c, IReadOnlyList<string> lines, string? course)
    {
        // "地点实验室三" of the class is not where the exercise is handed in
        if (c.Place is { Length: > 0 } at0 && !c.SourceLine.Contains(at0, StringComparison.Ordinal) && lines.Any(l => l.Contains(at0, StringComparison.Ordinal) && TimeOf(l) is not null && DatesIn(l, c.Anchor).Count > 0))
            c = c with { Place = null };
        if (CalledOff(c.SourceLine)) return c;
        if (RoomNow.Match(c.SourceLine) is { Success: true } room) c = c with { Place = room.Groups["p"].Value.Trim() };
        var code = CourseCode.Match(c.Title) is { Success: true, Index: 0 } its ? its.Value : string.Empty;
        var name = c.Title[code.Length..].Trim();
        string Full(string thing) => (CourseCode.IsMatch(thing) ? "" : CourseCode.Match(c.SourceLine) is { Success: true } own ? Regex.Replace(own.Value, @"\s+", "") + " " : code.Length > 0 ? code + " " : course is null ? "" : course + " ") + thing;

        if (c.EndAssumed || c.Start.Length == 0)
            if (HandsIn.IsMatch(c.SourceLine) && DueThing(c) is { } thing && !string.Equals(name, thing, StringComparison.OrdinalIgnoreCase) && Better(thing))
                return c with { Title = Cut(Full(thing)) };

        // "讲座推迟" on the old day keeps its word: only where the new time is given is it no part of the name
        if (WhenStays.Replace(Moves(c.SourceLine) || MakeUpOn.IsMatch(c.SourceLine) ? HappenedTo.Replace(name, string.Empty) : name, string.Empty) is { Length: >= 2 } still && still.Length < name.Length) (name, c) = (still, c with { Title = Cut(Full(still)) });
        if (AsksOnDay.Replace(name, string.Empty) is { Length: >= 2 } bare && bare.Length < name.Length && name.Any(SearchTerms.IsCjk)) (name, c) = (bare, c with { Title = Cut(Full(bare)) });
        if (!StandsFor.IsMatch(name) && !((Moves(c.SourceLine) || MakeUpOn.IsMatch(c.SourceLine)) && NoNameYet.IsMatch(name) && !EventWord.IsMatch(name))) return c;

        // the nearest sentence before it that names what is off, else the one it stands in
        var at = Enumerable.Range(0, lines.Count).FirstOrDefault(k => lines[k].Length > 0 && c.SourceLine.StartsWith(lines[k], StringComparison.Ordinal), lines.Count);
        var before = lines.Take(Math.Min(at + 1, lines.Count)).Reverse().Where(l => Off.IsMatch(l) || NotHeld.IsMatch(l) || Moves(l) || MakeUpOn.IsMatch(l)).Select(ThingIn).FirstOrDefault(t => t is not null);
        return before is null ? c : c with { Title = Cut(CourseCode.IsMatch(before) ? before : Full(before)) };

        // the hand-in's own words, unless the name stands for more: a heading that names the work ("CMT221 Assignment 2" over "submit your assignment by …")
        bool Better(string thing)
        {
            var own = Regex.Replace(c.SourceLine, @"\s+", string.Empty);
            var ofLine = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => own.Contains(w, StringComparison.OrdinalIgnoreCase));
            if (name.Length < 2 || IsFallback(name)) return true;
            // 「练习四请在 前交」; 「交实验报告」 says it well
            if (name.Contains(thing, StringComparison.OrdinalIgnoreCase)) return ofLine && name.Any(SearchTerms.IsCjk) && !Regex.IsMatch(name, @"^(?:上?交|提交|完成|写)\s*" + Regex.Escape(thing) + "$");
            return thing.Contains(name, StringComparison.OrdinalIgnoreCase) || !ofLine && !(Work.IsMatch(name) && lines.Any(l => l.Contains(name, StringComparison.OrdinalIgnoreCase) && DatesIn(l, c.Anchor).Count == 0));
        }
    }

    /// <summary>Design 48, 4-4: where the day of the make-up class begins in the sentence that calls the old one off (「…停上一次，补课时间是1月3日」); null when it is not one.</summary>
    internal static int? MakeUpAt(string line) =>
        MakeUpOn.Match(line) is { Success: true, Index: > 0 } m && (Off.IsMatch(line[..m.Index]) || NotHeld.IsMatch(line[..m.Index])) ? m.Index + m.Length : null;

    /// <summary>"will not be held", "no tutorial on …", 「停上一次」.</summary>
    internal static bool SaysNotHeld(string line) => NotHeld.IsMatch(line);

    /// <summary>What the sentence says is to be handed in, or null: no name of its own ("submit it by Friday").</summary>
    private static string? DueThing(ImageEventCandidate c)
    {
        var line = Besides.Replace(c.SourceLine.Trim(), string.Empty);
        string? Fit(string? o)
        {
            var t = Tidy(CourseCode.Replace(o ?? string.Empty, " "));
            return t.Length is >= 2 and <= 50 && t.Any(char.IsLetter) && !NoObject.IsMatch(t) && !NoticeOnly.IsMatch(t) && !Narrative.IsMatch(t) && DatesIn(t, c.Anchor).Count == 0 && TimeOf(t) is null ? t : null;
        }

        if (!line.Any(SearchTerms.IsCjk))
        {
            line = Regex.Replace(line, @"^(?:(?:please|kindly|also|and|remember\s+to|don['’]?t\s+forget\s+to|do\s+not\s+forget\s+to)\b\s*,?\s*)+", string.Empty, RegexOptions.IgnoreCase);
            return HandedEn.Select(r => r.Match(line)).Where(m => m.Success).Select(m => Fit(m.Groups["o"].Value)).FirstOrDefault(o => o is not null);
        }

        if (HandedZh.Match(line) is { Success: true } moved && Fit(moved.Groups["o"].Value) is { } given) return given;
        if (c.Words.Length > 0 && line.IndexOf(c.Words, StringComparison.Ordinal) is var day and > 1
            && Fit(LeadsToDay.Replace(line[..day].Split('，', ',', '。', '；', ';', '：', ':')[^1], string.Empty)) is { Length: <= 24 } head && head.Any(SearchTerms.IsCjk)) return head;
        return HandedZhAfter.Match(line) is { Success: true } after ? Fit(after.Groups["o"].Value) : null;
    }

    /// <summary>The thing a sentence is about, with its course code: "The ABC123 tutorial on Thursday 31 Dec is cancelled" is "ABC123 tutorial".</summary>
    private static string? ThingIn(string line)
    {
        var written = CourseCode.Match(line);
        var code = written.Success ? Regex.Replace(written.Value, @"\s+", "") : null;
        var words = Tidy(Somewhere.Replace(Place.Replace(WithoutWhen(code is null ? line : line.Replace(written.Value, " ")), " "), " "));
        var clause = words.Split([',', '，', '；', ';', '。'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault(k => EventWord.IsMatch(k) && !StandsFor.IsMatch(k));
        if (clause is null) return null;
        var thing = Tidy(HappenedTo.Replace(Phrase(clause), string.Empty));
        return thing.Length is >= 2 and <= 40 && EventWord.IsMatch(thing) && !StandsFor.IsMatch(thing) ? (code is null ? thing : code + " " + thing) : null;
    }
}
