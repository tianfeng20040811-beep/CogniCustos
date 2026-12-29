using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-28: what is typed in traditional characters, or with the everyday words of Cantonese, is read in the usual ones. 「把游泳改到七點」 was understood by the model and then lost, for no rule of the
/// program knew 「點」; ten of 275 practice sentences went wrong that way. The names of what is there stay as they are written there, and a text that is to be written is left to the student's own words.
/// </summary>
internal static class Simplified
{
    private const uint ToSimplified = 0x02000000;   // LCMAP_SIMPLIFIED_CHINESE: one character for one

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "LCMapStringEx", ExactSpelling = true)]
    private static extern int Map(string? locale, uint flags, string source, int length, [Out] char[]? target, int size, IntPtr version, IntPtr reserved, IntPtr handle);

    private static readonly (Regex Was, string Now)[] Words =
    [
        (new(@"^\W*得(?:啦|喇|了|嘞)?\W*$"), "好"), (new(@"^\W*得[，,]\s*"), "好，"), (new("得唔得"), "行不行"), (new("囉"), "啰"), (new("唔好意思"), "不好意思"), (new("唔該晒?|唔该晒?"), "谢谢"), (new("係咪|系咪|係唔係|系唔系"), "是不是"), (new("有冇"), "有没有"),
        (new("唔使"), "不用"), (new("唔好"), "不要"), (new("冇"), "没有"), (new("唔"), "不"), (new("嘅"), "的"), (new("咗"), "了"), (new("佢哋"), "他们"), (new("我哋"), "我们"), (new("你哋"), "你们"), (new("佢"), "他"), (new("喺"), "在"),
        (new("嗰"), "那"), (new("呢個|呢个"), "这个"), (new("咁就"), "那就"), (new("咁"), "那"), (new("幾耐|几耐"), "多久"), (new("耐啲"), "久一点"), (new("啲"), "一点"), (new("食(?=飯|饭|早|午|晚|夜|宵|嘢|野|東西|东西)"), "吃"),
        (new("聽日|听日"), "明天"), (new("尋日|寻日|琴日"), "昨天"), (new("(?<![一早晚快有大差整几幾两兩三四五六七八九十半0-9])[點点]解(?![释釋决決答析开開读讀散剖])"), "为什么"), (new("邊度|边度"), "哪里"), (new("邊個|边个"), "谁"), (new("傾偈|倾偈"), "聊天"), (new("傾|倾(?!向|斜|听|盆|力)"), "聊"), (new("返工"), "上班"),
        (new("放工"), "下班"), (new("返學|返学"), "上学"), (new("同埋"), "还有"), (new("得閒|得闲"), "有空"), (new("嚟"), "来"), (new("睇"), "看"), (new("瞓覺|瞓觉"), "睡觉"), (new("攰"), "累"), (new("嘢"), "东西"), (new("(?<!關|关)係(?!數|数)"), "是")
    ];

    /// <summary>The sentence in the usual characters; the same one when there is nothing to change.</summary>
    public static string Of(string s, IEnumerable<string>? names = null)
    {
        if (s.Length is 0 or > 600 || !s.Any(c => c is >= '\u3400' and <= '\u9FFF')) return s;
        var plain = Chars(Spoken(s));
        if (plain == s) return s;
        foreach (var name in (names ?? []).Where(n => n.Length > 1).Distinct().OrderByDescending(n => n.Length).Take(400))
            if (Chars(Spoken(name)) is var other && other != name) plain = plain.Replace(other, name, StringComparison.Ordinal);
        return plain;
    }

    private static string Spoken(string s)
    {
        foreach (var (was, now) in Words) s = was.Replace(s, now);
        return s;
    }

    private static string Chars(string s)
    {
        if (!OperatingSystem.IsWindows()) return s;
        var target = new char[s.Length];
        return Map("zh-CN", ToSimplified, s, s.Length, target, target.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) == s.Length ? Left(new string(target)) : s;
    }

    /// <summary>What Windows leaves as it is, for the character has two meanings.</summary>
    private static string Left(string s)
    {
        foreach (var (was, now) in LeftOver) s = s.Replace(was, now, StringComparison.Ordinal);
        return s;
    }

    private static readonly (string Was, string Now)[] LeftOver =
        [("後", "后"), ("麽", "么"), ("甚么", "什么"), ("於", "于"), ("乾", "干"), ("锺", "钟"), ("昇", "升"), ("慾", "欲"), ("藉", "借"), ("徵", "征"), ("牠", "它"), ("淩", "凌"), ("癒", "愈"), ("嚮", "向")];
}
