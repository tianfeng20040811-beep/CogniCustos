using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: 「快捷键有哪些」 stands in the guide word for word, and the built-in model still made up a list of keys. A sentence that is one of a page's own questions, but for
/// the small words round it ("please", 「请问」, 「一个」), opens that page; no model is asked.
/// </summary>
public static class GuideAsk
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex OpensZh = new("^(?:请问|想?问一下|我?想(?:要)?知道|我?想问|能告诉我|告诉我|麻烦|那么?|那个|对了|哎|诶|欸|所以|然后|嗨|嘿|你好|您好|现在)+", Loose),
        SmallZh = new("一个|一条|一下|到底|[个条的了呢吗啊呀吧嘛呗它我你]", Loose), HowZh = new("怎样|如何|咋样?|怎么样|怎么才能|要怎么|该怎么", Loose), DeleteZh = new("删掉|删除|删去|去掉|移除", Loose),
        AddZh = new("添加|新增|新建|加上|加入|增加", Loose), MoreZh = new("([大小快慢好])一?点儿?的?", Loose),
        OpensEn = new(@"^(?:(?:hey|hi|hello|so|ok(?:ay)?|please|pls|can you tell me|could you tell me|tell me|do you know|i want to know|now)\s+)+", Loose),
        HowEn = new(@"^(?:how (?:can|could|would|should|do|does|to)(?: (?:i|you|we|one))?|what is the way to)\b", Loose), SmallEn = new(@"\b(?:a|an|the|my|this|some|please)\b", Loose);

    /// <summary>The sentence without the words that change nothing about what is asked.</summary>
    public static string Core(string? sentence)
    {
        var said = Regex.Replace((sentence ?? string.Empty).Trim().ToLowerInvariant(), @"[\p{P}\p{S}]+", " ").Trim();
        if (said.Any(c => c is >= '\u3400' and <= '\u9fff'))
        {
            said = OpensZh.Replace(Regex.Replace(said, @"\s+", string.Empty), string.Empty);
            said = MoreZh.Replace(said, "更$1");   // 「大一点的模型」 is 「更大的模型」
            return SmallZh.Replace(AddZh.Replace(DeleteZh.Replace(HowZh.Replace(said, "怎么"), "删"), "加"), string.Empty);
        }

        said = HowEn.Replace(OpensEn.Replace(Regex.Replace(said, @"\s+", " "), string.Empty), "how");
        return Regex.Replace(SmallEn.Replace(said, " "), @"\s+", " ").Trim();
    }
}
