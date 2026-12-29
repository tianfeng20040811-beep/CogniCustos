using System.Text;

namespace CogniCustos.Documents;

/// <summary>
/// The letters a PDF names by their shape: Edge and Chrome print a Chinese page with U+2F42 for 文, U+2F00 for 一 and U+2F64 for 用, the
/// radicals of a dictionary's index. They look the same and are other characters, so a search for 文件 passed the page by, and no rule or
/// model prompt met the word. Both of Unicode's blocks are put back, one letter for one, so a place in the text stays the same place.
/// </summary>
public static class RadicalLetters
{
    /// <summary>Unicode itself says nothing about most letters of the supplement, gives 戶 for the letter Edge stores for both 户 and 戶 (户 is taken), and Noto Sans SC names
    /// 胶 by a rare letter of the same shape. Found by printing the 6763 letters of GB 2312 with Edge in seven fonts and reading them back.</summary>
    private const string Own = "⺠民⻁虎⻄西⻅见⻆角⻉贝⻋车⻑長⻓长⻔门⻘青⻙韦⻚页⻛风⻜飞⻝食⻢马⻣骨⻤鬼⻥鱼⻦鸟⻧卤⻨麦⻩黄⻪黾⻫斉⻬齐⻭歯⻮齿⻯竜⻰龙⺒巳⺎兀⺉刂⺅亻⻈讠⻖阝⺾艹⺐尢⺘扌⺨犭⻠饣⺖忄⺦丬⺡氵⻌辶⺕彐⺰纟⺓幺⺙攵⺣灬⺭礻⺺肀⻐钅⻂衤⻱龜⻲亀⻟飠⼾户㬵胶";

    public static string Plain(string text)
    {
        if (!text.Any(IsRadical)) return text;
        var plain = new StringBuilder(text.Length);
        foreach (var c in text) plain.Append(IsRadical(c) ? Letter(c) : c);
        return plain.ToString();
    }

    /// <summary>
    /// 12-24, seen in the window with a real lecture: the round mark before a line of a slide is a letter of a font of its own and comes out as U+FFFD or as a private
    /// letter, so the overview and the quotes showed "\uFFFD Sending data between two computers". For the first word of a line it is a dot; anywhere else nobody knows
    /// what it was, and it stays.
    /// </summary>
    public static string ListSign(string word) => word.Length is 1 or 2 && word.All(c => c is '\uFFFD' or >= '\uF000' and <= '\uF0FF') ? new string('•', word.Length) : word;

    private static bool IsRadical(char c) => c is >= '\u2E80' and <= '\u2FD5' or '㬵';

    private static char Letter(char c)
    {
        for (var i = 0; i < Own.Length; i += 2)
            if (Own[i] == c) return Own[i + 1];
        return c.ToString().Normalize(NormalizationForm.FormKC) is [var one] ? one : c;
    }
}
