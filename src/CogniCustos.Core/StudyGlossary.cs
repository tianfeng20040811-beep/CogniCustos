namespace CogniCustos.Core;

/// <summary>
/// One glossary row matched in a question (design 23, R5): what was found, and every saying of the other language.
/// A topic row (T) counts towards coverage; a question row (Q) only orders the passages.
/// </summary>
/// <param name="ToEnglish">The sayings are English (the row was found in Chinese words), else Chinese.</param>
/// <param name="Sayings">English: each saying in its index form, words joined by a space ("mid term"); Chinese: as written.</param>
public sealed record GlossaryGroup(bool Topic, string Found, bool ToEnglish, IReadOnlyList<string> Sayings)
{
    /// <summary>Whether any saying is in the passage: English, every word of it in the passage's index words; Chinese, in the text.</summary>
    public string? FoundIn(string text, ISet<string> words) => ToEnglish
        ? Sayings.FirstOrDefault(s => s.Split(' ').All(words.Contains))
        : Sayings.FirstOrDefault(s => text.Contains(s, StringComparison.Ordinal));

    /// <summary>What the full-text query looks for: the English words, or the two-character pieces of the Chinese sayings.</summary>
    public IEnumerable<string> QueryWords() => ToEnglish
        ? Sayings.SelectMany(s => s.Split(' '))
        : Sayings.SelectMany(s => s.Length <= 2 ? [s] : Enumerable.Range(0, s.Length - 1).Select(i => s.Substring(i, 2)));
}

/// <summary>The rows a question matched, and which of its own search words those rows stand for.</summary>
public sealed record GlossaryMatch(IReadOnlyList<GlossaryGroup> Groups, IReadOnlySet<string> Covered)
{
    public static readonly GlossaryMatch None = new([], new HashSet<string>());

    public bool HasTopic => Groups.Any(g => g.Topic);
}

/// <summary>
/// The Chinese–English glossary of course words (design 23, 4.3). It only widens a search that found nothing; it never
/// decides what the student wants. Rows may be added when a real run shows a gap (noted in the dev log), never removed.
/// </summary>
public static class StudyGlossary
{
    private const string TopicRows = """
        作业 功课 = assignment homework coursework
        测验 小测 小考 = quiz test
        考试 = exam examination test
        期中 = midterm mid+term mid+semester
        期末 = final
        实验 实验课 上机 = lab laboratory practical
        报告 = report
        小组 分组 组队 = group team
        展示 汇报 演讲 = presentation
        项目 = project
        论文 = essay paper
        评分 考核 评估 = assessment evaluation grading marking rubric
        老师 讲师 教授 = lecturer instructor professor
        课程大纲 教学计划 课程计划 大纲 = syllabus course+plan teaching+plan outline
        课表 时间表 = timetable schedule
        辅导课 答疑 = tutorial consultation
        出勤 考勤 点名 = attendance
        教材 课本 参考书 = textbook reference
        格式 模板 = format template
        字数 = word+count word+limit
        抄袭 查重 = plagiarism similarity
        迟交 逾期 = late penalty
        延期 = extension postpone
        不及格 挂科 = fail
        及格 = pass passing
        补考 重考 = resit supplementary
        开卷 = open+book
        闭卷 = closed+book
        选择题 = multiple+choice mcq objective
        简答题 问答题 = short+answer structured
        考试范围 范围 = scope coverage topic
        复习 = revision review
        学习成果 学习目标 = learning+outcome objective
        学分 = credit
        学期 = semester trimester
        办公时间 = office+hour consultation+hour
        需求获取 需求收集 需求调研 = requirements+elicitation requirements+gathering elicitation
        需求 = requirement requirements
        """;

    private const string QuestionRows = """
        截止 什么时候交 几号交 提交 = due deadline submit submission
        第几周 哪一周 哪周 = week
        时间 几点 = time
        日期 几号 哪天 = date day
        地点 在哪 教室 = venue location room hall
        占比 比重 占多少 百分比 = weight weightage percentage percent
        分数 多少分 成绩 = mark score grade
        讲义 课件 幻灯片 笔记 = lecture slide note handout
        章 = chapter
        定义 = definition
        例子 举例 = example
        区别 不同 = difference
        优点 好处 = advantage benefit
        缺点 坏处 = disadvantage drawback limitation
        总结 结论 = summary conclusion
        介绍 简介 概述 = introduction overview
        重点 要点 = key+point main+point important
        课程 这门课 = course subject
        上课 讲座 = class lecture
        题目 习题 练习 = question exercise problem
        """;

    /// <summary>One row: Chinese words as written; English sayings in index form ("mid term").</summary>
    public sealed record Row(bool Topic, IReadOnlyList<string> Chinese, IReadOnlyList<string> English);

    public static IReadOnlyList<Row> Rows { get; } = Parse(TopicRows, true).Concat(Parse(QuestionRows, false)).ToList();

    private static IEnumerable<Row> Parse(string block, bool topic)
    {
        foreach (var raw in block.Split('\n'))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var zh = line[..eq].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var en = line[(eq + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => string.Join(' ', s.Split('+').Select(part => string.Join(' ', SearchTerms.ForIndex(part)))))
                .Where(s => s.Length > 0)
                .ToList();
            yield return new Row(topic, zh, en);
        }
    }

    /// <summary>
    /// The rows found in the sentence (R5). Chinese words by substring, longest first, a place once taken not taken
    /// again ("不及格" is not also "及格"); English by the sentence's index words, every word of a "+" saying present.
    /// <paramref name="fromChinese"/>: look for the Chinese words (giving English sayings); <paramref name="fromEnglish"/>:
    /// the English ones (giving Chinese sayings). Covered: the sentence's own search words a found row stands for.
    /// </summary>
    public static GlossaryMatch Match(string sentence, bool fromChinese, bool fromEnglish)
    {
        var text = sentence ?? string.Empty;
        var groups = new List<GlossaryGroup>();
        var covered = new HashSet<string>(StringComparer.Ordinal);

        if (fromChinese)
        {
            var taken = new bool[text.Length];
            var found = new HashSet<Row>();
            foreach (var (word, row) in Rows.SelectMany(r => r.Chinese.Select(w => (Word: w, Row: r))).OrderByDescending(p => p.Word.Length))
            {
                for (var at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
                {
                    if (Enumerable.Range(at, word.Length).Any(i => taken[i])) continue;
                    for (var i = at; i < at + word.Length; i++) taken[i] = true;
                    if (found.Add(row)) groups.Add(new GlossaryGroup(row.Topic, word, true, row.English));
                }
            }

            // a search word made only of characters the found words took is said by them ("作业", "交", "业截")
            foreach (var term in SearchTerms.ForQuery(text).Where(t => t.All(SearchTerms.IsCjk)))
            {
                for (var at = text.IndexOf(term, StringComparison.Ordinal); at >= 0; at = text.IndexOf(term, at + 1, StringComparison.Ordinal))
                {
                    if (!Enumerable.Range(at, term.Length).All(i => taken[i])) continue;
                    covered.Add(term);
                    break;
                }
            }
        }

        if (fromEnglish)
        {
            var words = SearchTerms.ForIndex(text).ToHashSet(StringComparer.Ordinal);
            var found = new HashSet<Row>();
            foreach (var row in Rows)
            {
                var saying = row.English.FirstOrDefault(s => s.Split(' ').All(words.Contains));
                if (saying is null) continue;
                if (found.Add(row)) groups.Add(new GlossaryGroup(row.Topic, saying, false, row.Chinese));
                foreach (var s in row.English.Where(s => s.Split(' ').All(words.Contains)))
                    foreach (var w in s.Split(' ')) covered.Add(w);
            }
        }

        return groups.Count == 0 ? GlossaryMatch.None : new GlossaryMatch(groups, covered);
    }

    /// <summary>The Chinese and English question words: a word the model gives back that only asks ("deadline") is dropped (R9).</summary>
    public static bool IsQuestionWord(string word) =>
        Rows.Where(r => !r.Topic).Any(r => r.Chinese.Contains(word, StringComparer.Ordinal)
                                         || r.English.Any(s => s.Split(' ').Contains(word, StringComparer.Ordinal)));
}
