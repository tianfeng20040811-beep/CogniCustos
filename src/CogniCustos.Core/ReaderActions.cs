using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Reader quick actions and reading preferences, as the settings file holds them (design 14).</summary>
public sealed record ReaderSettings
{
    /// <summary>Design 21, X13: keys of the Reader section this build does not know, written back unchanged.</summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Unknown { get; init; }

    /// <summary>The student's list, in order. Null means the built-in list in its default order.</summary>
    public List<ReaderActionEntry>? Actions { get; init; }

    /// <summary>"auto", "zh" or "en"; null means auto.</summary>
    public string? AnswerLanguage { get; init; }

    /// <summary>"brief", "standard" or "detailed"; null means standard.</summary>
    public string? Depth { get; init; }

    /// <summary>Null means true.</summary>
    public bool? KeepTerms { get; init; }

    /// <summary>Design 27, R31 (E12): look for supporting sentences after each result; null means true.</summary>
    public bool? AutoEvidence { get; init; }

    /// <summary>User test round 2 (12-06): the reader's collapsed column ("left", "middle", "right"); null or empty: none.</summary>
    public string? Collapsed { get; init; }

    /// <summary>The left column's width in pixels while the page column shows; null: the default.</summary>
    public double? LeftWidth { get; init; }

    /// <summary>The right column's width in pixels while the page column shows; null: the default.</summary>
    public double? RightWidth { get; init; }

    /// <summary>The left column's share (0–1) of the two columns left when the page column is collapsed; null: half.</summary>
    public double? SplitShare { get; init; }

    /// <summary>Design 27, R80: the mind map's language, "zh", "en" or "both"; null (or anything else): never chosen.</summary>
    public string? MapLanguage { get; init; }

    /// <summary>Design 27, R73: the reader opens with the AI's highlights shown; null means true.</summary>
    public bool? ShowHighlights { get; init; }

    /// <summary>R73: "yellow", "green", "blue", "pink" or "orange"; null (or anything else) means yellow.</summary>
    public string? HighlightColour { get; init; }
}

public sealed record ReaderActionEntry
{
    /// <summary>A built-in id, or "c-" and eight hex digits.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Null for a built-in action that keeps its own name.</summary>
    public string? Name { get; init; }

    /// <summary>Null for a built-in action that keeps its default instruction.</summary>
    public string? Instruction { get; init; }

    /// <summary>"text" or "map"; not used for built-in actions ("flow" is the built-in approach's alone).</summary>
    public string? Form { get; init; }

    public bool Hidden { get; init; }
}

/// <summary>
/// A built-in action: its form, its default instruction in the three languages, and which rules apply to it. The Malay one is what the settings page shows in the Malay window
/// (12-29: it was the one text left in English there); the model is still given the English one, with a line that names Malay for the answer.
/// </summary>
public sealed record BuiltInReaderAction(
    string Id, string Form, string InstructionZh, string InstructionEn, string InstructionMs, bool UsesDepth, bool PageContext);

/// <summary>One action after the stored list was cleaned.</summary>
public sealed record ReaderActionView(
    string Id, string? Name, string? CustomInstruction, string Form, bool Hidden, bool BuiltIn);

public sealed record ReadingPrefs(string Language, string Depth, bool KeepTerms)
{
    public const string Auto = "auto";
    public const string Chinese = "zh";
    public const string English = "en";
    public const string Brief = "brief";
    public const string Standard = "standard";
    public const string Detailed = "detailed";

    /// <summary>Design 27, R80: a map with Chinese nodes and the English term in brackets.</summary>
    public const string Both = "both";

    /// <summary>Design 49, 5-2: a map in Malay, offered in the Malay interface only.</summary>
    public const string Malay = "ms";

    /// <summary>R80: a chosen map language, or null when none was chosen or the word is unknown.</summary>
    public static string? MapLanguageOf(string? word) => word is Chinese or English or Both or Malay ? word : null;

    /// <summary>Missing or unknown words become auto, standard, true.</summary>
    public static ReadingPrefs From(ReaderSettings? settings) => new(
        settings?.AnswerLanguage is Chinese or English ? settings.AnswerLanguage : Auto,
        settings?.Depth is Brief or Detailed or Standard ? settings.Depth : Standard,
        settings?.KeepTerms ?? true);
}

/// <summary>The six built-in actions (design 14, R8; texts in 6.7).</summary>
public static class ReaderActionCatalog
{
    public const string Explain = "explain";
    public const string Deep = "deep";
    public const string Example = "example";
    public const string Translate = "translate";
    public const string Quiz = "quiz";
    public const string MindMap = "mindmap";
    /// <summary>Design 33, R50: the seventh built-in, an answer approach drawn as a flow (N2).</summary>
    public const string Approach = "approach";
    public const string CustomPrefix = "c-";
    public const string FormText = "text";
    public const string FormMap = "map";
    /// <summary>Design 33, R50: 3 to 6 steps drawn top to bottom; built-in only, a custom action cannot pick it.</summary>
    public const string FormFlow = "flow";

    public static IReadOnlyList<BuiltInReaderAction> BuiltIns { get; } =
    [
        new(Explain, FormText,
            "把选中的内容讲明白：它在说什么，为什么重要。",
            "Explain the boxed passage: what it says and why it matters.",
            "Terangkan petikan yang dipilih: apa yang dinyatakan dan mengapa ia penting.",
            UsesDepth: true, PageContext: true),
        new(Deep, FormText,
            "深入解析选中的内容：先说结论，再讲它依据的概念和前提、各部分之间的关系、容易混淆或出错的地方、考试可能怎么考。不超过 400 个字。",
            "Analyse the boxed passage in depth: the conclusion first, then the concepts and assumptions it rests on, how its parts relate, where students usually go wrong, and how it could be examined. At most 300 words.",
            "Huraikan petikan yang dipilih dengan mendalam: kesimpulannya dahulu, kemudian konsep dan andaian yang menjadi asasnya, hubungan antara bahagiannya, kesilapan yang biasa dibuat pelajar, dan cara ia mungkin ditanya dalam peperiksaan. Tidak lebih daripada 300 patah perkataan.",
            UsesDepth: false, PageContext: true),
        new(Example, FormText,
            "给选中的内容举一个贴近大学生活的具体例子，并说明例子的每一部分对应材料里的哪一句。",
            "Give one concrete example from university life for the boxed passage, and say which sentence of the passage each part of the example matches.",
            "Beri satu contoh yang nyata daripada kehidupan universiti untuk petikan yang dipilih, dan nyatakan ayat dalam petikan yang sepadan dengan setiap bahagian contoh itu.",
            UsesDepth: true, PageContext: true),
        new(Translate, FormText,
            "把选中的内容翻译出来。只给译文，不要解释，不要加开场白。",
            "Translate the boxed passage. Give the translation only: no explanation, no opening line.",
            "Terjemahkan petikan yang dipilih. Beri terjemahan sahaja, tanpa penerangan dan tanpa ayat pembuka.",
            UsesDepth: false, PageContext: false),
        new(Quiz, FormText,
            "只根据选中的内容出两道题考我：先列出两道题，不要马上给答案；最后另起一段，以“答案：”开头，给出每题的答案和它在材料里的依据。",
            "Write two questions on the boxed passage only: list both questions first without the answers; then, in a last paragraph that starts with \"Answers:\", give each answer and the words in the passage it rests on.",
            "Tulis dua soalan berdasarkan petikan yang dipilih sahaja: senaraikan kedua-dua soalan dahulu tanpa jawapannya; kemudian, dalam perenggan terakhir yang bermula dengan \"Jawapan:\", beri setiap jawapan dan perkataan dalam petikan yang menjadi asasnya.",
            UsesDepth: false, PageContext: false),
        new(MindMap, FormMap,
            "把选中的内容整理成一份思维导图提纲。",
            "Turn the boxed passage into a mind-map outline.",
            "Susun petikan yang dipilih menjadi rangka peta minda.",
            UsesDepth: false, PageContext: false),
        // design 33, R50 and 4.3: after the mind map
        new(Approach, FormFlow,
            "选中的内容是一道题。写出在考场上答这道题的步骤：先审题，再写必须提到的要点和作答顺序，最后写容易丢分的地方。只给方法，不要写最后的答案，不要算出结果。",
            "The boxed passage is an exam question. Write the steps for answering it in the exam: what is asked, then the points to cover and their order, then where marks are usually lost. Give the method only: no final answer, no computed result.",
            "Petikan yang dipilih ialah soalan peperiksaan. Tulis langkah-langkah untuk menjawabnya: apa yang ditanya, kemudian isi yang perlu ada dan urutannya, kemudian bahagian yang selalu menyebabkan markah hilang. Beri kaedah sahaja, tanpa jawapan akhir dan tanpa hasil kiraan.",
            UsesDepth: false, PageContext: true),
    ];

    public static BuiltInReaderAction? Find(string id) => BuiltIns.FirstOrDefault(b => b.Id == id);

    public static string DefaultInstruction(string id, bool chinese) =>
        Find(id) is { } b ? (chinese ? b.InstructionZh : b.InstructionEn) : string.Empty;
}

/// <summary>Limits, cleaning and checking of the stored list (design 14, R11 to R17).</summary>
public static class ReaderActionRules
{
    public const int MaxActions = 13; // design 33, R51: 12 + approach, so Normalize keeps the student's own
    public const int MaxNameUnits = 16;
    public const int MaxInstructionChars = 400;

    private static readonly Regex CustomId = new("^c-[0-9a-f]{8}$", RegexOptions.Compiled);

    /// <summary>A character at or above U+2E80 (CJK, kana, hangul, full-width) counts 2, any other 1.</summary>
    public static int NameUnits(string? name) => (name ?? string.Empty).Trim().Sum(c => c >= '⺀' ? 2 : 1);

    private static bool IsCustomId(string? id) => id is not null && CustomId.IsMatch(id);

    /// <summary>R17: never throws, never returns more than MaxActions, always holds every built-in once.</summary>
    public static IReadOnlyList<ReaderActionEntry> Normalize(IEnumerable<ReaderActionEntry>? stored)
    {
        var list = new List<ReaderActionEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in stored ?? [])
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || !seen.Add(entry.Id)) continue;
            var builtIn = ReaderActionCatalog.Find(entry.Id);
            if (builtIn is null && !IsCustomId(entry.Id)) continue;
            var name = CutName(entry.Name);
            var instruction = Cut(entry.Instruction?.Trim(), MaxInstructionChars);
            if (builtIn is null && (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(instruction))) continue;
            list.Add(new ReaderActionEntry
            {
                Id = entry.Id,
                Name = string.IsNullOrWhiteSpace(name) ? null : name,
                Instruction = string.IsNullOrWhiteSpace(instruction) ? null : instruction,
                Form = builtIn is not null ? null : entry.Form == ReaderActionCatalog.FormMap ? ReaderActionCatalog.FormMap : ReaderActionCatalog.FormText,
                Hidden = entry.Hidden,
            });
        }

        // the built-ins missing from the file go at the end, shown
        foreach (var b in ReaderActionCatalog.BuiltIns)
            if (list.All(e => e.Id != b.Id)) list.Add(new ReaderActionEntry { Id = b.Id });

        // over the cap: custom ones go from the end
        for (var i = list.Count - 1; i >= 0 && list.Count > MaxActions; i--)
            if (ReaderActionCatalog.Find(list[i].Id) is null) list.RemoveAt(i);
        return list;

        static string? CutName(string? name)
        {
            if (name is null) return null;
            var line = name.Replace("\r", " ").Replace("\n", " ").Trim();
            while (line.Length > 0 && NameUnits(line) > MaxNameUnits) line = line[..^1].TrimEnd();
            return line;
        }
    }

    private static string? Cut(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];

    /// <summary>R11 to R13 on a list about to be saved: null when fine, else the reason in the interface language.</summary>
    public static string? Validate(IReadOnlyList<ReaderActionEntry> entries)
    {
        if (entries.Count > MaxActions)
            return PromptLanguage.L($"最多 {MaxActions} 个操作。", $"At most {MaxActions} actions.", $"Paling banyak {MaxActions} tindakan.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entries)
        {
            if (!ids.Add(e.Id)) return PromptLanguage.L("有两个操作的编号相同。", "Two actions have the same id.", "Dua tindakan mempunyai ID yang sama.");
            if (ReaderActionCatalog.Find(e.Id) is null && !IsCustomId(e.Id))
                return PromptLanguage.L($"不认识的操作编号：{e.Id}", $"Unknown action id: {e.Id}", $"ID tindakan tidak dikenali: {e.Id}");
        }

        if (ReaderActionCatalog.BuiltIns.Any(b => !ids.Contains(b.Id)))
            return PromptLanguage.L("内置操作不能删除。", "A built-in action cannot be deleted.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            var builtIn = ReaderActionCatalog.Find(e.Id) is not null;
            var name = e.Name?.Trim();
            if (!builtIn && string.IsNullOrWhiteSpace(name))
                return PromptLanguage.L("名字不能为空。", "The name cannot be empty.");
            if (name is { Length: > 0 })
            {
                if (name.Contains('\n') || name.Contains('\r'))
                    return PromptLanguage.L("名字不能换行。", "The name cannot have a line break.");
                if (NameUnits(name) > MaxNameUnits)
                    return PromptLanguage.L("名字太长：最多 8 个汉字或 16 个英文字母。", "The name is too long: at most 16 letters (a Chinese character counts as two).");
                if (!names.Add(name))
                    return PromptLanguage.L("已经有一个叫这个名字的操作。", "Another action already has this name.");
            }

            var instruction = e.Instruction?.Trim();
            if (!builtIn && string.IsNullOrWhiteSpace(instruction))
                return PromptLanguage.L("指令不能为空。", "The instruction cannot be empty.");
            if (instruction is { Length: > MaxInstructionChars })
                return PromptLanguage.L("指令太长：最多 400 字。", "The instruction is too long: at most 400 characters.");
            if (!builtIn && e.Form is not (ReaderActionCatalog.FormText or ReaderActionCatalog.FormMap))
                return PromptLanguage.L("结果形式只能是文字或思维导图。", "The result is either text or a mind map.");
        }

        return null;
    }

    /// <summary>The cleaned list, in order.</summary>
    public static IReadOnlyList<ReaderActionView> List(ReaderSettings? settings) =>
        Normalize(settings?.Actions).Select(e =>
        {
            var builtIn = ReaderActionCatalog.Find(e.Id);
            return new ReaderActionView(e.Id, e.Name, e.Instruction, builtIn?.Form ?? e.Form ?? ReaderActionCatalog.FormText, e.Hidden, builtIn is not null);
        }).ToList();

    public static ReaderActionView? Find(ReaderSettings? settings, string id) => List(settings).FirstOrDefault(a => a.Id == id);

    /// <summary>The student's instruction, else the default one in that language.</summary>
    public static string InstructionShown(ReaderActionView action, bool chinese) =>
        action.CustomInstruction ?? (!chinese && PromptLanguage.Malay && ReaderActionCatalog.Find(action.Id) is { } its ? its.InstructionMs : ReaderActionCatalog.DefaultInstruction(action.Id, chinese));
}

/// <summary>The three "the instruction already says so" checks and the language guess (design 14, 6.7).</summary>
public static class ReaderPromptRules
{
    private static readonly string[] LanguageWords =
    [
        "中文", "汉语", "华语", "简体", "繁体", "英文", "英语", "马来文", "马来语", "日文", "日语", "韩文", "韩语", "法文", "法语",
        "德文", "德语", "西班牙", "阿拉伯", "泰米尔", "淡米尔", "english", "chinese", "mandarin", "malay", "melayu", "bahasa",
        "japanese", "korean", "french", "german", "spanish", "arabic", "tamil",
    ];

    private static readonly string[] LengthWords =
        ["篇幅", "字数", "字以内", "个字", "句话", "简要", "简短", "详细", "word", "sentence", "brief", "short", "detailed", "length"];

    private static readonly string[] TermWords = ["术语", "名词", "term"];

    private static readonly string[] ExampleWords = ["水的三态", "固态", "冰", "液态", "气态", "水蒸气", "States of water", "Solid", "Ice", "Liquid", "Gas", "Steam"];

    private static bool Has(string text, string[] words) => words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    public static bool NamesLanguage(string instruction) => Has(instruction ?? string.Empty, LanguageWords);
    public static bool MentionsLength(string instruction) => Has(instruction ?? string.Empty, LengthWords);
    public static bool MentionsTerms(string instruction) => Has(instruction ?? string.Empty, TermWords);

    /// <summary>
    /// Design 27, R81: the map is not in the language chosen on its canvas ("both" is written in Chinese). 12-16 ruling
    /// (FB-22): a map in German is not an English one; words of <paramref name="region"/>, the box, do not count.
    /// </summary>
    public static bool MapLanguageOff(string text, string language, string region) =>
        MostlyChinese(text) != (language is not (ReadingPrefs.English or ReadingPrefs.Malay))
        || language == ReadingPrefs.English && AnswerLanguage.OtherLatinLanguage(text, region);

    /// <summary>CJK characters are at least 30% of (CJK characters + other letters).</summary>
    public static bool MostlyChinese(string text)
    {
        var cjk = 0;
        var letters = 0;
        foreach (var c in text ?? string.Empty)
        {
            if (c is >= '一' and <= '鿿' or >= '㐀' and <= '䶿') cjk++;
            else if (char.IsLetter(c)) letters++;
        }

        return cjk > 0 && cjk * 10 >= (cjk + letters) * 3;
    }

    private static readonly Regex NumberToken = new(@"\d+(?:[.,]\d+)*%?", RegexOptions.Compiled);
    private static readonly Regex LeadingNumber = new(@"^\s*(?:[-*+•·]\s*)?(?:(?:步骤|Step)\s*\d{1,2}\s*(?:[.)、:：](?!\d))?|第\s*\d{1,2}\s*步\s*(?:[.)、:：])?|\d{1,2}[.)、:：](?!\d))", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    public const string HiddenNumber = "＿＿";

    /// <summary>
    /// Design 33, R54 (N2): every number of <paramref name="text"/> that the material (the boxed text and the page) does
    /// not hold becomes "＿＿"; the numbering at the start of a line stays. Numbers are compared after NFKC, so full-width
    /// digits count; a number right after a Latin letter (Q1, ABC123) is a name, not a number of the material, and in the
    /// answer such a name stays only when the material has the same name. Returns the text and how many were hidden.
    /// </summary>
    public static (string Text, int Hidden) HideNewNumbers(string text, string material)
    {
        if (string.IsNullOrEmpty(text)) return (text ?? string.Empty, 0);
        var source = (material ?? string.Empty).Normalize(NormalizationForm.FormKC);
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in NumberToken.Matches(source))
        {
            if (m.Index > 0 && IsLatin(source[m.Index - 1])) names.Add(NameAt(source, m));
            else numbers.Add(m.Value);
        }

        var hidden = 0;
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var lead = LeadingNumber.Match(line);
            var start = lead.Success ? lead.Length : 0;
            var output = new StringBuilder(line[..start]);
            var at = start;
            foreach (Match m in NumberToken.Matches(line, start))
            {
                output.Append(line, at, m.Index - at);
                at = m.Index + m.Length;
                var value = m.Value.Normalize(NormalizationForm.FormKC);
                bool keep;
                if (m.Index > 0 && IsLatin(line[m.Index - 1])) keep = names.Contains(NameAt(line, m).Normalize(NormalizationForm.FormKC));
                else keep = numbers.Contains(value) || (value.EndsWith('%') && numbers.Contains(value[..^1]));
                if (keep) output.Append(m.Value);
                else
                {
                    output.Append(HiddenNumber);
                    hidden++;
                }
            }

            output.Append(line, at, line.Length - at);
            lines[i] = output.ToString();
        }

        return (string.Join("\n", lines), hidden);

        static bool IsLatin(char c) => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= 'Ａ' and <= 'Ｚ') or (>= 'ａ' and <= 'ｚ');

        static string NameAt(string s, Match m)
        {
            var from = m.Index;
            while (from > 0 && IsLatin(s[from - 1])) from--;
            return s[from..(m.Index + m.Length)];
        }
    }

    private static readonly Regex ListLine = new(@"^\s*(?:[-*+•·]|\d{1,2}[.)、])\s+(?<text>.+?)\s*$", RegexOptions.Compiled);

    /// <summary>R29: drop list lines that only repeat a word of the format example and are not in the passage.</summary>
    public static string DropExampleLines(string modelText, string region)
    {
        var lines = (modelText ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var kept = lines.Where(line =>
        {
            var m = ListLine.Match(line);
            if (!m.Success) return true;
            var text = m.Groups["text"].Value.Trim().Trim('*', '_', '`').Trim();
            var copied = ExampleWords.FirstOrDefault(w => string.Equals(w, text, StringComparison.OrdinalIgnoreCase));
            return copied is null || (region ?? string.Empty).Contains(copied, StringComparison.OrdinalIgnoreCase);
        });
        return string.Join("\n", kept).Trim();
    }
}
