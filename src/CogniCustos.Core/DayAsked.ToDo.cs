using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// F21 (real window, 12-24): "What should I do today?" was looked up in the lectures and answered "today you should implement both the stack and the queue",
/// with two entries in the calendar that day. The whole sentence asks what there is to do on a day, or next: the plans are told, as for 「我今天要做什么」.
/// "What should I do first in a binary search" has more in it, and is about the search.
/// </summary>
public sealed partial record DayAsked
{
    /// <summary>What the student should do on a day, or now; null when the sentence says anything else as well. With no day said, today.</summary>
    public static DayAsked? WhatToDo(string? message, DateTime today)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is 0 or > 60 || said.Contains('\n') || AboutYou.IsMatch(said) || Says.IsMatch(said) || !AsksToDo.IsMatch(said)) return null;
        (said, var between) = Plain(Shorten(AskFirst.Replace(said, string.Empty)), today);
        if (said.EndsWith(NoEnd, StringComparison.Ordinal)) return null;
        var days = DaysOf(said, today, between);
        var assumed = days.Count == 0;
        if (assumed && !PartOfDay.IsMatch(said) && !Shortly.IsMatch(said) && !NextUp.IsMatch(said)) return null;   // 「我该做什么」: about what was spoken of
        if (assumed) days = [today];
        if (days.Count > MostListed) return null;
        var left = IntentFrame.WithoutDatesAndTimes(Around.Replace(AsksToDo.Replace(said, " "), " "));
        foreach (var cut in new[] { Spans, Week, PartOfDay, Shortly, NextDay, NextUp, Glue }) left = cut.Replace(left, " ");
        return Regex.Replace(left, @"[\s\p{P}\p{S}]", string.Empty).Length > 0 ? null : new DayAsked(days, PartIn(said, days), false, string.Empty) { Assumed = assumed, FromNet = assumed };
    }

    private static readonly Regex AsksToDo = Words(
        @"(?:应该|应当|该|得|需要|需|要|可以|能|先|接下来|下一步|然后)(?:去|来)?(?:先|最先|首先|优先|开始)?(?:做|干|忙活?|弄|搞|处理|完成)(?:点儿?|些|一?下)?(?:什么|啥|哪[些件个样]|哪几[件个])(?:的?(?:事(?:情|儿)?|任务|活儿?))?|(?:什么|啥|哪[些件个])(?:事(?:情|儿)?|任务)?(?:是)?(?:应该|该|得|需要|要)?先?(?:做|干|弄|处理)(?:的)?(?=[呢啊呀吧\s]*[?？。]?\s*$)|下一步(?:是|该)?(?:什么|啥)"
        + @"|\bwhat\s+(?:else\s+)?(?:(?:should|shall|must|do|can|could|would)\s+(?:i|we)|(?:i|we)\s+(?:should|must|can|could)|(?:i|we)(?=\s+(?:need|have|ought|got)\s+to\b))\s+(?:(?:need|have|want|ought|got)\s+to\s+|be\s+)?(?:do(?:ing)?|work(?:ing)?\s+on|focus(?:ing)?\s+on|get\s+done|finish|start(?:\s+(?:with|on))?|tackle|begin\s+with|take\s+care\s+of|prioriti[sz]e|concentrate\s+on)\b(?:\s+with\s+my\s+(?:day|time|week|morning|afternoon|evening))?"
        + @"|\bwhat(?:['’]?s|\s+is)\s+(?:(?:up\s+)?next(?:\s+(?:up|for\s+me|on\s+my\s+(?:list|plate)))?|(?:there\s+)?(?:for\s+me\s+)?to\s+(?:do|be\s+done)|my\s+(?:next\s+(?:task|thing|step)|to-?do(?:\s+list)?|priorit(?:y|ies))|on\s+my\s+(?:plate|to-?do(?:\s+list)?))|\bwhat\s+(?:next|now)\b|\bwhat\s+are\s+my\s+(?:tasks|priorities|to-?dos)\b"
        + @"|\b(?:is\s+there\s+)?(?:anything|something)\s+(?:else\s+)?(?:(?:that\s+)?(?:i|we)\s+(?:(?:should|must)|(?:need|have|ought)\s+to)|to)\s+(?:do|work\s+on|finish|get\s+done|take\s+care\s+of|tackle|handle)\b"),
        NextUp = Words(@"接下来|下一步|然后|现在|先|\b(?:next|first|now|right\s+now|up)\b");
}
