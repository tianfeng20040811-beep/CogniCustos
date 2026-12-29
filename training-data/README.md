# 训练数据

自己训练的四个小文件（见 [`docs/trained-files.md`](../docs/trained-files.md)）用的就是这里的数据。对话全是为这个项目编的，名字、日期、课程都是假的，没有真实学生的数据。

| 文件 | 条数 | 用来做什么 |
|---|---|---|
| `reader.jsonl` | 24,647 | 练 `.reader`：读懂一句话 |
| `talk.jsonl` | 8,548 | 练 `.talk`：接闲聊、讲一个概念、写短信；两个模型用同一份 |
| `reader-check.jsonl` | 653 | 核对 `.reader`，没有拿去练 |
| `talk-check.jsonl` | 224 | 核对 `.talk`，没有拿去练 |

一行一条，UTF-8。中文和英文各占一半左右，`talk.jsonl` 里另有 323 条马来文。

## 每一栏是什么

- `u`：给模型看的内容。读懂一句话的那份里，先是现在的时间、日历和任务里相关的几行、前一两句，最后一行是学生的新话。
- `a`：应该写出来的答案。`reader.jsonl` 的答案有三样：`lean` 说的是哪一件，`kind` 是哪一类，`say` 是改写成的标准说法。
- `s`：这一条用的指令，只有 `talk.jsonl` 和 `talk-check.jsonl` 有。`reader.jsonl` 每条用的指令都一样。
- `lang`：语言。
- `w`、`rel`：整理时做的记号，没有给模型看。
- `runs`：这一条在哪几批里用过，各用了几次。

## 批次

| `runs` 里的名字 | 条数（含重复用的） | 练的是 |
|---|---|---|
| `2b` | 23,645 | 2B |
| `4b-1`、`4b-2`、`4b-3`、`4b-4` | 16,319、8,576、6,432、10,955 | 4B，一批接着一批 |

## 和考试题的关系

考试用的 1,551 句是另外写的，没有从这里拿。2026 年 12 月 29 日逐句比过，大小写和标点不算：有 25 句和这里的句子一样，都是很短的日常话，例如“ok”“撤销”“undo that”。去掉这 25 句，正确率不变：

| | 全部 1,551 句 | 去掉那 25 句 |
|---|---|---|
| 4B | 1,422 句对，91.7 % | 1,526 句里 1,400 句对，91.7 % |
| 2B | 1,370 句对，88.3 % | 1,526 句里 1,349 句对，88.4 % |

## In English

These are the data behind the four small trained files. All talks were made up for this project. Names, dates and courses are invented, and there is no data of a real student. Each line is one JSON object: `u` is what the model reads, `a` is the right answer, `s` is the instruction (talk files only), and `runs` says in which training runs the line was used and how often. `w` and `rel` are sorting notes that the model never saw. The two `-check` files were not used for training. The 1,551 test sentences were written separately. 25 of them, all very short, such as "ok" and "undo that", also stand here by chance. Without them the rates stay the same: 91.7 % for the 4B model and 88.4 % for the 2B model.
