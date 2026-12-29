using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: a book of sentences that are already written out in plain words. In front of every new sentence the model is shown the few that are nearest to it, with the turn that stood before them.
/// Of 97 sentences it had never seen, the 4B wrote about 80 in a hundred rightly without them and about 85 with five of them; the book costs a tenth of a second on a graphics card.
/// Near means: the rarer words the two share, with days, hours, numbers and names taken for the same, and the same kind of answer before.
/// </summary>
public static class ExampleBook
{
    private sealed record Example(string Key, string Said, string Kind, string Lean, string[] Say, Dictionary<string, int> Words);

    private sealed class Book
    {
        public required bool Chinese { get; init; }
        public Dictionary<string, (string Said, string Answer)> Before { get; } = new(StringComparer.Ordinal);
        public List<Example> Examples { get; } = [];
        public Dictionary<string, double> Rare { get; } = new(StringComparer.Ordinal);
        public double RareIfNew { get; set; }
        public List<double> Lengths { get; } = [];
        public double Weight(string word) => Rare.TryGetValue(word, out var w) ? w : RareIfNew;
    }

    private static readonly string[] Names = ["Yoga", "dinner with Zoe", "Project meeting", "Essay draft", "swimming", "瑜伽", "和小周吃饭", "项目会", "论文初稿", "游泳"];

    private static readonly Lazy<Book> BookEn = new(() => Read(ExampleBookText.En, false)), BookZh = new(() => Read(ExampleBookText.Zh, true));

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant;

    // what kind of answer stood before
    private static readonly (string Key, Regex Form)[] Kinds =
    [
        ("card", new(@"Put under To confirm|已放进待确认|still waiting for you to confirm|还在待确认", Loose)), ("moved", new(@"^Done:|is now on|「[^」]+」已改到|已改好|Changed back|is back on", Loose)),
        ("clash", new(@"^If so|要是这样改|To confirm: move|已放进待确认：把", Loose)), ("drop", new(@"Deleting is done|删除要在日历页|I have not deleted|没有删任何", Loose)),
        ("towhen", new(@"When should it move to|要改到什么时候|What time (?:in the|should)", Loose)), ("askhour", new(@"What time\?|几点？|morning or afternoon|上午还是下午", Loose)),
        ("askday", new(@"Which day is|是哪一天？|When is it due|什么时候截止", Loose)), ("freeweek", new(@"Days with nothing on|没有安排的日子", Loose)),
        ("free", new(@"nothing in your calendar|you are free|没有安排|有空。", Loose)), ("day", new(@"\d+ entr(?:y|ies) in your calendar|日历里有 ?\d+ ?条", Loose)),
        ("tasks", new(@"not done yet|Tasks due|Due (?:before|after|first)|还没做完|要交的任务|先交|按日子|In the order of", Loose)), ("when", new(@"^That is this one|是这一条|days? (?:from now|until|to go)|还有 ?\d+ ?天", Loose)),
        ("plan", new(@"^Planned|排了 ?\d|study plan", Loose)), ("app", new(@"guide topic|使用说明|Settings|设置", Loose)), ("course", new(@"The material says|资料里写的是|worked out from the plan|以老师说的为准", Loose)),
        ("text", new(@"^(?:Dear|Hi|Hello|Hey)\b|^[^。]{1,8}，(?:您好|你好)|谢谢！?$|Best regards", Loose)),
    ];

    private static readonly Dictionary<string, string> Same = new(StringComparer.Ordinal) { ["share"] = "course", ["week"] = "course", ["late"] = "course", ["parts"] = "course", ["mail"] = "text", ["later"] = "moved" };

    private static readonly Dictionary<string, string> Group = new(StringComparer.Ordinal)
    {
        ["moved"] = "change", ["later"] = "change", ["card"] = "change", ["clash"] = "change", ["when"] = "look", ["day"] = "look", ["free"] = "look", ["freeweek"] = "look", ["share"] = "course", ["week"] = "course", ["late"] = "course",
        ["parts"] = "course", ["course"] = "course", ["text"] = "text", ["mail"] = "text", ["know"] = "talk", ["sad"] = "talk", ["other"] = "talk",
    };

    /// <summary>The nearest examples as they go in front of the sentence, the nearest of all last; empty when there are none.</summary>
    public static string For(bool chinese, string said, string? answerBefore, IEnumerable<string> names, int most = 5)
    {
        if (most <= 0) return string.Empty;
        var book = (chinese ? BookZh : BookEn).Value;
        var picked = Nearest(book, said, answerBefore, names, most);
        if (picked.Count == 0) return string.Empty;
        var text = new StringBuilder(chinese ? "几句像的，已经写好（是别的学生的日历）：\n\n" : "A few that are like it, already written (another student, another calendar):\n\n");
        foreach (var i in Enumerable.Reverse(picked)) text.Append(Shown(book, book.Examples[i])).Append("\n\n");
        return text.Append(chinese ? "现在是这一句：\n" : "Now this one:\n").ToString();
    }

    /// <summary>For the tests: the sentences that are picked, the nearest first.</summary>
    public static IReadOnlyList<string> Picked(bool chinese, string said, string? answerBefore, IEnumerable<string> names, int most = 5) =>
        [.. Nearest((chinese ? BookZh : BookEn).Value, said, answerBefore, names, most).Select(i => (chinese ? BookZh : BookEn).Value.Examples[i].Said)];

    /// <summary>For the tests: how many examples there are.</summary>
    public static int Count(bool chinese) => (chinese ? BookZh : BookEn).Value.Examples.Count;

    private static List<int> Nearest(Book book, string said, string? answerBefore, IEnumerable<string> names, int most)
    {
        var words = Words(said, book.Chinese, names);
        var length = Length(book, words);
        var before = string.IsNullOrWhiteSpace(answerBefore) ? string.Empty : KindOf(answerBefore);
        var scores = new List<(double Score, int At)>(book.Examples.Count);
        for (var i = 0; i < book.Examples.Count; i++)
        {
            var one = book.Examples[i];
            var score = 0.0;
            foreach (var (word, times) in words)
                if (one.Words.TryGetValue(word, out var its)) score += times * its * book.Weight(word) * book.Weight(word);
            score /= length * book.Lengths[i];
            var key = Same.GetValueOrDefault(one.Key, one.Key);
            if (key == before) score += 0.22;
            else if (key.Length > 0 && before.Length > 0 && Group.GetValueOrDefault(one.Key, key) == Group.GetValueOrDefault(before, before)) score += 0.08;
            else if (key.Length > 0 != before.Length > 0) score -= 0.05;
            scores.Add((score, i));
        }

        return [.. scores.OrderByDescending(s => s.Score).ThenByDescending(s => s.At).Take(most).Select(s => s.At)];
    }

    private static string KindOf(string answer) => Kinds.FirstOrDefault(k => k.Form.IsMatch(answer)) is { Key: { } key } ? key : "other";

    private static readonly JsonSerializerOptions AsItIs = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Shown(Book book, Example one)
    {
        static string Quoted(string text) => JsonSerializer.Serialize(text, AsItIs);
        var before = book.Before.TryGetValue(one.Key, out var turn) ? book.Chinese ? $"学生：{turn.Said}\n助手：{turn.Answer}\n" : $"Student: {turn.Said}\nAssistant: {turn.Answer}\n" : string.Empty;
        return before + (book.Chinese ? "新话：" : "New: ") + one.Said + "\n{\"lean\": " + Quoted(one.Lean) + ", \"kind\": " + Quoted(one.Kind) + ", \"say\": [" + string.Join(", ", one.Say.Select(Quoted)) + "]}";
    }

    private static Book Read(string text, bool chinese)
    {
        var book = new Book { Chinese = chinese };
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (line[0] == '@')
            {
                if (Regex.Match(line, @"^@(\w+) S: (.*?) A: (.*)$") is { Success: true } m) book.Before[m.Groups[1].Value] = (m.Groups[2].Value, m.Groups[3].Value);
                continue;
            }

            var part = line.Split('|', 5);
            if (part.Length < 5) continue;
            book.Examples.Add(new Example(part[0], part[1], part[2], part[3], part[4].Split(" // ").Select(s => s.Trim()).Where(s => s.Length > 0).ToArray(), Words(part[1], chinese, Names)));
        }

        var count = book.Examples.Count;
        foreach (var word in book.Examples.SelectMany(e => e.Words.Keys).GroupBy(w => w, StringComparer.Ordinal)) book.Rare[word.Key] = Math.Log(1 + (double)count / (1 + word.Count()));
        book.RareIfNew = Math.Log(1 + (double)count);
        foreach (var one in book.Examples) book.Lengths.Add(Length(book, one.Words));
        return book;
    }

    private static double Length(Book book, Dictionary<string, int> words)
    {
        var sum = words.Sum(w => Math.Pow(w.Value * book.Weight(w.Key), 2));
        return sum > 0 ? Math.Sqrt(sum) : 1;
    }

    private static readonly Regex
        DayEn = new(@"\b(?:mon|tue(?:s)?|wed(?:s|nes)?|thu(?:r|rs)?|fri|sat(?:ur)?|sun)(?:day)?(?:s|'s)?\b|\b(?:today|tomorrow|tmr|tmrw|tonight)\b|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b", RegexOptions.CultureInvariant),
        DayZh = new(@"(?:下下?|这|上)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|今晚|明晚|\d+月\d+[日号]|\d+号|[一二三四五六七八九十]+月[一二三四五六七八九十]+[日号]", RegexOptions.CultureInvariant),
        HourEn = new(@"\b\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm|ish)\b|\bat \d{1,2}(?:[:.]\d{2})?\b|\b\d{1,2}[:.]\d{2}\b", RegexOptions.CultureInvariant),
        HourZh = new(@"(?:早上|上午|中午|下午|傍晚|晚上)?[\d一二两三四五六七八九十]+点(?:半|[\d一二三四五六七八九十]+分?|钟)?", RegexOptions.CultureInvariant),
        Digits = new(@"\d+", RegexOptions.CultureInvariant), WordEn = new("[a-zⓓⓗⓝ#]+", RegexOptions.CultureInvariant), EndEn = new("(?<=[a-z]{3})(?:ing|ed|es|s)$", RegexOptions.CultureInvariant);

    /// <summary>The words of a sentence and their pairs (in Chinese pairs and threes of characters), each with how often it stands there; days, hours, numbers and names are all the same.</summary>
    private static Dictionary<string, int> Words(string said, bool chinese, IEnumerable<string> names)
    {
        var s = said.ToLowerInvariant();
        foreach (var name in names.Where(n => n.Length > 1).OrderByDescending(n => n.Length)) s = s.Replace(name.ToLowerInvariant(), " ⓝ ", StringComparison.Ordinal);
        var words = new List<string>();
        if (chinese)
        {
            s = Digits.Replace(HourZh.Replace(DayZh.Replace(s, "ⓓ"), "ⓗ"), "#");
            var letters = s.Where(c => c is >= '\u4e00' and <= '\u9fff' or 'ⓓ' or 'ⓗ' or 'ⓝ' or '#' or >= 'a' and <= 'z').ToList();
            for (var i = 0; i + 1 < letters.Count; i++) words.Add($"{letters[i]}{letters[i + 1]}");
            for (var i = 0; i + 2 < letters.Count; i++) words.Add($"{letters[i]}{letters[i + 1]}{letters[i + 2]}");
            words.AddRange(letters.Where(c => c is 'ⓓ' or 'ⓗ' or 'ⓝ' or '#').Select(c => c.ToString()));
        }
        else
        {
            s = Digits.Replace(HourEn.Replace(DayEn.Replace(s, "ⓓ"), "ⓗ"), "#").Replace("'", string.Empty, StringComparison.Ordinal).Replace("’", string.Empty, StringComparison.Ordinal);
            var all = WordEn.Matches(s).Select(m => EndEn.Replace(m.Value, string.Empty)).ToList();
            words.AddRange(all);
            for (var i = 0; i + 1 < all.Count; i++) words.Add(all[i] + "_" + all[i + 1]);
        }

        return words.GroupBy(w => w, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
    }
}
