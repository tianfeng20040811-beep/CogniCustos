using System.Text.RegularExpressions;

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
        迟交 晚交 逾期 = late penalty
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
        时间片 = time+slice quantum time+quantum
        时间片轮转 轮转 = round+robin
        先来先服务 = first+come+first+served first+come+first+serve fcfs
        最短作业优先 短作业优先 = shortest+job sjf
        周转时间 = turnaround
        等待时间 = waiting+time
        响应时间 = response+time
        上下文切换 = context+switch context+switching
        抢占 = preemptive preemption preempt
        饥饿 = starvation starve
        调度 = scheduling scheduler
        死锁 = deadlock
        页表 = page+table
        虚拟内存 = virtual+memory
        缺页 = page+fault
        分页 = paging
        二叉树 = binary+tree
        链表 = linked+list
        排序 = sort sorting
        递归 = recursion recursive
        银行家算法 = banker
        鸵鸟算法 = ostrich
        护航效应 = convoy
        安全状态 = safe+state
        互斥 = mutual+exclusion
        循环等待 = circular+wait
        页面置换 页面替换 = page+replacement
        先进先出 = first+in+first+out fifo
        最近最少使用 = least+recently+used lru
        快表 = tlb translation+lookaside
        抖动 颠簸 = thrashing
        工作集 = working+set
        临界区 = critical+section
        信号量 = semaphore
        范式 = normal+form
        事务 = transaction
        原子性 = atomicity
        隔离性 = isolation
        一致性 = consistency
        持久性 = durability
        脏读 = dirty+read
        丢失更新 丢失修改 = lost+update
        命中率 = hit+ratio hit+rate
        不可重复读 = non+repeatable+read unrepeatable+read non+repeatable nonrepeatable
        幻读 = phantom+read
        规范化 = normalization normalisation normalizing normalising
        反规范化 = denormalization denormalisation
        异常 = anomaly
        最优页面置换 最优置换 最佳置换 = optimal
        外部碎片 = external+fragmentation
        内部碎片 = internal+fragmentation
        碎片 = fragmentation
        等待图 = wait+for+graph
        关系模型 = relational+model
        可串行化 = serializability serializable serialisable
        老化 = ageing aging
        共享锁 = shared+lock
        排他锁 排它锁 = exclusive+lock
        两段锁 = two+phase+locking
        索引 = index
        外键 = foreign+key
        主键 = primary+key
        红黑树 = red+black+tree
        计算器 = calculator
        笔记 小抄 = note notes cheat+sheet cheatsheet
        周转时间 = turnaround+time
        等待时间 = waiting+time
        超时 = timeout time+out
        栈 = stack
        队列 = queue
        哈希 散列 = hash hashing
        """;

    /// <summary>
    /// 12-24: the names of courses. 「系统分析在哪儿上课」 found nothing in the English plan of Systems Analysis, and "week 2 of the database course" was answered out of
    /// another course's plan, for the right one is in Chinese.
    /// </summary>
    private const string CourseRows = """
        数据库 = database
        系统分析 = systems+analysis
        操作系统 = operating+system
        计算机网络 计网 = computer+network networking
        数据结构 = data+structure
        算法 = algorithm
        软件工程 = software+engineering
        软件测试 = software+testing
        人工智能 = artificial+intelligence
        机器学习 = machine+learning
        深度学习 = deep+learning
        数据挖掘 = data+mining
        数据科学 = data+science
        编译原理 = compiler
        计算机组成 = computer+organisation computer+organization computer+architecture
        计算机图形学 图形学 = computer+graphic graphic
        图像处理 = image+processing
        信息安全 网络安全 = information+security network+security cybersecurity cyber+security
        人机交互 = human+computer+interaction hci
        项目管理 = project+management
        移动开发 移动应用 = mobile+development mobile+application
        离散数学 离散结构 = discrete+mathematics discrete+math discrete+structure
        线性代数 = linear+algebra
        微积分 高等数学 高数 = calculus
        概率论 = probability
        统计学 统计 = statistic
        物理 = physics
        化学 = chemistry
        生物 = biology
        经济学 = economic
        会计 = accounting
        市场营销 = marketing
        心理学 = psychology
        社会学 = sociology
        哲学 = philosophy
        法学 = law
        管理学 = management
        工程制图 = engineering+drawing technical+drawing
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

    public static IReadOnlyList<Row> Rows { get; } = Parse(TopicRows, true).Concat(Courses).Concat(Parse(QuestionRows, false)).ToList();

    private static IReadOnlyList<Row> Courses => _courses ??= Parse(CourseRows, true).ToList();
    private static IReadOnlyList<Row>? _courses;

    /// <summary>The question is about how a course runs (its weeks, tests, rooms, who teaches it), not about its subject.</summary>
    private static readonly Regex CourseMatter = new(
        @"课|周|考|测验|作业|老师|讲师|教授|谁教|学分|占(?:多少|几)|\b(?:course|class(?:es)?|module|lectures?|lecturer|tutorials?|weeks?|quiz(?:zes)?|exams?|tests?|midterms?|assignments?|syllabus|taught|teach(?:es)?|venue|room|credits?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The courses named in a question about how a course runs, in either language; empty when it names none, or is about the subject itself.</summary>
    public static IReadOnlyList<Row> CoursesNamed(string question)
    {
        if (!CourseMatter.IsMatch(question ?? string.Empty)) return [];
        var words = SearchTerms.ForIndex(question!).ToHashSet(StringComparer.Ordinal);
        // 银行家算法 is no course
        var named = OneAlgorithm.Replace(question!, string.Empty);
        return Courses.Where(r => r.Chinese.Any(z => named.Contains(z, StringComparison.Ordinal)) || r.English.Any(s => s.Split(' ').All(words.Contains))).ToList();
    }

    /// <summary>The courses a text names, whatever it asks. "OS" and "DB" are said for two of them.</summary>
    public static IReadOnlyList<Row> CoursesIn(string text)
    {
        var said = Regex.Replace(Regex.Replace(text ?? string.Empty, @"(?<![A-Za-z])OS(?![A-Za-z])", "operating system"), @"(?<![A-Za-z])DB(?![A-Za-z])", "database");
        var words = SearchTerms.ForIndex(said).ToHashSet(StringComparer.Ordinal);
        return Courses.Where(r => (r.Chinese.Any(z => said.Contains(z, StringComparison.Ordinal)) || r.English.Any(s => s.Split(' ').All(words.Contains)))
            && (!r.Chinese.Contains("算法") || AlgorithmsCourse.IsMatch(said.Trim()))).ToList();
    }

    // the banker's algorithm is no course
    private static readonly Regex OneAlgorithm = new(@"(?:银行家|鸵鸟|调度|置换|替换|排序|查找|搜索|加密|贪心|回溯|避免|检测)算法", RegexOptions.CultureInvariant);
    private static readonly Regex AlgorithmsCourse = new(@"^(?:那|the\s+)?(?:算法|algorithms)(?:$|[课的里呢])|算法(?:课|设计|分析)|\balgorithms?\s+(?:course|class|module|slides|notes)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The text with the names of these courses taken out.</summary>
    public static string WithoutCourses(string text, IReadOnlyList<Row> courses)
    {
        foreach (var name in courses.SelectMany(r => r.Chinese).OrderByDescending(z => z.Length))
            text = Regex.Replace(text, @"(?<![\u4e00-\u9fff-[和与跟、的在是那说讲对看]])" + Regex.Escape(name), string.Empty);   // 银行家算法 is no course
        foreach (var name in courses.SelectMany(r => r.English).OrderByDescending(s => s.Length))
            text = Regex.Replace(text, @"(?<![A-Za-z])" + string.Join(@"s?\s+", name.Split(' ').Select(Regex.Escape)) + @"(?:s|es)?(?![A-Za-z])", string.Empty, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return courses.Count == 0 ? text : Regex.Replace(text, @"(?<![A-Za-z])(?:OS|DB)(?![A-Za-z])", string.Empty);
    }

    /// <summary>A thing in its own words, and in every other way a row of this list has for it.</summary>
    public static IReadOnlyList<string> SayingsOf(string thing)
    {
        var own = string.Join(' ', SearchTerms.ForIndex(thing));
        var rows = Rows.Where(r => r.Chinese.Contains(thing, StringComparer.Ordinal) || r.English.Contains(own, StringComparer.Ordinal)
            || r.Topic && r.Chinese.Any(z => z.Length > 2 && thing.Contains(z, StringComparison.Ordinal)) || r.Topic && r.English.Any(s => s.Contains(' ') && own.Contains(s, StringComparison.Ordinal)));
        return rows.SelectMany(r => r.Chinese.Concat(r.English)).Concat(NormalForms(thing)).Prepend(thing).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>3NF, 第三范式, third normal form.</summary>
    private static string[] NormalForms(string thing)
    {
        if (Regex.Match(thing, @"^\s*(?:(?<n>[1-5])NF|第\s*(?<z>[一二三四五1-5])\s*范式|(?<e>first|second|third|fourth|fifth)\s+normal\s+form)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is not { Success: true } m) return [];
        string[] english = ["first", "second", "third", "fourth", "fifth"];
        var n = m.Groups["n"].Success ? m.Groups["n"].Value[0] - '0' : m.Groups["z"].Success ? StudyTurn.NumberOf(m.Groups["z"].Value) : Array.IndexOf(english, m.Groups["e"].Value.ToLowerInvariant()) + 1;
        return [$"{n}NF", $"第{"一二三四五"[n - 1]}范式", $"{english[n - 1]} normal form"];
    }

    /// <summary>A text or a file's name says one of these courses, in either language.</summary>
    public static bool NamesOne(IReadOnlyList<Row> courses, string text)
    {
        var words = SearchTerms.ForIndex(text).ToHashSet(StringComparer.Ordinal);
        return courses.Any(r => r.Chinese.Any(z => text.Contains(z, StringComparison.Ordinal)) || r.English.Any(s => s.Split(' ').All(words.Contains)));
    }

    /// <summary>The names of one thing as the table writes them, not in index form: 饥饿, "starvation". Null when no row has it as it stands.</summary>
    public static (string English, string Chinese)? NamesOf(string term)
    {
        var plain = term.Trim().Replace(' ', '+');
        foreach (var line in TopicRows.Split('\n'))
            if (line.Split('=') is [var zh, var en] && zh.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } chinese && en.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } english
                && (chinese.Contains(term.Trim(), StringComparer.Ordinal) || english.Contains(plain, StringComparer.OrdinalIgnoreCase))) return (english[0].Replace('+', ' '), chinese[0]);
        return null;
    }

    /// <summary>The words a set of letters is short for, as the table writes them: LRU, "least recently used", 最近最少使用. Null when no saying of its row has those first letters.</summary>
    public static (string English, string Chinese)? SpelledOut(string letters)
    {
        foreach (var line in TopicRows.Split('\n'))
        {
            if (line.Split('=') is not [var zh, var en]) continue;
            var sayings = en.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!sayings.Contains(letters, StringComparer.OrdinalIgnoreCase)) continue;
            if (sayings.FirstOrDefault(s => string.Concat(s.Split('+').Select(w => w[0])).Equals(letters, StringComparison.OrdinalIgnoreCase)) is { } whole)
                return (whole.Replace('+', ' '), zh.Trim().Split(' ')[0]);
        }

        return null;
    }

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
    /// <param name="own">Design 46, 2-4 R7: rows of the student's own textbooks (<see cref="OwnRows"/>), looked for as well; the program's list stays as it is.</param>
    public static GlossaryMatch Match(string sentence, bool fromChinese, bool fromEnglish, IReadOnlyList<Row>? own = null)
    {
        var rows = own is { Count: > 0 } ? Rows.Concat(own).ToList() : Rows;
        var text = sentence ?? string.Empty;
        var groups = new List<GlossaryGroup>();
        var covered = new HashSet<string>(StringComparer.Ordinal);

        if (fromChinese)
        {
            var taken = new bool[text.Length];
            var found = new HashSet<Row>();
            foreach (var (word, row) in rows.SelectMany(r => r.Chinese.Select(w => (Word: w, Row: r))).OrderByDescending(p => p.Word.Length))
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
            foreach (var row in rows)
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

    /// <summary>
    /// Terms whose translation was asked for, as rows of this glossary: one side Chinese, the other English. A pair in one language, or a Chinese word
    /// of one character, is no row.
    /// </summary>
    public static IReadOnlyList<Row> OwnRows(IEnumerable<(string Word, string Said)> terms) => terms.Select(t =>
        {
            var (zh, en) = t.Word.Any(SearchTerms.IsCjk) ? (t.Word, t.Said) : (t.Said, t.Word);
            var brief = en.IndexOfAny(['(', '（']);   // "Unified Modeling Language (UML)": the name
            var form = string.Join(' ', SearchTerms.ForIndex(brief > 0 ? en[..brief] : en));
            var plain = zh.IndexOfAny(['(', '（']) is > 0 and var cut ? zh[..cut].Trim() : zh.Trim();
            return plain.Length > 1 && plain.All(SearchTerms.IsCjk) && form.Length > 1 && !form.Any(SearchTerms.IsCjk) ? new Row(true, [plain], [form]) : null;
        }).OfType<Row>().ToList();

    /// <summary>The Chinese and English question words: a word the model gives back that only asks ("deadline") is dropped (R9).</summary>
    public static bool IsQuestionWord(string word) =>
        Rows.Where(r => !r.Topic).Any(r => r.Chinese.Contains(word, StringComparer.Ordinal)
                                         || r.English.Any(s => s.Split(' ').Contains(word, StringComparer.Ordinal)));
}
