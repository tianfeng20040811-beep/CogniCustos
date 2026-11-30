using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// A colour the student chose for a subject: every task whose name contains
/// <paramref name="Subject"/> (any case) is drawn in colour <paramref name="Hue"/> (1 to
/// <see cref="PlanColors.Count"/>, the tokens PlanHue1.. and PlanTint1..).
/// </summary>
public sealed record SubjectColor(string Subject, int Hue);

/// <summary>
/// Task colours on the study plan. The student's choices come first (by subject; the longest
/// matching subject wins), then automatic colours for the rest, taken from the colours no subject
/// holds, so a subject keeps its colour from one plan to the next. Red is not among them: it means
/// deadlines and problems.
/// </summary>
public static class PlanColors
{
    /// <summary>
    /// How many task colours there are. With more subjects than this in one plan the colours are
    /// used again; every block and every legend chip still says its name, so nothing is mixed up.
    /// </summary>
    public const int Count = 12;

    /// <summary>The order automatic colours are handed out in: the most distinct first.</summary>
    private static readonly int[] AutoOrder = [1, 2, 3, 4, 5, 6, 9, 11, 12, 10, 7, 8];

    /// <summary>The colour of every task: <c>task key → hue</c>.</summary>
    public static IReadOnlyDictionary<string, int> Assign(IReadOnlyList<PlanTask> tasks, IReadOnlyList<SubjectColor>? choices)
    {
        choices ??= [];
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var task in tasks)
            if (Match(task.Title, choices) is { } choice) result[task.Key] = Clamp(choice.Hue);

        var claimed = choices.Select(c => Clamp(c.Hue)).ToHashSet();
        var taken = new HashSet<int>(result.Values);
        var turn = 0;
        foreach (var task in tasks)
        {
            if (result.ContainsKey(task.Key)) continue;
            // a colour no subject holds and nothing here uses; then one nothing here uses; then the
            // one used least so far (more subjects than colours: they repeat as evenly as they can)
            var hue = AutoOrder.FirstOrDefault(h => !claimed.Contains(h) && !taken.Contains(h));
            if (hue == 0) hue = AutoOrder.FirstOrDefault(h => !taken.Contains(h));
            if (hue == 0)
            {
                var uses = result.Values.GroupBy(h => h).ToDictionary(g => g.Key, g => g.Count());
                hue = AutoOrder.OrderBy(h => uses.GetValueOrDefault(h)).ThenBy(h => Array.IndexOf(AutoOrder, h)).First();
                turn++;
            }
            result[task.Key] = hue;
            taken.Add(hue);
        }

        return result;
    }

    /// <summary>The student's choice that covers this task name, if any (the longest subject wins).</summary>
    public static SubjectColor? Match(string title, IReadOnlyList<SubjectColor>? choices) =>
        (choices ?? [])
            .Where(c => c.Subject.Trim().Length > 0 && title.Contains(c.Subject.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => c.Subject.Trim().Length)
            .FirstOrDefault();

    private static int Clamp(int hue) => hue < 1 || hue > Count ? 1 : hue;

    // a course code or an abbreviation: "SAD", "SDLC", "AKP202w", "CAT304"
    private static readonly Regex Code = new(@"\b(?:[A-Za-z]*[A-Z][A-Za-z]*[A-Z][A-Za-z]*|[A-Za-z]{2,}\d{2,}[A-Za-z]?)\b",
        RegexOptions.CultureInvariant);

    // words that say what to do, not which subject: they are taken off the name
    private static readonly Regex ChineseWork = new(
        @"^(?:读|看|交|写|做|复习|预习|准备|完成|背|整理|提交|上交)\s*|第\s*[0-9一二三四五六七八九十]+\s*[讲章节课周]|期中|期末|小测|测验|考试|测试|大作业|作业|小组报告|报告|论文|项目|实验|演示|讲座|课程|笔记",
        RegexOptions.CultureInvariant);

    private static readonly Regex EnglishWork = new(
        @"^(?:read|hand in|revise|review|prepare|finish|submit|write|do|study)\s+|\b(?:quiz|exam|test|midterm|final|report|group|project|lecture|chapter|assignment|essay|presentation|lab|notes|homework)\b(?:\s*\d+)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A first guess at the subject a task belongs to, for the colour panel (the student can edit
    /// it): a course code or abbreviation in the name ("交 SDLC 小组报告" → "SDLC"), else the name
    /// without the words about the work ("组织行为学测验" → "组织行为学"), else the whole name.
    /// </summary>
    public static string GuessSubject(string title)
    {
        var name = title.Trim();
        if (Code.Match(name) is { Success: true } code) return code.Value;

        var core = EnglishWork.Replace(ChineseWork.Replace(name, " "), " ");
        core = Regex.Replace(core, @"\s+", " ").Trim(' ', '·', '-', ':', '：', ',', '，');
        return core.Length >= 2 ? core : name;
    }
}
