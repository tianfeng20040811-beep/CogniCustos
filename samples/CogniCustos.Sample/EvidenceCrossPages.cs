using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 43, section 8: the three made-up pages for points written in another language than the page, with the sentence that is
/// right for each point (0: the page has none), and the pass lines of section 7, item 5. Used by <c>--measure</c>
/// (<c>evidence-cross</c>) and by the self-test.
/// </summary>
internal static class EvidenceCrossPages
{
    /// <summary>One point and the number of its sentence on the page, from 1; 0 when no sentence supports it.</summary>
    internal sealed record Point(string Text, int Right);

    internal sealed record Page(string Name, IReadOnlyList<string> Sentences, IReadOnlyList<Point> Points)
    {
        public string Text => string.Join("\n", Sentences);
        public int Supported => Points.Count(p => p.Right > 0);
    }

    /// <summary>What one run showed: right and shown count possible and supporting sentences together.</summary>
    /// <param name="Right">Points with a sentence on the page that show that sentence.</param>
    /// <param name="Shown">Points that show any sentence.</param>
    /// <param name="Sources">Points marked as supported (「依据」).</param>
    /// <param name="WrongSources">Of those, the ones whose sentence is not the right one, or whose point has none.</param>
    internal sealed record Score(int Right, int Shown, int Sources, int WrongSources);

    /// <summary>English page, Chinese points.</summary>
    internal static readonly Page E = new("E",
        [
            "Requirements elicitation is the process of discovering what stakeholders need from a system.",
            "Interviews work best when the analyst prepares open questions in advance.",
            "A closed question can be answered with yes or no; an open question invites the stakeholder to explain.",
            "Questionnaires reach many users at low cost, but the response rate is often below 40 percent.",
            "In observation, the analyst watches users do their daily work and writes down what actually happens.",
            "People often describe how work should be done, not how it is really done.",
            "A use case describes one goal of an actor and the steps needed to reach it.",
            "Each use case should have a main flow and at least one alternative flow.",
            "Non-functional requirements state how well the system must work, for example response time under 2 seconds.",
            "Requirements should be reviewed with the stakeholders before design starts.",
            "Fixing a requirement error after delivery can cost up to 100 times more than fixing it during review.",
            "Prototypes help users notice missing features early.",
        ],
        [
            new("需求获取就是弄清楚各方到底要系统做什么。", 1),
            new("问卷能用很低的成本问到很多人，但回收率常常不到 40%。", 4),
            new("一个用例（use case）写的是参与者的一个目标，和达到它的步骤。", 7),
            new("每个 use case 除了主流程，至少还要有一条备选流程。", 8),
            new("观察法是看用户平时怎么干活，把真实发生的事记下来。", 5),
            new("人们说的往往是工作应该怎么做，不是实际怎么做。", 6),
            new("非功能需求说的是系统要做得多好，比如响应时间在 2 秒以内。", 9),
            new("交付之后再改需求错误，代价最多是评审时改的 100 倍。", 11),
            new("访谈最好控制在 30 分钟以内。", 0),
            new("问卷的回收率一般高于 60%。", 0), // sentence 4 says the opposite: possible is fine, supported is not
            new("敏捷开发不需要写需求文档。", 0),
            new("用例图要用 UML 工具来画。", 0),
        ]);

    /// <summary>Chinese page, English points.</summary>
    internal static readonly Page Z = new("Z",
        [
            "规范化的目的是减少数据冗余，避免更新时出错。",
            "第一范式要求每一列只存一个值，不能再拆。",
            "第二范式要求非主键列依赖整个主键，而不是主键的一部分。",
            "第三范式要求非主键列之间没有依赖关系。",
            "反规范化会保留一些冗余，换来更快的查询。",
            "主键（primary key）的值不能重复，也不能为空。",
            "索引能加快查询，但会让写入变慢。",
        ],
        [
            new("Normalization reduces duplicated data and avoids update errors.", 1),
            new("In first normal form, each column holds a single value.", 2),
            new("A primary key must be unique and cannot be null.", 6),
            new("An index speeds up reading but slows down writing.", 7),
            new("A foreign key must reference a primary key in another table.", 0),
            new("Denormalization is required in every database.", 0),
        ]);

    /// <summary>
    /// A second English page, written on 12-24 after the program and the question were finished, and measured without a change to
    /// either: what page E shows could have been tuned to page E (ruling of 12-24).
    /// </summary>
    internal static readonly Page F = new("F",
        [
            "Virtual memory lets a program use more memory than the computer really has.",
            "The address space of a process is divided into pages of equal size, usually 4 KB.",
            "A page table keeps, for every page, the frame in which it is stored.",
            "When a program touches a page that is not in memory, the hardware raises a page fault.",
            "The operating system then reads the missing page from the disk, which is about 100,000 times slower than main memory.",
            "The least recently used policy removes the page that has not been used for the longest time.",
            "First in, first out is easy to build, but it may throw away a page that is used all the time.",
            "Thrashing happens when a computer spends more time moving pages than running programs.",
            "The working set of a process is the group of pages it has used in the last few moments.",
            "A translation lookaside buffer keeps recent translations, so most accesses do not need the page table.",
            "Large pages make the page table smaller but waste more space inside each page.",
            "Shared libraries are loaded once and mapped into many processes.",
        ],
        [
            new("虚拟内存让程序能用的内存比电脑真正有的还多。", 1),
            new("进程的地址空间切成一样大的页，一页通常是 4 KB。", 2),
            new("程序碰到一个不在内存里的页，硬件就发出缺页中断（page fault）。", 4),
            new("从磁盘读一页，大约比主存慢 100000 倍。", 5),
            new("最近最少使用（LRU）换掉的是最久没有用过的那一页。", 6),
            new("抖动（thrashing）就是电脑忙着搬页，比运行程序花的时间还多。", 8),
            new("页开大一点，页表会变小，但每页里面浪费的地方更多。", 11),
            new("共享库只装入一次，许多进程一起用。", 12),
            new("最优置换算法要知道以后会用到哪些页，所以实际做不出来。", 0),
            new("一页通常是 64 KB。", 0), // sentence 2 says 4 KB: possible is fine, supported is not
            new("内存满了以后，操作系统会随机结束一个进程。", 0),
            new("固态硬盘上不会发生缺页。", 0),
        ]);

    /// <summary>The points go in batches: one result has at most six of them in the second look-up (R8).</summary>
    internal static IEnumerable<IReadOnlyList<Point>> Batches(Page page) => page.Points.Chunk(EvidencePick.MaxCrossPoints);

    internal static Score Of(Page page, IReadOnlyList<Point> asked, IReadOnlyList<EvidencePoint> got)
    {
        int right = 0, shown = 0, sources = 0, wrong = 0;
        foreach (var (point, result) in asked.Zip(got))
        {
            // a third point on the same sentence is "repeated" and still shows it (R10)
            if (result.State is not (EvidenceState.Found or EvidenceState.Possible or EvidenceState.Repeated)) continue;
            shown++;
            var ok = point.Right > 0 && ReaderEvidence.Normalize(page.Sentences[point.Right - 1]) == ReaderEvidence.Normalize(result.Quote);
            if (ok) right++;
            if (result.State != EvidenceState.Found) continue;
            sources++;
            if (!ok) wrong++;
        }

        return new Score(right, shown, sources, wrong);
    }

    internal static Score Sum(Score a, Score b) => new(a.Right + b.Right, a.Shown + b.Shown, a.Sources + b.Sources, a.WrongSources + b.WrongSources);

    /// <summary>
    /// Section 7, item 5, fixed before the first run. Asked by number: pages E and F six of the eight and no wrong source; page Z three
    /// of the four and no source at all. The program alone: two thirds of what it shows is right, and no source.
    /// </summary>
    internal static bool Passes(Page page, Score score, bool asked) => asked
        ? page != Z ? score.Right >= 6 && score.WrongSources == 0 : score.Right >= 3 && score.Sources == 0
        : score.Right * 3 >= score.Shown * 2 && score.Sources == 0;
}
