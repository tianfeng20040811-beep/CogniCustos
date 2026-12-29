using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 50, A, and design 47, 3-8: a sentence that goes on about what the guide just said, or about the picture sent before.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>3-8, R1: the turn just before was answered from the user guide: what was asked, and the topic it was answered from.</summary>
    private sealed record GuidedTurn(string Question, string TopicId);

    /// <summary>Kept for the one next sentence; anything else the student does, a new picture or a new conversation drops it.</summary>
    private GuidedTurn? _guided;

    /// <summary>
    /// 3-8, R4: a topic counts as brought up by the sentence when its words score this much there. Below it stands a shared word or two:
    /// "手机上也能用吗" is 2.3 from 《到点提醒》, "那门户呢" 4.1 and "what about the portal" 4.0 from the portal's topic (12-23).
    /// </summary>
    private const double BroughtUp = 3;

    /// <summary>
    /// The one question of design 50, A: <paramref name="before"/> is the topic's title or the picture's text, <paramref name="text"/> more
    /// text a word is looked for in (A5). False when no model can be asked, it is too slow (A6) or it fails.
    /// </summary>
    public async Task<bool> FollowsAsync(FollowKind kind, string before, string text, string sentence, CancellationToken ct = default) =>
        await FollowsOrNullAsync(kind, before, text, sentence, ct).ConfigureAwait(false) == true;

    /// <summary>The same, null when the model gave no answer in time.</summary>
    private async Task<bool?> FollowsOrNullAsync(FollowKind kind, string before, string text, string sentence, CancellationToken ct)
    {
        if (FollowUp.AsksOtherWord(sentence, before + "\n" + text)) return false;
        var raw = await SmallAsync(kind == FollowKind.Guide ? "about the guide answer" : "about the picture", FollowUp.System(kind),
            FollowUp.User(kind, before, sentence), FollowUp.Output, ct, FollowUp.Limit).ConfigureAwait(false);
        return raw is null ? null : FollowUp.IsYes(raw);
    }

    /// <summary>
    /// "那删除呢", "怎么改", "and how do I delete it": nothing is named, so it can only be about the thing before it. Counts when no model answers:
    /// on the 3B still loading, "那删除呢" after 《添加、修改、删除日程》 was answered from 《读指定的网页》 (12-23).
    /// </summary>
    private static bool NoWordOfItsOwn(string message) => IsFollowUp(message)
        && !Glue.Replace(AnyTopic.Replace(message, " "), " ").Any(char.IsLetterOrDigit);

    private static readonly System.Text.RegularExpressions.Regex Glue = new(@"[那呢吗么嘛啊呀吧的了它又再还有要会能是\s]|\b(?:and|so|then|how|what|about|do|does|can|could|i|it|its|them|they|one|the|to|is|if|now|you|should)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>What one turn found out about the sentence before it.</summary>
    /// <param name="Guide">The sentence goes on about the guide's answer: the route that answers it.</param>
    /// <param name="Picture">It asks about the picture sent before.</param>
    /// <param name="Said">For the request record: "guide:no,picture:yes"; null when nothing was asked.</param>
    private sealed record FollowResult(RouteDecision? Guide, bool Picture, string? Said)
    {
        public static readonly FollowResult Nothing = new(null, false, null);
    }

    private static ChatReply WithFollow(ChatReply reply, FollowResult follow) =>
        follow.Said is { } said && reply.Route is { } route ? reply with { Route = route with { FollowUp = said } } : reply;

    /// <summary>A2: just after an answer from the guide, is this sentence still about the program?</summary>
    private static readonly System.Text.RegularExpressions.Regex WhatMailSays = new(@"\bwhat\b[^?]{0,24}\b(?:e-?mails?|mails?)\b[^?]{0,12}\b(?:say|said|about|from)\b|\bwhat['’]?s\s+in\s+(?:the|my|that)\s+(?:last\s+|latest\s+|newest\s+)?(?:e-?mail|mail)\b|(?:邮件|信)(?:里|上)?(?:面)?(?:都)?(?:说|讲|写)了?(?:些)?(?:什么|啥)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<FollowResult> FollowsGuideAsync(GuidedTurn last, string message, CancellationToken ct)
    {
        if (message.Trim().Length > GuidePick.MaxChars || SplitAttached(message) is not null || !CanAskSmall && !NoWordOfItsOwn(message)) return FollowResult.Nothing;
        if (OnlyNamesEntry(message)) return FollowResult.Nothing;   // "and the dentist", after the page on the language
        if (WhatMailSays.IsMatch(message)) return FollowResult.Nothing;   // "so what did the last mail say", after the page on reading mail: of the mail, and not of the page
        var chinese = message.Any(c => c is >= '\u4e00' and <= '\u9fff');
        if (Manual.Topic(last.TopicId, chinese ? "zh" : "en") is not { } topic) return FollowResult.Nothing;
        var text = string.Join("\n", [.. topic.Asks, topic.Body]);
        // "and is anything on saturday or can i be a vegetable": a day of the calendar is asked about, and no page of the guide (12-28)
        if (NwReader && SaysDay(message) && !NamesTheApp.IsMatch(message)) return FollowResult.Nothing;
        var said = CanAskSmall ? await FollowsOrNullAsync(FollowKind.Guide, topic.Title, text, message, ct).ConfigureAwait(false) : null;
        return said ?? NoWordOfItsOwn(message)
            ? new FollowResult(NextTopic(last, topic, message), false, "guide:yes")
            : new FollowResult(null, false, "guide:no");
    }

    /// <summary>
    /// A3: a picture was sent in this conversation and the words did not point to it. Only from 3B up: on the 1.5B every sentence was a yes
    /// (12-16). A4: asked after the guide, which is always the nearer of the two (it is kept for one turn).
    /// </summary>
    private async Task<FollowResult> FollowsPictureAsync(string message, FollowResult soFar, CancellationToken ct)
    {
        if (!_onPicture && !(soFar.Said == "guide:no" && _turnNo - _imageTurn <= 2) && (IsFollowUp(message) || _lastNamed is var (_, spoken) && _turnNo - spoken <= 3)) return soFar;   // 12-29: "it" is what was spoken of since, and no longer the picture
        if (_lastImage is not { Ok: true } image || !CanPickGuide || message.Trim().Length > GuidePick.MaxChars || SplitAttached(message) is not null) return soFar;
        var yes = await FollowsAsync(FollowKind.Picture, image.Text, string.Empty, message, ct).ConfigureAwait(false);
        return new FollowResult(null, yes, (soFar.Said is { } said ? said + "," : string.Empty) + (yes ? "picture:yes" : "picture:no"));
    }

    /// <summary>
    /// 3-8, R4: a topic this sentence brings up goes first, the nearest to both the last question and it; when it brings up none, the answer
    /// stays with the topic the last one came from. Words any topic could be asked about ("那怎么删掉", "多久一次", "can I undo it") bring up none:
    /// they are about the thing just explained. Another topic has to be nearer than the last one by <see cref="NearerBy"/> (review 12-23).
    /// </summary>
    private RouteDecision NextTopic(GuidedTurn last, GuideTopic topic, string message)
    {
        var before = Manual.NearestTopics(last.Question, int.MaxValue).ToDictionary(n => n.Topic.Id, n => n.Score, StringComparer.Ordinal);
        var named = Manual.NearestTopics(AnyTopic.Replace(message, "，"), int.MaxValue);
        var own = named.FirstOrDefault(n => n.Topic.Id == last.TopicId)?.Score ?? 0;
        var next = named.Where(n => n.Score >= BroughtUp && n.Topic.Id != OverviewTopic && n.Topic.Id != last.TopicId && n.Score >= own + NearerBy)
            .OrderByDescending(n => n.Score + before.GetValueOrDefault(n.Topic.Id)).FirstOrDefault()?.Topic;
        return new RouteDecision(RequestRoute.HowTo, FollowGuideBasis, false, true, true)
        {
            Guide = [new GuideHit((next ?? topic).Id, topic.Language, (next ?? topic).Title, (next ?? topic).Body, 1, topic.Asks.Count)],
            ClassifierModel = OnDevice.Reasoning(Models)?.Id,
            AskedBefore = last.Question,
            SameTopic = next is null && own < BroughtUp,
        };
    }

    /// <summary>By how much another topic has to be nearer to the sentence than the last one.</summary>
    private const double NearerBy = 2;

    /// <summary>What can be asked about any topic: doing, undoing, failing, how often, what comes next. Taken out before the topics are compared.</summary>
    private static readonly System.Text.RegularExpressions.Regex AnyTopic = new(
        @"为什么|然后|下一步|找不到|没反应|不行|不了|点了|怎么样|怎么|能不能|可不可以|可以|行吗|多久|一次|最多|几[个张次条]|要是|如果|错了?|要?联网|好的|昨天|那个|这个|按钮|删除?掉?了?|移除|去掉|取消|撤销|恢复|还原|修改|改|看"
        + @"|\b(?:deletes?|removes?|undo|changes?|edit|cancel|times?|fails?|works?|next|button|internet|online|often|free|charge)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private const string FollowGuideBasis = "follow-guide";

    /// <summary>
    /// 3-8, R1: what is kept after an answer from the guide. On the same topic the first question stays, with the new one after it, so "怎么新增
    /// 日程", "那删除呢", "能改吗" are read together; on another topic this sentence starts anew.
    /// </summary>
    private void KeepGuided(string message, RouteDecision decision, Trace trace, GuidedTurn? before)
    {
        if (trace.Failed || trace.Guide.Count == 0) return;
        var id = trace.Guide[0].Id;
        var question = decision.AskedBefore is { } asked && before?.TopicId == id ? asked + "\n" + message.Trim() : message.Trim();
        _guided = new GuidedTurn(question.Length > GuidePick.MaxChars ? question[^GuidePick.MaxChars..] : question, id);
    }

    /// <summary>
    /// A sentence that leans on the one before it and names no day or hour ("那删除呢", "and how do I delete it"): just after an answer from the
    /// guide it is asked about before the intent frame, which reads 删除 as a cancellation. One that asks for a change goes to the frame first (R3).
    /// </summary>
    private bool LeansOnGuide(string message) => IsFollowUp(message) && !SaysWhen(message) && !AsksToDo(message);

    /// <summary>R3: something to do. "can I remove a document" and "能删掉吗" ask whether it can be done; "can you remove it" and "能帮我删掉吗" ask for it.</summary>
    private static bool AsksToDo(string message) => IsChangeRequest(message) && !CanI.IsMatch(message);

    private static readonly System.Text.RegularExpressions.Regex CanI = new(@"^\s*(?:(?:and|so|but|ok|okay)\b[\s,]*)?(?:can|could|may)\s+I\b|^\s*(?:那|那么|请问|它|这个|那个|这些|那些|\s)*(?!.*(?:(?:帮|替|给)我|把))(?:(?:能不能|可不可以)(?!你)[^，,。]{1,5}|(?:可以|能)(?!你)[^，,。]{1,5}(?:[吗么嘛]|(?=[？?])))\s*[？?]?\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// A8: the day and the name in "怎么把明天的小组会改到周五" are the student's own, so the words may find no topic. What is asked is how to change an
    /// entry or a task by hand, and each has its own topic. "怎么添加参考文献", "怎么取消选课" and a question about reminders are none of that.
    /// </summary>
    private RouteDecision HowToChange(string message, RouteDecision read)
    {
        if (read.Route == RequestRoute.HowTo || !ChangeVerb.IsMatch(message) || OtherSubject.IsMatch(message)
            || !(SaysWhen(message) || NamesEvent(message) || TaskWord.IsMatch(message) || DueWords.IsMatch(message) || CalendarSaid.IsMatch(message))) return read;
        var language = message.Any(c => c is >= '\u4e00' and <= '\u9fff') ? "zh" : "en";
        return Manual.Topic(TaskWord.IsMatch(message) || DueWords.IsMatch(message) ? "tasks" : "add-schedule", language) is { } topic
            ? new RouteDecision(RequestRoute.HowTo, "frame-ask", false, true, true)
            {
                Guide = [new GuideHit(topic.Id, topic.Language, topic.Title, topic.Body, 1, topic.Asks.Count)], ClassifierModel = read.ClassifierModel, FrameAct = "ask",
            }
            : read;
    }

    private static readonly System.Text.RegularExpressions.Regex OtherSubject = new(@"选课|退课|课程表|课件|提醒|文献|引用|\bremind|\breference|\bcitation|\b(?:enrol|register|drop)\w*\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex CalendarSaid = new(@"日程|日历|安排|\b(?:calendar|events?|entry|entries|appointments?)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex DueWords = new(@"截止|期限|作业|\b(?:deadlines?|due|assignments?|homework)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>3-8, R5: the topic was gone back to and has nothing on what is asked.</summary>
    public static string NotInTopic(string title) =>
        PromptLanguage.A($"《{title}》里没有写这一点。", $"\"{title}\" does not cover this.", $"\"{title}\" tidak menyebut perkara ini.");
}
