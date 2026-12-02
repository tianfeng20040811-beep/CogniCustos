# 本周更新 · Weekly Update（中英对照 / Bilingual）

> 覆盖 2026-11-25 → 2026-12-02 · `ver1.0.0_261201` → `ver1.0.10_261201`
> 用法：左边中文用于自己看，右边英文可以直接讲。

---

## 1. 总览 / At a glance

| 指标 · Metric | 数字 · Value |
|---|---|
| 提交 · Commits | 74 次（含 5 个 PR 合并） · 74 (including 5 merged PRs) |
| 改动规模 · Diff size | 321 个文件，+50,173 / −2,563 行 · 321 files, +50,173 / −2,563 |
| 版本 · Releases | 11 个：1.0.0（11-30）→ 1.0.10（12-02） · 11 releases: 1.0.0 → 1.0.10 |
| 后端自检 · Self-test | 227 → 251 条 · 227 → 251 assertions |
| 界面测试 · UI tests | 172 → 202 条 · 172 → 202 tests |
| 日均提交 · Commits per day | 11-28: 12 次；11-29: 24 次；12-01: 12 次 |

开场三句 / Opening:

> **中文**：这一周我们把它从"能跑"推到"能演示、能交付"：门户读取、知识库与 AI 笔记接上，数据与配置可以跨版本保留，并且一天一个可运行版本。
>
> **English**: This week we took it from "runs" to "demonstrable and shippable": portal reading, the knowledge base and AI notes landed, data and settings now survive updates, and we shipped a runnable build almost every day.

---

## 2. 六条主线 / Six threads

### 2.1 门户读取（本周最大新功能）/ Portal reading (the largest piece)

**中文**
- 用 WebView2 登录一次学校门户，会话加密保存（DPAPI），下次启动不用再登录。
- 只读抓取，只发 GET；每一跳只带该域名自己的 cookie（逐跳白名单）。
- 把 Moodle 日历与作业页解析成**每种变化一张待确认卡**：新增 / 改期 / 消失 / 课件。
- 确认后写入任务与日历；改期时旧的一行**归档，不删除**。
- 课件卡下载文件、按页取文本，确认后进知识库并带来源。

**English**
- Sign in to the school portal once in an embedded WebView2 window; the session is encrypted on disk (DPAPI) and reused on the next start.
- Read-only crawling, GET only; each hop only carries the cookies of its own host (a per-hop allow-list).
- The Moodle calendar and assignment pages become **one confirmation card per change**: new, rescheduled, gone, or course material.
- Confirming writes the task and the calendar entry; on a reschedule the old row is **archived, not deleted**.
- A material card downloads the file, extracts its text page by page, and adds it to the knowledge base with a source link.

### 2.2 AI 笔记（UC11，同事）/ AI notes

**中文**：每次提问都留档——问题、来源、提议、答案、使用的模型；AI 写的文字标"待核实"，用户可以直接改；还有一栏"给助手的指导"。
**English**: Every request leaves a record — question, sources, proposal, answer, and the model used. Anything the AI wrote is marked as unchecked until the user confirms it, and a guidance box lets the user correct the assistant.

### 2.3 学习计划（UC09 step 1，同事）/ Study plan

**中文**：后端在截止日期之前的空闲时间里排出学习块；页面是一周时间栅格，带演示数据。
**English**: The back end places study blocks in free time before each deadline; the page shows them on a one-week time grid, with demo data.

### 2.4 知识库（同事）/ Knowledge base

**中文**：按页导入材料、回答带来源引用、追问时保留上下文；做过一轮对抗性审查并修复问题。
**English**: Materials are imported page by page, answers cite their sources, and follow-up questions keep the conversation context. We also ran an adversarial review of the import and search paths and fixed what it found.

### 2.5 数据与配置（看不见的工程）/ Data and settings

**中文**
- 数据目录固定到 `%LOCALAPPDATA%\CogniCustos`，不再跟着 exe 走。
- 旧数据自动迁移，连相邻的旧版本目录也能找到。
- `settings.json` 带 `schemaVersion`、未知字段保留、坏文件备份成 `settings.broken-*.json`。
- 数据目录可以搬到别的盘（填路径 → 复制 → 重启生效）。
- 数据库 schema 从 10 升到 12，旧库启动时自动升级。

**English**
- The data folder is fixed at `%LOCALAPPDATA%\CogniCustos` and no longer travels with the executable.
- Existing data is migrated automatically, including a previous version's folder next to the program.
- `settings.json` carries a schema version, keeps unknown fields, and backs a broken file up as `settings.broken-*.json`.
- The data folder can be moved to another drive (enter a path, copy, restart).
- The database schema went from 10 to 12; an older file upgrades itself on startup.

### 2.6 模型与更新 / Models and updates

**中文**
- 本地模型先选大小（0.5B / 1.5B / 3B / 7B），带"按硬件推荐"，选中后才下载。
- 界面语言成为设置项：这次选英语，下次打开还是英语。
- 设置里可以检查更新：从 GitHub 取回新版本并解包到 `updates\`，**不自动替换**正在运行的程序。

**English**
- Local models are chosen by size first (0.5B / 1.5B / 3B / 7B), with a recommendation based on the machine's memory; nothing downloads until a size is picked.
- The interface language is part of the settings: choose English once and it stays English.
- The settings page can check GitHub for a newer build and unpack it into `updates\`; the running program is deliberately not replaced.

---

## 3. 修掉的 bug / Bugs fixed

| 问题 · Problem | 修复 · Fix |
|---|---|
| 点课件卡确认后窗口卡死 · Confirming a material card froze the window | 下载与解析移到线程池，90 秒超时，下载到网页时明确报"登录可能过期" · Moved off the UI thread with a 90-second timeout; an HTML response is reported as an expired session |
| 解压到新文件夹就"丢数据" · Unzipping into a new folder lost the data | 迁移时同时扫描相邻的旧版本目录 · The migration also scans a previous version's folder beside the program |
| 配置文件没有版本，出错就静默重置 · Settings had no version and silently reset | 版本号 + 迁移链 + 坏文件备份 · Schema version, migration chain, broken-file backup |
| 扫描后待确认列表不刷新 · The pending list did not refresh after a scan | 扫描后重新读取待确认项 · Reload the board after the scan |
| 4 种门户变化没有渲染规则 · Four portal change types had no rendering rule | 补齐四类确认文案与卡片 · Added all four confirmation renderers |
| 云模型已配置却被判"缺失" · A configured cloud model was reported missing | 修正探测逻辑 · Fixed the probe |
| 界面字符串散落在代码里 · UI strings were hard-coded | 全部走语言资源，回答跟随界面语言 · Everything goes through the language resources |
| 时间敏感测试跨午夜失败 · A date-sensitive test failed after midnight | 同时接受"今天/昨天" · Accept either today or yesterday |

---

## 4. 工程面 / Engineering

**中文**
- 11 个可运行版本，每个都有安装包与发布说明，回退成本低。
- PR #1–#5 全部合并；main 现在是完整最新代码（一次 312 文件的合并），合并后重新跑过构建与全部测试。
- GitHub 首页 README 原先写 LanceDB / Semantic Kernel / Avalonia 11 / macOS+Linux，已按实际技术栈改正（SQLite 全文检索、自研编排、Avalonia 12、仅 Windows x64）。
- 文档：`docs/PORTAL-WEB.md`、`UPGRADE-PATH.md`、`ANDROID-PORT.md`、`DEMO-GUIDE.md`。

**English**
- Eleven runnable builds, each with a package and release notes, so rolling back is cheap.
- PRs #1–#5 are merged; `main` now holds the complete latest code (a 312-file merge), and the build and all tests were re-run after the merge.
- The front-page README still advertised LanceDB, Semantic Kernel, Avalonia 11 and a macOS/Linux build; it now matches the code — SQLite full-text search, an in-house orchestrator, Avalonia 12, Windows x64 only.
- New documents: `docs/PORTAL-WEB.md`, `UPGRADE-PATH.md`, `ANDROID-PORT.md`, `DEMO-GUIDE.md`.

---

## 5. 讲解顺序（5 分钟）/ Presentation order

1. **数字**（30 秒）：74 次提交、11 个版本、测试从 227 到 251。
   *Numbers: 74 commits, 11 releases, self-tests from 227 to 251.*
2. **演示门户**（2 分钟）：扫描 → 一张卡 → 确认 → 日历。
   *Demo the portal: scan, one card, confirm, calendar.*
3. **演示数据目录与更新检查**（1 分钟）。
   *Demo the data folder and the update check.*
4. **讲一个 bug 故事 + 测试数字**（1 分钟）。
   *Tell one bug story and quote the test numbers.*
5. **收尾**（30 秒）：11 个版本、数据不丢、AI 不能乱写。
   *Close: eleven builds, data survives updates, the AI cannot write without approval.*

---

## 6. 可能被问到 / Likely questions

| 问题 · Question | 回答 · Answer |
|---|---|
| 谁做了什么？· Who did what? | 三条线并行：门户读取、数据与配置、模型与更新；知识库、AI 笔记、学习计划；UI 重构、发布与评审。· Three parallel tracks: portal/data/models; knowledge base, AI notes, study plan; UI refactor, releases, review. |
| 为什么一天一个版本？· Why a release a day? | 改动小、可回退；数据与程序分离，升级不动数据库。· Small changes, cheap rollback; data is separate from the program, so an upgrade does not touch it. |
| 数据会不会丢？· Can the data be lost? | 独立目录、schema 自动迁移、旧记录归档不删除。· A separate folder, automatic schema migration, old rows archived rather than deleted. |
| AI 会不会乱写？· Can the AI write on its own? | 不会：所有写入都过审批门，只有点确认才执行。· No: every write goes through the approval gate, and it only runs after a confirmation. |

---

## 7. 一个故事（最有说服力）/ One story worth telling

**中文**：用户报告"点课件卡的确认后卡死"。我们定位到下载在 UI 线程同步执行；改成后台线程 + 90 秒超时 + 检测"下载到的其实是登录页"；把界面测试改成等待异步确认；当天发布 1.0.7。

**English**: A user reported that confirming a material card froze the window. The download ran on the UI thread; we moved it to the background with a 90-second timeout and a check for "what came back is a login page, not a file", updated the UI tests to wait for the asynchronous confirmation, and shipped 1.0.7 the same day.

---

## 8. 演示前检查 / Before the demo

- [ ] 应用能启动，窗口标题里的数据目录是 `%LOCALAPPDATA%\CogniCustos`
- [ ] 门户已登录过（必要时先点一次「登录门户」）
- [ ] 网络可用（扫描与更新检查都要网）
- [ ] 关掉通知弹窗；窗口 ≥ 1280×720
- [ ] 想演示"确认后落库"，先留一张待确认卡别点
- [ ] 手机拍下第 3、4、6 节
