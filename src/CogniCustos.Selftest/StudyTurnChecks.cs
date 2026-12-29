using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>43 made-up study conversations on the real models (12-24): each row is one that went wrong. No real model here: what the program says, or what it hands to the model.</summary>
    private static async Task StudyTurnChecksAsync()
    {
        await Check("study turn (12-24): half a sentence is read with the question before it, and one that stands for itself is left alone", () =>
        {
            (string Said, string Before, string Subject, string? Whole)[] cases =
            [
                ("我说的是操作系统的", "第三讲讲了什么", "", "操作系统第三讲讲了什么"), ("数据库的呢", "操作系统在哪上课", "", "数据库在哪上课"), ("for ABC221 I mean", "Can I bring a calculator to the final?", "calculator", "Can I bring a calculator to the final for ABC221"),
                ("the operating systems one", "what does lecture 6 say", "", "what does lecture 6 say for operating systems"), ("不对，我是说鸵鸟算法", "讲讲银行家算法", "银行家算法", "讲讲鸵鸟算法"),
                ("no wait, I meant the banker's algorithm", "Explain the ostrich algorithm", "ostrich algorithm", "Explain the banker's algorithm"), ("能避免死锁吗", "两段锁是什么", "两段锁", "两段锁能避免死锁吗"),
                ("how is it solved", "what is starvation", "starvation", "how is starvation solved"), ("排它锁呢", "共享锁是什么意思", "共享锁", "排它锁是什么意思"), ("那B+树呢", "讲义里有没有讲红黑树", "红黑树", "讲义里有没有讲B+树"),
                ("四天呢", "作业晚交两天扣几分", "", "作业晚交四天扣几分"), ("and 5 days?", "my lab report is 2 days late, how many marks do I lose", "", "my lab report is 5 days late, how many marks do I lose"),
                ("用一句话说", "时间片太大会怎样", "", "时间片太大会怎样"), ("simpler please", "what is isolation", "isolation", "what is isolation"), ("后面那个再说简单点", "我分不清隔离性和原子性", "", "原子性是什么"),
                ("那明天有课吗", "死锁是什么", "死锁", null), ("谢谢", "死锁是什么", "死锁", null), ("ok, I understand it now", "what is deadlock", "deadlock", null), ("那太大呢", "时间片太小会怎样", "时间片", "时间片太大会怎样"), ("what if it's too large", "what happens when the quantum is too small", "quantum", "what happens when the quantum is too large"), ("how do I import a file", "what is deadlock", "deadlock", null), ("虚拟内存是什么", "死锁是什么", "死锁", null),
            ];
            var wrong = cases.Where(c => StudyTurn.After(c.Said, c.Before, c.Subject)?.Question != c.Whole).ToList();
            foreach (var c in wrong) Console.WriteLine($"      {c.Said}: \"{StudyTurn.After(c.Said, c.Before, c.Subject)?.Question}\", not \"{c.Whole}\"");
            string[] again = ["刚才那个再说一遍", "再说一遍", "say that last one again", "can you repeat that please"], not = ["刚才那个会改到周五", "remind me again tomorrow", "再说一遍死锁是什么"];
            foreach (var s in again.Where(s => !StudyTurn.SaysAgain(s)).Concat(not.Where(StudyTurn.SaysAgain))) { wrong.Add(cases[0]); Console.WriteLine("      once more: " + s); }
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("study turn (12-24): an answer that says the opposite of the page is seen, one that agrees or speaks of something else is not", () =>
        {
            IReadOnlyList<KnowledgeHit> pages = [new KnowledgeHit("a.pdf", "两段锁协议：先只加锁不放锁，可以保证可串行化。\n两段锁协议不能避免死锁。\nLRU replaces the oldest use. It never shows Belady's anomaly.\nIf the quantum is very large, round robin becomes FCFS.\nIf the quantum is very small, too much time is lost to context switches.", 1, 1)];
            (string Answer, bool Against)[] answers =
            [
                ("两段锁协议包括两个步骤。通过这种方式，可以避免死锁的发生。", true), ("两段锁协议是一种避免死锁的方法。", true), ("两段锁协议并不能避免死锁。", false), ("两段锁协议保证可串行化。为避免死锁，可以设超时。", false),
                ("银行家算法可以避免死锁。", false), ("LRU shows Belady's anomaly when frames are added.", true), ("Unlike LRU, FIFO shows Belady's anomaly.", false), ("LRU never shows Belady's anomaly.", false), ("LRU 也会有 Belady 异常。", true), ("FIFO 会有 Belady 异常，LRU 不会。", false),
            ];
            var wrong = answers.Where(a => StudyTurn.Contradicted(a.Answer, pages) is not null != a.Against).Select(a => a.Answer).ToList();
            string? Side(string q) => StudyTurn.HeldTogether(q, pages) is [var one] ? one.Sentence : null;
            if (Side("round robin 的 quantum 太小会怎样")?.Contains("very small", StringComparison.Ordinal) != true) wrong.Add("too small");
            if (Side("what happens when the quantum is too large")?.Contains("very large", StringComparison.Ordinal) != true) wrong.Add("too large");
            // real 3B, 12-25: the answer once more as a call under it, and the last sentence of what the question told it
            if (PromptEcho.WithoutCallBelow("用户态线程的优点是控制简单，创建和销毁的代价也小得多。\n\n工具：{\"action\":\"answer\",\"text\":\"用户态线程的优点\n是控制简单。\"}") != "用户态线程的优点是控制简单，创建和销毁的代价也小得多。") wrong.Add("the call below");
            if (PromptEcho.WithoutKeepToIt("资料里的原话是：“A is B.” 照它的意思讲，不要说反。") != "资料里的原话是：“A is B.”") wrong.Add("keep to it");
            if (StudyTurn.WithoutLecture("数据库第3讲里说的共享锁是什么意思") is var bare && bare != "共享锁是什么意思") wrong.Add(bare);
            (string Said, (string, int)? Share)[] shares = [("I think the final is 45 percent, right?", ("how much is the final worth", 45)), ("期末占 40%，对吧", ("期末占多少", 40)), ("期末占 40%。", null), ("我觉得这讲挺难的", null)];
            wrong.AddRange(shares.Where(x => StudyTurn.ShareClaimed(x.Said) != x.Share).Select(x => x.Said + " → " + StudyTurn.ShareClaimed(x.Said)));
            foreach (var w in wrong) Console.WriteLine("      not so: \"" + w + "\"");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("study turn (12-24): over two courses' files the program names the place, the number, the rule and the course; the model gets the whole question", async () =>
        {
            (string Name, string[] Pages)[] files =
            [
                ("ABC221_课程安排.pdf", ["ABC221 数据库原理 课程安排\n讲师：林老师。上课地点：B 座 204。上课时间：每周二 10:00–12:00\n第 3 周：范式\n第 5 周：索引与 B+ 树\n第 8 周：期中小测", "成绩构成\n期中小测 20%\n作业 20%\n期末考试 45%\n作业迟交每天扣 10 分，超过三天不收。\n期末考试可以带一张 A4 手写笔记，不能带计算器。"]),
                ("ABC221_第3讲_范式.pdf", ["第3讲 范式\n第二范式（2NF）要求非主属性完全依赖于整个主键，消除部分依赖。\n第三范式（3NF）要求在 2NF 的基础上，消除非主属性对主键的传递依赖。\nBCNF 要求每个决定因素都是候选键，比第三范式更严格。"]),
                ("ABC221_第6讲_事务.pdf", ["第6讲 事务\n事务的四个特性（ACID）\n原子性：操作要么全部完成，要么全部不做。\n一致性：前后都满足完整性约束。\n隔离性：并发的事务互相不干扰。\n持久性：提交以后结果不会丢。", "脏读：读到了别的事务还没有提交的数据。\n丢失更新：后写的盖掉先写的。\n不可重复读：同一个事务里两次读同一行，结果不一样。", "共享锁（S 锁）用来读，多个事务可以同时持有。\n排他锁（X 锁）用来写。\n两段锁协议不能避免死锁。", "数据库里的死锁\n两个事务互相等对方的锁，就是死锁。\n也可以设超时。"]),
                ("ABC331_Course_Plan.pdf", ["ABC331 Operating Systems - Course Plan\nLecturer: Dr Tan. Venue: Hall C1. Class time: Thursday 14:00-16:00\nWeek 6: Deadlock\nWeek 7: Paging and virtual memory\nWeek 9: Test 1\nWeek 13: Project demonstration", "Assessment\nLab reports 20%\nTest 1 15%\nProject 25%\nFinal exam 40%\nLate lab reports lose 5 marks a day and are not accepted after 4 days.\nThe final exam is closed book. A simple calculator is allowed."]),
                ("ABC331_Lecture3_CPU_Scheduling.pdf", ["Lecture 3 CPU Scheduling\nTurnaround time is completion time minus arrival time.\nWaiting time is turnaround time minus burst time.", "The convoy effect: many short processes wait behind one long process.\nSJF can starve long processes.", "Low priority processes may starve. Ageing solves this: the priority rises the longer a process waits.\nThe quantum is usually 10 to 100 ms. If the quantum is very large, round robin becomes FCFS."]),
                ("ABC331_Lecture6_Deadlock.pdf", ["Lecture 6 Deadlock\nThe four necessary conditions\nMutual exclusion: only one process can use the resource at a time.\nHold and wait: a process holds one resource while waiting for another.\nNo preemption: a resource cannot be taken away by force.\nCircular wait: there is a circle of processes.", "Most operating systems ignore the problem. This is called the ostrich algorithm.\nThe banker's algorithm checks whether a request leaves a safe state."]),
                ("OS_线程.pdf", ["线程\n一个线程崩溃会让整个进程崩溃。线程崩溃会让整个进程崩溃（C/C++），Java 里的线程崩溃不会。", "用户线程的优点\n线程切换快，不用进内核。", "用户线程的不足\n一个线程等待时会挡住整个进程。"]),
                ("Storage_notes.pdf", ["Failures\nhttp://example.org/doc/5.5/buffer-pool.html\nHard disks fail every 5 years or so. The rule: mainframes crash once a year, Linux once a month, other systems once a week.", "Caching\n\u20223/8 of the bu\uFB00er pool is the old part of the list."]),
                ("ABC331_Lecture7_Paging.pdf", ["Lecture 7 Paging\nThe translation lookaside buffer (TLB) is a small, fast cache of page table entries.\nWith a hit ratio of 90%, most accesses need no extra access.", "LRU replaces the page that has not been used for the longest time. It never shows Belady's anomaly.", "Thrashing: a process spends more time paging than running."]),
            ];
            // what comes after "»" is looked for in what the model was given, the rest in the answer and its notes
            (string Language, (string Said, string[] Has)[] Turns)[] talks =
            [
                ("zh", [("死锁有五个条件，第五个是什么", ["4 个，不是 5 个", "Circular wait"]), ("那到底是哪几个", ["Mutual exclusion"])]),
                ("zh", [("第三讲讲了什么", ["ABC331_Lecture3", "ABC221_第3讲"]), ("我说的是操作系统的", ["»Turnaround time is completion time"]), ("护航效应在里面吗", ["有，", "第 2 页"])]),
                ("zh", [("操作系统在哪上课，谁教，几点", ["Hall C1", "Dr Tan", "14:00"]), ("数据库的呢", ["B 座 204", "林老师", "10:00"])]),
                ("zh", [("作业晚交两天扣几分", ["扣 20 分"]), ("四天呢", ["不收了"])]),
                ("zh", [("实验报告占多少分", []), ("晚交一天会怎样", ["扣 5 分"])]),
                ("zh", [("可以带计算器吗", ["不能带计算器", "ABC331"]), ("那数据库呢", ["不能带计算器"])]),
                ("zh", [("讲义里有没有讲红黑树", ["没有"]), ("那B+树呢", ["有，", "ABC221_课程安排"])]),
                ("zh", [("讲义说第三范式是消除部份依赖，对吧", ["不是这么写", "传递依赖"])]),
                ("zh", [("第二范式是消除部分依赖，对吧", ["对，和资料一致"])]),
                ("zh", [("数据库第3讲里说的共享锁是什么意思", ["没有写到「共享锁」", "第 3 页", "»多个事务可以同时持有"])]),
                ("zh", [("死琐是什么", ["按「死锁」"])]),
                ("zh", [("索引是第几周讲的，那周之后隔多久小测", ["第 5 周", "隔 3 周"]), ("小测占几分", ["20%"])]),
                ("zh", [("什么是脏读，它和不可重复读有什么不一样，顺便说说这两个在第几讲", ["「脏读」在《ABC221_第6讲_事务.pdf》第 2 页", "»什么是脏读"]), ("考试会考吗", ["没有写考试考哪些内容"])]),
                ("zh", [("那数据库第6讲第3页写了什么", ["两段锁协议不能避免死锁"])]),
                ("zh", [("我分不清隔离性和原子性", []), ("今天还有什么事没做", []), ("刚才那个再说一遍", ["没有安排"])]),
                ("en", [("The slides say deadlock has five conditions, what's the fifth?", ["4, not 5", "Circular wait"])]),
                ("en", [("In lecture 3 it says LRU never has Belady's anomaly, right?", ["agrees", "Lecture7"]), ("which lecture is it in then", ["ABC331_Lecture7_Paging.pdf"])]),
                ("en", [("Turnaround time is waiting time minus burst time, yes?", ["does not put it that way", "completion time minus arrival time"])]),
                ("en", [("whats the convoi effect", ["\"convoy\"", "»many short processes"])]),
                ("zh", [("LRU 会不会有 Belady 异常", ["资料原话", "It never shows Belady's anomaly"])]),
                ("zh", [("讲讲鸵鸟算法", ["Most operating systems ignore the problem. This is called the ostrich algorithm."]), ("它是哪些系统在用", ["»Most operating systems ignore"])]),
                ("zh", [("死锁的三个必要条件是啥", ["4 个，不是 3 个"]), ("诶那剩下那个呢", ["Circular wait"])]),
                ("zh", [("操作系统第七讲讲什么的", ["»Lecture 7 Paging"]), ("那数据库第六讲呢", ["»原子性：操作要么"])]),
                ("zh", [("我想问 ABC331 的 project 占多少，第几周展示", ["25%", "Week 13"]), ("那 lab report 呢", ["20%", "没有写"])]),
                ("zh", [("丢失更新和脏读有啥区别", []), ("这俩在哪一讲", ["「脏读」在《ABC221_第6讲_事务.pdf》第 2 页"])]),
                ("zh", [("讲义里提到红黑树的旋转了吗", ["没有"]), ("那事务呢", ["有，"])]),
                ("zh", [("数据库期末能带手机吗", ["没有写到「手机」", "不能带计算器"])]),
                ("zh", [("我刚才问的那个重复一遍", ["还没有回答可以重复"])]),
                ("en", [("what are the three conditions for deadlock", ["4, not 3"]), ("which one did I miss", ["Circular wait"])]),
                ("en", [("what's in lecture 3 of the databases course", ["»第3讲 范式"]), ("and lecture 6?", ["»第6讲 事务"])]),
                ("en", [("if I hand in the database homework 3 days late what happens", ["30 marks"]), ("what about 4 days", ["too late"]), ("and for the OS lab report?", ["20 marks"])]),
                ("en", [("can i bring my notes to the operating systems final", ["do not mention \"note\"", "closed book"]), ("databases?", ["手写笔记"])]),
                ("en", [("when is the group presentation for operating systems and how much is it worth", ["does not mention"]), ("how much is the project worth for ABC331 and which week is it", ["25%", "Week 13"]), ("and the midterm for the other course?", ["20%", "第 8 周"])]),
                ("en", [("Is thrashing in the database notes?", ["No.", "Lecture7"]), ("where is it then", ["ABC331_Lecture7_Paging.pdf"])]),
                ("zh", [("报告晚交一天扣多少", ["5 分"]), ("那晚两天", ["10 分"])]),
                ("zh", [("期中考哪一周", ["第 8 周"])]),
                ("zh", [("操作系统的老师是谁", ["Dr Tan"]), ("他教数据库吗", ["不是同一位", "林老师"])]),
                ("zh", [("资料里讲了线程池没", ["没有"]), ("那鸵鸟算法呢", ["有，"])]),
                ("zh", [("第六讲第二页讲啥", ["哪一份"]), ("操作系统那份", ["ABC331_Lecture6_Deadlock.pdf", "第 2 页"])]),
                ("zh", [("数据库期末占 40%，对吧", ["不是 40%", "45%"])]),
                ("en", [("I think the final for OS is 45 percent, right?", ["not 45%", "40%"]), ("what about databases", ["45%"])]),
                ("en", [("whats the diffrence between a dirty read and a lost update", []), ("the second one again but simpler", ["»what is lost update"]), ("which lecture", ["ABC221_第6讲_事务.pdf"])]),
                ("en", [("does LRU have Belady's anomaly", ["»LRU"]), ("and fifo", ["»fifo have Belady"])]),
                ("en", [("is 3NF stricter than BCNF", ["Go by the material", "比第三范式更严格"])]),
                ("zh", [("数据库作业占几分啊，晚一天交扣不扣", ["20%", "扣 10 分"]), ("那晚两天", ["扣 20 分"])]),
                ("zh", [("操作系统期末是开卷还是闭卷", ["closed book"]), ("ABC331 有没有期中", ["没有"]), ("那数据库呢", ["有，", "期中小测"])]),
                ("zh", [("页表是干嘛的", ["»page table"])]),
                ("en", [("Does ABC331 have a midterm?", ["No."]), ("who do I ask about it", ["Dr Tan"])]),
                ("zh", [("有人说 LRU 也会有 Belady 异常，是真的吗", ["正好相反", "never shows"]), ("FIFO 呢", ["»FIFO"])]),
                ("zh", [("索引那周还讲别的吗", ["第 5 周", "没有写别的"]), ("操作系统第七周讲什么", ["Paging"])]),
                ("en", [("which week is deadlock", ["Week 6"]), ("what else do we do that week", ["week 6", "Nothing else"])]),
                ("zh", [("第二范式是什么", []), ("第三跟第二差在哪", ["»第三范式跟第二范式"])]),
                ("zh", [("操作系统的报告晚交六天还收吗", ["不收了"]), ("那项目晚交呢", ["没有写「项目」", "Late lab reports"])]),
                ("zh", [("时间片一般多长", []), ("太长呢", ["»时间片太长"])]),
                ("en", [("how long is a time slice usually", ["about \"quantum\""]), ("and too long", ["»too long"])]),
                ("en", [("my lab report is 2 days late, how many marks do I lose", ["10 marks"]), ("and the project?", ["do not say", "project"])]),
                ("zh", [("ACID 里的 D 是啥", ["「持久性」", "durability"]), ("C 呢", ["「一致性」"])]),
                ("en", [("what does the D in ACID stand for", ["durability"]), ("and the I?", ["isolation"])]),
                ("zh", [("数据库老师是谁", ["林老师"]), ("周六上午帮我记一下去图书馆还书", ["几点"]), ("那门课期末占多少来着", ["45%"])]),
                ("en", [("what does the D in ACID stand for", ["durability"]), ("which page", ["ABC221_第6讲", "page 1"])]),
                ("zh", [("我记得抖动是说进程太多所以死锁了对不对", []), ("那怎么治", ["»抖动怎么解决"])]),
                ("zh", [("听说 BCNF 不用管候选键，是这样的吗", []), ("那它在哪一页", ["ABC221_第3讲"])]),
                ("zh", [("ABC331 第九周是啥", ["Test 1"]), ("第十周呢", ["没有写第 10 周"])]),
                ("zh", [("第三讲的例子是啥", []), ("数据库的", ["»数据库第三讲的例子"])]),
                ("zh", [("数据库的作业占多少，操作系统的项目呢", ["作业 20%", "Project 25%"])]),
                ("zh", [("数据库的小测占多少，操作系统的 Test 1 呢", ["20%", "15%"]), ("这俩哪个更早", ["第 8 周", "Week 9"])]),
                ("zh", [("操作系统和数据库哪门期末占得多", ["40%", "45%"]), ("差多少", ["差 5 个百分点"])]),
                ("en", [("who gives the database lectures and when", ["林老师", "10:00"]), ("is it on the same day as OS", ["每周二", "Thursday"])]),
                ("en", [("what is the convoy effect", []), ("how many marks for it", ["do not say how many marks"])]),
                ("en", [("how long is a time slice usually", ["about \"quantum\""]), ("and if its huge", ["»too large"])]),
                ("en", [("which weeks have tests or presentations in the OS course", ["Week 9: Test 1", "Week 13"]), ("and the databases course", ["第 8 周"])]),
                ("zh", [("操作系统的课在哪栋楼，谁上，跟数据库是同一天吗", ["Hall C1", "Dr Tan", "不是同一天", "每周二"]), ("那期末呢，哪门占得多", ["45%", "40%"]), ("多多少", ["差 5 个百分点"])]),
                ("zh", [("昨天听课没跟上，护航效应是啥来着", ["»convoy effect"]), ("SQL 那讲在第几周，再往后两周讲啥", [])]),
                ("zh", [("老师说更新丢失和脏读是一回事，对吗", ["后写的盖掉先写的", "没有提交的数据"]), ("那更新丢失怎么避免", ["»后写的盖掉先写的"])]),
                ("zh", [("范式那讲在第几周，再往后两周讲啥", ["第 3 周", "索引"]), ("那周我有别的事吗", ["没有写日期"])]),
                ("zh", [("讲义第5讲里说 TLB 命中率是 95%，没错吧", ["不是 95%，是 90%", "不在第 5 讲"]), ("TLB 命中率到底是啥意思", ["»hit ratio"])]),
                ("zh", [("实验报告晚交五天还收不收，数据库作业呢", ["ABC331", "晚 5 天不收", "ABC221"]), ("要是晚三天，各扣多少", ["扣 15 分", "扣 30 分"])]),
                ("zh", [("饥饿怎么解决", ["»Ageing solves this"]), ("这个词英文是啥", ["starvation"])]),
                ("zh", [("那索引到底在哪讲的", ["第 5 周"])]),
                ("en", [("the notes claim shared locks are for writing, is that right", ["»共享锁（S 锁）用来读"])]),
                ("en", [("what comes after deadlock in the OS plan, and how many weeks until the project demo from there", ["Week 7", "7 weeks"]), ("what about the week before paging", ["Week 6"])]),
                ("en", [("move on: what's the convoy effect, is it bad", ["»many short processes"])]),
                ("en", [("explain dirty read", ["»脏读"]), ("and the other one, non repeatable", ["»不可重复读"]), ("which lecture was that, 6 or 7", ["ABC221_第6讲"])]),
                ("en", [("lecture 9 of operating systems, what is it about", ["Lecture 9 is not in your materials", "ABC331_Lecture7"])]),
                ("en", [("i thought sjf never starves long processes", ["SJF can starve long processes"])]),
                ("en", [("whats the difference between the finals, databases vs OS", ["40%", "45%", "closed book"]), ("which allows a calculator", ["A simple calculator is allowed", "不能带计算器"])]),
                ("en", [("which of my courses drops late work sooner", ["ABC221 stops taking late work sooner", "ABC331"])]),
                ("zh", [("银行家算法第几周讲来着，跟死锁一周吗", ["Week 6"])]),
                ("zh", [("两段锁协议能防死锁不", ["不是这样", "两段锁协议不能避免死锁"]), ("是谁提出的", ["没有写"])]),
                ("zh", [("X 锁能几个事务一起拿吗", ["»排他锁（X 锁）用来写"])]),
                ("en", [("how long is a time slice usually", ["»10 to 100 ms"])]),
                ("en", [("define convoy effect", []), ("is it bad", []), ("how many marks for it", ["\"convoy effect\""])]),
                ("en", [("lecture 9 of operating systems, what is it about", []), ("fine, lecture 7 then", ["»what does lecture 7 say"])]),
                ("zh", [("饥饿是啥意思", ["»饥饿 = starvation"])]),
                ("zh", [("X 锁能几个事务一起拿吗", []), ("S 呢", ["»S 锁能几个事务一起拿吗"])]),
                ("en", [("sorry what was the definition of turnaround time", ["completion time minus arrival time"]), ("and waiting time", ["turnaround time minus burst time"])]),
                ("zh", [("范式是第几周讲的，那周之后隔多久小测", ["第 3 周", "第 8 周"])]),
                ("en", [("compare FIFO and LRU", []), ("the first one's weakness?", ["»what is the weakness of FIFO"])]),
                ("zh", [("比较 FIFO 和 LRU", []), ("第一个的缺点呢", ["»FIFO的缺点是什么"])]),
                ("en", [("im confused about shared vs exclusive locks", []), ("ok and the other one?", ["»shared vs exclusive locks"])]),
                ("en", [("what is a wait-for graph", []), ("is that the same as in OS", ["»what is a wait-for graph"])]),
                ("zh", [("第一范式要求啥", []), ("那第二呢", ["第二范式（2NF）"])]),
                ("en", [("whats a safe state", []), ("remind me what the time is", []), ("ok back to it, does the banker check a request", ["»banker"])]),
                ("en", [("explain dirty read like im five", []), ("and the other one, non repeatable", ["»explain non repeatable"]), ("which lecture was that, 6 or 7", ["ABC221_第6讲"])]),
                ("en", [("define the page table", []), ("and if there arent enough frames for it", ["»enough frames for page table"]), ("is that the same as deadlock", ["»is page table the same as deadlock"])]),
                ("en", [("how many entries has the page table in lecture 7", []), ("what about the frame table", ["»how many entries has the frame table"])]),
                ("en", [("how often do hard disks fail", ["5 years"]), ("linux crashes once a week right", ["not once a week", "Linux once a month"]), ("how much of the buffer pool is the old part", ["3/8 of the buffer pool"])]),
                ("zh", [("一个线程崩了整个进程会不会崩", ["»一个线程崩溃整个进程会不会崩溃"]), ("Java 也这样吗", ["»一个线程崩溃整个进程会不会崩溃，Java 也这样吗"]), ("刚才那个线程的问题，在第几页讲的", ["OS_线程.pdf", "第 1 页"])]),
                ("zh", [("用户线程有啥好处，毛病又是啥", ["»线程切换快", "»会挡住整个进程"])]),
                ("zh", [("死锁是什么", []), ("那第三周呢", ["»那第三周呢"])]),
                ("zh", [("TLB 的作用是什么", []), ("它全称叫什么", ["TLB 的全称是", "ookaside buffer"])]),
                ("zh", [("FIFO 会不会有 Belady 异常，LRU 呢", []), ("LRU 全称是啥", ["least recently used", "最近最少使用"])]),
                ("zh", [("操作系统和数据库哪门期末占得多", ["40%", "45%"])]),
                ("zh", [("死锁第几周讲来着", ["Week 6"]), ("那周之后讲啥", ["Paging"])]),
                ("zh", [("数据库老师是谁", ["林老师"]), ("周六上午九点去图书馆还书", []), ("那门课期末占多少来着", ["45%"])]),
                ("en", [("which has a bigger final, OS or databases", ["40%", "45%"]), ("do both allow calculators", ["is allowed", "不能带计算器"])]),
                ("en", [("what is deadlock in databases", []), ("is that the same as in OS", ["»vs in operating systems"])]),
                ("en", [("What's 2NF", ["第二范式（2NF）"])]),
                ("en", [("starvation", ["»may starve"]), ("how is it solved", ["»Ageing solves this"])]),
                ("en", [("What is a TLB, why does it help, and which week do we do it?", ["Week 7", "»small, fast cache"])]),
                ("en", [("How much is Test 1 worth and when is it?", ["15%", "Week 9"]), ("and the project?", ["25%", "Week 13"])]),
                ("en", [("Can I bring a calculator to the final?", ["ABC331: A simple calculator is allowed", "ABC221: "]), ("for ABC221 I mean", ["不能带计算器"]), ("and notes?", ["手写笔记"])]),
                ("en", [("my lab report is 2 days late, how many marks do I lose", ["costs 10 marks"]), ("and 5 days?", ["too late"])]),
                ("en", [("Who teaches operating systems and where, and is it the same person as databases?", ["Not the same", "Dr Tan", "Hall C1", "林老师"])]),
                ("en", [("what does lecture 6 say", ["Which one"]), ("the operating systems one", ["»The four necessary conditions"]), ("does it mention thrashing", ["No.", "ABC331_Lecture7_Paging.pdf"])]),
                ("en", [("deadlock in databases vs in operating systems, what's different", ["»也可以设超时", "»four necessary conditions"]), ("which one uses a timeout", ["»也可以设超时"])]),
            ];
            var wrong = 0;
            var (own, was) = (Path.Combine(AppContext.BaseDirectory, "study-" + Guid.NewGuid().ToString("N")[..6]), PromptLanguage.Code);
            try
            {
                // one library for each language: the files are the same, and a new conversation starts with nothing of the last one
                var ready = new Dictionary<string, (CogniCustosRuntime Runtime, SayingModel Model)>();
                foreach (var (language, turns) in talks)
                {
                    PromptLanguage.Set(language);
                    if (!ready.TryGetValue(language, out var there))
                    {
                        there = (CogniCustosRuntime.Create(Path.Combine(own, language)), new SayingModel(language == "zh" ? "这是模型写的一句回答，讲的是资料里的内容。" : "This is one sentence the model wrote about the material."));
                        there.Runtime.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                        foreach (var (name, pages) in files) there.Runtime.KnowledgeStore!.Import(new MaterialImport(name, "material", Path.Combine(own, name), pages));
                        there.Runtime.AddModel(there.Model);
                        ready[language] = there;
                    }

                    var (rt, model) = there;
                    rt.ResetConversation();
                    foreach (var (said, has) in turns)
                    {
                        var before = model.Given.Count;
                        var reply = await rt.ChatReplyAsync(said);
                        var (shown, given) = (string.Join("\n", reply.Notes) + "\n" + reply.Answer, string.Join("\n", model.Given.Skip(before)));
                        foreach (var words in has.Where(h => !(h[0] == '»' ? given.Contains(h[1..], StringComparison.Ordinal) : shown.Contains(h, StringComparison.Ordinal))))
                        {
                            wrong++;
                            Console.WriteLine($"      {said}: no \"{words}\" in: {string.Concat((words[0] == '»' ? given : shown).Replace("\n", " / ").Take(420))}");
                        }
                    }
                }
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }

            return wrong == 0;
        });
    }
}
