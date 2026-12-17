# Task cards / 任务卡

Read each card aloud. Do not show how to click. / 照念，不教怎么点。

1. Next Tuesday from 3 pm to 4 pm you will return books to the library. Put this into the calendar by chatting with the assistant.
   你下周二下午三点到四点要去图书馆还书。请和助手聊天，把这件事放进日历。
2. `notice.png` on the desktop is a notice about a replacement class. Send the picture to the assistant and get the class into the calendar.
   桌面上的 `notice.png` 是一张补课通知。把图发给助手，让补课进日历。
3. The knowledge base holds the ABC221 course plan. Ask when Assignment 1 is due, then say which page the answer comes from.
   知识库里有一份英文的 ABC221 课程计划。请用中文问：作业 1 什么时候交？再说出答案出自哪一页。
4. Open page 2 of `ABC123_L3.pdf` in Intensive reading, select the paragraph about the stack and have it explained; then click one "Source" line to see where it is on the page.
   在「资料精读」打开 `ABC123_L3.pdf` 第 2 页，选中讲栈的那段，让程序讲明白；再点讲解里的一条「依据」看原文在哪。
5. Have the program plan your study for the next 7 days and keep the plan.
   让程序排接下来 7 天的学习计划，并留下来。
6. Have the program check the mail, find one with a deadline or an exam time, and put it into the calendar or the tasks.
   让程序检查邮件，找一封有截止或考试时间的，放进日历或任务。
7. Have the program check whether this computer can run it properly, and copy the result.
   让程序检查这台电脑能不能正常运行它，并复制结果。
8. Use the search to find the entry from task 1 and open it.
   用搜索找到任务 1 的那条日程并打开。

## For the host only / 只给主持人看

| # | Done when / 做成的标准 | Alternative / 替代做法 |
|---|---|---|
| 1 | After Confirm, next Tuesday has 15:00–16:00 | |
| 2 | 2027-01-12 has 10:00–12:00 | 2b: if the picture is not read (the text reader is in the package, no Ollama needed), paste `notice.txt` |
| 3 | Week 6, page 2 | 3b: participant who uses only English asks in English |
| 4 | 4: an explanation appears. 4e: a Source line clicked and its place seen (reading the mark out also counts when there is no Source line) | |
| 5 | The plan page has blocks, confirmed or kept | |
| 6 | One card confirmed; it is in the calendar or on the task page | |
| 7 | The result is listed and copied; paste it into `env-Pn.txt` | |
| 8 | The entry is open | |

- A feature missing from the package being tested: write `n/a`, not `N`.
- Give one hint only after 60 seconds stuck or when asked. At 3 minutes write `N`, show it once, go on.
- Result: `A` alone, `H` with hints (write how many), `N` not done. Seconds from the end of reading the card.
