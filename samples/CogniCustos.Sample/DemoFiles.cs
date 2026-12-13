using System.Globalization;
using SkiaSharp;

namespace CogniCustos.Sample;

/// <summary>
/// Design 35, E1 step 2: the made-up files the demo uses, drawn with SkiaSharp so the package needs
/// nothing else. Every name, course and room is invented; dates are relative to the day it runs.
/// </summary>
internal static class DemoFiles
{
    public const string CoursePlan = "ABC123_Course_Plan.pdf";
    public const string LectureNotes = "ABC123_第7讲_用例图.pdf";
    public const string NoticePng = "notice.png";
    public const string NoticeTxt = "notice.txt";

    // A4 in points
    private const float PageW = 595, PageH = 842, Margin = 56;

    /// <summary>The two lines of the notice picture; both dates fall after tomorrow (next Wednesday, next Friday).</summary>
    public static string[] NoticeLines(DateTime today)
    {
        var wed = NextAfter(today.AddDays(1), DayOfWeek.Wednesday);
        var fri = NextAfter(today.AddDays(1), DayOfWeek.Friday);
        return
        [
            $"ABC214 Lab test, {Day(wed)}, 16:30–17:30, Lab 2",
            $"Group presentation, {Day(fri)}, 16:30–18:00, Room 108",
        ];
    }

    /// <summary>The first day strictly after <paramref name="after"/> that falls on <paramref name="day"/>.</summary>
    public static DateTime NextAfter(DateTime after, DayOfWeek day)
    {
        var d = after.Date.AddDays(1);
        while (d.DayOfWeek != day) d = d.AddDays(1);
        return d;
    }

    private static string Day(DateTime d) => d.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);

    public static IReadOnlyList<string[]> CoursePlanPages() =>
    [
        [
            "# ABC123 Systems Analysis and Design",
            "## Course plan (made-up demo document)",
            "",
            "Course description",
            "This course introduces the analysis and design of information systems:",
            "requirements, use case modelling, activity diagrams, class diagrams and",
            "the system development life cycle.",
            "",
            "Learning outcomes",
            "1. Elicit and document functional and non-functional requirements.",
            "2. Model a system with use case and activity diagrams.",
            "3. Compare development life cycle models for a given project.",
            "",
            "Weekly schedule",
            "Weeks 1-2   Requirements and stakeholders",
            "Weeks 3-4   Use case diagrams and use case descriptions",
            "Week 5      Activity diagrams",
            "Weeks 6-7   Class diagrams",
            "Weeks 8-10  Life cycle models and project planning",
            "Weeks 11-13 Design review and group project",
        ],
        [
            "# Assessment",
            "",
            "Assignment 1   individual report        due Week 6     15%",
            "Test 1         in Week 9, covers Weeks 1-7          20%",
            "Assignment 2   group project            due Week 12    25%",
            "Final exam     all topics                              40%",
            "",
            "Late work loses 10% of the mark per day.",
            "Assignment and test dates are given as teaching weeks only;",
            "the exact days are announced in class.",
        ],
    ];

    public static IReadOnlyList<string[]> LectureNotePages() =>
    [
        [
            "# ABC123 第 7 讲：用例图",
            "## 讲义（演示用，内容是编的）",
            "",
            "用例图描述参与者和系统之间的交互。",
            "参与者在系统边界之外，可以是人，也可以是别的系统。",
            "用例画成椭圆，放在表示系统边界的矩形里面。",
            "每个用例对应参与者想达成的一个目标。",
        ],
        [
            "# 用例之间的关系",
            "",
            "包含（include）：一个用例总会调用另一个用例。",
            "例：「借书」总会包含「验证读者身份」。",
            "",
            "扩展（extend）：只在满足条件时插入的行为。",
            "例：「还书」在逾期时扩展出「缴纳罚款」。",
            "",
            "泛化：子用例或子参与者继承父的行为，再加上自己的。",
            "例：「网上付款」和「现场付款」都是「付款」的泛化子用例。",
        ],
        [
            "# 小结和练习",
            "",
            "画用例图的步骤：先找参与者，再找每个参与者的目标，",
            "然后画系统边界，最后补上用例之间的关系。",
            "",
            "练习：为学校图书馆画一张用例图，",
            "至少包括借书、还书、续借三个用例。",
        ],
    ];

    /// <summary>
    /// One made-up page on organisational behaviour for the merge point 2 microphone retest (待定 「麦克风第 5 句」):
    /// written next to the others but not put into the knowledge base; the tester imports it and reads the
    /// question aloud in close reading.
    /// </summary>
    public const string OrgBehaviour = "ABC310_Organisational_Behaviour.pdf";

    public static IReadOnlyList<string[]> OrgBehaviourPages() =>
    [
        [
            "# ABC310 Week 4: Working in groups",
            "## Lecture handout (made up for the demo)",
            "",
            "Groupthink: members of a close group agree too quickly because they want",
            "to keep the peace. Doubts are not said aloud, so weak ideas go unchallenged.",
            "",
            "Task Force: a small team formed for one clear job and a fixed time.",
            "Members come from different units and the team ends when the job is done.",
            "",
            "Planning: deciding the goal, the steps, who does each step and by when,",
            "before the work starts. A good plan also says how progress is checked.",
            "",
            "Groupthink vs Task Force: Groupthink is a way a group thinks badly;",
            "a Task Force is a way to organise people. A Task Force can still fall",
            "into Groupthink if nobody is asked to question its plan.",
        ],
    ];

    /// <summary>Writes all four files into <paramref name="folder"/>; returns their paths.</summary>
    public static IReadOnlyList<string> WriteAll(string folder, DateTime today)
    {
        Directory.CreateDirectory(folder);
        var plan = Path.Combine(folder, CoursePlan);
        var notes = Path.Combine(folder, LectureNotes);
        WritePdf(plan, CoursePlanPages(), cjk: false);
        WritePdf(notes, LectureNotePages(), cjk: true);
        var lines = NoticeLines(today);
        var png = Path.Combine(folder, NoticePng);
        WriteNoticePng(png, lines);
        var txt = Path.Combine(folder, NoticeTxt);
        File.WriteAllText(txt, string.Join("\r\n", lines) + "\r\n", new System.Text.UTF8Encoding(false));
        var ob = Path.Combine(folder, OrgBehaviour);
        WritePdf(ob, OrgBehaviourPages(), cjk: false);
        return [plan, notes, png, txt, ob];
    }

    private static SKTypeface Face(bool cjk, bool bold)
    {
        var style = bold ? SKFontStyle.Bold : SKFontStyle.Normal;
        var names = cjk ? new[] { "Microsoft YaHei", "SimHei", "SimSun" } : new[] { "Arial", "Segoe UI" };
        foreach (var n in names)
        {
            var face = SKTypeface.FromFamilyName(n, style);
            if (face is not null && string.Equals(face.FamilyName, n, StringComparison.OrdinalIgnoreCase)) return face;
        }

        // last resort: whatever face the system has for a CJK character (or the default)
        return (cjk ? SKFontManager.Default.MatchCharacter('用') : null) ?? SKTypeface.Default;
    }

    private static void WritePdf(string path, IReadOnlyList<string[]> pages, bool cjk)
    {
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream);
        using var body = new SKFont(Face(cjk, false), 12);
        using var h1 = new SKFont(Face(cjk, true), 18);
        using var h2 = new SKFont(Face(cjk, false), 14);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var grey = new SKPaint { Color = new SKColor(0x55, 0x55, 0x55), IsAntialias = true };
        for (var p = 0; p < pages.Count; p++)
        {
            var canvas = doc.BeginPage(PageW, PageH);
            var y = Margin + 18;
            foreach (var raw in pages[p])
            {
                var (font, paint, text, gap) = raw.StartsWith("# ", StringComparison.Ordinal) ? (h1, ink, raw[2..], 28f)
                    : raw.StartsWith("## ", StringComparison.Ordinal) ? (h2, grey, raw[3..], 24f)
                    : (body, ink, raw, 19f);
                if (text.Length > 0) canvas.DrawText(text, Margin, y, SKTextAlign.Left, font, paint);
                y += text.Length == 0 ? 10 : gap;
            }

            canvas.DrawText($"{p + 1} / {pages.Count}", PageW - Margin, PageH - 30, SKTextAlign.Right, body, grey);
            doc.EndPage();
        }

        doc.Close();
    }

    private static void WriteNoticePng(string path, string[] lines)
    {
        using var font = new SKFont(Face(false, false), 30);
        var width = (int)Math.Ceiling(lines.Max(l => font.MeasureText(l))) + 80;
        var height = 60 + lines.Length * 46;
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
        {
            canvas.Clear(SKColors.White);
            for (var i = 0; i < lines.Length; i++)
                canvas.DrawText(lines[i], 40, 60 + i * 46, SKTextAlign.Left, font, ink);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }
}
