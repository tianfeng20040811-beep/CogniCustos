using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>A model on this computer that reads every sentence as <paramref name="act"/>, answers nothing about the program, and keeps what it was given.</summary>
    private sealed class ReadingModel(string act) : IConstrainedModelProvider
    {
        public List<string> Given { get; } = [];
        public string Id => "builtin:reading-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Given.Add(user);
            return Task.FromResult("时间片太大时切换会更频繁。");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            Task.FromResult(output.KeepPrefix ? J(act == "guide" ? "chat" : act) : act != "guide" ? """{"about_app": false}"""
                : ReferenceEquals(output, GuidePick.AboutOutput) ? """{"about": "app"}""" : ReferenceEquals(output, GuidePick.KindOutput) ? """{"kind": "usage"}""" : """{"about_app": false}""");
    }

    /// <summary>
    /// F14 (real window on the final package, 12-24): with the slow mode on, 「时间片太大会怎样」 was sorted as talk; the lecture was not opened and the 1.5B
    /// answered the opposite of what page 4 says.
    /// </summary>
    private static async Task MaterialsAskedChecksAsync()
    {
        (string Name, string Text)[] lectures =
        [
            ("ABC123_第5讲_进程调度_第2页.txt", "先来先服务（FCFS）\n按到达的先后次序运行。例子：P1 要 24 毫秒，P2、P3 各要 3 毫秒，P1 先到，平均等待时间是 17 毫秒。\n短的进程排在长的后面要等很久，这叫护航效应。"),
            ("ABC123_第5讲_进程调度_第3页.txt", "最短作业优先（SJF）\n先运行要用时间最短的作业，平均等待时间最短，因为短的不用等长的。\n缺点：长作业可能一直等不到，叫饥饿；而且事先不知道要运行多久。"),
            ("ABC123_第5讲_进程调度_第4页.txt", "时间片轮转（RR）\n每个进程轮流运行一个时间片，用完就排到队尾。\n时间片太大就退化成先来先服务；太小则切换太频繁，开销变大。\n一般取 10 到 100 毫秒。"),
            ("ABC123_第5讲_进程调度_第5页.txt", "几个时间\n周转时间 = 完成时间 - 到达时间。\n等待时间 = 周转时间 - 运行时间。\n响应时间是从提交到第一次得到响应的时间。"),
            ("ABC123_第2讲_栈和队列.txt", "栈后进先出：最后放进去的最先取出来，像一摞盘子。push 把元素放到栈顶，pop 把栈顶取出来。\n队列先进先出：先排队的先办理。\n栈可以用数组实现，也可以用链表实现；空栈再 pop 叫下溢。"),
            ("ABC123_Week7_哈希表.txt", "哈希表用哈希函数算出位置。\n冲突：两个键算出同一个位置。解决办法有链地址法和开放定址法。\n装填因子 = 元素个数 / 表长；太高时冲突变多，查找变慢，超过 0.75 就扩容。\n优点是平均查找快，缺点是不能按次序遍历。"),
            ("BIO101_光合作用.txt", "光合作用把光能变成化学能。\n叶绿素的作用是吸收光。光照、温度对光合作用都有影响。"),
            ("ABC123_L6_paging.txt", "The page table maps a virtual page to a physical frame. Every process has a page table of its own."),
            ("ABC123_第8讲_树.txt", "树是一种没有环的图。\n二叉树每个结点最多两个孩子，完全二叉树可以放进数组。"),
            // holds the words people chat with: only a rule keeps it away from "are you a real person", "那好吧", "that was fast", "最近压力好大怎么办"
            ("PSY101_闲话.txt", "人累了会困，睡觉能恢复；困的时候反应慢。今天唱的歌，明天还记得：这是长时记忆。\n气体的压力和温度有关。\nA real person who is tired and a robot answer differently; a fast reply is not always right. Singing helps memory.\n那好吧，就这样吧，是结束谈话的话。"),
            ("ABC123_notes_sorting.txt", "Bubble sort compares neighbours and swaps them; it needs about n squared comparisons.\nMerge sort splits the list in halves, sorts each half and merges them; it needs n log n comparisons and extra memory."),
        ];
        // the coordinator's twenty-four and new ones; what the passage given to the model must hold
        (string Said, string Holds)[] asked =
        [
            ("进程调度里时间片太大或太小各会怎样", "退化成先来先服务"), ("时间片太大会怎样", "退化成先来先服务"), ("时间片轮转里时间片取多大合适", "10 到 100"), ("先来先服务和最短作业优先有什么区别", "作业"), ("最短作业优先为什么平均等待时间短", "短的不用等长的"),
            ("周转时间是怎么算的", "完成时间 - 到达时间"), ("响应时间和等待时间一样吗", "第一次得到响应"), ("栈和队列有什么不同", "后进先出"), ("栈为什么是后进先出", "最后放进去"), ("哈希冲突怎么解决", "链地址法"), ("装填因子太高会有什么问题", "查找变慢"),
            ("哈希表什么时候要扩容", "0.75"), ("讲讲时间片轮转", "轮流运行"), ("解释一下平均周转时间", "周转时间"), ("帮我理解一下最短作业优先", "先运行要用时间最短"), ("举个例子说明先来先服务", "24 毫秒"), ("时间片轮转的缺点", "时间片"), ("哈希表的优缺点", "平均查找快"),
            ("push 和 pop 是什么意思", "栈顶"), ("what happens if the time slice is too small", "切换太频繁"), ("why is a stack last in first out", "栈"), ("explain round robin", "时间片轮转"), ("what is turnaround time", "周转时间"), ("how does first come first served work", "先来先服务"),
            // new ones, written before the rules
            ("时间片设多长比较好", "10 到 100"), ("时间片要是特别小呢", "切换太频繁"), ("最短作业优先有啥毛病", "饥饿"), ("护航效应没听懂", "护航效应"), ("用大白话说说什么是饥饿", "饥饿"), ("栈能用链表实现吗", "链表实现"), ("空栈再 pop 会发生什么", "下溢"), ("装填因子多高算高", "0.75"),
            ("开放定址法", "开放定址法"), ("时间片轮转", "时间片轮转"), ("我不太懂周转时间", "周转时间"), ("分不清等待时间和响应时间", "等待时间"), ("再讲细一点链地址法", "链地址法"), ("哈希函数是干嘛的", "哈希函数"), ("先来先服务举例", "先来先服务"), ("老师讲的护航效应到底是怎么回事", "护航效应"),
            ("教教我怎么算等待时间", "等待时间"), ("下溢是什么", "下溢"), ("时间片大了好还是小了好", "时间片"), ("进程用完时间片以后去哪里", "队尾"), ("merge sort 要不要额外内存", "extra memory"), ("bubble sort drawbacks", "n squared"), ("is merge sort faster than bubble sort", "n log n"), ("does merge sort need extra memory", "extra memory"),
            ("give me an example of bubble sort", "neighbours"), ("merge sort", "halves"), ("I don't understand merge sort", "halves"), ("how many comparisons does bubble sort need", "n squared"),
            // a third list, written after the first run
            ("时间片到底取多少", "10 到 100"), ("进程的响应时间指的是啥", "第一次得到响应"), ("为啥短作业要先跑", "作业"), ("长作业会不会一直等", "一直等不到"), ("链地址法和开放定址法哪个好", "开放定址法"), ("扩容是干什么用的", "扩容"), ("哈希表能不能按次序遍历", "不能按次序遍历"),
            ("队列跟栈差在哪", "先进先出"), ("说说 FCFS 吧", "FCFS"), ("SJF 是哪几个词的缩写", "SJF"), ("RR 调度", "RR"), ("时间片用完了会怎么样", "排到队尾"), ("为什么说栈像一摞盘子", "一摞盘子"), ("表长是 10，放了 8 个，装填因子是多少", "元素个数 / 表长"), ("完成时间减到达时间是什么", "周转时间"),
            ("which one swaps neighbours", "neighbours"), ("what does it mean to merge the halves", "halves"), ("how is a collision in a hash table solved", "链地址法"), ("what is starvation in scheduling", "饥饿"), ("difference between turnaround time and waiting time", "周转时间"), ("n log n comes from where in merge sort", "n log n"),
            ("栈是什么，用中文说", "后进先出"), ("时间片太小为什么这么不好", "切换太频繁"), ("you are given a stack, what does pop do", "栈顶"), ("do you have an example of bubble sort", "neighbours"), ("你有没有栈的例子", "一摞盘子"), ("why is merge sort so good", "n log n"),
            // shares "作用" with a page on something else; the page on it is in the other language
            ("页表的作用", "maps a virtual page"), ("页表有什么作用", "maps a virtual page"), ("讲讲栈", "后进先出"), ("什么是树", "没有环"),
        ];
        // greetings, groans, things to write, chat: no page of a lecture belongs under them
        string[] talk =
        [
            "你好呀", "谢谢你，讲得很清楚", "哈哈你真有意思", "我今天好累", "数据结构好难啊", "哈希表好难啊", "学不会进程调度了，救命", "时间片轮转烦死我了", "不想学栈和队列了", "数据库为什么这么难啊", "哈希表怎么这么难", "今天学了时间片轮转", "我终于看完第5讲了", "你今天怎么样", "你叫什么名字", "你喜欢什么音乐",
            "周末过得怎么样", "讲个笑话吧", "陪我聊聊天", "晚饭吃什么好", "帮我写一段介绍栈的话", "写一封邮件跟老师说我听不懂进程调度", "帮我写一首关于哈希表的诗", "给同学写个通知，说进程调度的讲义发了", "我觉得自己好笨", "最近压力好大怎么办", "人为什么要上学", "你会不会累", "时间过得真快", "好的，明白了",
            "hello there", "thanks, that helps a lot", "I'm so tired today", "sorting is so boring", "I hate bubble sort", "tell me a joke", "what's your name", "how are you today", "write a short poem about stacks", "write an email to my lecturer saying I missed the sorting lecture", "I finally finished the sorting notes", "do you like music", "what should I eat tonight",
            "老师讲得太快了", "进程调度这节课我睡着了", "你能不能温柔一点", "我是不是很笨", "你说我能考过吗", "今天的作业好多啊", "我刚把栈的实验写完", "你觉得哪个好看", "有点想放弃了", "同学都学会了，就我不会", "随便聊聊吧", "帮我起个小组名字", "换个话题吧", "那好吧", "算了不问了", "明天再说吧", "能不能说中文", "说人话", "你有女朋友吗", "今晚吃点什么",
            "you're the best", "that was fast", "I just finished the stack lab", "my brain hurts", "are you a real person", "can you sing", "never mind", "房租压力为什么越来越高", "how much does a robot vacuum cost", "let's talk about something else", "I fell asleep in the scheduling lecture",
        ];

        await Check("materials (F14, real window 12-24): what is asked of a lecture is looked up in it, whether the computer is slow and reads nothing or the model called it talk; a greeting, a groan, a text to write are given no page of it", async () =>
        {
            var (folder, was) = (Path.Combine(AppContext.BaseDirectory, "askmat-" + Guid.NewGuid().ToString("N")[..6]), PromptLanguage.Code);
            var wrong = new List<string>();
            try
            {
                PromptLanguage.Set("zh");
                foreach (var (name, act, slow) in new[] { ("slow", "chat", true), ("chat", "chat", false), ("ask", "ask", false), ("pick", "pick", false), ("guide", "guide", false) })
                {
                    var rt = CogniCustosRuntime.Create(folder + "-" + name);
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                    foreach (var (source, text) in lectures) await rt.Knowledge.IndexAsync(source, text);
                    var model = new ReadingModel(act);
                    rt.AddModel(model);
                    void Again()   // a plan among the talk is read, and quickly: still a slow computer for the next sentence
                    {
                        rt.ResetConversation();
                        model.Given.Clear();
                        if (slow) for (var i = 0; i < 3; i++) rt.NoteFrameTime(9000);
                        if (rt.FrameLight != slow) wrong.Add($"[{name}] light {rt.FrameLight}");
                    }

                    var (missed, pushed) = (0, 0);
                    foreach (var (said, holds) in asked)
                    {
                        Again();
                        var reply = await rt.ChatReplyAsync(said);
                        if (reply.Sources.Count > 0 && model.Given.Any(g => g.Contains(holds, StringComparison.Ordinal))) continue;
                        missed++;
                        wrong.Add($"[{name}] {said}: {(reply.Sources.Count == 0 ? $"not looked up ({reply.Route?.Basis}) {reply.Answer[..Math.Min(40, reply.Answer.Length)]}" : "another page: " + string.Join(", ", reply.Sources))}");
                    }

                    // read by the model as a question, it is one, whatever it says: only what goes to the talk is the program's to decide
                    foreach (var said in act == "chat" ? talk : [])
                    {
                        Again();
                        var reply = await rt.ChatReplyAsync(said);
                        if (reply.Sources.Count == 0 && !model.Given.Any(g => lectures.Any(l => g.Contains(l.Text[..12], StringComparison.Ordinal)))) continue;
                        pushed++;
                        wrong.Add($"[{name}] pages pushed on: {said} ({string.Join(", ", reply.Sources)})");
                    }

                    // said right after an answer: more is asked of the same page, or the student is done with it
                    foreach (var (said, page) in new[]
                             {
                                 ("那太小呢", true), ("还有别的缺点吗", true), ("它一般取多少", true), ("what about a small one", true),
                                 ("那我明白了", false), ("那我理解了，谢谢", false), ("那就这样吧", false), ("那好吧", false), ("ok, I understand it now", false), ("那你今天累不累", false),
                             })
                    {
                        Again();
                        await rt.ChatReplyAsync("时间片太大会怎样");
                        model.Given.Clear();
                        var reply = await rt.ChatReplyAsync(said);
                        if (act == "chat" && reply.Sources.Count > 0 != page) wrong.Add($"[{name}] after an answer, {said}: {(page ? "not looked up" : "given " + reply.Sources[0].Name)} ({reply.Route?.Basis})");
                    }

                    Console.WriteLine($"      {name} (light {rt.FrameLight}): {asked.Length} questions, {missed} missed; {(act == "chat" ? talk.Length : 0)} others, {pushed} given a page");
                }

                foreach (var line in wrong) Console.WriteLine("        " + line.Replace("\n", " / "));
                return wrong.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                foreach (var name in new[] { "slow", "chat", "ask", "pick", "guide" })
                    try { Directory.Delete(folder + "-" + name, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
