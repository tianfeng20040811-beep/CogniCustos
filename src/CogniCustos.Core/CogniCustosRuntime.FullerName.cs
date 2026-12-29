using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, read from what the real models answered in the harder conversations: the day and the hour were right, but 「约了学姐吃饭」 stood in the calendar as 学姐吃饭, 「我室友周五下午三点要去看牙」 as the
/// student's own 看牙, and "mum lands on Saturday, picking her up from the airport at 10am" as "mum lands" at ten. The name is the one the sentence gives it.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    // somebody else is the one who goes; 「室友让我…」, "my friend asked me to" are the student's own
    private static readonly Regex OtherPersonZh = new(@"^\s*(?:听说|对了|那个)?\s*(?:我们?|咱们?)?的?(?<who>室友|舍友|同学|朋友|妈妈?|老妈|爸爸?|老爸|父母|爸妈|爷爷|奶奶|外公|外婆|姥姥|姥爷|妹妹?|弟弟?|哥哥?|姐姐?|女朋友|男朋友|对象|表[哥姐弟妹]|堂[哥姐弟妹]|学姐|学长|学弟|学妹)们?(?![的和跟与])(?![^，,。]*(?:说|讲|让|叫|约|邀|请我|问|通知|告诉|要我|要求|催|找我|陪我|帮我|给我|来我|见我|和我|跟我))", Loose),
        OtherPersonEn = new(@"^\s*(?:(?:oh|so|and|btw|fyi)[,\s]+)*(?:(?:my|our)\s+)?(?<who>room-?\s?mate|flatmate|housemate|friend|mum|mom|mother|dad|father|parents|brother|sister|cousin|girlfriend|boyfriend|grandma|grandpa|grandmother|grandfather|uncle|aunt)\b(?!['’]s\b(?!\s+(?:going|coming|flying|seeing|having|taking|getting|got)\b))(?!\s+and\s+I\b)(?![^,.;]*\b(?:asked|asks|told|tells|said|says|invited|wants?\s+(?:me|us)|with\s+(?:me|us))\b)", Loose),
        AskedByZh = new(@"^(?:我们?|咱们?)?的?(?<who>[^\s，,。]{1,4}?)(?:(?<with>约)了?|让|叫|喊|求)我们?\s*(?:去|一起)?\s*(?<do>\S{2,})$", RegexOptions.CultureInvariant),
        InvitesEn = new(@"^(?:my\s+|our\s+|a\s+)?(?<who>friends?|room\s*mates?|classmates?|bestie|girlfriend|boyfriend|sister|brother|cousin|mum|mom|dad|parents|[A-Z][a-z]+)\s+(?:wants?|wanted|would\s+like)\s+(?:to\s+)?(?:have\s+|get\s+|grab\s+)?(?<do>(?:lunch|dinner|breakfast|brunch|supper|coffee|drinks?|(?:a\s+)?movie|eat|play|watch|hang\s+out|catch\s+up|meet(?:\s+up)?|study)\b.*)$", RegexOptions.CultureInvariant),
        InvitesZh = new(@"^(?:我们?的?)?(?<who>室友|舍友|同学|朋友|闺蜜|哥们|发小|女朋友|男朋友|爸妈|妈妈?|爸爸?|姐姐?|妹妹?|哥哥?|弟弟?|小[\u4e00-\u9fff])(?:们)?(?:说)?想(?:约我们?|跟我们?|和我们?|请我)?(?:一起)?(?:去)?(?<do>(?:吃|喝|打|看|玩|逛|唱|爬|聚|见面|聊)\S*)$", RegexOptions.CultureInvariant),
        AskedByEn = new(@"^(?:my\s+|our\s+)?[\w-]+\s+(?:asked|asks|told|wants|wanted|reminded)\s+(?:me|us)\s+to\s+(?<do>\S.+)$", Loose),
        // what a small model leaves out in front of the name and what the name is not the same without
        LeadsNameEn = new(@"^(?:write|finish|submit|hand\s+in|print|buy|call|ring|email|read|review|revise|prepare|pack|pick\s+up|drop\s+off|return|pay|send|clean|fix|collect|rehearse|practi[cs]e|bring|renew)\s+(?:(?:the|my|our|a|an|some|for)\s+)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        LeadsMy = new(@"^(?:my|our)\s+(?=\S{3})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        LeadsName = new(@"^(?:我?(?:约了?|陪着?|帮|替|给|请|送|接|和|跟|与|去和|去跟|去找|去接|去送|去帮|去陪))[^，,。\s]{0,4}$", RegexOptions.CultureInvariant),
        MustZh = new(@"^(?<who>\S{1,4})\s*(?:还|也|就)?(?:得|需要|要|会|打算|准备|想)\s*(?=\S)", RegexOptions.CultureInvariant);

    /// <summary>The model's name for a new entry, with what the sentence has beside it and the name needs.</summary>
    private static string FullerName(string title, string message, string? place)
    {
        if (title.Length < 2 || message.Length > 160 || message.Contains('\n')) return title;
        // "Friday prayers tomorrow at 1pm" (12-25): the weekday is the name's own
        if (Regex.IsMatch(title, @"^prayers?$", Loose) && Regex.Match(message, @"\b(?:Friday|Jumaat)\s+prayers?\b", Loose) is { Success: true } prayers) return prayers.Value;
        // "schedule review meeting tomorrow at 3pm": the word that asks for the entry is no part of its name (3B, 12-25)
        if (Regex.Match(title, @"^(?:schedule|create|arrange|insert|set\s+up|pencil\s+in)\s+(?<x>\S.*)$", Loose) is { Success: true } asks
            && string.Equals(NameFromSentence(message, place), asks.Groups["x"].Value, StringComparison.OrdinalIgnoreCase)) return asks.Groups["x"].Value;
        // 「明天上午十点多媒体课」: the 3B heard 十点多 and called it 媒体课 (12-25). The character that also could belong to the hour goes back to the name when the program reads it so
        if (title.Any(SearchTerms.IsCjk) && NameFromSentence(message, place) is var whole && whole.EndsWith(title, StringComparison.Ordinal)
            && (whole.Length - title.Length == 1 && ("多半十一二三四五六七八九时点分日天早晚中大前后月周年还有再".Contains(whole[0]) || whole.StartsWith("上机", StringComparison.Ordinal))   // 上 itself not: 「上线性代数」 is 线性代数
                || whole.Length - title.Length == 2 && "晚后前早午年日月时".Contains(whole[0]))) return whole;   // 后端组会, 晚会彩排 (built-in)
        if (OtherPersonEn.IsMatch(title)) title = LeadsMy.Replace(title, string.Empty);   // "My roommate has to see the dentist", as the program's own names have it; "My shift" stays
        // 「室友让我周五下午三点帮他拿快递」, 「同学约我周六晚上七点吃火锅」: 帮室友拿快递, 和同学吃火锅
        if (AskedByZh.Match(title) is { Success: true } asked)
            return asked.Groups["with"].Success ? "和" + asked.Groups["who"].Value + asked.Groups["do"].Value : Regex.Replace(asked.Groups["do"].Value, "(?<=[帮替给陪接送和跟])[他她它](?!们)", asked.Groups["who"].Value);
        if (AskedByEn.Match(title) is { Success: true } wants) return wants.Groups["do"].Value;
        // "my friend wants lunch on Tuesday at 1", 「室友周五晚上七点想吃火锅」: together with them
        if (InvitesEn.Match(title) is { Success: true } invites) return $"{invites.Groups["do"].Value} with {invites.Groups["who"].Value}";
        if (InvitesZh.Match(title) is { Success: true } together) return "和" + together.Groups["who"].Value + together.Groups["do"].Value;
        var clauses = Regex.Split(message, ClauseEnd).Where(c => c.Trim().Length > 0).ToList();
        var english = !message.Any(SearchTerms.IsCjk);
        var others = english ? OtherPersonEn : OtherPersonZh;
        var own = NameFromSentence(message, place);
        if (title[0] == '约' && own.Length > 2 && own[0] == '和' && title.EndsWith(own[1..], StringComparison.Ordinal)) return own;   // 「约小陈吃饭」 as copied by the 3B: 和小陈吃饭
        // "mum lands on Saturday, picking her up … at 10am", 「老妈周六到，我十点去机场接她」: what stands at ten is the student's part
        if (clauses.Count == 2 && clauses.Where(c => HourSaid.IsMatch(c)).ToList() is [var timed] && clauses.First(c => c != timed) is var beside && others.IsMatch(beside) && !others.IsMatch(timed)
            && beside.Contains(title, StringComparison.OrdinalIgnoreCase) && !timed.Contains(title, StringComparison.OrdinalIgnoreCase))
            return NameFromSentence(timed, place) is { Length: > 1 } part ? part : title;
        // the whole of it is what somebody else does
        if (others.Match(clauses.FirstOrDefault(c => c.Contains(title, StringComparison.OrdinalIgnoreCase)) ?? message) is { Success: true } m && m.Groups["who"].Value is var who)
        {
            if (english) return Regex.IsMatch(title, $@"\b{Regex.Escape(who)}\b", Loose) ? title : own.Contains(who, StringComparison.OrdinalIgnoreCase) && own.Contains(title, StringComparison.OrdinalIgnoreCase) ? own : $"{who}: {title}";
            var plain = title.Contains(who, StringComparison.Ordinal) ? title : own.Contains(who, StringComparison.Ordinal) && own.Contains(title, StringComparison.Ordinal) ? own : who + title;
            plain = Regex.Replace(plain, @"^(?:我们?|咱们?)的?(?=\S{2})", string.Empty);
            return MustZh.Match(plain) is { Success: true } must && must.Groups["who"].Value.StartsWith(who, StringComparison.Ordinal) ? must.Groups["who"].Value + plain[must.Length..] : plain.Replace(" ", string.Empty, StringComparison.Ordinal);
        }

        // "remind me to write it on the 29th" came back as "speech" from the 1.5B: what is to be done with it belongs to the name
        if (english) return own.Length > title.Length && own.Length <= 40 && own.EndsWith(title, StringComparison.OrdinalIgnoreCase) && LeadsNameEn.IsMatch(own[..^title.Length]) ? own : title;
        return own.Length > title.Length && own.Length <= 20 && own.EndsWith(title, StringComparison.Ordinal) && LeadsName.IsMatch(own[..^title.Length]) ? own : title;
    }
}
