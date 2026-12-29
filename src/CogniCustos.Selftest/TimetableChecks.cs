using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-2: a week's timetable from the words of a picture and their places: days across, days down, a phone's timetable, and what is no timetable.</summary>
internal static partial class Program
{
    /// <summary>A grid drawn in words: column k begins at 100 + 120k, row r at 100 + 60r; a cell's lines stand 14 apart.</summary>
    private static List<PlacedText> GridOf(string[] columns, string[] rows, (int Column, int Row, int Rows, string Text)[] cells, bool edges = true, bool changedOver = false)
    {
        var made = new List<PlacedText>();
        void Put(double x, double y, double top, double bottom, double left, double right, string text)
        {
            var lines = text.Split('/');
            for (var i = 0; i < lines.Length; i++)
            {
                var wide = lines[i].Sum(c => c >= 0x2E80 ? 12 : 7);
                var t = changedOver ? new PlacedText(lines[i], y, x + 14 * i, y + wide, x + 14 * i + 11) { Left = top, Right = bottom, Top = left, Bottom = right }
                    : new PlacedText(lines[i], x, y + 14 * i, x + wide, y + 14 * i + 11) { Left = left, Right = right, Top = top, Bottom = bottom };
                made.Add(edges ? t : t with { Left = t.X0, Right = t.X1, Top = t.Y0, Bottom = t.Y1 });
            }
        }

        for (var k = 0; k < columns.Length; k++) if (columns[k].Length > 0) Put(130 + 120 * k, 110, 100, 130, 100 + 120 * k, 215 + 120 * k, columns[k]);
        for (var r = 0; r < rows.Length; r++) Put(110, 150 + 60 * r, 135 + 60 * r, 190 + 60 * r, 100, 215, rows[r]);
        foreach (var c in cells) Put(125 + 120 * c.Column, 145 + 60 * c.Row, 136 + 60 * c.Row, 136 + 60 * (c.Row + c.Rows) - 6, 101 + 120 * c.Column, 214 + 120 * c.Column, c.Text);
        return made;
    }

    private static string ClassSaid(TimetableClass c) => $"{c.Day.ToString()[..3]} {c.Start}-{c.End} {c.Title}{(c.Place is { } p ? " @" + p : "")}{(c.Unsure ? " ?" : "")}";

    private static async Task TimetableChecksAsync()
    {
        async Task Same(string name, IReadOnlyList<PlacedText> texts, string problem, params string[] want) => await Check("timetable: " + name, () =>
        {
            var read = TimetableReader.Read(texts);
            var got = read.Classes.Select(ClassSaid).ToList();
            var ok = read.Problem == problem && got.SequenceEqual(want);
            if (!ok) Console.WriteLine($"      problem '{read.Problem}'\n      got  {string.Join("; ", got)}\n      want {string.Join("; ", want)}");
            return Task.FromResult(ok);
        });

        string[] week = ["", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"], hours = ["8:00", "9:00", "10:00", "11:00", "12:00", "1:00", "2:00", "3:00"];
        (int, int, int, string)[] classes = [(1, 0, 2, "ABC123/Data Systems!/DK4"), (1, 5, 1, "ABC205 Tutorial/Room 108"), (2, 2, 2, "XYZ201/Networks/Lab 3"), (3, 0, 1, "ABC101 Calculus/DK1"), (4, 6, 2, "ABC230 Workshop/Lab 2"), (5, 3, 1, "ABC123 Lab/Lab 5")];
        string[] read = ["Mon 08:00-10:00 ABC123 Data Systems @DK4", "Mon 13:00-14:00 ABC205 Tutorial @Room 108", "Tue 10:00-12:00 XYZ201 Networks @Lab 3", "Wed 08:00-09:00 ABC101 Calculus @DK1", "Thu 14:00-16:00 ABC230 Workshop @Lab 2", "Fri 11:00-12:00 ABC123 Lab @Lab 5"];
        await Same("weekdays across the top, the hours down the side go past noon without am or pm", GridOf(week, hours, classes), "", read);
        await Same("weekdays down the side", GridOf(week, hours, classes, changedOver: true), "", read);
        await Same("a phone's timetable: 周一 to 周五, each period a start over an end, rooms behind @, one class not this week",
            GridOf(["", "周一", "周二", "周三", "周四", "周五"], ["08:00/08:45", "08:55/09:40", "10:00/10:45", "10:55/11:40", "14:00/14:45", "14:55/15:40"],
                [(1, 0, 2, "数据结/构/@东2-30/2"), (3, 2, 2, "大学英/语/@外语楼/402"), (4, 4, 2, "计算机/网络实/验/@机房B4"), (5, 0, 2, "[非本周]/形势与/政策/@大礼堂")]), "",
            "Mon 08:00-09:40 数据结构 @东2-302", "Wed 10:00-11:40 大学英语 @外语楼402", "Thu 14:00-15:40 计算机网络实验 @机房B4", "Fri 08:00-09:40 形势与政策 @大礼堂 ?");
        // 12-24: "一" and "二" alone were not read on a dark phone picture, and all of Monday and Tuesday was left out without a word
        IReadOnlyList<PlacedText> Lost(string[] head, params string[] dates) => [.. GridOf(head, ["08:30/10:05", "10:20/11:55", "14:00/15:35"], [(1, 0, 1, "计算机组成/@东教210"), (2, 1, 1, "编译原理/@信息楼105"), (3, 2, 1, "专业实习/@实训中心/B2"), (4, 0, 1, "操作系统/@信息楼301"), (5, 1, 1, "毛概/@大阶梯1")]),
            .. dates.Select((d, k) => new PlacedText(d, 250 + 120 * k, 124, 275 + 120 * k, 134)).Where(t => t.Text.Length > 0)];
        string[] five = ["Mon 08:30-10:05 计算机组成 @东教210", "Tue 10:20-11:55 编译原理 @信息楼105", "Wed 14:00-15:35 专业实习 @实训中心B2", "Thu 08:30-10:05 操作系统 @信息楼301", "Fri 10:20-11:55 毛概 @大阶梯1"];
        await Same("weekday names that were not read are found by the dates under them", Lost(["", "", "", "三", "四", "五"], "5日", "6日", "7日", "8日", "9日"), "", five);
        await Same("the same over the end of a month", Lost(["", "", "", "三", "四", "五"], "30日", "31日", "1日", "2日", "3日"), "", five);
        await Same("a period's own number beside Monday the 2nd is no Sunday the 1st", [.. Lost(["", "一", "二", "三", "四", "五"], "2日", "3日", "4日", "5日", "6日"), new PlacedText("1", 128, 124, 136, 134)], "", five);
        await Same("without dates a day whose name was lost is asked about, not left out", Lost(["", "", "", "三", "四", "五"]), "header");
        await Same("the hours written in the cells are taken as they are", GridOf(week, ["Morning", "Afternoon"], [(1, 0, 1, "ABC123/9:30 - 11:00/DK4"), (2, 1, 1, "XYZ201/2:00pm-4:00pm/Lab 3")]), "",
            "Mon 09:30-11:00 ABC123 @DK4", "Tue 14:00-16:00 XYZ201 @Lab 3");
        await Same("a school's own page: the weeks with their odd half, the periods and the teacher are no part of the name",
            GridOf(["", "星期一", "星期二", "星期三", "星期四", "星期五"], ["第1-2节/08:00-09:35", "第3-4节/09:55-11:30"],
                [(1, 0, 1, "高等数学A/1-16周/王老师/教1-203"), (2, 1, 1, "体育/1-16周(单周)/孙老师/田径场"), (4, 1, 1, "大学物理实验/(3-4节)3-14周(双)/李老师/理科楼512")]), "",
            "Mon 08:00-09:35 高等数学A @教1-203", "Tue 09:55-11:30 体育 @田径场", "Thu 09:55-11:30 大学物理实验 @理科楼512");
        // 12-24, a faculty's real page: the hours over the columns, a year in the title, and several classes of one hour under each other, each in its own box
        string[] heads = ["8.0 am", "9. 00 am", "10.00 am", "11.00 am", "12.00 pm", "2.00pm", "3.00 pm", "8.00 pm"];
        PlacedText Box(int day, int half, int from, int many, double line, string text) =>
            new(text, 145 + 60 * from, 125 + 120 * day + 30 * half + line, 145 + 60 * from + 7 * text.Length, 136 + 120 * day + 30 * half + line) { Left = 136 + 60 * from, Right = 130 + 60 * (from + many), Top = 123 + 120 * day + 30 * half, Bottom = 151 + 120 * day + 30 * half };
        await Same("a faculty's page: only starting hours, a year in the title is none, two classes at one hour stay two",
            [.. GridOf(week, heads, [(2, 7, 1, "ABC300/DK2")], changedOver: true), new PlacedText("TIMETABLE SEMESTER 1, SESSION 2024/2025", 300, 40, 620, 56),
                Box(1, 0, 2, 2, 0, "ABC204"), Box(1, 0, 2, 2, 14, "BT148"), Box(1, 1, 2, 2, 0, "ABC402"), Box(1, 1, 2, 2, 14, "DK5"), Box(4, 0, 5, 2, 0, "ABC231"), Box(4, 0, 5, 2, 14, "DK5")], "",
            "Mon 10:00-12:00 ABC204 @BT148", "Mon 10:00-12:00 ABC402 @DK5", "Tue 20:00-21:00 ABC300 @DK2", "Thu 14:00-16:00 ABC231 @DK5");
        // the same page: Monday has four rows of classes and Tuesday one, and the fourth row stands nearer to Tuesday's name than to Monday's
        PlacedText Row(string text, double x, double y, double left, double right, double top, double bottom) => new(text, x, y, x + 7 * text.Length, y + 11) { Left = left, Right = right, Top = top, Bottom = bottom };
        await Same("days of different height: a row goes with the day whose cell it stands beside",
            [Row("8.00 am", 210, 20, 200, 300, 10, 38), Row("9.00 am", 310, 20, 300, 400, 10, 38), Row("10.00 am", 410, 20, 400, 500, 10, 38),
                Row("MONDAY", 110, 94, 100, 198, 40, 160), Row("TUESDAY", 110, 174, 100, 198, 162, 200), Row("WEDNESDAY", 110, 214, 100, 198, 202, 240), Row("THURSDAY", 110, 254, 100, 198, 242, 280),
                Row("ABC101", 210, 44, 201, 299, 41, 69), Row("ABC102", 210, 74, 201, 299, 71, 99), Row("ABC103", 210, 104, 201, 299, 101, 129), Row("ABC104", 210, 133, 201, 299, 131, 159), Row("DK4", 210, 147, 201, 299, 131, 159),
                Row("ABC201", 310, 174, 301, 499, 163, 199), Row("ABC401", 410, 254, 401, 499, 243, 279)], "",
            "Mon 08:00-09:00 ABC101", "Mon 08:00-09:00 ABC102", "Mon 08:00-09:00 ABC103", "Mon 08:00-09:00 ABC104 @DK4", "Tue 09:00-11:00 ABC201", "Thu 10:00-11:00 ABC401");
        await Same("\"08:00-08: 45\" is a whole period, and an evening that says only when it begins keeps its class, to be looked at",
            GridOf(["", "星期一", "星期二", "星期三", "星期四", "星期五"], ["08:00-08: 45", "08:50-09:35", "09:55-10:40", "10: 45-11:30", "18: 30-"], [(1, 0, 2, "大学英语"), (2, 2, 2, "光学"), (3, 4, 1, "天文选修"), (5, 1, 1, "电磁学")]), "",
            "Mon 08:00-09:35 大学英语", "Tue 09:55-11:30 光学", "Wed 18:30-19:15 天文选修 ?", "Fri 08:50-09:35 电磁学");
        await Same("small print and the notes under the table: a code and a room are whole again, notes are no classes, two classes taking turns in one cell are to be looked at",
            [.. GridOf(week, ["08:00-09:00", "09:00-10:00", "10:00-11:00"], [(1, 0, 1, "ABc205 Design/Ro0m 12"), (2, 1, 1, "数据结构/1-9周/操作系统/10-17周")]), new PlacedText("注：1.本学期上课时间从2025.9.1-2025.12.28，共17周。", 105, 330, 480, 344),
                new PlacedText("3.2025.12.29-2026.1.11停课考试。", 105, 350, 330, 364), new PlacedText("4.素质教育由各学院统筹安排。", 105, 370, 320, 384)], "",
            "Mon 08:00-09:00 ABC205 Design @Room 12", "Tue 09:00-10:00 数据结构 操作系统 ?");
        await Same("only the numbers of the periods: that there are no hours is said, a date in the notes is none",
            [.. GridOf(["", "星期一", "星期二", "星期三", "星期四", "星期五"], ["1", "2", "3"], [(1, 0, 1, "生物化学/309"), (2, 1, 1, "生理学/402"), (4, 0, 2, "体育课")]), new PlacedText("3.2025.12.29-2026.1.11停课考试。", 105, 350, 330, 364)], "times");
        await Check("timetable: \"1-16周(单周)\" and \"3-14周(双)\" keep their half", () =>
        {
            var made = TimetableReader.Read(GridOf(["", "周一", "周二", "周三"], ["08:00-09:35", "09:55-11:30"], [(1, 0, 1, "体育/1-16周(单周)"), (2, 1, 1, "物理实验/(3-4节)3-14周(双)"), (3, 0, 1, "英语/1-8周/10-12周")])).Classes;
            string On(TimetableClass c) => string.Join(",", Enumerable.Range(1, 16).Where(w => TimetableReader.WeeksOn(c.Weeks)?.Invoke(w) == true));
            Console.WriteLine("      " + string.Join("; ", made.Select(c => $"{c.Title} [{c.Weeks}] {On(c)}")));
            return Task.FromResult(made.Select(On).SequenceEqual(["1,3,5,7,9,11,13,15", "4,6,8,10,12,14", "1,2,3,4,5,6,7,8,10,11,12"]));
        });

        // a list, one class a line; its cells may have borders or not
        static List<PlacedText> ListOf(bool edges, params string[] lines) => lines.SelectMany((l, i) => l.Split('|').Select((c, k) => (Text: c.Trim(), X: 20 + 170 * k, Y: 40 + 40 * i)).Where(c => c.Text.Length > 0)
            .Select(c => new PlacedText(c.Text, c.X, c.Y, c.X + c.Text.Sum(x => x >= 0x2E80 ? 12 : 7), c.Y + 11) is var t && edges ? t with { Left = c.X - 6, Right = c.X + 164, Top = c.Y - 14, Bottom = c.Y + 26 } : t)).ToList();
        string[] courses = ["No|Code|Course|Day|Time|Venue|Lecturer", "1|ABC123|Data Systems|Monday|09:00 - 11:00|DK 4|Dr. A. Lee", "2|ABC123|Data Systems (Tutorial)|Wednesday|10:00 - 11:00|BT 205|Mr. B. Ong",
            "3|ABC205|Software Engineering|Monday|14:00 - 16:00|DK 2|Dr. C. Raj", "4|XYZ110|Calculus|Tuesday|08:00 - 10:00|DK 1|Prof. D. Lim", "5|LKM400|English|Friday|08:00 - 10:00|Room 12|Ms. E. Noor"];
        string[] listed = ["Mon 09:00-11:00 ABC123 Data Systems @DK 4", "Mon 14:00-16:00 ABC205 Software Engineering @DK 2", "Tue 08:00-10:00 XYZ110 Calculus @DK 1", "Wed 10:00-11:00 ABC123 Data Systems (Tutorial) @BT 205", "Fri 08:00-10:00 LKM400 English @Room 12"];
        foreach (var edges in new[] { true, false })
            await Same($"a list, one class a line, Monday twice{(edges ? "" : ", no borders")}", ListOf(edges, courses), "", listed);
        await Same("a Chinese list, two weekdays in one line, the start and the end in cells of their own", ListOf(true, "课程|星期|开始|结束|地点", "操作系统|周一、周三|10:20|11:55|信息楼301", "编译原理|周四|14:00|15:35|信息楼105", "体育|周五|15:50|17:25|操场"), "",
            "Mon 10:20-11:55 操作系统 @信息楼301", "Wed 10:20-11:55 操作系统 @信息楼301", "Thu 14:00-15:35 编译原理 @信息楼105", "Fri 15:50-17:25 体育 @操场");
        await Same("a list of exams has its own dates: no week's timetable", ListOf(true, "Exam|Date|Day|Time|Venue", "ABC123|14 Dec 2026|Monday|09:00 - 12:00|Hall A", "ABC205|15 Dec 2026|Tuesday|09:00 - 12:00|Hall B", "XYZ110|17 Dec 2026|Thursday|14:00 - 17:00|Hall A"), "none");
        await Same("a weekday lost in the header: nothing is guessed", GridOf(["", "Monday", "Tuesday", "", "Thursday", "Friday"], hours, classes), "header");
        await Same("no hours anywhere are said to be missing", GridOf(week, ["Block 1", "Block 2"], [(1, 0, 1, "ABC123"), (2, 1, 1, "XYZ201"), (3, 0, 1, "ABC101")]), "times");
        await Same("a list of dated classes is no week's timetable", [.. "Quiz 1 Monday 14 Dec 10:00/Lab Tuesday 15 Dec 14:00/Talk/DK1/Room 3/Bring a laptop/See you".Split('/').Select((l, i) => new PlacedText(l, 20, 20 + 30 * i, 20 + 8 * l.Length, 34 + 30 * i))], "none");
        await Check("timetable: laid out over the weeks, no class on the days off, at most 300", () =>
        {
            var made = TimetableReader.Read(GridOf(week, hours, classes)).Classes;
            var days = TimetableReader.Days(made, new DateTime(2026, 10, 5), new DateTime(2026, 12, 13), [(new DateTime(2026, 11, 23), new DateTime(2026, 11, 29))]);
            var full = TimetableReader.Days(made, new DateTime(2026, 1, 1), new DateTime(2027, 12, 31), []);
            Console.WriteLine($"      {days.Count} entries, {full.Count} at most");
            return Task.FromResult(days.Count == 9 * 6 && days.All(d => d.Date.DayOfWeek == d.Class.Day) && !days.Any(d => d.Date >= new DateTime(2026, 11, 23) && d.Date <= new DateTime(2026, 11, 29)) && full.Count == TimetableReader.MaxDays + 1);   // one more: the list says that it is too long
        });
    }
}
