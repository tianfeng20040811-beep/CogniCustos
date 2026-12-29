using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Real window, 12-24: "Send my report to the lecturer" was answered "The student wants to send their report to the lecturer. I need to ask which day it is
/// for." (1.5B). A model that talks about the student is talking to itself: those sentences go, and what it says to the student stays.
/// </summary>
public static class ThinkingAloud
{
    private const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>The answer without the sentences the model wrote for itself; empty when there was nothing else.</summary>
    /// <param name="context">The question and what was read for it: where a student or a user is spoken of there, the answer may speak of one too.</param>
    public static string Strip(string answer, string context)
    {
        if (!OfThem.IsMatch(answer) || Person.IsMatch(context)) return answer;
        var kept = new System.Text.StringBuilder();
        var aside = false;   // "I need to ask which day" is the model's own plan only behind "The student wants …"
        foreach (Match sentence in Sentence.Matches(answer))
        {
            if (OfThem.IsMatch(sentence.Value) || aside && OwnPlan.IsMatch(sentence.Value)) aside = true;
            else kept.Append(sentence.Value);
        }

        return aside ? kept.ToString().Trim() : answer;
    }

    private static readonly Regex Sentence = new(@"(?:[^。！？!?.\n]|\.(?=\S))*(?:[。！？!?\n]+|\.\s*|$)(?<=.)", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex Person = new(@"学生|用户|\b(?:students?|users?)\b", NoCase);

    /// <summary>A sentence that tells what the student wants, asks or has left out.</summary>
    private static readonly Regex OfThem = new(@"(?:^|(?<=[。！？!?\n.]))\s*(?:(?:ok(?:ay)?|so|well|hmm|alright|好的?|嗯|那么|首先)[\s,，.。]*)?(?:"
        + @"(?:the|this)\s+(?:student|user)(?:\s+(?:is\s+(?:asking|requesting|trying|looking)|wants?|wanted|asks?|asked|says?|said|would\s+like|has\s+(?:asked|requested|not)|mentioned|requests?|requested|did(?:n't|\s+not)|has(?:n't)|does(?:n't|\s+not))\b|['’]s\s+(?:message|request|question|intent(?:ion)?)\b)"
        + @"|(?:这位|这个|该)?(?:学生|用户)(?:现在|刚才|这次|只是|似乎|好像)?(?:想|要(?!是)|说|问|在问|希望|要求|请求|让我|叫我|提到|没有?(?:说|给|提|写)|的(?:意思|问题|要求|请求|消息|意图)))", NoCase);

    /// <summary>What the model tells itself to do next.</summary>
    private static readonly Regex OwnPlan = new(@"^\s*(?:(?:so|therefore|then|first|next|所以|因此|那么|首先|接下来)[\s,，]*)?(?:"
        + @"i\s+(?:need\s+to|have\s+to|should|must|will|can(?:not|'t)?|am\s+going\s+to)\s+(?:first\s+)?(?:ask|check|confirm|find\s+out|clarify|respond|reply|answer|tell|use|call|explain|help\s+(?:them|him|her))\b|let\s+me\s+(?:think|check|ask|see)\b"
        + @"|我(?:现在)?(?:需要|应该|得|要|先|必须|可以)(?:先)?(?:问|确认|询问|查|回答|回复|告诉|调用|使用|提醒(?:他|她|学生|用户)))", NoCase);
}
