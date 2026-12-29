# 演示手册 · Demo Guide（中英对照）

> 用途：明天现场演示与英文讲解时的**提示卡**，不是逐字稿。左边是"讲什么"，右边是"怎么说"。
> 版本：v1.0.10_261201 · 数据目录可配置 · 门户读取可用

---

## 1. 一句话定位（开场用，挑一句）

| 中文 | English |
|---|---|
| 一个本地优先的 AI 学习助手：AI 只能提议，人确认后才写入；你自己说要改期的，当场改好，可以撤销。 | A local-first AI study assistant. The AI only *proposes*, and a proposal is written only when you confirm it. A move that you ask for yourself is made at once and can be undone. |
| 它把课程门户、邮件、任务、日历和知识库接到一个受控的 AI 上。 | It connects the course portal, email, tasks, calendar and a knowledge base to one *controlled* AI. |
| 所有数据留在本机；云端模型是可选项，不是前提。 | Everything stays on this machine; a cloud model is optional, not required. |

---

## 2. 演示流程（10 分钟版）

| 步骤 | 界面 | 讲什么（English） |
|---|---|---|
| 1 | 启动 → **Today** | "This is the home screen: what's due, and what's waiting for my decision." |
| 2 | **To confirm** | "Two cards here: one deadline from the portal, one from my mailbox. Let me open this one." |
| 3 | 卡片详情 | "Before I confirm, it shows **exactly what will be written**. That's the core rule of the app." |
| 4 | 点 **Confirm** | "Now it lands in my calendar and task list. If the portal later changes the date, the old row is **archived, not deleted**." |
| 5 | **Calendar** | "Here is the entry it created — same date, same time, same room." |
| 6 | **Study** | "Recent documents, the pages I keep re-reading, and a review sheet built from my own material." |
| 7 | **AI notes** | "Every question leaves a record: question, sources, proposal, answer, model. Anything the AI wrote is marked **unchecked** until I confirm it." |
| 8 | **Settings → Portal** | "Sign in once in the embedded browser; the session is encrypted on disk. Then a scan reads the calendar and the assignment pages." |
| 9 | 点 **Scan now** | 等结果读出："Twenty-two pages, four dated events, four event cards and seven material cards — each one asks before it writes anything." |
| 10 | 打开**课件卡** → Confirm | "Downloads the file, extracts its text page by page, and adds it to the knowledge base with a source link." |
| 11 | **Settings → Model** | "Local model: I pick a size, or let it recommend one for this machine. Nothing downloads until I choose." |
| 12 | **Settings → Privacy** | "Data folder, current version, and a check for updates. The database and models can live on another drive; the settings stay in my user folder." |
| 13 | 收尾 | "Replacing the program never touches my data — the schema migrates forward on startup." |

**5 分钟精简版**：步骤 2–4（待确认）→ 8–10（门户）→ 13（数据保留）。

---

## 3. 每个界面的三句话（英语，可念）

- **Today**：*"Today's reminders and two things waiting for me. Nothing here was written by the AI without approval."*
- **To confirm**：*"One deadline from the portal, one email that looks like an announcement. I can confirm, ignore, or edit — the edit changes what will be written."*
- **Calendar**：*"A week view; the block it just created is here."*
- **Study**：*"My reading history, the pages I struggle with, and a one-page review sheet."*
- **AI notes**：*"This is the AI's own notebook: what it asked, what it found, what it proposed. I can correct it directly."*
- **Portal**：*"One sign-in, then it reads what I can already see in my browser — calendar events and assignment due dates."*
- **Model**：*"Model size matters on a laptop. It suggests one from the available memory; I decide."*
- **Privacy**：*"Where the data lives, and the version. Both are settings, not assumptions."*

---

## 4. 设计取舍（如果有人问"为什么这样做"，用这四句）

1. *"The AI never writes directly. It stages a **proposal**; the **approval gate** applies it inside a transaction."*
2. *"Old data is **archived**, not deleted — a portal that changes its mind must not erase my history."*
3. *"Pages are read **one hop at a time**, and each hop only gets the cookies for its own host."*
4. *"The schema has a version and a migration step; that's why an update keeps my database."*

架构词：
- **four zones**: raw → sandbox → main database → knowledge base
- **tools are MCP-shaped, but there is no JSON-RPC layer yet** (be honest)
- **read-only crawler**, **proposal cards**, **cited answers**

---

## 5. 可能忘的术语（中 → 英）

| 中文 | English | 备注 |
|---|---|---|
| 待确认 | to confirm / pending | "pending items" |
| 提议 | proposal | |
| 审批门 | approval gate | 核心概念 |
| 确认 / 驳回 | confirm / reject（或 ignore） | |
| 归档（不删除） | archive, not delete | |
| 原始区 | raw zone / raw material | |
| 沙箱 | sandbox | |
| 知识库 | knowledge base | |
| 检索、带来源引用 | retrieve, cite the source | |
| 课程门户 | course portal (Moodle) | |
| 登录一次 | sign in once | |
| 会话 / Cookie | session / cookie | |
| 抓取、解析、抽取 | crawl, parse, extract | |
| 作业截止日期 | assignment due date | |
| 提交状态 | submission status | |
| 课件 / 教学计划 | course material / course planner | |
| 本地模型 | local model (on-device) | |
| 量化模型 | quantized model | |
| 云端模型 | cloud model | |
| 离线可用 | works offline | |
| 本地优先 | local-first | |
| 回滚 / 迁移 | roll back / migrate | "schema migration" |
| 回归测试 | regression test | |
| 自检断言 | self-test assertions | "251 assertions" |
| 界面测试 | UI tests | |
| 兼容性 | compatibility | |
| 数据目录 | data folder | |
| 更新检查 | update check | |

---

## 6. 常用句式（卡壳时直接念）

**开场**
- *"Let me show you the flow first, then the design decisions behind it."*

**解释卡片**
- *"This card tells me what will change **before** anything is written."*
- *"If I don't like it, I can edit the field and the sentence updates."*

**解释门户**
- *"The portal is behind a university login, so the app opens a real browser window once — I sign in, it keeps the session encrypted."*
- *"It then reads only what I can already see: the calendar and the assignment pages."*

**解释更新**
- *"An update replaces the program, never the data. The database upgrades itself on startup."*

**回答"AI 会不会乱写"**
- *"It can't: every write goes through the same gate, and the gate only runs after I press confirm."*

**回答"为什么不是网页版"**
- *"Because the point is local data and the portal session. A server would have to hold both."*

**结尾**
- *"That's the whole loop: read → propose → confirm → write. Everything else is detail."*

---

## 7. 现场故障预案（讲的时候不慌）

| 现象 | 应对（English） |
|---|---|
| 门户扫描很慢 | *"It's reading about twenty pages; the status line updates when it finishes."*（然后继续讲设计，别盯着转圈） |
| 登录态过期 | *"The portal session expired — that's expected; I'll sign in once more."* |
| 课件卡下载失败 | *"This file needs a converter that isn't installed; the card reports it instead of pretending."* |
| 卡片没出现 | *"The scan found no new items — which is also a valid result; it means nothing changed since the last scan."* |
| 模型没配 | *"A local model is optional for this demo; the pending cards and the portal scan don't need one."* |

---

## 8. 演示前 5 分钟检查

- [ ] 应用能启动，窗口标题里的数据目录是 `%LOCALAPPDATA%\CogniCustos`
- [ ] 门户已验证登录过（设置 → 门户 显示种子地址；必要时先点一次「登录门户」）
- [ ] 网络可用（门户扫描、更新检查都要网）
- [ ] 关掉通知/微信弹窗；窗口调成 1280×720 以上
- [ ] 想展示"确认后落库"的话，先留一张待确认卡不要点
- [ ] 手机拍下本页第 5、6 节，卡壳时看一眼

---

## 9. 三个可能被问到的问题（准备好答案）

1. **"Is the AI talking to the cloud?"**
   *"Only if I configure a cloud model; the outbound gate checks the text first and logs every decision. This demo runs on local models."*

2. **"Why SQLite instead of a vector database?"**
   *"Exact quotes and citations matter more than fuzzy similarity at this size; the knowledge base is full-text search inside the same file. Vectors can come later."*

3. **"Cross-platform?"**
   *"The core is portable .NET and the UI is Avalonia, but only Windows x64 is built and tested today. Android is a long-term plan, documented but not scheduled."*
