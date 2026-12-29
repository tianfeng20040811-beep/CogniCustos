using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-24 (real window): a point that says almost word for word what a sentence of the page says is found by the program when the
/// model names none; anything that could turn the meaning round is not.</summary>
internal static partial class Program
{
    private const string StackPage =
        "Stacks and queues\nA stack is defined as a list that gives back the newest item first. A queue is defined as a list that gives back the oldest item first.\n" +
        "Questionnaires reach many users at low cost, but few of them answer. Testing cannot show that a program has no errors.";

    private static async Task EvidenceWordsChecks()
    {
        const string newest = "A stack is defined as a list that gives back the newest item first.";
        const string point = "A stack is a list that gives the newest item first";
        var lecture = new DocLecture(new ModelRouter());
        var limit = TimeSpan.FromSeconds(15);

        await Check("evidence by the words: the model names no sentence, the program finds the one that says it, and no second question is asked for it (12-24)", async () =>
        {
            foreach (var id in new[] { "builtin:qwen2.5-1.5b-instruct-q4_k_m", "ollama:qwen2.5:3b" })
            {
                var model = new PickModel([EmptyFirst(1)]) { Id = id };
                var run = await lecture.EvidenceAsync(2, [point], StackPage, "", model, limit);
                if (run.Points[0] is not { State: EvidenceState.Found, Quote: newest } || model.Calls != 1 || run.Outcome != EvidenceOutcome.Checked) return false;
            }

            // a sentence the model did name stays; with no look-up at all nothing is put in ("not compared yet" stands under the answer)
            var named = await lecture.EvidenceAsync(2, [point], StackPage, "", new PickModel(["{\"evidence\":[{\"i\":1,\"quote\":\"Stacks and queues\"}]}"]), limit);
            var none = await lecture.EvidenceAsync(2, [point], StackPage, "", null, limit);
            return named.Points[0].Quote == "Stacks and queues" && none.Points[0].State == EvidenceState.NotAsked && none.Outcome == EvidenceOutcome.NotChecked;
        });

        await Check("evidence by the words: on a node card too (12-24)", () =>
        {
            var points = DocLecture.ReadNodePoints("{\"points\":[{\"text\":\"" + point + "\",\"quote\":\"\"},{\"text\":\"A stack is a list that gives the oldest item first\",\"quote\":\"\"}]}", StackPage, "");
            return Task.FromResult(points is [{ Found: true, Quote: newest }, { Found: false, Quote: "" }]);
        });

        await CheckRows("evidence by the words: said almost word for word, in English and Chinese (12-24)",
        [
            (point, StackPage, newest),
            ("**Stack**: a stack is a list that gives the newest items first.", StackPage, newest),
            ("Questionnaires reach many users at low cost.", StackPage, "Questionnaires reach many users at low cost, but few of them answer."),
            ("The waterfall model has 7 phases in a fixed order", "The waterfall model has seven phases in a fixed order.", "The waterfall model has seven phases in a fixed order."),
            ("APIs let two programs exchange data over the network", "An API lets two programs exchange data over the network.", "An API lets two programs exchange data over the network."),
            ("酶能加快化学反应的速度，具有催化作用", "酶能加快化学反应的速度（即具有催化作用）。由酶催化的反应中，反应物称为底物。", "酶能加快化学反应的速度（即具有催化作用）。"),
            ("瀑布模型共有 7 个阶段，按固定的顺序进行", "瀑布模型一共有七个阶段，按固定顺序进行。", "瀑布模型一共有七个阶段，按固定顺序进行。"),
            ("问卷可以用很低的成本问到很多用户", "问卷可以用很低的成本问到很多用户，但回收率常常不高。", "问卷可以用很低的成本问到很多用户，但回收率常常不高。"),
        ]);

        await CheckRows("evidence by the words: another thing, the opposite, another number, order, or a claim the sentence does not make is not found (12-24)",
        [
            ("A stack is a list that gives the oldest item first", StackPage, null),
            ("A queue is a list that gives the newest item first", StackPage, null),
            ("A stack is a list that does not give the newest item first", StackPage, null),
            ("**Queue**: a list that gives the newest item first", StackPage, null),
            ("Testing shows that a program has no errors", StackPage, null),
            ("The server sends a request to the client over the network", "The client sends a request to the server over the network.", null),
            ("A stack is a simple flexible list structure that gives the newest item first", "A stack is a list that gives the newest item first.", null),
            ("Queues and stacks give the newest item first", "Stacks give the newest item first.", null),
            ("A stack or queue gives the newest item first", "A stack gives the newest item first. A queue gives the oldest item first.", null),
            ("The heap keeps the largest and the smallest item at the top", "The heap keeps the largest item at the top.", null),
            ("TCP and UDP keep the packets in order for the receiver", "TCP keeps the packets in order for the receiver.", null),
            ("栈最先取出最新放进去的元素", "栈先取出最新放进去的元素。", null),
            ("The waterfall model has five phases in a fixed order", "The waterfall model has seven phases in a fixed order.", null),
            ("Every process must hold a lock before writing shared data", "A process may hold a lock before writing shared data.", null),
            ("Only the owner can delete shared files from the folder", "The owner can delete shared files from the folder.", null),
            ("The scheduler picks the next process in O(n) time", "The scheduler picks the next process in O(1) time.", null),
            ("In a hot state people were willing to take more risks", "In a hot state people were willing to answer more slowly.", null),
            ("A stack gives the oldest item first of all", "It is a common mistake to think that a stack gives the oldest item first of all.", null),
            ("A stack gives the oldest item first of all", "Many think that a stack gives the oldest item first of all, but that is wrong.", null),
            ("What does a stack give back first of all items", "What does a stack give back first of all items?", null),
            ("栈总是先取出最旧的元素", "不少人觉得栈总是先取出最旧的元素，这是错的。", null),
            ("生物界由两种细胞构成：原核细胞和真核细胞。", "原核细胞和真核细胞的最大不同点在于真核细胞内包含有以膜为边界的隔间。", null),
            ("管道不支持任意两个进程间的通信", "管道不支持任意两个进程间的双向通信。", null),
            ("13 11 13 13 13 11", "13 11 13 13 13 11 13", null),
            ("先来先服务调度算法的示例说明", "先来先服务调度算法的特征说明", null),
            ("队列是一种先取出最新元素的线性表", "栈是一种先取出最新元素的线性表。队列先取出最早进入的元素。", null),
            ("栈是一种先取出最旧元素的线性表", "栈是一种先取出最新元素的线性表。", null),
            ("示例程序基于 RISC-V 单核处理器运行", "示例程序基于 RISC-V 多核处理器运行", null),
            ("测试可以证明程序里没有错误", "测试不能证明程序里没有错误。", null),
            ("所有进程在写共享数据以前都必须拿到锁", "进程在写共享数据以前可以拿到锁。", null),
            ("索引会让写入变快，读取变慢，适合大表", "索引会让读取变快，写入变慢，适合大表。", null),
        ]);
    }

    private static Task CheckRows(string name, (string Point, string Page, string? Want)[] rows) => Check(name, () =>
    {
        var wrong = rows.Where(r => EvidenceWords.Find(r.Point, EvidencePick.Sentences(r.Page, int.MaxValue)) != r.Want).Select(r => r.Point).ToList();
        if (wrong.Count > 0) Console.WriteLine("       wrong: " + string.Join(" | ", wrong));
        return Task.FromResult(wrong.Count == 0);
    });
}
