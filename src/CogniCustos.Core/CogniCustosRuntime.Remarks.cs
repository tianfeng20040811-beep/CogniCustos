using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 64, 3.7, 4 and 5: what a sentence touches without saying its name in full; a remark, a wish or a groan, which is no order (a model says a word or two back, and what is a fact stands under it in
/// the program's own line); and what is said beside the calendar: an alarm, "I have bought it already", "not fixed yet, so don't add it".
/// </summary>
public sealed partial class CogniCustosRuntime
{
    // ---- what a sentence touches (V2′)

    /// <summary>Letters that stand in any sentence: they tie it to no name.</summary>
    private const string RkCommon = "的了是我你您他她它在有和跟与把将被让给对为要去来到上下不会能可以就都还再也很这那哪个件条次场节只种些么吗吧呢啊呀哦嗯好多少大小中里外前后左右一二三四五六七八九十零半两几日月号点分秒周天年时候今明昨早晚午夜";

    private static readonly Regex
        RkWeekday = new(@"(?:周|星期|礼拜)[一二三四五六日天]|\b(?:mon|tue|tues|wed|weds|wednes|thu|thur|thurs|fri|sat|satur|sun)(?:day)?\b", Loose),
        RkTheMeeting = new("[的个场次]会(?!议?室)|开的?会|会(?:议|要?改|要?挪|要?推|要?提前|不开|取消)", RegexOptions.CultureInvariant),
        RkEnGlue = new(@"^(?:thank|thanks|the|and|for|with|from|you|your|our|his|her|their|new|one|two|all|day|week|time|book|room|about|have|get|make|return|next|this|that|project)$", Loose);

    /// <summary>How closely the sentence touches a name: 3 for two letters of it in a row or a word of it, 2 for two letters apart, 1 for one letter on its own day; 0 when not at all.</summary>
    private static int TouchOf(string bare, string name, bool onDay)
    {
        if (!name.Any(SearchTerms.IsCjk))
            return Regex.Matches(name.ToLowerInvariant(), "[a-z][a-z0-9]{2,}").Select(m => m.Value).Any(w => !RkEnGlue.IsMatch(w) && Regex.IsMatch(bare, $@"\b{w}s?\b", Loose)) ? 3 : 0;
        for (var i = 0; i + 1 < name.Length; i++)
            if (SearchTerms.IsCjk(name[i]) && SearchTerms.IsCjk(name[i + 1]) && !(RkCommon.Contains(name[i]) && RkCommon.Contains(name[i + 1])) && bare.Contains(name.Substring(i, 2), StringComparison.Ordinal)) return 3;
        var apart = name.Where(c => SearchTerms.IsCjk(c) && !RkCommon.Contains(c)).Distinct().Count(c => bare.Contains(c));
        if (apart >= 2) return 2;
        return onDay && (apart == 1 || name.Contains('会') && RkTheMeeting.IsMatch(bare)) ? 1 : 0;
    }

    /// <summary>The one thing ahead that the sentence touches; its day, when it is said, comes first.</summary>
    private async Task<(string Title, bool Task, string Line, DateTime Day, int Fit, bool OnDay)?> TouchedAsync(string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var said = RelativeDates.SpelledOut(OtherTongue.Of(message, [.. ahead.Select(a => a.Title)]), today);
        var days = ImageEvents.DatesIn(said, today).Select(d => d.Date.Date).ToHashSet();
        var weekdays = RkWeekday.Matches(message).Select(m => RelativeDates.WeekdayNamed(m.Value)).OfType<DayOfWeek>().ToHashSet();
        var bare = IntentFrame.WithoutDatesAndTimes(said);
        bool On(DateTime d) => days.Contains(d.Date) || weekdays.Contains(d.DayOfWeek);
        var fits = ahead.Select(a => (A: a, Fit: TouchOf(bare, PlannerTools.SplitPlace(a.Title).Title, On(a.Day)), On: On(a.Day))).Where(f => f.Fit > 0).ToList();
        if (fits.Any(f => f.On)) fits = fits.Where(f => f.On).ToList();
        if (fits.Count == 0) return null;
        var best = fits.Max(f => f.Fit);
        return fits.Where(f => f.Fit == best).DistinctBy(f => f.A.Line).ToList() is [var one] ? (one.A.Title, one.A.Task, one.A.Line, one.A.Day, one.Fit, one.On) : null;
    }

    private static string RkName(string title) => PlannerTools.SplitPlace(title).Title.Trim();

    // ---- F4: a change or a cancel of a thing whose name was said in part

    /// <summary>「书我续借了，改到1月2号还」, 「把周二的会改到上午十点」: the thing the words touch, in the plain order the rules read.</summary>
    private async Task<(ChatReply? Handled, RouteDecision? Decision)?> TouchedOrderAsync(string act, string message, CancellationToken ct)
    {
        // "mkt210 lecture so 10 am not 09:00 rite", 「讲座是十点不是九点对吧」: whether it is so is asked, and nothing is moved (12-28)
        if (act != "cancel" && RkIsItSo.IsMatch(message)) return null;
        if (_leanDone == _turnNo || message.Length > 120 || message.Contains('\n') || AsksByForm(message) || WorkNow.WantsText(message) || WorkNow.BringsText(message) || await TouchedAsync(message, ct).ConfigureAwait(false) is not { } thing) return null;
        var (english, name) = (!message.Any(SearchTerms.IsCjk), RkName(thing.Title));
        string? again;
        if (act == "cancel") again = LeanDone.IsMatch(message) && thing.Task ? english ? $"{name} is done" : $"{name}做完了" : english ? $"cancel the {name}" : $"取消{name}";
        else
        {
            // 「周二的会」: the weekday says which thing, and is not where it goes
            var rest = message;
            if (thing.OnDay)
            {
                var today = FrameClock().Date;
                var words = ImageEvents.DatesIn(message, today).Where(d => d.Date.Date == thing.Day.Date).Select(d => d.Text).Concat(RkWeekday.Matches(message).Where(m => RelativeDates.WeekdayNamed(m.Value) == thing.Day.DayOfWeek).Select(m => m.Value)).ToList();
                if (words.Count > 0 && rest.IndexOf(words[0], StringComparison.OrdinalIgnoreCase) is >= 0 and var at) rest = rest.Remove(at, words[0].Length);
            }

            var it = await StandsNowAsync(name, thing.Day.Date, _turnNo, ct).ConfigureAwait(false);
            again = LeanChange(rest, name, it, english, FrameClock().Date);
        }

        if (again is null || again.Trim() == message.Trim()) return null;
        _leanDone = _turnNo;
        NoteLean($"touches {name}, read as: {again}");
        var typed = _typed;
        var (reply, decision) = await FrameTurnAsync(again, ct).ConfigureAwait(false);
        _typed = typed;
        return reply is not null ? (reply, null) : decision is { Route: RequestRoute.Planner } ? (null, decision) : null;
    }

    // ---- words that are no order (section 4, B9, B10)

    private static readonly Regex RkIsItSo = new(@"\bso\b.*\bnot\b.*\b(?:right|rite|ryt|innit|correct|huh)\W*$|\b(?:right|rite|ryt|innit|correct|huh)\s*\?\W*$|是.*不是.*(?:对吧|是吧|对不对|吧)\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex
        RkAsksFor = new(@"^\W*(?:(?:please|pls|can|could|would|will)\s+(?:you|u)\b|(?:(?:please|pls|and|so|then|ok(?:ay)?|now|just|also)\s+)*(?:explain|tell|give|write|list|show|summari[sz]e|translate|help\s+me|recommend|suggest|teach|describe|compare|define|draft|make|find|look\s+up|search|calculate|solve|check|read|open|remind|add|put|set|schedule|book|plan|create|send|import|export|delete|remove|cancel|skip|drop|scrap|change|move|print|save|(?:more|again)\s+(?:on|about))\b)"
            + @"|帮(?:我|忙)|给我|替我|请|麻烦你?|讲讲|讲一|讲个|再讲|讲(?:细|清|详)|展开|细说|解释|说说|介绍|推荐|翻译|总结|概括|列(?:出|一|个)|写(?:一|个|份|封|首)|算一?下|查一?下|搜|打开|告诉我|教我|出(?:几|一|道)|举(?:个|几)|提醒|加(?:个|一|上)|安排|记(?:一|下|个)|排(?:个|一)|删|取消|改(?:到|成|为)", Loose),
        RkRhetoric = new(@"\bwho\s+(?:even\s+)?(?:does|schedules?|planned|plans|decided|puts?|thought|wants|needs)\b|\bwhy\s+(?:me|is\s+(?:it|this|everything)\s+(?:so|always)|so)\b|\b(?:isn['’]?t|aren['’]?t)\s+(?:it|that|they)\b|谁(?:排|定|安排|想|规定|说|受得了)|怎么(?:这么|那么|又)|为什么(?:总|老|又|偏|这么)|有没有搞错|搞什么|凭什么", Loose),
        RkGroan = new(@"\b(?:omg|lol|lmao|(?:ha){2,}h?|(?:he){2,}|ugh+|a+rgh+|wow|yay|damn|jeez|sigh|phew|oof|meh|yikes|help|tired|sleepy|exhausted|bored|boring|stressed|scared|nervous|worried|sad|happy|excited|hungry|sick\s+of|hate|give\s+up|kill\s+me|so\s+(?:much|many|hard|done|dead|early|late|long)|too\s+(?:much|many|hard|early)|screwed|doomed|good\s*night|sleep|nap|no\s+way|finally|whatever|unfair|not\s+fair)\b"
            + @"|救命|天[哪啊]|我的天|哈哈|呵呵|嘻嘻|[唉呜]|哎呀|啊啊|累|困|烦|慌|怕|紧张|焦虑|压力|难过|开心|无聊|饿|受不了|懒得|崩溃|要死|完了|完蛋|惨|糟|绝了|离谱|无语|追剧|睡|躺|加油|终于|真是|太难|好难|不公平", Loose),
        // "I just want to stay home on New Year's Day", 「元旦那天我只想在家躺着」
        RkWishEn = new(@"\bi\s+(?:(?:just|only)\s+(?:want|wanna)\b|(?:don['’]?t|do\s+not|really\s+don['’]?t)\s+(?:really\s+|even\s+)?(?:feel\s+like|want\s+to|wanna)\b|can['’]?t\s+be\s+bothered\b)(?!\s+(?:to\s+)?(?:know|ask|see|check|make\s+sure|confirm|say|find|hear|be\s+sure))", Loose),
        RkWishZh = new(@"(?:只想|就想|不想|懒得|好想|真想|只打算|不太想|才不想)(?!办法|要(?:一|个|句)|知道|问|看看?(?!电影|剧|书|球|星)|了解|确认|查|听听|说|请)", RegexOptions.CultureInvariant),
        RkPutsDown = new(@"\b(?:my|the)\s+(?:to-?do\s+)?list\s+needs\b|^\W*(?:hey|hi|ok(?:ay)?|so|also)?[,\s]*(?:on|onto|for)\s+(?:my|the)\s+(?:to-?do\s+)?list\s*[:,]|\b(?:(?:can['’]?t|must(?:n['’]?t|\s+not))\s+forget|gotta\s+remember|add|put|schedule|book|note|remind|set|block|to-dos?|todos?)\b|\bto\s+do(?=\s*:|\s+['""“‘])|\b(?:a|as)\s+to\s+do\b|待办|加(?!班|油)|记(?!得)|安排|(?<![谁安])排(?:个|一|上|进)|提醒|写进|订(?:个|一|上)", Loose),
        RkCallsOff = new(@"(?:只想|就想|不想|懒得|好想|真想)(?:去|来|上|开|参加|要|做|交)|\b(?:go|attend|join)\b", Loose);

    /// <summary>A sentence that asks for nothing and orders nothing: a word or two back is all it wants.</summary>
    private static bool TalkOnly(string message) =>
        message.Length <= (message.Any(SearchTerms.IsCjk) ? 34 : 90) && !message.Contains('\n') && !RkAsksFor.IsMatch(message) && !WorkNow.WantsText(message) && !WorkNow.BringsText(message)
        && (RkRhetoric.IsMatch(message) || !AsksByForm(message) && message.TrimEnd() is var said && !said.EndsWith('?') && !said.EndsWith('？'));

    /// <summary>The turn whose few words ended in an offer, and the last turn that was only talk.</summary>
    private int _talkOffer = -1, _talkTurn = -1;

    /// <summary>4.1: the frame read an act, and there is nothing to act on: no day, no hour, no name, nothing asked for (「救命」 read as a cancel, "sleep in then lol" as an answer to nothing).</summary>
    private async Task<bool> TalkAloneAsync(string message, CancellationToken ct) =>
        TalkOnly(message) && RkGroan.IsMatch(message) && !SaysWhen(message) && !HourSaid.IsMatch(message) && !ChangeAsked.IsMatch(message) && !LeanChanges.IsMatch(message) && !RkPutsDown.IsMatch(message) && !AsksToDelete(message) && !IsChangeRequest(message) && !SaysCancelled(message)
        && !(CurrentFrame is { } f && (f.Waiting != "none" || PendingStaged(f).Count > 0)) && await TouchedAsync(message, ct).ConfigureAwait(false) is null;

    /// <summary>B9 and B10: a remark on a thing that is there ("haha exam on a Friday, who does that"), and what somebody would rather do that day.</summary>
    private async Task<ChatReply?> RemarkOnlyAsync(string message, bool english, CancellationToken ct)
    {
        if (!TalkOnly(message) || RkPutsDown.IsMatch(message) || _textBefore is not null || CurrentFrame is { Waiting: not "none" } || ChangeAsked.IsMatch(message) || IsChangeRequest(message) || AsksToDelete(message) || SaysCancelled(message)) return null;
        var decision = new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true);
        if (RkRhetoric.IsMatch(message) || RkGroan.IsMatch(message))
        {
            if (await TouchedAsync(message, ct).ConfigureAwait(false) is { OnDay: true, Fit: > 1 } on) return await TalkReplyAsync(message, on.Line, decision, ct).ConfigureAwait(false);
            // 「周五早上九点考试，谁排的啊」 of the exam two weeks ahead: the weekday, the hour and the kind are its own
            if (HourSaid.Match(message) is { Success: true } hour && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && RkWeekday.Matches(message).Any(m => RelativeDates.WeekdayNamed(m.Value) == a.Day.DayOfWeek) && ImageEvents.TimeOf(hour.Value)?.Start is { } start && a.Line.Contains(start, StringComparison.Ordinal)).ToList() is [var its])
                return await TalkReplyAsync(message, its.Line, decision, ct).ConfigureAwait(false);
        }

        if (!(english ? RkWishEn : RkWishZh).IsMatch(message) || HourSaid.IsMatch(message) || RkCallsOff.IsMatch(message) && await NamesAThingThereAsync(message, ct).ConfigureAwait(false)) return null;
        var today = FrameClock().Date;
        var days = ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Select(d => d.Date.Date).Distinct().ToList();
        if (days is not [var day] || day < today) return days.Count == 0 && RkGroan.IsMatch(message) ? await TalkReplyAsync(message, null, decision, ct).ConfigureAwait(false) : null;
        var there = await DayLinesAsync(new DayAsked([day], null, false, string.Empty), null, ct).ConfigureAwait(false);
        return await TalkReplyAsync(message, null, decision, ct, there is var (lines, _) ? string.Join("\n", lines.Take(5)) : null).ConfigureAwait(false);
    }

    /// <summary>Section 4: talk goes to the model with a few lines of instructions and nothing else; what is a fact stands under it in the program's own words. Null when there is no model to ask: then the letter says what works without one.</summary>
    private async Task<ChatReply?> SmallTalkAsync(string message, RouteDecision decision, CancellationToken ct)
    {
        if (!(decision.Basis == "small-talk" || decision.Basis == "frame-chat" && TalkOnly(message)) || OnDevice.Reasoning(Models) is not { } model || !CanTalk && !OnDevice.IsSmall(model)) return null;
        if (CurrentFrame is { Waiting: not "none" } && !RkGroan.IsMatch(message)) return null;   // our own question is open, and this may be an answer to it
        if (decision.Basis == "frame-chat" && await InMaterialsAsync(message, ct).ConfigureAwait(false)) return null;   // 「开放定址法」 and nothing else, on a page of the lecture, is a question to it (F14)
        string? line = null, under = null;
        if (await TouchedAsync(message, ct).ConfigureAwait(false) is { Fit: 3 } on && (on.OnDay || !SaysDay(message))) line = on.Line;
        else if (SaysDay(message) && !message.TrimEnd().EndsWith('?') && !message.TrimEnd().EndsWith('？'))
        {
            var today = FrameClock().Date;
            // "so tired today": an empty day is no news there
            if (ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Select(d => d.Date.Date).Distinct().ToList() is [var day] && day >= today && (day > today || Regex.IsMatch(message, @"[忙满挤空]|安排|日程|有课|有事|\b(?:busy|packed|full|plans?|schedule|free)\b", Loose))   // 「今天天气热到爆」 (12-28)
                && await DayLinesAsync(new DayAsked([day], null, false, string.Empty), null, ct).ConfigureAwait(false) is var (lines, there) && there.Count > 0) under = lines.Count > 1 && lines[0].TrimEnd().EndsWith('.') | lines[0].TrimEnd().EndsWith('：') | lines[0].TrimEnd().EndsWith(':') ? lines.Count <= 4 ? string.Join("\n", lines) : null : lines.FirstOrDefault();   // the head of a list without its list says nothing (12-28)
        }

        return await TalkReplyAsync(message, line, decision, ct, under).ConfigureAwait(false);
    }

    /// <summary>The model on this computer with the file for short talk beside it.</summary>
    private IConstrainedModelProvider? Talker => (OnDevice.Reasoning(Models) is FallbackModelProvider chain ? chain.Primary : OnDevice.Reasoning(Models)) as IConstrainedModelProvider is { HasTalker: true } talker ? talker : null;

    private const string RkTalkZh = """
        你是学生自己电脑上这个学习程序里的助手。学生刚说的话不用查，也不用改：是一句感受、玩笑或随口的话。
        用中文回一两句短话，像一个友善的同学那样。
        - 顺着学生的话说。不解释，没被问就不讲学习方法。
        - 不提日期、星期几、钟点、截止、分数，不出现数字。
        - 没告诉你的事不要说成事实：谁定的、以后会怎样、学生做了什么没做什么。
        - 不说自己做了、加了、设了、发了、订了什么。不推销程序的功能：不问要不要看日历、排复习、出练习题。
        - 不列条目，不加标题，不用表情。可以不问；要问也只问一句，问学生刚说的那件事。
        """;

    private const string RkTalkEn = """
        You are the study assistant inside the student's own study program. The student has just said something that needs no look-up and no change: a feeling, a joke, a remark.
        Reply in {lang}, in one or two short sentences, the way a kind classmate would.
        - Stay with what the student said. Do not explain, and do not give study advice unless asked.
        - No dates, days of the week, hours, deadlines, marks or numbers.
        - Do not state as a fact anything you were not told: who decided something, what will happen, what the student has or has not done.
        - Do not say you did, added, set, sent or booked anything. Do not advertise the program: never offer to show the calendar, plan revision time or make practice questions.
        - No lists, no headings, no emoji. A question is not needed; if you ask one, only about what the student just said.
        """;

    /// <summary>A few words back from the model on this computer, sifted by the program; under them a line of the program when the sentence was about a thing or a day that is there.</summary>
    /// <param name="line">The calendar's own line of the thing the remark was about.</param>
    /// <param name="under">Another line of the program: what stands on the day that was named.</param>
    private async Task<ChatReply> TalkReplyAsync(string message, string? line, RouteDecision decision, CancellationToken ct, string? under = null)
    {
        var trace = new Trace();
        var code = PromptLanguage.A("zh", "en", "ms");
        var said = _rawSaid is { Length: > 0 } raw ? raw.Trim() : message;
        var before = _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && FrameClock() - _talkSoFar[^1].At <= TimeSpan.FromMinutes(10) ? WorkNow.OneLine(_talkSoFar[^1].Answer, 200) : null;
        var words = string.Empty;
        // only a model on this computer: the answer before may hold a line of the student's calendar. The smallest ones made things up here (5 of 28 on the 1.5B, design 64, 4.2), so they are not asked
        // 12-27: a small model has a file trained for this beside it, or the program says a sentence of its own
        var small = OnDevice.Reasoning(Models) is { } mine && OnDevice.IsUnder(mine, 3);
        if (Talker is { } talker)
        {
            var (system, user) = PlainTalk.Remark(code, before, said);
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(12));
                var (text, sure) = PlainTalk.Heard(await talker.CompleteConstrainedAsync(system, user, PlainTalk.Form, limit.Token).ConfigureAwait(false));
                trace.Model = talker.Id;
                var kind = PlainTalk.KindOf(said);
                Log?.Invoke($"talk, trained ({sure.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}, {kind}): {WorkNow.OneLine(text, 200)}");
                if (sure >= (kind == PlainTalk.Kind.None ? PlainTalk.Guesses - 0.25 : PlainTalk.Guesses) && (code == "ms" || !AnswerLanguage.Wrong(text, code, string.Empty, said))) words = Sifted(text, said, before, code);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log?.Invoke("talk: " + ex.GetType().Name);
            }
        }
        else if (!small && CanTalk && OnDevice.Reasoning(Models) is { } model)
        {
            var system = code == "zh" ? RkTalkZh : RkTalkEn.Replace("{lang}", code == "ms" ? "Malay (Bahasa Melayu, as used in Malaysia)" : "English", StringComparison.Ordinal);
            var user = code == "zh" ? (before is null ? string.Empty : "助手刚才说的：" + before + "\n") + "学生现在说：" + said : (before is null ? string.Empty : "Said just before by the assistant: " + before + "\n") + "The student now: " + said;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(25));
                for (var i = 0; i < 2 && words.Length == 0; i++)
                {
                    var came = await ModelCalls.CompleteAsync(model, system, user + (i == 0 ? string.Empty : code == "zh" ? "\n只用中文回答。" : code == "ms" ? "\nJawab dalam Bahasa Melayu sahaja." : "\nReply in English only."), limit.Token, Models as ModelRouter).ConfigureAwait(false);
                    (trace.Model, trace.FellBack) = (came.ServedBy.Id, came.FellBack);
                    var text = AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text;
                    Log?.Invoke($"talk: {WorkNow.OneLine(text, 200)}");
                    if (code != "ms" && AnswerLanguage.Wrong(text, code, string.Empty, said)) continue;
                    words = Sifted(text, said, before, code, i == 0);   // nothing left ("omg" said back): asked once more
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log?.Invoke("talk: " + ex.GetType().Name);
            }
        }

        _talkOffer = words.EndsWith('?') || words.EndsWith('？') ? _turnNo : -1;
        _talkTurn = _turnNo;
        var own = words.Length == 0;
        if (own) (words, _ownRemarkAt) = (PlainTalk.Reply(said, code), _turnNo);
        if (line is not null)
        {
            (_dayListed, _listedTurn) = ([line], _turnNo);
            under = FrameMessages.T88Line(line);
        }

        var answer = string.Join("\n", new[] { words, under }.Where(w => !string.IsNullOrEmpty(w)));
        var reply = new ChatReply(answer, []) { ByProgram = own, ServedBy = own ? null : trace.Model };
        reply = reply with { Route = RouteOf(decision, trace, reply) };
        Remember(message, answer, withOwnNotes: true, unsent: true);
        RecordRequest(message, trace, answer, reply.Route);
        return reply;
    }

    /// <summary>The turn that was answered with a short reply of the program's own.</summary>
    private int _ownRemarkAt = -1;

    /// <summary>Too little to be an answer in another language, and nothing of the language asked for in it.</summary>
    private static bool OnlyAFewWords(string answer, string expected)
    {
        var (han, words) = (answer.Count(SearchTerms.IsCjk), Regex.Matches(answer, @"[A-Za-zÀ-ɏ]{2,}").Count);
        return answer.Length <= 80 && (expected == "zh" ? han == 0 && words <= 8 : words < 3 || han == 0 && words <= 8);
    }

    private static readonly Regex
        RkBlanks = new(@"[\[(（](?:your\s+|the\s+)?(?:name|student|friend|学生|姓名|名字)[^\])）\n]{0,12}[\])）]", Loose),
        RkCalls = new(@"^(?:学生|同学|助手|assistant|student)\s*[，,：:]\s*", Loose),
        RkPictures = new(@"[\p{Cs}\p{So}\uFE0F]+", RegexOptions.CultureInvariant),
        RkPieces = new(@"(?<=[。！？!?])(?![。！？!?""”’])|(?<=\.)(?=\s)|\n+", RegexOptions.CultureInvariant),
        // "I can …", 「要不要我…」 are offers and stay
        RkDid = new(@"\bI(?:['’]ve|\s+have)?\s+(?:just\s+|already\s+)?(?:added|set|sent|booked|scheduled|changed|moved|deleted|marked|noted|put)\b|\bI(?:['’]ll|\s+will|['’]m\s+going\s+to|\s+am\s+going\s+to)\s+(?:show|add|set|send|book|plan|make|remind|schedule|put|move|change|check)\b"
            + @"|(?:已经|帮你|给你|为你)[^，,。？?！!]{0,8}(?:加|设|发|订|改|删|标|记|排)[^，,。？?！!]{0,8}了|我(?:会|来|这就|马上)(?:帮你|给你|为你)?[^，,。？?！!]{0,8}(?:看|加|排|设|发|订|提醒|安排|查)", Loose),
        // "I will proceed with only one action per turn. I will also ensure the response is in the language of your question.": the model repeats what it was told to do (12-27)
        RkOfItself = new(@"\b(?:per|this)\s+turn\b|\blanguage\s+of\s+(?:your|the|this)\b|\b(?:the|my|this|each)\s+(?:response|reply|answer)s?\s+(?:is|are|will|should|must|stays?|remains?)\b|\binstructions?\b|\bas\s+(?:an?|your)\s+(?:ai|assistant|language\s+model)\b|\bI(?:['’]ll|\s+will)\s+(?:also\s+)?(?:ensure|proceed|respond|reply|answer|follow|stick)\b|按照?(?:你的)?(?:要求|指示|规则)|作为(?:一个)?(?:AI|人工智能|助手)|(?:回答|回复)(?:会|将|要|应)(?:用|是|保持|控制)", Loose),
        RkWhens = new(@"\d+|(?:本|这|下|上)?(?:周|星期|礼拜)[一二三四五六日天末]|(?:今|明|后|昨)(?:天|晚|早)|[一二三四五六七八九十两几]+\s*(?:天|周|点|个月|小时|分钟|月|号)|\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\b(?:january|february|march|april|june|july|august|september|october|november|december)\b|\b(?:tonight|tomorrow|yesterday|weekend|today)\b|周末", Loose),
        RkOwnThings = new(@"\b(?:calendar|schedule|tasks?|exam|deadline|quiz|meeting)\b|日历|日程|任务|考试|截止|会议|资料", Loose);

    /// <summary>What is left of the model's words: no day or number nobody said, nothing it claims to have done, nothing about the calendar it cannot know; two sentences at most.</summary>
    private static string Sifted(string raw, string message, string? before, string code, bool first = false)
    {
        var text = RkPictures.Replace(RkCalls.Replace(RkBlanks.Replace(raw.Replace("\r", string.Empty, StringComparison.Ordinal), string.Empty).Trim(), string.Empty), string.Empty).Trim(' ', '"', '“', '”');
        if (text.StartsWith("--", StringComparison.Ordinal)) text = text.TrimStart('-', ' ', '\n');
        static string Bare(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}]", string.Empty).ToLowerInvariant();
        var known = (message + " " + before).ToLowerInvariant();
        var kept = new List<string>();
        foreach (var piece in RkPieces.Split(text).Select(p => p.Trim()).Where(p => Bare(p).Length > 1))
        {
            // "Alright, saved.", while the card was waiting for its button (12-28)
            if (CwClaims.Match(piece) is { Success: true } claims && !known.Contains(claims.Value.ToLowerInvariant(), StringComparison.Ordinal)) continue;
            if (RkDid.IsMatch(piece) || RkOfItself.IsMatch(piece) || Bare(piece) == Bare(message) || RkWhens.Matches(piece).Any(w => !known.Contains(w.Value.ToLowerInvariant(), StringComparison.Ordinal))) continue;
            if (RkOwnThings.Match(piece) is { Success: true } own && !piece.EndsWith('?') && !piece.EndsWith('？') && !known.Contains(own.Value.ToLowerInvariant(), StringComparison.Ordinal)) continue;
            // "would you like me to plan some revision time?" under every remark (4B, 12-26): an offer stands only when nothing else is there
            if (OwnOffers.IsMatch(piece) && (kept.Count > 0 || first)) continue;
            if (kept.Sum(k => k.Length) + piece.Length > 200) break;
            kept.Add(piece);
            if (kept.Count == 2) break;
        }

        return string.Join(code == "zh" ? string.Empty : " ", kept);
    }

    // ---- what is said beside the calendar

    private static readonly Regex
        // "wake me at 10 tho", 「明早七点叫我起床」
        RkWakeEn = new(@"^\W*(?:(?:and|also|then|so|but|please|pls|ok(?:ay)?|can\s+you|could\s+you|just)[,\s]+)*wake\s+me(?:\s+up)?(?:\s+(?<d1>tomorrow|(?:on|this|next)\s+\w+))?\s+(?:at|by|around|@)?\s*(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|noon)(?:\s+(?<d>tomorrow(?:\s+morning)?|on\s+[\w ]+?|in\s+the\s+morning))?(?:\s+(?:tho(?:ugh)?|please|pls|then|ok(?:ay)?|thanks?))*\W*$", Loose),
        RkWakeZh = new(@"^\W*(?:(?:那|再|顺便|然后|对了|请|帮我|麻烦|能不能|可以)[，,\s]*)*(?<d>(?:明|后)(?:天|早)(?:早上|上午)?|(?:下|这)?(?:周|星期)[一二三四五六日天](?:早上|上午)?|早上|上午)?\s*(?<h>[\d一二两三四五六七八九十]{1,3}(?:点半|点[\d一二三四五六七八九十]{0,3}分?|[:：]\d{2}))\s*(?:的时候|左右)?\s*(?:叫|喊)(?:醒)?我(?:起床|起来)?(?:一下)?(?:吧|啊|哦)?(?:可以吗|行吗|好吗)?\W*$|^\W*(?:(?:那|再|请|帮我|麻烦)[，,\s]*)*(?:叫|喊)(?:醒)?我(?:起床)?[，,\s]*(?<d>(?:明|后)(?:天|早)(?:早上|上午)?)?(?<h>[\d一二两三四五六七八九十]{1,3}(?:点半|点|[:：]\d{2}))\W*$", RegexOptions.CultureInvariant),
        // 「时间还没定呢，先别加了」
        RkNotYetZh = new(@"^[^，,。！!？?\n]{2,24}[，,。]\s*(?:(?:那|就|所以|还是|你|先|暂时)\s*)*(?:别|不|不要|不用|甭)(?:加|记|放|写|添|弄)(?:进去|上去?|进来)?(?:了|吧|啦|先|呗|这条|那条)*\W*$", RegexOptions.CultureInvariant),
        RkNotYetEn = new(@"^[^,.!?\n]{4,60}[,.;]\s*(?:(?:so|then|please|pls|but|just|and)\s+)*(?:don['’]?t|do\s+not)\s+(?:add|put|save|keep|note)\s+(?:it|that|this)(?:\s+(?:yet|now|for\s+now|down|in|first))*\W*$", Loose),
        // 「哦已经买好啦」 while the hour of the thing to be bought is asked
        RkOverZh = new(@"^\W*(?:(?:哦|噢|啊|诶|哎|对了|不好意思|其实|那个|算了)[，,\s]*)*(?:我|都|早就|早|已经|刚刚?|刚才)*(?:买|做|弄|办|搞|写|交|还|订|寄|送|打|取|拿|约|定|付|看|洗|修|去|吃|搞定)(?:过|好|完|掉|到|成|定)?(?:了|啦|咯)(?:哈|的)?\W*$", RegexOptions.CultureInvariant),
        RkOverEn = new(@"^\W*(?:(?:oh|ah|wait|actually|sorry|nvm|never\s*mind)[,\s]+)*(?:i\s+|we\s+)?(?:(?:['’]?ve|have|already|just)\s+)*(?:already\s+)?(?:bought|did|done|got|finished|sent|paid|returned|handed|submitted|ordered|booked)\s*(?:it|that|this|them)?(?:\s+(?:in|back))?(?:\s+(?:already|yesterday|today|just\s+now|earlier))?\W*$", Loose),
        // "how many weeks from now", 「复习时间够不够啊」
        RkFromNow = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then|hm+|wait)[,\s]+)*how\s+(?:many\s+(?<u>days|weeks)|long|far)\s+(?:is\s+(?:it|that)\s+)?(?:from\s+(?:now|today)|away(?:\s+is\s+(?:it|that))?|left|to\s+go|until\s+then|till\s+then|do\s+i\s+have(?:\s+left)?)\W*$|^\W*(?:(?:那么?|所以|还)[，,\s]*)*(?:(?:离现在|从现在(?:起|算)?|距离?现在)(?:还)?(?:有|剩)?|(?:那|这)?是|还有|还剩)?(?<z>几|多少)个?(?<zu>天|周|星期|礼拜)(?:以?后|之后|的时间)?(?:了|呢|啊)?\W*$", Loose),
        RkEnough = new(@"(?:复习|准备|看书)(?:的)?时间(?:还)?(?:够不够|够吗|够么|足够吗|来得及吗|够用吗)|(?:还)?来得及(?:复习|准备|看完)(?:吗|么|不)?|(?:时间)?(?:还)?够(?:我)?(?:复习|准备)(?:吗|么|不)|(?:够不够|来不来得及)(?:时间)?(?:复习|准备)|\b(?:do\s+i\s+(?:still\s+)?have|is\s+(?:that|there|it|this)|have\s+i\s+got|will\s+i\s+have)\s+(?:still\s+)?(?:enough|sufficient)\s+time\s+(?:to|for)\s+(?:revis\w+|stud\w+|prepar\w+|review)|\benough\s+time\s+to\s+(?:revise|study|prepare)\b", Loose),
        // "whats the group meeting about?", 「周二的会讲什么」
        RkAboutEn = new(@"\bwhat(?:['’]?s|\s+is|\s+was|\s+will)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^?,.\n]{3,40}?)\s+(?:(?:be\s+|going\s+to\s+be\s+)?(?:all\s+)?about|for)\W*$|\bwhat(?:['’]?s|\s+is)\s+the\s+(?:topic|agenda|purpose|point|plan)\s+(?:of|for)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^?,.\n]{3,40}?)\W*$", Loose),
        RkAboutZh = new(@"(?:讲|聊|谈|讨论|说|关于|干|做|弄|开)(?:的(?:是)?|些|点)?(?:什么|啥)(?:的|内容|事情?|呀|啊|呢)*\W*$|(?:是)?(?:什么|啥)(?:主题|内容|议题|议程)\W*$|(?:主题|内容|议题|议程)(?:是)?(?:(?:什么|啥)(?:呢|啊|呀)?\W*|呢\W*|[？?]\s*)$", RegexOptions.CultureInvariant),
        // "when am I free next week, need to study for the final", 「下周哪天有空复习期末」
        RkRoomForEn = new(@"\b(?:when|which\s+days?|what\s+days?)\b[^?\n]{0,40}?\b(?:free|time)\b[^,?\n]{0,24}?(?:[,?.]\s*|\s+)(?:(?:i\s+|we\s+)?(?:need|have|want|got|gotta|should|must)(?:\s+to)?\s+|to\s+|for\s+)(?<x>(?!i\b|me\b|you\b)[a-z][^,?.\n]{3,40}?)\W*$", Loose),
        RkRoomForZh = new(@"(?:哪(?:一)?天|什么时候|几号|哪(?:一)?个(?:上午|下午|晚上))(?:我)?(?:比较)?(?:有空|有时间|得空|空着)(?:可以|能|去|来)?(?<x>[^，,。？?！!\n]{2,14}?)(?:呢|啊|呀)?\W*$|(?:要|想|得)(?<x>[^，,。？?！!\n]{2,14}?)[，,]\s*[^，,。？?\n]{0,6}(?:哪(?:一)?天|什么时候)(?:我)?(?:比较)?(?:有空|有时间|得空)(?:呢|啊)?\W*$", RegexOptions.CultureInvariant),
        RkHoursEn = new(@"^\W*(?:(?:ok(?:ay)?|and|then|so|great|good|alright|cool|let['’]?s|please|pls|can\s+you)[,\s]+)*(?:put|add|book|block(?:\s+(?:off|out))?|set\s+aside|give\s+me|schedule|do|make\s+it)\s+(?<n>(?:\d{1,2}(?:\.5)?|an?|one|two|three|four|half\s+an?)\s*(?:hours?|hrs?|h)|\d{2,3}\s*(?:minutes?|mins?))\s+(?<w>(?:on\s+|this\s+|next\s+|tomorrow\b)[^,?!\n]{0,40}?)(?:\s+(?:then|please|pls|for\s+(?:it|that)))*\W*$", Loose),
        RkHoursZh = new(@"^\W*(?:(?:那就|那么?|就|行|好的?)[，,\s]*)*(?<w>(?:(?:下|这)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|\d{1,2}月\d{1,2}[号日]|\d{1,2}[号日])(?:的)?(?:早上|上午|中午|下午|傍晚|晚上)?)(?:吧)?[，,\s]*(?<n>(?:\d{1,2}|[一两二三四五六半])\s*个?(?:半)?(?:小时|钟头)|\d{2,3}\s*分钟)(?:吧|就行|左右)?\W*$", RegexOptions.CultureInvariant);

    /// <summary>The turn in which something was asked for that needs an alarm.</summary>
    private int _alarmAt = -1;

    private string AlarmNoted(string sentence)
    {
        _alarmAt = _turnNo;
        return sentence;
    }

    /// <summary>The sentence in the words the rules read, or as it was.</summary>
    private async Task<string> BesideCalendarAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n')) return message;
        var today = FrameClock().Date;
        // a card waits, and the reason why it is not wanted stands in front
        if ((english ? RkNotYetEn : RkNotYetZh).IsMatch(message) && !SaysDay(message) && CurrentFrame is { } holds && PendingStaged(holds).Count > 0) return english ? "don't add it" : "先别加";
        if ((english ? RkWakeEn : RkWakeZh).Match(message) is { Success: true } wake && wake.Groups["h"].Value.Trim() is { Length: > 0 } hour)
        {
            _alarmAt = _turnNo;
            var said = wake.Groups["d"].Success ? wake.Groups["d"].Value : wake.Groups["d1"].Value;
            var spoken = TalkDay() ?? DaySpokenOf();
            var morning = english ? Regex.IsMatch(hour, "[ap]\\.?m|noon", Loose) ? hour : hour + "am" : "上午" + Regex.Replace(hour, "^(?:早上|上午)", string.Empty);
            var at = ImageEvents.TimeOf(english ? "at " + morning : morning)?.Start;
            var day = SaysDay(said) ? ImageEvents.DatesIn(RelativeDates.SpelledOut(said, today), today).Select(d => (DateTime?)d.Date.Date).FirstOrDefault() : spoken is { } on && on >= today ? on : null;
            day ??= at is not null && string.CompareOrdinal(at, FrameClock().ToString("HH:mm", CultureInfo.InvariantCulture)) > 0 ? today : today.AddDays(1);
            return english ? $"add wake up on {DayText(day.Value, true)} at {morning}" : $"加个日程，{DayText(day.Value, false)}{morning}起床";
        }

        if (ForOthersTold(message, english) is { } forThem) return forThem;
        // 「期中没考好，期末还能拉回来不」: what each of them counts; whether it is enough is not for the program to say
        if ((english ? RkCatchUpEn : RkCatchUpZh).Match(message) is { Success: true } catchUp && Knowledge.Documents().Count > 0)
        {
            _putAway = (FrameMessages.T314(), _turnNo);
            return english ? $"how much are the {catchUp.Groups["a"].Value.Trim()} and the {(catchUp.Groups["b"].Success ? catchUp.Groups["b"].Value : "final")} worth?" : $"{catchUp.Groups["a"].Value}和{catchUp.Groups["b"].Value}各占多少";
        }

        if (_turnNo < 2) return message;
        // "we got 2 more days, change it", 「老师多给了两天」: the task talked of, that much later
        if (!AsksByForm(message) && OnlyLonger(message, english) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: true, Card: null } due && MoreDays(message, due, english) is { } longer) return longer;
        // what the free day was asked for, and now the day and how long
        if (_wished is var (want, wished) && _turnNo - wished <= 3 && !(_lastMade is var (_, made) && made > wished) && (english ? RkHoursEn : RkHoursZh).Match(message) is { Success: true } hours && SaysDay(hours.Groups["w"].Value))
        {
            _wished = null;
            return english ? $"add {want} {hours.Groups["w"].Value.Trim()} for {hours.Groups["n"].Value.Trim()}" : $"加个日程，{hours.Groups["w"].Value.Trim()}{want}，{hours.Groups["n"].Value.Trim()}";
        }

        if (RkFromNow.Match(message) is { Success: true } far && await FocusAsync(2, ct).ConfigureAwait(false) is { Card: null } it && it.Day > today)
        {
            var weeks = far.Groups["u"].Value.StartsWith("week", StringComparison.OrdinalIgnoreCase) || far.Groups["zu"].Value is "周" or "星期" or "礼拜";
            return english ? $"how many {(weeks ? "weeks" : "days")} until the {it.Name}?" : $"离{it.Name}还有几{(weeks ? "周" : "天")}";
        }

        return message;
    }

    private static readonly Regex
        RkLongerGlue = new(@"\b(?:we|i|us|me|got|get|gets|gave|give|given|gives|have|has|had|the|our|my|lecturer|teacher|prof|professor|dr|he|she|they|it|that|this|change|move|update|fix|push|extend(?:ed)?|extension|deadline|due|date|by|for|to|so|and|ok(?:ay)?|oh|yay|just|now|please|pls|can|could|you|is|was|been|there|actually|said|says|allowed|allow|then|its|accordingly|too|as|well|again|hey|ve|s|d)\b|老师|他们?|她们?|我们?|咱们?|大家|又|再|可以|能|让|允许|截止|日期|时间|了|说|给|多|交|改|帮|一下|下|吧|那|就|的|到|这个|那个|它|请|麻烦|宽限|延长|延期|延后?|晚|推迟|啊|呢|哈|都|对应", Loose),
        RkCatchUpEn = new(@"(?:mess(?:ed)?\s+up|fail(?:ed)?|bomb(?:ed)?|flunk(?:ed)?|screw(?:ed)?\s+up|did\s+(?:badly|bad|terribly|poorly)\s+(?:in|on|for))\s+(?:the\s+|my\s+)?(?<a>mid-?\s?terms?|quiz(?:zes)?(?:\s*\d)?|assignments?|tests?)\b[^?\n]{0,40}\b(?:the\s+)?(?<b>finals?)\b[^?\n]{0,20}\b(?:save|help|pull|make\s+up|fix|recover|bring)|(?:mess(?:ed)?\s+up|fail(?:ed)?|bomb(?:ed)?|flunk(?:ed)?|screw(?:ed)?\s+up|did\s+(?:badly|bad|terribly|poorly)\s+(?:in|on|for))\s+(?:the\s+|my\s+)?(?<a>mid-?\s?terms?|quiz(?:zes)?(?:\s*\d)?|assignments?|tests?)\b[^?\n]{0,30}\b(?:can|could|will)\s+i\s+(?:still\s+)?(?:save|pull|recover|make\s+up|pass|catch\s+up)\b", Loose),
        RkCatchUpZh = new(@"(?<a>期中|小测[一二三\d]?|作业|测验[一二三\d]?)(?:考试)?[^，,。？?\n]{0,4}(?:没(?:有)?(?:考|做|写)好|考砸|搞砸|砸|挂|没考|考?得?(?:很|太|好|特别)?(?:差|烂|低)|不及格)(?:了)?[，,。\s]*(?:那|这样)?(?<b>期末)(?:考试)?[^，,。？?\n]{0,6}(?:拉|补|救|追)(?:得|不|一)?(?:回来|上来|回|分|救)?", RegexOptions.CultureInvariant),
        // "write a short text to Dina asking if she can bring her charger", 「给小林发条消息，问他周六有没有空」
        RkTextIfEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|help\s+me|ok(?:ay)?|and|now)[,\s]+)*(?:write|draft|send|make|compose|text)\s+(?:me\s+)?(?:(?:an?\s+)?(?:(?:short|quick|little|brief|simple|friendly)\s+)*(?:text(?:\s+message)?|message|msg|whatsapp(?:\s+message)?|note)\s+(?:to|for)\s+)?(?<w>(?:my\s+)?[a-z][\w'’]*(?:\s+[a-z][\w'’]*)?)\s*,?\s+(?:to\s+)?(?:ask(?:ing)?\s+(?:(?:him|her|them)\s+)?(?:if|whether)\s+(?<s>she|he|they|(?!i\b|we\b|you\b)[a-z]+)\s+(?<v>can|could|will|would|is|are|has|have|wants?|needs?|does|do)\s+(?<t>[^\n?]{3,90}?)|ask(?:ing)?\s+(?:him|her|them)\s+to\s+(?<do>[^\n?]{3,90}?))[.?!\s]*$", Loose),
        RkTextIfZh = new(@"^\W*(?:(?:请|帮我|麻烦你?|替我)[，,\s]*)*(?:给|跟)(?<w>[^，,。：:\s]{1,6}?)(?:发|写|编|留)(?:一)?(?:条|个|句)?(?:消息|短信|微信|信息|话|留言)[，,\s]*(?:去)?问(?:问|一下)?(?:他们?|她们?)?(?:一下)?[，,\s]*(?<t>[^\n]{3,60}?)\W*$", RegexOptions.CultureInvariant),
        RkTextDoZh = new(@"^\W*(?:(?:请|帮我|麻烦你?|替我)[，,\s]*)*(?:写|发|编|想)(?:一)?(?:条|个|句|段)?(?:群)?(?:消息|短信|通知|公告|话|提醒|留言)?(?:给(?<g>大家|组员们?|他们?|她们?))?[，,\s]*(?:催(?:一下)?|让|叫|提醒(?:一下)?|请)(?<w>大家|各位|组员们?|同学们?|队友们?|他们?|她们?)(?:一下)?[，,\s]*(?<t>[^\n，,]{3,40}?)\W*$", RegexOptions.CultureInvariant);

    private static readonly Regex RkDayNames = new(@"\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\b(?:january|february|april|june|july|august|september|october|november|december)\b", Loose);

    /// <summary>The text for somebody else that the program made of the student's own words in this turn.</summary>
    private (string Text, int Turn)? _textMade;

    /// <summary>Nothing but "that many days more" stands in the sentence: no other thing is named.</summary>
    private static bool OnlyLonger(string message, bool english)
    {
        if (message.Length > 80 || (english ? LeanMoreEn : LeanMoreZh).Match(message) is not { Success: true } more) return false;
        var left = RkLongerGlue.Replace(message.Remove(more.Index, more.Length), " ");
        return english ? !left.Any(char.IsLetter) : left.Count(SearchTerms.IsCjk) < 2;
    }

    /// <summary>C6: a short text whose words stand in the request is handed over in those words ("asking if she can …" is "can you …" to her); null when the model is to write it.</summary>
    private string? ForOthersTold(string message, bool english)
    {
        // the words as they are to be read, handed over when the text is written (WorkNow.cs); the sentence itself only has to bring it there
        string Made(string request, string text)
        {
            _textMade = (text, _turnNo);
            return request + text;
        }

        if (message.Length > 160 || message.Contains('\n')) return null;
        if (english)
        {
            if (RkTextIfEn.Match(message) is not { Success: true } m || Regex.IsMatch(m.Groups["w"].Value, @"\b(?:dr|prof|professor|lecturer|teacher|supervisor|tutor|dean|boss|email|mail|letter|it|that|this)\b", Loose) || Regex.IsMatch(message, @"\b(?:polite|formal|malay|chinese)", Loose)) return null;
            var one = !Regex.IsMatch(m.Groups["s"].Value + m.Groups["w"].Value, @"they|group|team|class|friends|mates|everyone|all\b", Loose);
            string You(string t) => Regex.Replace(Regex.Replace(Regex.Replace(t, one ? @"\b(?:his|her)\b(?=\s+\w)" : @"\btheir\b", "your", Loose), one ? @"\b(?:he|she|him|her)\b" : @"\b(?:they|them)\b", "you", Loose), one ? @"\b(?:himself|herself)\b" : @"\bthemselves\b", one ? "yourself" : "yourselves", Loose);
            var who = m.Groups["w"].Value.Trim();
            var hi = who.StartsWith("my ", StringComparison.OrdinalIgnoreCase) ? one ? "Hi, " : "Hi everyone, " : $"Hi {char.ToUpperInvariant(who[0])}{who[1..]}, ";
            string Named(string t) => RkDayNames.Replace(t, d => char.ToUpperInvariant(d.Value[0]) + d.Value[1..].ToLowerInvariant());
            if (m.Groups["do"].Success) return Made($"tell {who}: ", $"{hi}can you please {Named(You(m.Groups["do"].Value.Trim()))}?");
            var (v, rest) = (m.Groups["v"].Value.ToLowerInvariant(), Named(You(m.Groups["t"].Value.Trim())));
            return Made($"tell {who}: ", hi + v switch { "is" or "are" => $"are you {rest}?", "has" or "have" => $"do you have {rest}?", "want" or "wants" => $"do you want {rest}?", "need" or "needs" => $"do you need {rest}?", "does" or "do" => $"do you {rest}?", _ => $"{v} you {rest}?" });
        }

        if (RkTextIfZh.Match(message) is { Success: true } asks && !Regex.IsMatch(asks.Groups["w"].Value, "老师|教授|导师|讲师|助教|主任|老板|经理"))
        {
            var words = Regex.Replace(asks.Groups["t"].Value.Trim(), "^[他她]们?", string.Empty);
            words = Regex.Replace(words, "[他她](?!们|人)", "你");
            return Made($"告诉{asks.Groups["w"].Value}：", $"{(Regex.IsMatch(asks.Groups["w"].Value, "^(?:大家|各位|他们?|她们?|组员|同学|室友|朋友|群里?)") ? string.Empty : asks.Groups["w"].Value + "，")}{(words.Contains('你') ? string.Empty : "你")}{words}{(Regex.IsMatch(words, "[吗么呢]$|不|没有|几|什么|哪|多少|谁") ? "？" : "吗？")}");
        }

        if (RkTextDoZh.Match(message) is { Success: true } does)
        {
            var words = does.Groups["t"].Value.Trim();
            var all = Regex.IsMatch(does.Groups["w"].Value, "大家|各位|组员|同学|队友|们");
            return Made($"告诉{does.Groups["w"].Value}：", $"{(all ? "大家好，" : string.Empty)}{(Regex.IsMatch(words, "^(?:记得|别|不要|请|一定|务必)") ? string.Empty : "请")}{words}。");
        }

        return null;
    }

    // ---- somebody of the course, and what a piece of work is about

    private static readonly Regex
        RkWhoEn = new(@"\b(?:Dr|Prof(?:essor)?|Mr|Mrs|Ms|Madam|Sir)\.?\s+[A-Z][\w'’-]+(?:\s+[A-Z][\w'’-]+)?", RegexOptions.CultureInvariant),
        RkWhoZh = new(@"[\u4e00-\u9fff]{1,3}?(?:老师|教授|博士|讲师|导师)", RegexOptions.CultureInvariant),
        RkPersonEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|btw|hey|then|by\s+the\s+way)[,\s]+)*(?:(?<office>(?:where(?:['’]?s|\s+is)|which\s+(?:room|floor)\s+is|what(?:['’]?s|\s+is))\s+(?<w>his|her|their|the\s+lecturer['’]?s?|my\s+lecturer['’]?s?|(?:dr|prof(?:essor)?|mr|mrs|ms|madam|sir)\.?\s+[a-z]+(?:['’]?s)?)\s+(?:office|room)(?:\s+(?:number|no\.?))?)|(?<hours>(?:when|what)(?:['’]?s|\s+are|\s+is|\s+time\s+(?:are|is))\s+(?<w>his|her|their|the\s+lecturer['’]?s?|(?:dr|prof(?:essor)?|mr|mrs|ms|madam|sir)\.?\s+[a-z]+(?:['’]?s)?)\s+(?:office|consultation)\s+hours?)|(?<like>is\s+(?<w>he|she|the\s+lecturer|my\s+lecturer|(?:dr|prof(?:essor)?|mr|mrs|ms|madam|sir)\.?\s+[a-z]+)\s+(?:(?:an?|very|really|too|kinda|that)\s+)*(?:strict|nice|kind|good|easy|harsh|mean|friendly|tough|generous|chill|fair|funny|boring|scary|helpful|approachable)(?:\s+(?:lecturer|teacher|person|marker|grader|one))?))(?:\s+(?:btw|tho(?:ugh)?|then))*\W*$", Loose),
        RkPersonZh = new(@"^\W*(?:(?:那|对了|话说|请问|顺便问一?下|你知道)[，,\s]*)*(?<w>他|她|老师|[\u4e00-\u9fff]{1,3}?(?:老师|教授|博士|讲师|导师))(?:的)?(?:人)?(?:(?<office>(?:的)?办公室(?:在|是)?(?:哪(?:里|儿|个|间|一?层)?|几(?:号|楼)|什么地方)?)|(?<hours>(?:的)?(?:答疑|办公|咨询)(?:时间)?(?:是)?(?:什么时候|几点|哪天|周几)?)|(?<like>(?:是不是)?(?:很|特别|挺|太)?(?:严不严|严格|严厉|严|凶不凶|凶|好说话|好不好说话|好相处|给分(?:高|好|松|严)?(?:不高|不好)?|怎么样|好不好|人好|点不点名|点名)))(?:吗|么|不|啊|呀|呢|吧)?\W*$", RegexOptions.CultureInvariant),
        RkOfTheOffice = new(@"\boffice\b(?!\s+hours)|办公室", Loose),
        RkOfTheHours = new(@"office\s+hours|consultation|答疑|办公时间|咨询时间", Loose);

    /// <summary>C4: where somebody's office is, when they can be asked, what they are like: the line of the plan that names them, and that the rest is written nowhere. The 3B told what was in the plan about marks instead.</summary>
    private async Task<ChatReply?> PersonAskedAsync(string message, bool english, CancellationToken ct)
    {
        if ((english ? RkPersonEn : RkPersonZh).Match(message) is not { Success: true } asked || KnowledgeStore is not { } kb) return null;
        var who = Regex.Replace(asked.Groups["w"].Value.Trim(), @"['’]s?$", string.Empty);
        if (Regex.IsMatch(who, "^(?:he|she|his|her|their|他|她)$", Loose))
            who = Enumerable.Reverse(_talkSoFar).Take(3).SelectMany(t => new[] { t.Answer, t.Said }).Select(t => (english ? RkWhoEn : RkWhoZh).Match(t)).FirstOrDefault(m => m.Success)?.Value ?? string.Empty;
        var name = Regex.Replace(Regex.Replace(who, @"^(?:dr|mr|ms|mrs|prof(?:essor)?|madam|sir|the|my)\.?\s+", string.Empty, Loose), @"老师|教授|博士|讲师|导师|\b(?:lecturer|teacher|tutor|professor|instructor)s?\b", string.Empty, Loose).Trim();   // "wheres the lecturers office" looked for "s"
        var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
        var lines = await Task.Run(() => plans.SelectMany(p => p.Pages).SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length is > 3 and < 200).Select(l => (Line: l, Hit: h)))
            .Where(l => name.Length > 0 ? l.Line.Contains(name, StringComparison.OrdinalIgnoreCase) : Regex.IsMatch(l.Line, @"lecturer|instructor|任课|授课|讲师|老师", Loose)).DistinctBy(l => l.Line).ToList(), ct).ConfigureAwait(false);
        var kind = asked.Groups["office"].Success ? RkOfTheOffice : asked.Groups["hours"].Success ? RkOfTheHours : null;
        if (kind is not null && lines.Count == 0)
            lines = await Task.Run(() => plans.SelectMany(p => p.Pages).SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length is > 3 and < 200 && kind.IsMatch(l)).Select(l => (Line: l, Hit: h))).DistinctBy(l => l.Line).ToList(), ct).ConfigureAwait(false);
        if (lines.Count == 0) return asked.Groups["like"].Success ? null : FrameReply(FrameMessages.T259(LiveAsk.Topic.Contact, FrameClock()));
        var said = kind is null ? default : lines.FirstOrDefault(l => kind.IsMatch(l.Line));
        var (line, hit) = said.Line is null ? lines[0] : said;
        var answer = said.Line is not null ? FrameMessages.T313Says(line) : FrameMessages.T313(line, asked.Groups["office"].Success ? 'o' : asked.Groups["hours"].Success ? 'h' : 'l');
        return ChatReply.Of(answer) with { ByProgram = true, Sources = SourcesOf([hit]), Retrieval = PlanTrace(1) };
    }

    /// <summary>「第11周要交的作业是做什么的」 with nothing but the plan among the materials: the plan's own lines, and that what it is about stands nowhere.</summary>
    private ChatReply? PlanItemAbout(string message, string words)
    {
        if (KnowledgeStore is not { } kb || PlanTable.KindIn(words) is not { Length: > 1 } item) return null;
        var documents = Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList();
        var plans = Plans(documents, kb);
        if (plans.Count == 0 || plans.Count != documents.Count) return null;
        var lines = plans.SelectMany(p => PlanTable.LinesOf(item, p.Pages)).DistinctBy(l => l.Text).ToList();
        if (lines.Count is 0 or > 4) return null;
        _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Week, item), plans.Select(p => p.Document.Id).ToHashSet());
        return ChatReply.Of(FrameMessages.T315([.. lines.Select(l => l.Text.Trim())])) with { ByProgram = true, Sources = SourcesOf(lines.Select(l => l.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(lines.Count) };
    }

    /// <summary>"when am I free next week, need to study for the final" without what the time is for: the final was taken for what is asked, and a model said there was no free time (4B, 12-26). Null for any other sentence.</summary>
    private string? RoomAsked(string message)
    {
        var english = !message.Any(SearchTerms.IsCjk);
        if (message.Length > 120 || (english ? RkRoomForEn : RkRoomForZh).Match(message) is not { Success: true } room || room.Groups["x"] is not { Length: > 1 } what || SaysDay(what.Value)) return null;
        var rest = message.Remove(what.Index, what.Length);
        rest = english ? Regex.Replace(rest, @"[,.\s]*(?:\b(?:i|we)\s+)?(?:\b(?:need|have|want|got|gotta|should|must)\b\s*)?(?:\b(?:to|for)\b\s*)?[\s,.?!]*$", string.Empty, Loose) + "?"
            : Regex.Replace(Regex.Replace(rest, @"^\W*我?(?:要|想|得)\s*[，,]\s*", string.Empty), @"(?:可以|能|去|来)?[\s，,。？?！!呢啊呀]*$", string.Empty);
        if (DayAsked.Net(rest, FrameClock().Date, loose: true) is { Free: true }) return rest;
        // 「什么时候有空去剪头发」, "when do I have time for the lab report": no days were said, so the next seven
        if (SaysDay(message) || message.Length > 60 || !(english ? Regex.IsMatch(rest, @"^\W*(?:(?:and|so|ok)[,\s]+)*(?:when|which\s+days?|what\s+days?)\s+(?:am\s+i|are\s+we|do\s+i|do\s+we|will\s+i|can\s+i)\b[^,]{0,30}\b(?:free|time)\W*$", Loose) : Regex.IsMatch(rest, @"^\W*(?:那|我|大概)*(?:哪(?:一)?天|什么时候)(?:我)?(?:比较)?(?:有空|有时间|得空)\W*$"))) return null;
        var from = FrameClock().Date;
        return english ? $"when am I free from {DayText(from, true)} to {DayText(from.AddDays(6), true)}?" : $"{DayText(from, false)}到{DayText(from.AddDays(6), false)}什么时候有空";
    }

    /// <summary>Answers of the program to what is said beside the calendar.</summary>
    private async Task<ChatReply?> BesideToldAsync(string message, bool english, CancellationToken ct)
    {
        if ((english ? RkRoomForEn : RkRoomForZh).Match(message) is { Success: true } room && room.Groups["x"].Value.Trim() is { Length: > 1 } what && !SaysDay(what) && !LtNotWish.IsMatch(what)) _wished = (WithoutGe(what), _turnNo);
        // "drop the Friday one", 「周五那次不要了」 with several cards waiting: the card of that day
        if (CurrentFrame is { Waiting: "none", StagedIds.Count: > 1 } many && PendingStaged(many) is { Count: > 1 } theirs && (english ? TpDropDayEn : TpDropDayZh).Match(message) is { Success: true } dropDay
            && CardOfDay(theirs, await TpDayAsync((english ? "on " : string.Empty) + dropDay.Groups["d"].Value, ct).ConfigureAwait(false), dropDay.Groups["d"].Value) is { } ofDay
            && ofDay.Proposal.Changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd) is { } dayCard) return Program(message, WaitingCard(ofDay.Id, dayCard, message), "frame-cancel");
        if ((english ? RkHasAlarmEn : RkHasAlarmZh).IsMatch(message)) return Program(message, WithSettingsButton(FrameReply(FrameMessages.T317(LeadNow())), ReminderSettingsAction), "small-talk");
        if (await PersonAskedAsync(message, english, ct).ConfigureAwait(false) is { } ofPerson)
        {
            Remember(message, ofPerson.Answer, withOwnNotes: false);
            RecordRequest(message, new Trace { Model = "program:plan" }, ofPerson.Answer, null);
            return ofPerson;
        }

        // B8: "library book returned, anything else on Monday?": the first half is done, and the second is asked behind it
        if (Clause.Split(message).Select(c => c.Trim()).Where(c => c.Length > 0).ToList() is [var over, var next] && TellsDone(over) && !AsksToTick(message) && !RkAsksFor.IsMatch(next) && (AsksByForm(next) || next.EndsWith('?') || next.EndsWith('？'))
            && DoneNamed(DoneThing(over), (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList()).Count == 1 && await TaskDoneAskedAsync(over, ct).ConfigureAwait(false) is { } ticked)
        {
            _restAsked = next;
            return Program(over, ticked, "frame-task");
        }

        if (RkEnough.IsMatch(message))
        {
            var it = await FocusAsync(2, ct).ConfigureAwait(false);
            var exams = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && TitleExam.IsMatch(a.Title)).ToList();
            var line = it is { Card: null } ? (it.Day, it.Line) : exams.Select(e => e.Title).Distinct().ToList() is [_] ? (exams[0].Day, exams[0].Line) : ((DateTime, string)?)null;
            if (line is var (day, its)) return Program(message, Listed(message, FrameMessages.T274Days((int)(day.Date - FrameClock().Date).TotalDays, its) + "\n" + FrameMessages.T310(), [its]), "own-days");
        }

        // what a meeting is about is noted nowhere: the calendar has a name, a time and a place
        if ((english ? RkAboutEn : RkAboutZh).Match(message) is { Success: true } about && !WorkNow.WantsText(message))
        {
            var words = english ? about.Groups["x"].Value : message[..about.Index];
            if (words.Trim().Length is > 1 and <= 40 && words.IndexOfAny(['，', ',', '：', ':', '、', '。']) < 0 && await TouchedAsync(words, ct).ConfigureAwait(false) is { Task: false } of && !TitleExam.IsMatch(of.Title) && !TitleClass.IsMatch(of.Title)) return Program(message, Listed(message, FrameMessages.T309(of.Line), [of.Line]), "own-days");
            if (words.IndexOfAny(['，', ',', '：', ':', '、', '。']) < 0 && PlanItemAbout(message, words) is { } ofItem)
            {
                Remember(message, ofItem.Answer, withOwnNotes: false);
                RecordRequest(message, new Trace { Model = "program:plan" }, ofItem.Answer, null);
                return ofItem;
            }
        }

        return await RemarkOnlyAsync(message, english, ct).ConfigureAwait(false);
    }

    /// <summary>The one card of that day; "Friday" said on a Friday of cards on Monday, Wednesday and the Friday behind them is that Friday (12-26).</summary>
    private static (string Id, Proposal Proposal, string Title)? CardOfDay(IReadOnlyList<(string Id, Proposal Proposal, string Title)> cards, DateTime? day, string words)
    {
        DateTime? On((string Id, Proposal Proposal, string Title) c) => DateTime.TryParse(Field(c.Proposal.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;
        if (day is { } on && cards.Where(c => On(c) == on.Date).ToList() is { Count: > 0 } there) return there is [var only] ? only : null;
        return RelativeDates.WeekdayNamed(words.Trim()) is { } name && cards.Where(c => On(c)?.DayOfWeek == name).ToList() is [var one] ? one : null;
    }

    /// <summary>「时间还没定呢，先别加了」: a reason, and then that it is not to be added yet.</summary>
    private bool NotYetWanted(string message) => message.Length <= 60 && (message.Any(SearchTerms.IsCjk) ? RkNotYetZh : RkNotYetEn).IsMatch(message) && !SaysDay(message)
        || CurrentFrame is { Waiting: "title" } && (RkEnoughSaid.IsMatch(message) || message.Length <= 14 && ApDayRemark.IsMatch(message));   // 「可以了」 to "what is it called?" is no name

    private static readonly Regex RkEnoughSaid = new(@"^\W*(?:(?:好的?|嗯|哦|行)[，,\s]*)?(?:可以了|没事了|没了|没有了|(?:那)?就这样|先这样|不用了)(?:吧|啦|了)*\W*$|^\W*(?:ok(?:ay)?[,\s]+)?(?:that['’]?s\s+(?:all|it|fine|enough)|all\s+good|i['’]?m\s+(?:done|good)|no\s+need)\W*$", Loose);

    /// <summary>「加上截止时间，后天晚上」, "add the deadline" right after a text: a part of the text, also when no model can be asked what is meant.</summary>
    private static readonly Regex RkAddsToText = new(@"^\W*(?:(?:再|帮我|给我|把|也|顺便|还要|请)[，,\s]*)*(?:加上?|补上?|写上|注明|标上)(?:一?[句个]|一下)?(?:截止|时间|日期|地点|称呼|落款|名字|开头|结尾|谢谢|感谢|表情|理由|原因)|^\W*(?:(?:and|also|please|pls|can\s+you|could\s+you|then)[,\s]+)*(?:add|include|mention|put\s+in|write\s+in)\s+(?:(?:the|a|an|my|our)\s+)?(?:deadline|due\s+date|date|time|place|location|greeting|thanks|thank\s+you|emojis?|name|reason|sign-?off)\b", Loose);

    private static readonly Regex
        RkHasAlarmEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|but|hey)[,\s]+)*(?:(?:does|do|is|are|has|have)\s+(?:(?:it|this|you|there|the\s+(?:app|program))\s+)+(?:(?:have|got|set|any)\s+)*(?:an?\s+|any\s+)?alarms?(?:\s+(?:clock|sound|function|feature))?|(?:is|are)\s+there\s+(?:an?\s+|any\s+)?alarms?(?:\s+(?:clock|function|feature))?)(?:\s+(?:in|on)\s+(?:it|this|here|the\s+app))?\W*$"
            // "will the reminder make a sound", "does it ring" (12-26)
            + @"|^\W*(?:(?:and|so|ok(?:ay)?|but|hey)[,\s]+)*(?:will|does|do|can|would)\s+(?:(?:the|my|your|these|those)\s+)?(?:reminders?|notifications?|alerts?|cards?|it|they|that)(?:\s+cards?)?\s+(?:(?:also|even|actually)\s+)?(?:(?:make|play|have|give)\s+(?:an?\s+|any\s+)?(?:sounds?|noises?)|ring|beep|buzz)(?:\s+(?:too|as\s+well|or\s+not|when\b[^?]{0,40}))?\W*$"
            + @"|^\W*(?:(?:and|so|ok(?:ay)?|but)[,\s]+)*(?:is|are)\s+there\s+(?:an?\s+|any\s+)?sounds?(?:\s+(?:with|for|on|when)\b[^?]{0,40})?\W*$", Loose),
        RkHasAlarmZh = new(@"^\W*(?:(?:那么?|请问|对了|所以)[，,\s]*)*(?:到点了?|到时候?|到时间了?|这个|程序|软件|它|你)?(?:的)?(?:提醒|通知|卡片|提醒卡片?|闹钟)?(?:的时候|的话|出来时?)?(?:也)?(?:会不会|能不能|会|能|有没有|有)(?:发出?|带|放)?(?:响铃|响|出声音?|叫|声音|铃声|声儿?)(?:吗|么|不|没有?|啊|呀|呢)?\W*$|"
            + @"^\W*(?:(?:那么?|请问|对了)[，,\s]*)*(?:这个|这里|你|你们|它|程序|软件|这软件|里面)?(?:里面?|这)?(?:有没有|有|带|能不能|可不可以|可以|能|会)(?:设|定|用|当)?(?:一?个)?(?:闹钟|闹铃)(?:的)?(?:功能)?(?:用)?(?:吗|么|不|啊|呀|呢)?\W*$", RegexOptions.CultureInvariant);

    /// <summary>What a page of the guide says on something that is asked right after it, by the words of the question; the 3B said of both pages that they do not say it, and they do (12-26).</summary>
    private static readonly (string Topic, Regex Asked, Regex Line)[] RkPageSays =
    [
        ("appearance", new(@"\b(?:pdfs?|pages?|files?|documents?|slides?|notes|materials?|textbooks?)\b|资料|课件|文件|文档|PDF|讲义|页面|书", Loose), new(@"[^。.\n]*(?:Pages\s+of\s+your\s+files|资料页面)[^。.\n]*[。.]", RegexOptions.CultureInvariant)),
        ("phone-calendar", new(@"\b(?:updates?|updated|sync(?:s|ed)?|automatic(?:ally)?|by\s+itself|on\s+its\s+own|changes?|refresh|again|later|new\s+(?:ones?|events?|entries))\b|自动|更新|同步|改(?:了|动)|再导|变|新加|以后", Loose), new(@"The\s+file\s+is\s+the\s+calendar[^.\n]*\.|文件里是导出那一刻[^。\n]*。", RegexOptions.CultureInvariant)),
        ("add-schedule", new(@"\b(?:places?|where|rooms?|venues?|locations?|links?)\b|地点|教室|地方|链接|在哪|哪里", Loose), new(@"Fill\s+in\s+\*\*Title\*\*[^.\n]*\.|填「标题」[^。\n]*。", RegexOptions.CultureInvariant)),
        ("reminders", new(@"\b(?:alarm|sounds?|ring(?:s|ing)?|noise|loud|beep)\b|闹钟|闹铃|声音|铃|响", Loose), new(@"Only\s+on\s+this\s+computer[^.\n]*\.|程序里的提醒卡没有声音。", RegexOptions.CultureInvariant)),
    ];

    private static bool AsksOfPage(string message) => AsksByForm(message) || message.TrimEnd() is { Length: > 0 } said && (said.EndsWith('?') || said.EndsWith('？') || Regex.IsMatch(said, "(?:吗|不|么|没有?|呢)$"));

    /// <summary>"does it change my pdf pages also" right behind the page on dark colours: the page's own sentence on that.</summary>
    private ChatReply? PageSays(string message, GuidedTurn? guided)
    {
        if (guided is null || message.Length > 80 || SaysWhen(message) || !AsksOfPage(message)) return null;
        if (Manual.Topic(guided.TopicId, message.Any(SearchTerms.IsCjk) ? "zh" : "en") is not { } topic) return null;
        foreach (var (id, asked, line) in RkPageSays)
            if (id == topic.Id && asked.IsMatch(message) && line.Match(topic.Body) is { Success: true } says)
            {
                _guided = guided;
                return FrameReply(FrameMessages.T316(topic.Title, says.Value.Trim().TrimStart('3', '.', ' ')));
            }

        return null;
    }

    /// <summary>「哦已经买好啦」, "oh I got it already" to a question about a thing to be bought: it is over, and the question with it.</summary>
    private static bool OverBeforeAdded(OpenFrame? open, string message) => open is { Waiting: not "none", StagedIds.Count: 0 } && message.Length <= 40 && (message.Any(SearchTerms.IsCjk) ? RkOverZh : RkOverEn).IsMatch(message);
}

public static partial class FrameMessages
{
    /// <summary>Design 64, 4.3: nothing usable came back from the model.</summary>
    public static string T305() => PromptLanguage.A("我在。想查什么、想排什么，直接说。", "I'm here. Tell me what you want to look up or plan.", "Saya ada di sini. Beritahu saya apa yang anda mahu semak atau rancang.");

    /// <summary>Design 64, 4.5: a few words in another language, twice running.</summary>
    public static string T306() => PromptLanguage.A("这次没能用中文答好。换个说法再问一次。", "I could not answer that properly in English this time. Ask again in other words.", "Saya tidak dapat menjawab dengan baik dalam bahasa Melayu kali ini. Tanya sekali lagi dengan cara lain.");

    /// <summary>Design 64, C4: what an entry is about is not noted.</summary>
    public static string T309(string line) => PromptLanguage.A($"日历里只记了名字、时间和地点，没有记讲什么：{line}。", $"The calendar only notes the name, the time and the place, not what it is about: {line}.", $"Kalendar hanya mencatat nama, masa dan tempat, bukan isinya: {line}.");

    /// <summary>Whether the days left are enough is not for the program to say.</summary>
    public static string T310() => PromptLanguage.A("够不够要看你复习到哪了，我说不准。想排复习计划，就说「给我排个复习计划」。", "Whether that is enough depends on how far you are, so I can't say. For a plan, say \"make me a study plan\".", "Sama ada masa itu cukup bergantung pada sejauh mana anda sudah mengulang kaji, jadi saya tidak pasti. Untuk mendapatkan pelan belajar, taip \"make me a study plan\".");

    /// <summary>Design 64, B11: no alarm.</summary>
    public static string T311() => PromptLanguage.A("我没有闹钟，叫不醒你：到时候只在这台电脑上出一张提醒卡，没有声音，程序要开着。要起床，请另外设手机闹钟。", "I have no alarm and can't wake you: when it is time, a reminder card shows on this computer, without a sound and only while the program is open. To get up, set the alarm on your phone as well.", "Saya tidak mempunyai penggera dan tidak boleh mengejutkan anda daripada tidur: apabila tiba masanya, kad peringatan muncul pada komputer ini sahaja, tanpa bunyi dan hanya semasa aplikasi ini terbuka. Untuk bangun, tetapkan juga penggera pada telefon anda.");

    /// <summary>Design 64, C4: the plan has the line that was asked for.</summary>
    public static string T313Says(string line) => PromptLanguage.A($"资料里写着：「{line}」。", $"The material says: \"{line}\".", $"Bahan menyatakan: \"{line}\".");

    /// <summary>Design 64, C4: the plan names the person, and what was asked stands nowhere.</summary>
    /// <param name="of">'o' the office, 'h' the hours for questions, 'l' what the person is like.</param>
    public static string T313(string line, char of) => PromptLanguage.A(
        $"资料里写到这位老师的是：「{line}」。{(of switch { 'o' => "办公室在哪没有写，要直接问老师，或者看学校的网页。", 'h' => "答疑时间没有写，要直接问老师，或者看学校的网页。", _ => "老师严不严、好不好说话，资料里没有，我不猜；可以问上过这门课的同学。" })}",
        $"The material says this about the lecturer: \"{line}\". {(of switch { 'o' => "Where the office is, is not written there; ask the lecturer or look at the school's web pages.", 'h' => "The office hours are not written there; ask the lecturer or look at the school's web pages.", _ => "What the lecturer is like is not written there, and I will not guess; students who took the course would know." })}",
        $"Tentang pensyarah ini, bahan menyatakan: \"{line}\". {(of switch { 'o' => "Lokasi pejabatnya tidak ditulis di situ; tanya pensyarah itu atau lihat laman web universiti.", 'h' => "Waktu perundingan tidak ditulis di situ; tanya pensyarah itu atau lihat laman web universiti.", _ => "Sikap pensyarah itu tidak ditulis di situ, dan saya tidak akan meneka; tanya pelajar yang pernah mengambil kursus itu." })}");

    /// <summary>One sentence of a guide page, for a question right behind it.</summary>
    public static string T316(string title, string line) => PromptLanguage.A($"使用说明《{title}》里写着：{line}", $"The guide topic \"{title}\" says: {line}", $"Topik panduan \"{title}\" menyatakan: {line}");

    /// <summary>Whether there is an alarm.</summary>
    public static string T317(int minutes) => PromptLanguage.A(
        $"没有闹钟。日历里有时间的安排，开始前 {minutes} 分钟会在这台电脑上出一张提醒卡，没有声音，程序要开着。",
        $"There is no alarm. For an entry with a time, a reminder card shows on this computer {minutes} minutes before it starts, without a sound and only while the program is open.",
        $"Tiada penggera. Bagi entri yang mempunyai masa, kad peringatan muncul pada komputer ini {minutes} minit sebelum entri itu bermula, tanpa bunyi dan hanya semasa aplikasi ini terbuka.");

    /// <summary>Under the shares of the part that went badly and of the final.</summary>
    public static string T314() => PromptLanguage.A("期末这部分的分还没定，还能争取。能不能拉回来，要看你平时的分和期末考得怎么样，我不猜。", "The marks of the final are still open. Whether they make up for it depends on your other marks and on how the final goes, so I will not guess.", "Markah peperiksaan akhir belum ditentukan. Sama ada markah itu cukup bergantung pada markah anda yang lain dan prestasi anda nanti, jadi saya tidak akan meneka.");

    /// <summary>What a piece of work is about, where only the plan is among the materials.</summary>
    public static string T315(IReadOnlyList<string> lines) => PromptLanguage.A(
        $"资料里只写了：{string.Join("、", lines.Select(l => $"「{l}」"))}。具体做什么没有写，要看老师发的要求。",
        $"The material only says: {string.Join("; ", lines.Select(l => $"\"{l}\""))}. What it is about is not written there; look at the instructions from your lecturer.",
        $"Bahan hanya menyatakan: {string.Join("; ", lines.Select(l => $"\"{l}\""))}. Kandungannya tidak ditulis di situ; lihat arahan pensyarah anda.");

    /// <summary>Design 64, 4.4: "yes" to an offer that came with a few friendly words.</summary>
    public static string T312() => PromptLanguage.A("好。直接说要做什么就行，比如「周六下午三点复习两小时」。", "OK. Just say what you want, for example \"revise on Saturday at 3pm for two hours\".", "Baik. Beritahu saya apa yang anda mahu buat, contohnya \"ulang kaji hari Sabtu pukul 3 petang selama dua jam\".");
}
