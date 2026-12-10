# Record sheet / 记录表

One sheet per participant. No name, student number or contact details; no audio or video. / 每人一张。不记姓名、学号、联系方式；不录音录像。

## Before / 开始前

Consent, read aloud / 同意的话（念出来）:

> Taking part is voluntary and you can stop at any time. We only note whether each task was completed, how long it took, your questionnaire answers and your comments, under a code in place of your name. There is no audio or video recording, and we do not look at anything else on your computer. The program and the test data are deleted in front of you at the end. The results are used only in our course report and presentation. We are testing the program, not you. Do you agree?
>
> 参加是自愿的，可以随时停下。我们只记每个任务做没做成、用了多久，还有你的问卷和意见，用编号代替名字。不录音录像，不看你电脑上别的东西。程序和测试数据结束后当面删掉。结果只用在课程报告和演示里。我们测的是程序，不是你。你同意吗？

| pid | year_group | field (computing / non-computing) | own_pc (y/n) | pc_label | ui_lang | package_commit | start_seconds | consent (✓) |
|---|---|---|---|---|---|---|---|---|
| P | | | | | | | | |

`start_seconds`: from double-clicking the program to seeing the Today page (not timed as a task).

## Tasks / 任务

| task | variant | result (A/H/N/n/a) | hints | seconds | user_errors | program_errors | note (one sentence per program error) |
|---|---|---|---|---|---|---|---|
| 1 | | | | | | | |
| 2 | 2 / 2b | | | | | | |
| 3 | 3 / 3b | | | | | | |
| 4 | | | | | | | |
| 4e | | | | | | | |
| 5 | | | | | | | |
| 6 | | | | | | | |
| 7 | | | | | | | |
| 8 | | | | | | | |

Program error = an error message, a wrong answer, no response, or a crash. / 程序出错 = 报错、答错、没反应、闪退。

## SUS (all ten answered; 1 = Strongly disagree, 5 = Strongly agree)

| # | Statement | 中文（我们的译文） | 1–5 |
|---|---|---|---|
| 1 | I think that I would like to use this system frequently. | 我想我会愿意经常使用这个程序。 | |
| 2 | I found the system unnecessarily complex. | 我觉得这个程序复杂得没有必要。 | |
| 3 | I thought the system was easy to use. | 我觉得这个程序容易使用。 | |
| 4 | I think that I would need the support of a technical person to be able to use this system. | 我想我需要懂技术的人帮忙，才能使用这个程序。 | |
| 5 | I found the various functions in this system were well integrated. | 我觉得这个程序的各项功能整合得很好。 | |
| 6 | I thought there was too much inconsistency in this system. | 我觉得这个程序里不一致的地方太多。 | |
| 7 | I would imagine that most people would learn to use this system very quickly. | 我想大多数人都能很快学会使用这个程序。 | |
| 8 | I found the system very cumbersome to use. | 我觉得这个程序用起来很麻烦。 | |
| 9 | I felt very confident using the system. | 使用这个程序时我很有信心。 | |
| 10 | I needed to learn a lot of things before I could get going with this system. | 我要先学很多东西，才能开始使用这个程序。 | |

Score: odd items = answer − 1; even items = 5 − answer; sum × 2.5 (0–100). A sheet with a missing answer is left out of the mean and counted apart.

The Chinese wording is our own translation. The source of the questionnaire and any recognised Chinese version are still to be checked by the report author [UNVERIFIED]; until then only the English statements go into the report.

## Open questions / 开放问题（记要点，不写能认出人的细节）

1. Which step held you up the most? / 哪一步最让你卡住？
2. Which feature would you use yourself, and why? / 哪个功能你自己会用？为什么？
3. Compared with the chat AI tools you use now, what is different about this program? / 和你现在用的聊天式 AI 比，这个程序有什么不同？

## End / 结束

Delete the program folder, the test data and `%LOCALAPPDATA%\CogniCustos` in front of the participant. Take away only `env-Pn.txt` and this sheet.
