using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Fable 12-19 (pending list line 1294): what the window shows for a stored title. The words the program puts around a title
/// when it stores one are interface words, so the window shows them in the interface language of now; the stored title is not
/// changed, and what the student, a mail, the portal or a model wrote stays as it was stored (plan A4 and design 39 R2 keep
/// the content; this is about the program's own frame around it). Only four whole formats are read, in either language:
/// <list type="number">
/// <item>a mail's category and colon at the start, the five of <see cref="InfoPoller.BucketLabel"/> ("考试：", "Exam: ");</item>
/// <item>a study plan block's prefix at the start ("复习：", "做：", "Revise: ", "Work on: ");</item>
/// <item>the place at the end, the two forms <see cref="PlannerTools.SplitPlace"/> reads ("（地点：X）", " (place: X)");</item>
/// <item>a proposal's origin at the start ("来自图片的安排：", "来自对话的安排：", "来自粘贴的原文的安排：", "新增任务：" and their English).</item>
/// </list>
/// 12-23 (the user: no Chinese may be left on an English screen): two more of the program's own starts, the same way: a task made
/// from a mail that wants a reply ("回复：", "Reply: "), and the starts of a card's own title (<see cref="ShowCard"/>).
/// Nothing else in the title is touched. A known edge: a student's own title in one of these shapes ("作业：第三章") is shown in
/// the interface language too, since a calendar entry keeps no record of where its title came from (post-course: keep the
/// category, the place and the origin as their own fields).
/// </summary>
public static class StoredTitles
{
    /// <summary>A mail's five categories (<see cref="InfoPoller.BucketLabel"/> with its colon).</summary>
    private static readonly (string Zh, string En)[] Categories =
        [("考试：", "Exam: "), ("行政：", "Admin: "), ("活动：", "Event: "), ("作业：", "Assignment: "), ("通知：", "Notice: ")];

    /// <summary>A study plan block's two prefixes (StudyPlanner.StudyPrefixes).</summary>
    private static readonly (string Zh, string En)[] Study = [("复习：", "Revise: "), ("做：", "Work on: ")];

    /// <summary>A task made from a mail that wants a reply (Mail.Reply.TaskTitle in the language files); the mail's subject follows as the mail wrote it.</summary>
    private static readonly (string Zh, string En) Reply = ("回复：", "Reply: ");

    /// <summary>What may stand after a study prefix: the start of the task the block is for ("做：考试：Quiz 2", "做：回复：…").</summary>
    private static readonly (string Zh, string En)[] AfterStudy = [.. Categories, Reply];

    /// <summary>The fixed starts, Chinese and English, in the order they are tried (the checks look for them too).</summary>
    private static readonly (string Zh, string En)[] Starts =
    [
        .. Categories, .. Study, Reply,
        ("来自图片的安排：", "From a picture: "), ("来自对话的安排：", "From the chat: "), ("来自粘贴的原文的安排：", "From pasted text: "),
        ("新增任务：", "Add task: "),
    ];

    /// <summary>
    /// The starts only a card's own title has (the proposal's title, not the title it writes): a task or a calendar entry of the
    /// student's that begins with one of these words is not read this way.
    /// </summary>
    private static readonly (string Zh, string En)[] CardStarts =
    [
        ("新增计划：", "Plan: "), ("收进知识库：", "Add to the knowledge base: "), ("下载课件：", "Download material: "),
        ("门户上找不到了：", "Gone from the portal: "), ("时间有变化：", "Time changed: "), ("时间对不上：", "Dates differ: "), ("新增：", "New: "),
        ("修改日程：", "Change: "), ("修改任务：", "Change task: "),
        ("取消了：", "Called off: "), ("推迟了：", "Put off: "), ("换了上课链接：", "New class link: "), ("改期：", "Moved: "), // design 48, 4-4
    ];

    /// <summary>A card that marks a task done names it by number and title (BuiltinTools, task.complete).</summary>
    private static readonly Regex Complete = new(@"^(?:完成任务|Complete task|Siapkan tugas) #(?<id>\d+)(?:：|: )", RegexOptions.CultureInvariant);

    /// <summary>The small tags a mail's or a web page's card is stored with (InfoPoller).</summary>
    private static readonly (string Zh, string En)[] Tags = [("重要通知", "Important notice"), ("重要发件人", "Important sender"), ("重要邮件", "Important mail")];

    /// <summary>The Malay of each English word above (design 49): a card made while the interface is Malay is stored with it, and a Malay window shows it.</summary>
    private static readonly Dictionary<string, string> InMalay = new(StringComparer.Ordinal)
    {
        ["Exam: "] = "Peperiksaan: ", ["Admin: "] = "Pentadbiran: ", ["Event: "] = "Acara: ", ["Assignment: "] = "Tugasan: ", ["Notice: "] = "Notis: ",
        ["Revise: "] = "Ulang kaji: ", ["Work on: "] = "Kerjakan: ", ["Reply: "] = "Balas: ",
        ["From a picture: "] = "Daripada gambar: ", ["From the chat: "] = "Daripada sembang: ", ["From pasted text: "] = "Daripada teks yang ditampal: ",
        ["Add task: "] = "Tambah tugas: ", ["Plan: "] = "Pelan: ", ["Add to the knowledge base: "] = "Tambah ke dalam pangkalan pengetahuan: ",
        ["Download material: "] = "Muat turun bahan: ", ["Gone from the portal: "] = "Tiada lagi di portal: ", ["Time changed: "] = "Masa berubah: ",
        ["Dates differ: "] = "Tarikh berbeza: ", ["New: "] = "Baharu: ", ["Change: "] = "Ubah: ", ["Change task: "] = "Ubah tugas: ",
        ["Important notice"] = "Notis penting", ["Important sender"] = "Pengirim penting", ["Important mail"] = "E-mel penting",
        ["Called off: "] = "Dibatalkan: ", ["Put off: "] = "Ditangguhkan: ", ["New class link: "] = "Pautan kelas baharu: ", ["Moved: "] = "Dialihkan: ",
        [" (place: "] = " (tempat: ", ["Complete task #"] = "Siapkan tugas #",
    };

    private static string Interface => PromptLanguage.Malay ? "ms" : PromptLanguage.Code;

    private static string Word((string Zh, string En) format, string language) =>
        language == "zh" ? format.Zh : language == "ms" && InMalay.TryGetValue(format.En, out var malay) ? malay : format.En;

    /// <summary>Every fixed start, Chinese and English.</summary>
    public static IReadOnlyList<(string Zh, string En)> Formats => Starts;

    /// <summary>Every fixed start of a card's own title, Chinese and English.</summary>
    public static IReadOnlyList<(string Zh, string En)> CardFormats => CardStarts;

    /// <summary>Every stored tag, Chinese and English.</summary>
    public static IReadOnlyList<(string Zh, string En)> TagFormats => Tags;

    /// <summary>A stored title as the window shows it now: the four fixed formats in the interface language, the rest as stored.</summary>
    public static string Show(string? stored) => Show(stored, Interface);

    /// <summary>A stored title with the four fixed formats in English (<paramref name="english"/>) or Chinese, the rest as stored.</summary>
    public static string Show(string? stored, bool english) => Show(stored, english ? "en" : "zh");

    /// <summary>A stored title with the four fixed formats in the language given ("zh", "en", "ms"), the rest as stored.</summary>
    public static string Show(string? stored, string language)
    {
        if (string.IsNullOrEmpty(stored)) return stored ?? string.Empty;
        var head = new StringBuilder();
        var rest = stored;
        // one start; after a study prefix a mail's category may follow (a block for a task a mail made: "做：考试：Quiz 2").
        // Nothing after that is read: "通知：Notice: …" keeps the subject's own "Notice: " as the mail wrote it.
        if (Take(ref rest, Starts, language, head) is { } first && Study.Contains(first)) Take(ref rest, AfterStudy, language, head);

        var (title, place) = PlannerTools.SplitPlace(rest);
        if (place is not null) rest = language == "ms" ? $"{title} (tempat: {place})" : PlannerTools.TitleWithPlace(title, place, language == "en");
        return head.Append(rest).ToString();
    }

    /// <summary>
    /// A card's own stored title as the window shows it now ("完成任务 #5：Quiz 1", "收进知识库：Lecture notes"), for a card whose
    /// change has no title of its own; any other title as <see cref="Show(string?)"/>.
    /// </summary>
    public static string ShowCard(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return stored ?? string.Empty;
        if (Complete.Match(stored) is { Success: true } done)
        {
            var id = done.Groups["id"].Value;
            return (Word(("完成任务 #", "Complete task #"), Interface) + id + (Interface == "zh" ? "：" : ": ")) + Show(stored[done.Length..]);
        }

        var (head, rest) = (new StringBuilder(), stored);
        return Take(ref rest, CardStarts, Interface, head) is null ? Show(stored) : head.Append(rest).ToString();
    }

    /// <summary>A stored tag of a mail's or a web page's card in the interface language; any other tag as it is.</summary>
    public static string? Tag(string? stored)
    {
        foreach (var tag in Tags)
            if (stored == tag.Zh || stored == tag.En || stored == InMalay[tag.En]) return Word(tag, Interface);
        return stored;
    }

    /// <summary>
    /// A stored title with the name after its fixed start changed, when that whole name is one of <paramref name="names"/>: the
    /// samples follow the interface language, and so does what the program made from one ("做：示例：…", "完成任务 #1：示例：…"). The
    /// start stays as it is stored (<see cref="Show(string?)"/> takes care of it); a name with anything more or less in it is the student's.
    /// </summary>
    public static string Renamed(string stored, IReadOnlyDictionary<string, string> names)
    {
        var rest = stored;
        var skipped = new StringBuilder();
        if (Complete.Match(rest) is { Success: true } done) rest = rest[done.Length..];
        else if (Take(ref rest, [.. Starts, .. CardStarts], "en", skipped) is { } first && Study.Contains(first)) Take(ref rest, AfterStudy, "en", skipped);
        return names.TryGetValue(rest, out var name) ? stored[..^rest.Length] + name : stored;
    }

    /// <summary>
    /// A new title cut to <paramref name="room"/> characters after its fixed start, not with it: "回复：" and "Reply: " are not the same length, so the same mail's task
    /// was cut at two places and offered twice once the language was switched (review 12-24).
    /// </summary>
    public static string Clipped(string title, int room, Func<string, int, string> clip)
    {
        var rest = title;
        Take(ref rest, Starts, "en", new StringBuilder());
        return title[..^rest.Length] + clip(rest, room);
    }

    /// <summary>
    /// What a word typed in the search box stands for when it is part of the program's own words around a title: the same words as stored in the other language
    /// ("Revise" finds what is stored as "复习：Quiz 1", which is shown as "Revise: Quiz 1").
    /// </summary>
    public static IReadOnlyList<string> StoredFor(string word)
    {
        var shown = Interface;
        return word.Trim().Length < 2 ? [] : Starts.Concat(CardStarts).Append(("（地点：", " (place: ")).Append(("完成任务 #", "Complete task #"))
            .Where(f => Word(f, shown).Contains(word.Trim(), StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => new[] { "zh", "en", "ms" }.Where(l => l != shown).Select(l => l == "zh" ? f.Item1 : Word(f, l).Trim())).Distinct().ToList();
    }

    /// <summary>The first of <paramref name="formats"/> at the start of <paramref name="rest"/>, in either language, written in the language asked for.</summary>
    private static (string Zh, string En)? Take(ref string rest, IReadOnlyList<(string Zh, string En)> formats, string language, StringBuilder head)
    {
        foreach (var format in formats)
        {
            var length = rest.StartsWith(format.Zh, StringComparison.Ordinal) ? format.Zh.Length
                : rest.StartsWith(format.En, StringComparison.Ordinal) ? format.En.Length
                : rest.StartsWith(Word(format, "ms"), StringComparison.Ordinal) ? Word(format, "ms").Length : 0;
            if (length == 0) continue;
            head.Append(Word(format, language));
            rest = rest[length..];
            return format;
        }

        return null;
    }

    /// <summary>
    /// The title to store after an edit box that was filled with <see cref="Show(string?)"/>: when the student left it as shown,
    /// the stored title as it was (comparing with what was shown, not with what is stored, so that opening and saving does not
    /// count as a new name); otherwise what is in the box.
    /// </summary>
    public static string Saved(string edited, string stored) =>
        string.Equals(edited.Trim(), Show(stored).Trim(), StringComparison.Ordinal) ? stored : edited;
}
