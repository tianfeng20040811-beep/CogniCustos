# 门户读取（Moodle）— 结构、规则与排查

> 这一页说明「登录一次 → 扫描 → 待确认 → 落库」这条链在代码里怎么走、依赖哪些页面结构、出问题时看哪里。
> 设计取舍与分步记录见仓库外的 `_review/PORTAL-PLAN.md`（开发过程文档，不进产品）。

## 1. 它做什么

1. 用户在学校门户（elearning.usm.my，Moodle 装在 `/sidang2627/` 下）**登录一次**，登录态只留在内存；
2. 扫描：读门户主页 → 课程页 → 日历（本月 + upcoming）→ 每份作业页，另发现课件文件；
3. 抽取：把页面里的**带日期事件**抽成 `PortalEvent`（课程、类型、标题、日期/时间、状态、URL）；
4. 比对：与主库已有的任务/日程比较，**每个事件一张卡**：
   - 库里没有 → 「新增」卡；
   - 时间变了 → 「更新」卡（确认后写新行，旧行归档）；
   - 一样 → 不出卡；
   - 上次门户上有、这次没了 → 「门户上找不到了」卡（确认后归档）；
   - 课件/planner 文件 → 「是否下载进知识库」卡（确认后才下载 + 解析 + 入库）。
5. 确认后由审批门（`ApprovalGate`）在事务里落库，走和其它写入完全相同的规则。

## 2. 代码位置

| 文件 | 作用 |
|---|---|
| `src/CogniCustos.Core/PortalSession.cs` | 内存 Cookie 仓：按域名/路径/secure/过期匹配，值永不落盘 |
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
| 时间变化 | 更新 | `tasks.update` / `schedule.update`：写新行，旧行 `archived_at` + `superseded_by` |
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
- Cookie 只在内存；登录窗口的 `GetCookiesAsync` 按页面实际路径询问（Moodle 在子路径下时，会话 Cookie 的 path 是 `/sidang2627/`）。
- 响应体有上限（页面 16 MiB、下载 32 MiB）；登录页/401/403 判为 `NeedsLogin` 而不是当成正文。
- 所有写入都经审批门；归档是「隐藏」不是删除。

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
.\samples\CogniCustos.Sample\bin\Debug\net8.0-windows\CogniCustos.Sample.exe --portal-capture "I:\...\fixtures" "https://elearning.usm.my/sidang2627/my/"

# 离线复算：不登录、不联网，直接对已保存的 HTML 跑抽取
.\samples\CogniCustos.Sample\bin\Debug\net8.0-windows\CogniCustos.Sample.exe --portal-events "I:\...\fixtures"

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
- 门户里出现的姓名/学号目前不落盘；如果以后把原始 HTML 存进 `state/portal/`，要先过一次 `SensitiveContentChecker`。
