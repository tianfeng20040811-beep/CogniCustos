using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>12-25: greetings, apologies and thanks around a request ("Hi! Sorry to bother you, but could you please add … Thanks a lot!") are no part of what is asked; the 3B asked what to call the entry. Also a Malay request to add something, read by its form.</summary>
internal static class Courtesy
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex
        Front = new(@"^\s*(?:(?:(?:hi|hello|hey|good\s+(?:morning|afternoon|evening))(?:\s+there)?[,!.\s]+)|(?:(?:i['’]?m\s+)?sorry\s+(?:to|for)\s+(?:bother|disturb|trouble)(?:ing)?\s+you(?:\s+(?:again|so\s+late))?[,.!\s]*(?:but|and)?\s+)|(?:(?:(?:just\s+)?a\s+)?(?:quick|small)\s+(?:question|favou?r|thing|one)\s*[:,.!]\s*)|(?:excuse\s+me[,.!\s]+))+", Loose),
        FrontZh = new(@"^\s*(?:(?:你好|您好|哈喽|嗨)[呀啊]?[，,！!。\s]*|(?:不好意思|打扰(?:一下|了|你了)?|抱歉)[，,！!。\s]*)+", Loose),
        Tail = new(@"(?<=[.!?,\w])\s*[,.!]?\s*\b(?:thanks?(?:\s+(?:you|a\s+lot|so\s+much|very\s+much|in\s+advance|a\s+bunch|again))*|thx|tq|cheers|much\s+appreciated|appreciate\s+it)[\s!.]*$", Loose),
        TailZh = new(@"[，,。！!\s]*(?:非常|太|真的?)?(?:谢谢|多谢|感谢|辛苦|拜托)(?:你|您|啦|了|哦|呀|啊)*[。！!~～\s]*$", Loose),
        // "could you please add a meeting …?", 「能不能帮我加一个…？」: a request, not a question
        AsksToAdd = new(@"^\s*(?:can|could|would|will|may)\s+(?:(?:you|u|i\s+(?:ask|trouble)\s+you\s+to)\s+|(?=help\s+me\s))(?:(?:please|pls|plz|kindly|just|maybe|help(?:\s+me)?(?:\s+to)?)\s+)*(?=(?:add|put|set|schedule|create|make|note|record|book|save|remind|insert|jot|write|pencil)\b)", Loose),
        AsksToAddZh = new(@"^\s*(?:请问)?(?:你)?(?:能不能|能否|可不可以|可以不可以|可否|可以|能|麻烦你?|劳烦你?)(?:请|麻烦)?(?:你)?(?=(?:帮我|给我|替我)(?:加|记|放|添|安排|建|设|排|存|写|把))", Loose),
        EndsAsking = new(@"\s*(?:可以|好|行|成)?(?:(?:不可以|吗|么|呢|嘛)\s*[?？]?|[?？])\s*$", Loose),
        // "my supervisor just told me that our meeting on Tuesday is now at 11am": who said it is no part of the change
        ToldBy = new(@"^\s*(?:(?:oh|ah|wait|btw|by\s+the\s+way|hey|also|so)[,\s]+)*(?:my|our|the)\s+[a-z]+(?:\s+[a-z]+)?\s+(?:(?:just|already|has|have)\s+)*(?:told\s+(?:me|us)|said|says|informed\s+(?:me|us)|messaged(?:\s+(?:me|us))?|texted(?:\s+(?:me|us))?|emailed(?:\s+(?:me|us))?|announced|let\s+(?:me|us)\s+know)\s+(?:to\s+say\s+)?(?:that\s+)?(?=(?:the|our|my|his|her|their)\s+[^,.;?]{2,40}?\s+(?:is|are|will\s+be|has\s+been|was|got)\s+(?:now|moved|changed|shifted|pushed|postponed|brought|rescheduled)\b)", Loose),
        AddsMalay = new(@"^\s*(?:(?:tolong|sila|boleh(?:kah)?(?:\s+(?:awak|anda))?(?:\s+tolong)?)\s+)?(?:tambah(?:kan)?|letak(?:kan)?|masuk(?:kan)?|catat(?:kan)?|simpan(?:kan)?)\s+(?:(?:satu\s+)?(?:acara|jadual|entri)\s*:?\s+)?(?=\S)", Loose);

    /// <summary>A line that names nothing and only wants the calendar changed: 「帮我改一下日历」, 「按这个更新日历」, "update my calendar with this:", "change it in my calendar".</summary>
    public static bool FollowsCalendar(string line) => CalendarZh.IsMatch(line) || CalendarEn.IsMatch(line);

    private static readonly Regex
        CalendarZh = new(@"^\s*(?:请|麻烦你?|能不能|可不可以|可以|帮我|帮忙|给我|替我|帮|你|按照?|照着?|根据|这个|这条|这封|下面(?:的|这个|这条)?|以下|通知|邮件|消息|来|的|\s)*(?:(?:把|将)?\s*(?:我的?)?(?:日历|日程|课表|时间表|行程)(?:里面?|上)?(?:也|帮我|要|得|该|跟着|按这个|照这个|\s)*(?:改|更新|调整|修改|同步)(?:一下|下)?|(?:改|更新|调整|修改|同步)(?:一下|下|到)?\s*(?:我的?)?(?:日历|日程|课表|时间表|行程)(?:里面?|上)?)(?:了|吧|呢|吗|嘛|哦|啊|一下|\s)*[:：，,。.!！?？~～]*\s*$", Loose),
        CalendarEn = new(@"^\s*(?:(?:(?:can|could|would|will)\s+(?:you|u)|please|pls|plz|kindly|help\s+me(?:\s+to)?|just|so|ok(?:ay)?|hey|hi)[,\s]+)*(?:(?:update|change|fix|adjust|correct|edit|sync)\s+(?:my|the)\s+(?:calendar|schedule|timetable|planner|diary)(?:\s+(?:with|for|from|using|based\s+on|according\s+to|to\s+match|to\s+follow|accordingly)(?:\s+(?:this|that|it|the))?(?:\s+(?:below|notice|message|e-?mail|announcement|one))*)?|(?:update|change|fix|put|reflect)\s+(?:this|that|it)\s+(?:in|on|into)\s+(?:my|the)\s+(?:calendar|schedule|timetable|planner|diary))(?:\s+(?:please|pls|thanks))?[\s:,.!?-]*$", Loose),
        // "update my calendar: the group meeting is moved to Thursday 10am": what stands behind it is said by the student
        CalendarLead = new(@"^\s*(?:(?:(?:can|could)\s+(?:you|u)|please|pls|plz|kindly)\s+)*(?:update|change|fix|adjust|correct)\s+(?:my|the)\s+(?:calendar|schedule|timetable|planner|diary)\s*[:,;-]\s*(?=\S)", Loose);

    /// <summary>The request alone, when what is left still says a day or an hour; else the sentence as it was.</summary>
    public static string Without(string message, Func<string, bool> saysWhen)
    {
        if (message.Contains('\n') || message.Length > 260 || WorkNow.ToAGroup(message)) return message;   // "Hi everyone, the quiz is on Friday at 9 am" is a notice
        var said = message.Any(SearchTerms.IsCjk) ? TailZh.Replace(FrontZh.Replace(message, string.Empty), string.Empty) : Tail.Replace(Front.Replace(message, string.Empty), string.Empty);
        if (AddsMalay.Match(said) is { Success: true } add) said = said[add.Length..];
        if (CalendarLead.Match(said) is { Success: true } lead) said = said[lead.Length..];
        if (ToldBy.Match(said) is { Success: true } told) said = said[told.Length..];
        if (AsksToAdd.Match(said) is { Success: true } asks) said = "please " + said[asks.Length..].TrimEnd('?', ' ');
        else if (AsksToAddZh.Match(said) is { Success: true } asksZh) said = EndsAsking.Replace(said[asksZh.Length..], string.Empty);
        return said.Trim().Length > 3 && said != message && saysWhen(said) ? said.Trim() : message;
    }
}
