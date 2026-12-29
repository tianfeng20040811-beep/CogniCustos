using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 64, B16 and D6b: what is asked of a course plan by leaning on the question before it: 「那剩下的都是啥」, "and both quizzes together", 「再晚呢」, "which week was that".</summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        PmRestEn = new(PoLeadEn + @"(?:what(?:['’]?s|\s+is|\s+are|\s+about)?|how\s+about)\s+(?:(?:in\s+)?the\s+rest|the\s+(?:other|remaining)\s+(?:parts?|marks?|ones?|\d{1,2}\s*(?:%|percent))|the\s+others)(?:\s+(?:made\s+(?:up\s+)?of|made\s+up\s+from|for|of\s+(?:it|the\s+(?:marks?|grade))))?\W*$", Loose),
        PmRestZh = new(PoLeadZh + @"(?:剩下的?|其余的?|其他的?|其它的?|余下的?|另外的?)(?:[\d一二三四五六七八九十百]+\s*(?:%|％|分))?(?:部分|分数?|成绩)?(?:都|又|各)?(?:是|有|占|由)?(?:什么|啥|哪些|哪几项|怎么分|怎么算|多少)?(?:组成)?(?:呢|啊|呀)?\W*$", Loose),
        PmBothEn = new(PoLeadEn + @"(?:(?:what|how)\s+about\s+)?(?:both|all|the\s+(?:two|three)|two|three)\s+(?:of\s+)?(?:the\s+|my\s+)?(?<t>quizzes|assignments|labs|lab\s+reports|tests|reports|projects|presentations|exams)(?:\s+(?:together|combined|in\s+total|altogether|added\s+up))?\W*$", Loose),
        PmBothZh = new(PoLeadZh + @"(?:(?:两|三|四|几|所有的?|全部的?)[次个份篇场]?)(?<t>小测|测验|作业|实验报告|实验|报告|项目|考试)(?:加起来|一共|总共|合起来|合计|加一起)?(?:呢|是多少|占多少|多少)?\W*$", Loose),
        PmLaterEn = new(PoLeadEn + @"(?:(?:what|how)\s+(?:about|if)\s+)?(?:(?:it['’]?s|i['’]?m|it\s+is|i\s+am)\s+)?(?:(?:even\s+)?(?:later|longer|more)(?:\s+than\s+(?:that|(?:\d|three|two|four|five)\s*(?:days?)?))?|after\s+(?:that|(?:\d|three|two|four|five)\s*days?))\W*$", Loose),
        PmLaterZh = new(PoLeadZh + @"(?:(?:要是|如果|万一)?(?:再晚(?:一?点|几天|一?些)?|更晚|再久|再迟|超过(?:了)?(?:[\d一二三四五]\s*天)?(?:以后|之后)?|(?:[\d一二三四五]\s*天)?(?:以后|之后))(?:的话|交)?(?:呢|会怎样|怎么办|怎么算)?)\W*$", Loose),
        PmWeekEn = new(PoLeadEn + @"(?:(?:which|what)\s+week\s+(?:was|is|were|are|has|had|covers?|did\s+(?:we|they)\s+(?:do|cover|have|learn))\s*(?:that|this|it|the\s+(?:topic|one))?(?:\s+(?:in|on|again|covered|taught))*|when\s+(?:do|did|will)\s+we\s+(?:learn|cover|do|have)\s+(?:that|this|it))\W*$", Loose),
        PmWeekZh = new(PoLeadZh + @"(?:(?:是|在)?(?:第几周|哪一?周|哪一?节课|第几[讲节章])(?:会)?(?:讲|学|上|教|有)(?:的)?(?:是)?(?:到)?(?:这个|那个|它|这|这块|这部分)?(?:的)?|(?:这个|那个|它|这|这块|这部分)(?:是|在)?(?:第几周|哪一?周|第几[讲节章])(?:讲|学|上|教|有)?(?:的|到)?)(?:呢|啊|呀|来着)?\W*$", Loose),
        PmClaimEn = new(PoLeadEn + @"if\s+i\s+(?:mess(?:ed)?\s+up|fail(?:ed)?|skip(?:ped)?|miss(?:ed)?|bomb(?:ed)?|flunk(?:ed)?|screw(?:ed)?\s+up|do\s+(?:badly|bad)\s+(?:in|on))\s+(?:the\s+|my\s+)?(?<t>[^,?\n]{3,30}?),?\s+(?:it['’]?s|its|it\s+is|that['’]?s|thats|that\s+is|i\s+(?:only\s+)?lose)\s+(?:only\s+|just\s+)?(?<n>\d{1,3})\s*(?:%|percent)\W*(?:right|yeah|yes|ok)?\W*$", Loose),
        PmLateEn = new(PoLeadEn + @"(?:can|could|may)\s+(?:i|we)\s+(?:hand\s+(?:it|that|this)\s+in|submit(?:\s+(?:it|that|this))?|turn\s+(?:it|that)\s+in|give\s+(?:it|that)\s+in)\s+(?:a\s+(?:bit|little)\s+)?(?:late|later)\W*$", Loose),
        PmLateZh = new(PoLeadZh + @"(?:那)?(?:能|可以|可不可以|能不能|允许|让不让)(?:再)?(?:晚|迟|拖)(?:一?点|几天|一?些|一?两天)?(?:再)?交(?:吗|么|不|啊|呢)?\W*$", Loose),
        PmTopicEn = new(@"^\W*(?:(?:so|and|hey|hi|ok(?:ay)?|pls|please|can\s+you|could\s+you|um|btw)\W+)*(?:what(?:['’]?s|\s+is|\s+are|\s+does)|explain|tell\s+me\s+(?:about|what)|how\s+(?:does|do|is|are))\s+(?:an?\s+|the\s+)?(?<t>[^?,.\n]{2,40}?)(?:\s+(?:mean|work|again|in\s+(?:simple|plain|short|easy)\s+\w+|for\s+dummies))*\W*$", Loose),
        PmTopicZh = new(@"^\W*(?:(?:那|请问|帮我|给我|麻烦|讲讲|讲一下|解释一?下|说说|什么是|啥是|啥叫|什么叫)[，,\s]*)*(?<t>[^，,。？?\n]{2,16}?)(?:(?:到底|究竟|具体|大概)?(?:是|指)(?:什么|啥|怎么回事)(?:意思|东西|啊|呀)?|(?:是)?(?:啥|什么)意思|怎么(?:理解|用|算)|有什么用|的(?:概念|定义))?(?:[，,][^？?\n]{0,14})?\W*$", Loose);

    /// <summary>The question in full words, or as it was. Only right behind an answer from a plan, or (which week) behind a question about a topic.</summary>
    private string PlanMoreSaid(string message, bool english)
    {
        if (message.Length > 90 || _talkSoFar.Count == 0 || _turnNo - _talkSoFar[^1].Turn > 1 || CurrentFrame is { Waiting: not "none" }) return message;
        var ofPlan = _planTalk is var (turn, before, _) && _turnNo - turn <= 1 ? before : null;
        if (english && PmClaimEn.Match(message) is { Success: true } claim) return $"is {claim.Groups["t"].Value.Trim()} worth {claim.Groups["n"].Value}%?";
        if (ofPlan is not null)
        {
            if (ofPlan.What is PlanTable.Want.Share or PlanTable.Want.All or PlanTable.Want.Together)
            {
                if ((english ? PmRestEn : PmRestZh).IsMatch(message)) return english ? "how is the course graded?" : "成绩是怎么组成的";
                if ((english ? PmBothEn : PmBothZh).Match(message) is { Success: true } both) return english ? $"how much are the {both.Groups["t"].Value.ToLowerInvariant()} worth in total?" : $"{both.Groups["t"].Value}一共占多少";
            }

            if ((english ? PmLateEn : PmLateZh).IsMatch(message)) return english ? $"what is the penalty for handing in the {(ofPlan.Thing.Length > 1 ? ofPlan.Thing : "work")} late?" : $"{(ofPlan.Thing.Length > 1 ? ofPlan.Thing : "作业")}晚交怎么扣分";
        }

        // "what is a join in sql", …, "which week was that": the thing asked about before
        if ((english ? PmWeekEn : PmWeekZh).IsMatch(message) && (ofPlan is null || _talkSoFar[^1].Turn > (_planTalk?.Turn ?? 0)))
            for (var i = _talkSoFar.Count - 1; i >= 0 && i >= _talkSoFar.Count - 3; i--)
                if ((english ? PmTopicEn : PmTopicZh).Match(_talkSoFar[i].Said) is { Success: true } topic && topic.Groups["t"].Value.Trim() is { Length: > 1 } about && !SaysWhen(about) && !LeanPointEn.IsMatch(about) && !LeanPointZh.IsMatch(about) && !Regex.IsMatch(about, "例子|再说|简单|\\b(?:example|simple|again|more)\\b", Loose))
                    return english ? $"which week covers {about}?" : $"第几周讲{about}";
        return message;
    }

    private static readonly Regex PmLateTold = new(@"晚交|迟交|\bdays?\s+late\b|\blate\s+(?:costs|work|submi)|\blewat\b", Loose);

    /// <summary>「再晚呢」 after "three days late costs 30%" of a rule that ends at three days: the rule once more, and that it says nothing of what comes after.</summary>
    private ChatReply? BeyondLate(string message, bool english)
    {
        if (!(english ? PmLaterEn : PmLaterZh).IsMatch(message) || _talkSoFar.Count == 0 || _turnNo - _talkSoFar[^1].Turn > 1 || !PmLateTold.IsMatch(_talkSoFar[^1].Answer) || KnowledgeStore is not { } kb) return null;
        var told = _talkSoFar[^1].Answer;
        var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
        if (PlanTable.LateRules(plans.SelectMany(p => p.Pages).ToList()).Where(r => told.Contains(r.Text.TrimEnd('.', '。', ' '), StringComparison.Ordinal)).ToList() is not [var rule, ..]) return null;
        var most = Regex.Match(rule.Text, @"(?:最多|不超过|至多|up\s+to|at\s+most|max(?:imum)?\.?(?:\s+of)?|within)\s*(?<n>\d{1,2}|[一二两三四五六七八九十]|one|two|three|four|five|six|seven|ten)\s*(?:天|日|days?)", Loose);
        return ChatReply.Of(FrameMessages.T308(rule.Text.TrimEnd('.', '。', ' '), most.Success ? most.Groups["n"].Value : null)) with { ByProgram = true, Sources = SourcesOf([rule.Hit]), Retrieval = PlanTrace(1) };
    }
}

public static partial class FrameMessages
{
    /// <summary>Design 64, B16: later than the days a rule on late work names.</summary>
    public static string T308(string rule, string? most) => PromptLanguage.A(
        $"资料里写的是「{rule}」。{(most is null ? "再往后" : $"只写到 {most} 天，再往后")}怎么算没有写，要问老师。",
        $"The material says: \"{rule}\". {(most is null ? "What" : $"It goes up to {most} days; what")} happens after that is not written there, so ask your lecturer.",
        $"Bahan menyatakan: \"{rule}\". Apa yang berlaku selepas itu tidak ditulis di situ; tanya pensyarah anda.");
}
