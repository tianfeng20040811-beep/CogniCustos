# CogniCustos — 从源码构建、自检与打包

> **已经可以下载运行了**：见 [Releases](../../../releases)（Windows x64，免安装）。这份代码的版本是 1.1.2，发布页上目前最新的是 1.0.22。
> 下面的说明保留为「从源码构建与自检」的参考。

这份文件从 2026 年 11 月的架构验证版写起。那一版是**一个能跑的“系统与操作层面”的主体**，用来验证：

1. 分层是否成立（UI / 编排 / 模型 / 工具 / 数据 各自可换）；
2. “AI 只能提议、人确认后才落库”这条规则能否在代码层面强制；
3. 既有 JS 仓库的能力能不能通过**接口**接进来，而不是被重写或丢弃。

那时的界面是占位的，后来已经换掉。

---

## 〇、可运行小样（UI + 运行时，单独目录）

`samples/CogniCustos.Sample/` 把 `src/CogniCustos.Ui` 的界面接到本仓库的运行时上，用一条闭环验证"设计 → 数据"：

```
提醒条 / 三张卡  ←  任务、日程、待确认提议、沙箱笔记（真实数据）
确认 / 无视        →  审批处理器（真写 SQLite）
编辑笔记           →  沙箱 notes 分区
底部输入           →  runtime.ChatAsync（Ollama 在则真跑，不在则降级）
```

```bash
dotnet run --project samples/CogniCustos.Sample                      # 开发运行
samples/CogniCustos.Sample/bin/Debug/net8.0/CogniCustos.Sample.exe --check   # 不开窗口，验证落库
```

界面通过 `IShellDataSource` 这个接缝取数据；默认实现是演示数据（测试与出图用它），
小样传入基于 `CogniCustosRuntime` 的实现。打包（自包含、免装 .NET）：

```powershell
dotnet publish samples/CogniCustos.Sample -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -o artifacts/pack/CogniCustos

# 发布包里不该带的三类东西：调试符号、WebView2 的 XML 文档、别的平台的原生库
Get-ChildItem artifacts/pack/CogniCustos -Recurse -File -Filter *.pdb | Remove-Item -Force
Get-ChildItem artifacts/pack/CogniCustos -Recurse -File -Filter 'Microsoft.Web.WebView2*.xml' | Remove-Item -Force
Get-ChildItem artifacts/pack/CogniCustos/runtimes -Directory |
  Where-Object { $_.Name -ne 'win-x64' } | Remove-Item -Recurse -Force

# 开发/演示入口不是给用户的：它启动的是演示数据（AKP202w 等），点开会被当成真实内容
# （CogniCustos.Ui.dll 要留着，Sample 依赖它；去掉的是能启动的 exe 与其配置）
Get-ChildItem artifacts/pack/CogniCustos -File |
  Where-Object { $_.Name -like 'CogniCustos.Ui.exe' -or $_.Name -like 'CogniCustos.Ui.deps.json' -or $_.Name -like 'CogniCustos.Ui.runtimeconfig.json' } |
  Remove-Item -Force

# 对外的程序名是 CogniCustos.exe（README 与使用说明都这么写）。只改 exe 文件名：apphost 内嵌的
# 程序名是 CogniCustos.Sample，运行时配置与依赖清单仍按原名查找，两个 json 保持原名即可
Move-Item artifacts/pack/CogniCustos/CogniCustos.Sample.exe artifacts/pack/CogniCustos/CogniCustos.exe -Force
Remove-Item artifacts/pack/CogniCustos/createdump.exe -Force -ErrorAction SilentlyContinue

# 原生库（LLamaSharp / ONNX Runtime）依赖 VC++ 运行库：拷到程序旁边，别的电脑不用另外装
foreach ($d in 'msvcp140.dll','msvcp140_1.dll','vcruntime140.dll','vcruntime140_1.dll','vcomp140.dll') {
  Copy-Item (Join-Path $env:SystemRoot "System32\$d") artifacts/pack/CogniCustos -Force
}

# 包里只有一个顶层文件夹，解开即用
tar -a -c -f artifacts/CogniCustos-ver1.1.2-win-x64.zip -C artifacts/pack CogniCustos
```

`Directory.Build.props` 已经在 Release 下关掉 `DebugType`（此前 pdb 占了 100 MB）；其余几项在 publish 之后清，因为 NuGet 的原生包会把所有平台的 `runtimes/` 一起复制。清理后从发布目录直接跑一次 `--check`（改名后是 `CogniCustos.exe --check`）再打包，确认没有删到需要的文件。

协作者另有一份更完整的流水线 `scripts/publish-release.ps1`：在上述步骤之外还会装内置模型、OCR/语音模型、`THIRD-PARTY-NOTICES.txt`、做隐私扫描，并在新文件夹里验证 zip；它需要 `-RedistDir`、`-ModelFile`/`-NoModel`、`-OcrDir`/`-NoOcr`、`-SpeechModelFile`/`-NoSpeechModel` 与运行时包（默认 8.0.34），这些素材不在仓库里。上面的简版只做程序本体，模型留给用户在应用内下载。

细节见 `samples/CogniCustos.Sample/README.md`。

## 一、它在架构验证版时能做什么（2026-11 实测）

> 第一到八节是 2026 年 11 月架构验证版的记录，留作历史，里面的数字和「没接」「占位」都是那时的。现在的功能看 [README](../README.md) 和 `docs/user-guide/`，自检和界面测试的条数以运行时打印的为准。

| 能力 | 状态 |
|---|---|
| 工具注册表（MCP 形状：name + description + 参数 + 单一 invoke） | ✅ 11 个工具 |
| AI 私有沙箱（文本分区，`brief/notes/proposals/output`，append-only 思考日志） | ✅ |
| 确认处理器（提议 → 批准/驳回 → 应用；重启不丢） | ✅ 持久化 JSON |
| 主数据库（SQLite：任务 / 截止） | ✅ |
| **规划层次（长期 / 中期 / 短期 + 父子归属）** | ✅ 原地迁移旧库 |
| **日程（日 / 周视图，时段块）** | ✅ 与任务同库，独立表 |
| 提醒（轮询已到期任务，25 小时内触达一次） | ✅ |
| 本地模型对话（Ollama，`/api/chat`、`/api/embeddings`） | ✅ 已连 qwen2.5:7b |
| 模型按角色路由 + 无模型时的备用回答（不编造内容） | ✅ |
| 知识库检索（关键词占位实现，接口与 LanceDB 一致） | ✅ 占位 |
| **敏感内容本地检查（规则层，9 类）** | ✅ 不联网，只报告不静默改写 |
| **云端模型 + 出站闸门**（OpenAI 兼容端点） | ✅ 检查→拦截/放行→审计 |
| **出站审计**（含被拒记录） | ✅ JSONL，`/audit` 可查 |
| **只读文件访问**（限制在应用目录内，≤512 KB） | ✅ 无任何写工具 |
| **自文档检索**（README + 源码，AI 能解释系统怎么用） | ✅ 启动时自动索引 |
| **学校门户读取**（WebView2 登录一次 → 扫描日历/作业 → 每事件一张待确认卡 → 确认后落库） | ✅ 结构、规则与排查见 `docs/PORTAL-WEB.md` |
| 大学门户只读读取（经本地 HTTP 接口复用 cookie-whitelist） | ⚠️ 旧的 sidecar 预留接口保留，但已被上面的门户读取取代 |
| 图像识别 | ❌ 仅预留 `ModelRole.Vision`，未接 |
| MCP 协议的真正实现（JSON-RPC over stdio/HTTP） | ❌ 工具已是 MCP 形状，但还没有协议层 |

自检：**242 条离线不变式**（其中门户相关 20 条）+ 界面测试 202 条，全过。

```bash
dotnet build -c Debug
dotnet run --project src/CogniCustos.Selftest -c Debug          # 37/37
$env:COGNICUSTOS_LIVE_MODEL="1"; dotnet run --project src/CogniCustos.Selftest -c Debug   # + 3 条真模型
dotnet run --project src/CogniCustos.Desktop                    # 打开窗口
```

> 本机注意：这个沙盒下 `dotnet restore/build` 会因 SChannel 凭据不可访问而失败，必须在完全权限下执行。

---

## 二、分层与“两个接口”

```
Avalonia UI  (CogniCustos.Desktop)
      │  只依赖接口，不认识模型也不认识 SQL
CogniCustos.Core
   ├─ CogniCustosRuntime     组装 + 对话循环
   ├─ ToolRegistry           ← 接口一：工具（MCP 形状）
   ├─ ModelRouter            ← 接口二：模型（按角色选）
   ├─ ApprovalGate           提议 / 批准 / 驳回 / 应用
   ├─ SandboxStore           AI 的文本沙箱
   ├─ SqliteTaskStore        主库（AI 写不进来）
   ├─ KeywordKnowledgeBase   知识库（LanceDB 的目标位）
   └─ ReminderService        本地提醒
CogniCustos.Adapters
   ├─ OllamaModelProvider    直接说 Ollama REST
   └─ PortalSidecarTool      GET-only，指向既有 JS 实现
CogniCustos.Contracts       全部接口与 DTO，无依赖
```

**AI 能写什么**：只有 `SandboxStore`。对主库和知识库的每次修改都是一条 `Proposal`，存在沙箱里，等人在 UI 上点“批准”，再由 `ApprovalGate` 的应用器写入。

---

## 三、和既有仓库的关系（接口耦合，不复制粘贴）

| 既有仓库 | 在本骨架里的位置 | 处理方式 |
|---|---|---|
| `dsh-plugin-sandbox-mode` | `SandboxStore` | **借设计**：单文档为唯一事实源、按节替换、独立思考日志；不搬代码 |
| `dsh-plugin-ollama-bridge` | `OllamaModelProvider` | **借接口**：直接说同一套 Ollama REST，因此两个实现可共存、可替换 |
| `dsh-plugin-cookie-whitelist` | `PortalSidecarTool` | **留接口**：只发 GET，通过本地 HTTP 合同调用既有实现；未配置时如实失败 |
| `dsh-video-localmodel` | `ModelRole.Vision` | **留位**：多模态角色已在路由里，实现待接 |
| `dsh-plugin-mail-triage` | — | 未接。邮件在内部文档里算 MVP，本轮未纳入 |
| `dsh-resource-guard` | — | 不接。它是工具链闸门，不属于产品 |

`PortalSidecarTool` 期望的合同（任何实现都能满足）：

```
GET {base}/v1/status                    -> { ok, vaultDomains: [] }
GET {base}/v1/read?url=...&domain=...   -> { ok, title, text, links: [] }
```

---

## 四、和两份计划文档的关系

- 架构与术语遵循 `CogniCustos_Extended_Proposal_clean.docx`：七模块、两个接口、只读边界、沙箱暂存、确认后应用。
- 优先级参考 `内部文档.docx`：先“模块化骨架 + 工具层 + GUI + 多模态接口”，其余往后。
- **冲突未解决的那部分不在本骨架里表态**（邮件是否入 MVP、AI 能否直写知识库、NAS、识图范围）。骨架只提供机制，不替计划做决定。

---

## 五、已知限制（都是有意留下的）

- 对话循环最多 3 步工具调用；没有规划器、没有反思、没有记忆压缩。
- 协议是“宽松解析 + 严格执行”：模型把工具名写进 `action` 也能认，但认不出就原样显示，绝不猜测。
- 知识库是关键词打分，不是向量检索；接口稳定，实现可换。
- 没有多用户、没有登录、没有加密存储（本地单机假设）。
- UI 只有最小交互，没有设计；截图仅供确认“确实跑起来了”。

---

## 六、下一步（按依赖排序，不是按优先级）

1. 把 `ToolRegistry` 包一层真正的 MCP server（stdio），让外部 agent 也能接；
2. 接 `ModelRole.Vision`（本机有 qwen3-vl），把图像 → 文本的链路补上；
3. `KeywordKnowledgeBase` 换成 LanceDB（接口不变）；
4. 门户 sidecar：给 cookie-whitelist 补一个 `/v1/read` 端点，或写一个独立 Node 小进程；
5. 邮件分诊接口化接入；
6. 再谈 UI 设计。

---

## 七、状态

2026-11-17 第二轮：补上提案目标 2（只读文件工具）、目标 3（本地敏感检查 + 云端通路）、目标 7（自文档检索），
并加了出站审计（§5.2.6 要求“包括被拒的请求”）。`passed=29 failed=0`。截图：`docs/screenshot-main.png`。

第一轮（2026-11-16）：分层骨架、确认处理器、沙箱、SQLite、提醒、Ollama 对话、关键词检索、门户接口位。

**出站闸门的行为**（这是本轮最需要验收的部分）：

```
cloud.ask → 本地规则检查（9 类：邮箱/电话/学号/密钥/密码/银行卡/身份证…）
          ├─ 干净      → 发送 → 审计 "sent"
          ├─ 命中      → 拒发 → 审计 "refused"，返回理由 + 脱敏预览
          └─ 命中+人工放行 → 发送 → 审计 "sent-overridden"
```

---

## 八、UI 沙箱（2026-11-20）

界面从这一版开始独立开发：新增 `src/CogniCustos.Ui`，**不引用** Core / Adapters，用假数据把
主窗口（顶栏 / 三张卡片 / 推理记录 / 输入条 / 右侧竖排栏）和三个抽屉（菜单抽屉、预留功能区、设置页）做出来。
界面按 **1280×720（16:9）** 画布设计并整体等比缩放到窗口（16:9 铺满，其他比例留边、不变形）；结构是"左栏 logo+推理记录 / 顶部今天提醒条 / 三张卡（首张是压缩日历）/ 输入框 / 右栏"。文案在 `Resources/Lang.*.axaml`（运行时切换，按钮显示当前语言；新增语言=复制一份文件、只改值并登记到 `Localizer.Languages`）。配套 `tools/CogniCustos.Ui.Shots` 可无头渲染 10 个状态，`tools/CogniCustos.Ui.Tests` 有 44 条无头断言（非 0 退出即失败）。

- 框架：Avalonia **12.1.6**（全解决方案已从 11.2.3 升级，`Selftest 37/37` 仍全过）；包版本集中在 `Directory.Packages.props`
- 结构、交互、设计约定、回归测试与"还没做的事"：见 [docs/UI-SANDBOX.md](docs/UI-SANDBOX.md)
- VS Code：`.vscode/launch.json` 已配好「跑窗口 / 跑回归 / 无头出图 / 跑旧骨架」四个 F5 配置


