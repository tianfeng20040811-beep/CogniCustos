# 门户读取（Moodle）— 结构、规则与排查

> 这一页说明「登录一次 → 扫描 → 待确认 → 落库」这条链在代码里怎么走、依赖哪些页面结构、出问题时看哪里。
> 分阶段取舍与合并过程见 PR #3 的说明，以及 `docs/stage1/开发日志_CogniCustos.md` 里对应日期的条目。

## 1. 它做什么

1. 用户在学校门户（elearning.usm.my，Moodle 装在 `/sidang2627/` 下）**登录一次**。登录信息保存在这台电脑上（Cookie 用 Windows DPAPI 加密存一份，登录窗口另有自己的浏览器文件夹 `portal-profile`），直到在设置里点「退出并清除登录信息」；
2. 扫描：读门户主页 → 课程页 → 日历（本月 + upcoming）→ 每份作业页，另发现课件文件；
3. 抽取：把页面里的**带日期事件**抽成 `PortalEvent`（课程、类型、标题、日期/时间、状态、URL）；
4. 比对：与主库已有的任务/日程比较，**每个事件一张卡**：
   - 库里没有 → 「新增」卡；
   - 时间变了 → 「更新」卡（确认后写新行，旧行归档）；
   - 一样 → 不出卡；
   - 上次门户上有、这次没了 → 「门户上找不到了」卡（确认后归档）；
   - 课件/planner 文件 → 「是否下载进知识库」卡（确认后才下载 + 解析 + 入库）。
5. 确认后由审批门（`ApprovalGate`）写入：任务、日程、归档在审批门的事务里；课件在事务外先下载、读出文字，再导入知识库。

## 2. 代码位置

| 文件 | 作用 |
|---|---|
| `src/CogniCustos.Core/PortalSession.cs` | 内存里的 Cookie 仓：按域名/路径/secure/过期匹配。保存登录（DPAPI 加密文件）由 `CogniCustos.Portal.Windows/PortalCookieStore.cs` 负责，退出时删除 |
| `src/CogniCustos.Core/PortalFetch.cs` | 单跳抓取（GET、字节上限、登录墙判定）+ 逐跳校验的读取器（每跳各用自己主机的 Cookie） |
| `src/CogniCustos.Core/PortalLinks.cs` | 链接提取（相对转绝对、去重、过滤非 http）、文件判定（扩展名 / pluginfile / planner 关键词） |
| `src/CogniCustos.Core/PortalCrawler.cs` | 分类（日历/作业/测验/课程/文件/其它）与爬取，含「upcoming + 作业页」的补充读取 |
| `src/CogniCustos.Core/PortalExtract.cs` | Moodle 页面 → `PortalEvent` / `PortalCourse` / 作业状态 |
| `src/CogniCustos.Core/PortalDiff.cs` | 与主库比对：`New / TimeChanged / Unchanged / Gone`，以及卡片文案 |
| `src/CogniCustos.Core/PortalProposals.cs` | 出卡（事件卡、课件卡、消失卡），含去重与 `level` 分档 |
| `src/CogniCustos.Core/PortalStore.cs` | `portal_sites` / `portal_events`：记住上次扫描，用于「消失」检测 |
| `src/CogniCustos.Core/PortalService.cs` | 编排：扫描 → 抽取 → 出卡；并注册 `portal.file` / `portal.archive` 两个 applier |
| `src/CogniCustos.Portal.Windows/WebView2PortalLogin.cs` | 登录窗口（WebView2），按**页面实际路径**导出 Cookie |
| `src/CogniCustos.Ui/ViewModels/PortalViewModel.cs` + `SettingsPage.axaml` | 设置 → 门户：种子地址、登录、立即扫描、状态 |

## 3. 依赖的页面结构（2026-11-29 实测）

**日历月视图**（`/calendar/view.php?view=month`）

- 日期在**日锚点**上：`<a data-action="view-day-link" data-year="2026" data-month="11" data-day="8" …>`；
  两个日锚点之间的事件属于那一天。
- 事件：`<li data-region="event-item" data-event-component="mod_assign" data-event-eventtype="due">`，
  名字在 `span.eventname`，链接在 `a[data-action="view-event"]`。
- `data-event-component`：`mod_assign`=作业、`mod_quiz`=测验、`mod_feedback`/`mod_lesson`/`mod_workshop`=带截止的活动、
  `mod_attendance`=点到（**丢弃**）。
- `data-event-eventtype`：`due`/`close` 是截止；`open` 只表示开放（**丢弃**）。
- 标题里的 "… is due" 会被去掉；`Hide …` 这类筛选菜单行也丢弃。

**日历 upcoming**（同地址 `view=upcoming`）

- 事件项里多一个带日期的 `span`（`class` 含 `date`），例如 `Friday, 4 December 2026, 11:59 PM` → 日期 + 时间。

**课程页**（`/course/view.php?id=`）

- 标题：`<title>Course: CMT221W … | elearn2627</title>`；课程短名取第一个词。
- 活动行：`<a href="…/mod/<kind>/view.php?id=…">` + `<span class="instancename">标题<span class="accesshide">类型</span></span>`。
- 课件识别：`resource`/`folder`/`url` 类型且标题含 `planner|schedule|timetable|teaching plan|course plan|syllabus|timeline`；
  另外任何扩展名属于 `.pdf/.docx/.pptx/.xlsx/…` 的链接也算候选。

**作业页**（`/mod/assign/view.php?id=`）

- `Due date` 行给出准确到分钟的时间；`Submission status` 行给出「No submissions have been made yet」等状态。
- 页面上的 activity id 是**唯一的关联键**：日历事件只带 id，用课程页把 id 映射回课程。

## 4. 卡片语义（用户规则）

| 情况 | 卡片 | 确认后 |
|---|---|---|
| 新事件 | 新增 | `tasks.add`（截止）或 `schedule.add`（有起止时间） |
| 时间变化 | 改时间 | `portal.retime`：原地改同一条任务的截止和同一条全天日程的日期（编号、完成状态不变），旧值复制成一行已归档的副本（`superseded_by` 指向原编号）；旧版本留下的 `tasks.update` / `schedule.update` 卡也原地改 |
| 没变化 | 不出卡 | — |
| 门户上消失 | 门户上找不到了 | `portal.archive`：归档任务/日程，不删除 |
| 课件文件 | 下载课件 | `portal.file`：下载 → `MaterialReader` 解析 → 知识库（`source_ref` = URL） |

- 一张卡只包含一个 change，所以确认/驳回只影响一个事件。
- 同样的卡已在待确认里（同 target + 同 payload）不会重复生成。
- 任务标题带课程前缀（`CMT221W · Tutorial 2 Submission`），diff 用的就是同一个字符串，所以下次扫描能对上。
- `level` 按距今天数分档：≤7 天 `short`、≤30 天 `mid`、更远 `long`。

## 5. 安全规则（沿用应用既有约定）

- 只发 GET；重定向逐跳校验，**跨主机不带上一个主机的 Cookie**；拒绝 https→http。
- 域名必须在允许列表里，**登录成功即视为允许该门户域名**（`WebSourcesService.Allow`）。
- 读取时 Cookie 从内存里的会话取；为了重启后不用重新登录，另有一份用 DPAPI 加密存在本机（只有当前 Windows 用户能解开），退出并清除时删除。登录窗口的 `GetCookiesAsync` 按页面实际路径询问（Moodle 在子路径下时，会话 Cookie 的 path 是 `/sidang2627/`）。
- 响应体有上限（页面 16 MiB、下载 128 MiB）；登录页/401/403 判为 `NeedsLogin` 而不是当成正文。
- 任务、日程和知识库的写入都经审批门；归档是从任务列表里拿掉、不再提醒，行本身不删除。不经审批门、由程序直接写的有：读到的页面文字（存进本机原始区）、门户事件表、读取记录（只留 90 天，可在隐私设置里清空）。

## 6. 怎么加一个新校区/新站点

1. 设置 → 门户，把种子地址改成该站点的登录后主页（例如 `https://<host>/<site>/my/`）；
2. 在「网页浏览配置」里允许该域名（登录门户会自动允许）；
3. 跑一次扫描。若事件数为 0 但页面读到了，说明**页面结构不同**：先看 `--portal-events` 的抽取结果，
   再按 §3 的规则补 `Moodle.*` 的匹配（结构不认识时宁可不产出，也不要猜）。

## 7. 排查

| 现象 | 看这里 |
|---|---|
| 扫描说「还没有登录」 | 先点「登录门户」；登录窗口里的档案在 `%LOCALAPPDATA%\CogniCustos\portal-profile` |
| 扫描说「这一页是登录页」 | 登录态过期或 Cookie 路径没取到；重开登录窗口，确认落地页是 `/sidang2627/my/` |
| 读到页面但没有事件 | 页面结构变化，或该月没有截止类事件（点到与 open 事件被有意丢弃） |
| 卡片里没有时间/状态 | 没读到 upcoming 或作业页（扫描会各读一次）；看扫描状态里的页面数 |
| 课件卡确认后失败 | 卡片结果里会写「下载失败/读不了这个文件/数据库占用」；Moodle 的 `mod/resource` 包装页会被跟随一次 |

## 8. 开发命令

```powershell
# 抓一页样本（登录窗口 + 保存 HTML + 作业页），给解析器当回归样本
.\samples\CogniCustos.Sample\bin\Debug\net10.0-windows\CogniCustos.Sample.exe --portal-capture "I:\...\fixtures" "https://elearning.usm.my/sidang2627/my/"

# 离线复算：不登录、不联网，直接对已保存的 HTML 跑抽取
.\samples\CogniCustos.Sample\bin\Debug\net10.0-windows\CogniCustos.Sample.exe --portal-events "I:\...\fixtures"

# 再进一步：把抽出来的事件生成到临时库的待确认里（不碰真实数据）
... --portal-events "I:\...\fixtures" --stage --root "I:\...\portal-plan-db"
```

自检里与门户相关的用例（`CogniCustos.Selftest`）覆盖：Cookie 匹配、逐跳重定向、字节上限、登录墙、
链接/文件识别、子路径站点、日历/课程/作业解析、diff 四种结果、出卡与去重、归档而非删除、消失检测、
upcoming 时间与作业状态合并。

## 9. 已知边界

- 只有 Moodle 形状的解析器；别的门户需要新的抽取器（接口已是「页面 → PortalEvent」）。
- 只读一条主线：主页 → 课程页 → 日历/作业；不点「下一页」，不处理 JS 渲染的日历。
- 课件下载依赖 `DocumentOpener`：PDF 原生可靠，docx/pptx 需要 Office 转换（这台机器上转换不可靠，会如实报错）。
- 读到的页面文字会原样存进本机的原始区，页面上显示的姓名、学号也在里面；这些文字不上传，也不直接进对话。清除读到的页面内容是第 11 步（F9/F14）的事。

## 10. 设计说明（为什么这样切）

### 10.1 分层与接缝

这条链被切成七段，每一段都能单独测，也都能单独换：

```
登录窗口(Windows)        只做一件事：把登录态交出来
   │  PortalCookie[]
PortalSession            内存 Cookie 仓；只回答「这个 URL 该带哪个 Cookie」
   │  Cookie header
PortalFetcher            一跳 GET；只回答「这一跳拿到了什么」
   │  PortalResponse
PortalReader             逐跳策略：白名单、跨主机、https、登录墙
   │  PortalScan
PortalCrawler            读哪些页（含 upcoming 与作业页）
   │  pages
Moodle.*                 页面 → PortalEvent / PortalCourse / 状态
   │  PortalEvent[]
PortalDiff + Proposals   与主库比对 → 一张卡一个事件
   │  Proposal
ApprovalGate(appliers)   确认后才写；事务 + 归档规则
```

几个刻意的取舍：

- **登录窗口不在 Core 里**：WebView2 是 Win32 组件，放进 `CogniCustos.Portal.Windows`（`net10.0-windows`），
  Core 只接受 `PortalCookie[]`。所以 Core/Ui/测试仍是 `net10.0`，自检里能用假会话跑完整的抓取链路。
- **抓取与读取分开**：`PortalFetcher` 不跟重定向，`PortalReader` 才决定跟不跟；这样「每一跳各用自己主机的
  Cookie」是结构上成立的，而不是靠记得清空请求头。
- **抽取器只认结构，不认语义**：认不出就返回空，由 `PortalCrawler` 的 notes 和扫描状态如实报「一个页面都没读到 /
  没有识别到事件」，不猜。
- **出卡与写入分开**：出卡只是 `Propose`，写库是 applier；这样「确认后才生效」不是约定，而是唯一路径。

### 10.2 数据模型（schema v12）

两张新表 + 两列归档信息：

```sql
portal_sites(id, seed_url UNIQUE, label, enabled, last_scan_at, partition, author, source_ref, representation)
portal_events(id, site_id, course, kind, key, title, due, start_time, end_time, place, status, url,
              first_seen, last_seen, active, task_id, block_id, …provenance…, UNIQUE(site_id, key))
tasks.archived_at / archived_reason / superseded_by
schedule_blocks.archived_at / archived_reason / superseded_by
```

- `portal_events.key = 归一化(课程) | kind | 归一化(标题)`：**时间变了 key 不变**，所以能识别「同一个事件改期」。
- `active` 是「上次扫描还在不在」；`first_seen` 保留第一次出现的时间，扫十次也不会改变它。
- 归档三列让「更新」和「消失」都能留下痕迹：`superseded_by` 指向替代它的新行。

### 10.3 一次扫描的时序

1. 界面调 `PortalService.ScanAsync(seed)`；会话为空 → 直接返回「还没有登录」；
2. `PortalReader` 读种子页（域名不在允许列表 → `Failed` 并说明原因）；
3. `PortalCrawler` 读课程页/日历页，再补读 `view=upcoming` 与最多 20 个作业页；
4. 每个页面先写入**原始区**（`raw_artifacts`，R1：标题 + 可读文本）；
5. `Moodle.*` 抽取事件与课件；用 activity id 把事件关联回课程、时间与提交状态；
6. `PortalDiff` 与 `tasks`/`schedule_blocks` 比对 → 四种结果；
7. `PortalProposals` 出卡：事件卡（新增/更新）、课件卡、消失卡；
8. `PortalEventStore` 记录本次事件并返回「上次有、这次没有」的行；
9. 返回 `PortalScanOutcome`，界面把摘要写到状态行；用户确认后 applier 才落库。

### 10.4 事务边界（踩过的坑）

- `portal.add` / `portal.retime` / `portal.archive` / `tasks.update` / `schedule.update` 都是**事务内** applier：和审批门的
  `conn`+`tx` 同一个连接，原地修改和归档副本同进同退。
- 事件身份（设计稿 03）：活动链接 `/mod/<模块>/view.php?id=N` 的事件键是 `a:N:<类型>`；没有时用日历的 `data-event-id`（`c:`），
  都没有才用课程、种类、标题（`t:`）。事件行记着门户上次的日期和钟点、对应的任务和全天日程、学生的决定（不加入、保持原时间、保留、删掉）。
  门户没变就不再问；"门户上不见了"要月历和课程页两头都没有才提，按编号归档。
- 曾经把 `portal.archive` 写成「另开连接」的普通 applier，结果审批门持着事务时 SQLite 直接报
  `database is locked`（自检 `portal: an event the portal dropped …` 复现并修复）。
- `portal.file` 必须是**非事务**的：它要下载、写盘、导入知识库，无法回滚；代价是它只能单独成卡
  （审批门自身会拒绝「事务 + 文件」混合的变更集）。
- 知识库与主库同一个 SQLite 文件，所以导入时对 `SQLITE_BUSY` 做短暂重试（3 次 × 120ms）。

### 10.5 与 PR #2 的合并（schema 编号）

同事的 #2 也需要 schema 升级（重建检索索引），两边都写了 v11。合并时的处理：

- **#2 的搜索词修复保持 v11**（先发布的编号不动）；
- 门户的归档列与两张表顺延为 **v12**（`Step12Portal`），`Version = 12`；
- 旧库启动时自动 10→11→12 连升，`tasks`/`schedule_blocks` 行保留。

## 11. 怎么继续推进

### 11.1 当前状态

| 项 | 状态 |
|---|---|
| 登录一次 → 扫描 → 原始区 → 出卡 → 确认落库 | 完成，自检覆盖 |
| 时间与提交状态（upcoming + 作业页） | 完成，自检覆盖（假站点） |
| 课件 → 知识库 | 完成，**未对真站下载过** |
| 设置页入口（种子/登录/扫描/状态） | 完成（简版界面） |
| 文档 | 本页 |

### 11.2 下一步（按优先级）

1. **真站验收**（半天）：按 §12 的清单跑一遍，把三件未验证的事坐实：真站上的时间/状态、课件下载、消失卡。
   验收时保存 `--portal-capture` 的样本，作为解析器回归基线。
2. **每日扫描**（1 天）：`InfoPoller` 已有「每天一次」的调度与「启动时跑一次」的习惯，接上 `PortalService.ScanAsync`，
   会话为空/过期时**不静默跳过**，而是在待确认里放一条「门户登录已过期，请重新登录」。
3. **多站点/多校区**（2 天）：`portal_sites` 已经按 `seed_url` 唯一；界面要能列出站点并分别扫描，
   `PortalService` 需要接受 site id 而不是每次现取设置。
4. **其他门户形态**（3 天起）：`IKnowledgeBase` 式的接缝已经有了——增加一个 `IPortalExtractor` 接口，
   把 `Moodle.*` 作为它的一个实现，其它 LMS 再写实现即可。
5. **界面美化**（交给负责 UI 的同学）：现状是可用的最小表单，设计稿见 `docs/UI-SANDBOX.md` 的风格。

### 11.3 风险与回退

- **页面结构变化**：抽取器返回空 → 状态行会写「没有识别到事件」；回退方式是 `--portal-events` 对着新样本调规则，
  不需要动抓取层。
- **登录过期**：扫描会明确报「这一页是登录页」，不会把登录页当正文；重新登录即可。
- **门户限流**：一次扫描是 1 + 课程数 + 1(upcoming) + 所选科目的作业页和测验页 个 GET，且都是顺序请求；
  上限在 `PortalCrawler.DefaultMaxPages`（96 页）和 `MaxRequests`（240 个请求），没读到的页数会写在结果里。
- **schema 冲突**（多人同时升级）：本次已按「先发布者保留编号、后来者顺延」处理；
  继续遵守这条规则就不会再撞。

## 12. 验收记录（2026-11-29）

| 项 | 命令 | 结果 |
|---|---|---|
| 编译 | `dotnet build CogniCustos.slnx -c Debug` | 0 错误，2 警告（原有 CS8602） |
| 后端自检 | `src/CogniCustos.Selftest` | **passed=227 failed=0**（其中门户 20 条） |
| 界面测试 | `tools/CogniCustos.Ui.Tests` | **ALL PASS（172）** |
| 示例端到端 | `Sample --check` | `OK: confirm wrote through the approval gate` |
| 真实样本抽取 | `Sample --portal-events <fixtures>` | 7 条带日期事件 / 5 门课程 / 6 个计划文件 |

门户自检覆盖的 20 条：Cookie 域名/路径/secure/过期匹配、跨主机重定向不带会话、非白名单不请求、
字节上限、200 状态码的登录墙、链接绝对化与文件判定、子路径站点（`/sidang2627/`）、日历月视图解析、
课程页与作业页解析（时间 + 状态）、upcoming 合并、diff 的 new/time-changed/unchanged、出卡与去重、
更新写新行并归档旧行、掉线事件 → 归档卡、课件卡只出一次、扫描写原始区 + 出卡。

