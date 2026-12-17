> 开发、构建、自检与打包说明见 **[docs/README-CORE.md](docs/README-CORE.md)**（可运行骨架 + UI 沙箱 + 小样）。
> 最新可运行版本：**[ver1.0.21_261201](../../releases/tag/ver1.0.21_261201)** — Windows x64，免安装，解压即可运行。

<div align="center">

<h1>CogniCustos</h1>

<p><b>知识管理者 · 本地优先的个人 AI 学习助手</b></p>

<p>让 AI 全知，让用户全能。</p>

<p><sub>Local-first · Private · Offline-ready · Multimodal</sub></p>

<p>
  <img alt="status" src="https://img.shields.io/badge/status-v1.0.10__261201-16A34A?style=flat-square" />
  <img alt="platform" src="https://img.shields.io/badge/platform-Windows%20x64-2563EB?style=flat-square" />
  <img alt="dotnet" src="https://img.shields.io/badge/.NET-8%2B-512BD4?style=flat-square&amp;logo=dotnet&amp;logoColor=white" />
  <img alt="avalonia" src="https://img.shields.io/badge/UI-Avalonia%2012-8B5CF6?style=flat-square" />
  <img alt="local-first" src="https://img.shields.io/badge/local--first-offline%20ready-16A34A?style=flat-square" />
  <img alt="mcp" src="https://img.shields.io/badge/tools-MCP-shaped-7C3AED?style=flat-square" />
  <img alt="sdg4" src="https://img.shields.io/badge/SDG%204-Quality%20Education-C5192D?style=flat-square" />
</p>

</div>

---

## 💡 项目简介

**CogniCustos**（*Cognition* × *Custos*，认知的守护者）是一个**本地优先的个人 AI 学习助手**。它把「数据库 + 知识库 + AI Harness（模型编排与工具调用框架）」组合成一个整体：任务与日程落在 SQLite，资料与笔记沉淀为可检索的 SQLite 知识库（全文检索），AI 通过工具层在两者之间流转。

- **无服务器、无登录**：所有数据（数据库、知识库、邮件缓存）只留在本地设备；
- **模型与数据源可配置**：云端 API、本地量化模型、NAS、网盘、邮件与社交消息，按需接驳；
- **不只是回答**：AI 会主动标注、总结、产出，并把结果直接写回数据库与知识库。

它面向**大学生、研究生与自学者**，源于一个很具体的处境：课程多、DDL 密集、资料散落，自学又缺少方向。目标也很明确——做一个高度集成、深度本地、主动省时、低使用成本的学习助手。

## ✨ 核心特性

- 🔒 **本地优先，配置自由** — 数据隔离在设备本地，无服务器、无登录；云端 API、本地模型、NAS、网盘与邮件 / 社交消息都按需接驳。内置小模型还可以作为隐私守门人，先对敏感内容过滤或脱敏，再决定是否外发。
- 🗂 **数据库 × 知识库 × AI 三位一体** — 结构化数据与语义检索各司其职，AI 在同一上下文中完成查询、整理、写入与调用。
- 📥 **AI 主动落库** — 不必先问“要不要产出”：日程规划、学习方案、课程准备、学术工具、项目指导等产出会直接写进数据库 / 知识库——用户要用时调用，不用时就是 AI 自己的上下文。
- 📬 **主动式信息管家** — 读取邮件与社交消息，联网检索学校官网（课表、校历、教授信息），主动生成通知、提醒与日程草稿；邮件只做总结、标注、筛选和分类，删除与否始终由用户决定。
- 🎓 **学校门户读取** — 内嵌浏览器登录学校门户**一次**，之后扫描日历与作业页，把每个事件变成一张**待确认卡**（新增 / 时间变化 / 门户上消失 / 课件是否收进知识库）。确认后才写进任务与日程；更新时旧行**归档而不删除**，课件确认后才下载并解析进知识库。（详见 [docs/PORTAL-WEB.md](docs/PORTAL-WEB.md)）
- 📝 **AI 笔记** — 每次提问留一条记录：问题、查到的资料、提议、回答、用的模型；AI 写的内容标「待核实」，学生确认后去掉。可以写「给助手的指导」，它只是偏好而不是命令；学生亲手写在本机的话不会发到云端。
- 🗓️ **学习计划** — 按截止日期把学习时间排进空档（后端自动排块 + 周视图时间网格），计划落库前同样走确认。
- 🧩 **工具层（MCP 形状）** — 数据库、知识库、文件、沙箱、邮箱都以工具形式注册，写入统一经过审批门；工具经进程内的 MCP 列出和调用，不开端口。
- 📖 **自带说明书的 AI** — AI 可以只读地查看项目全部代码与内置文档，清楚自己能做什么、怎么用，因此也能反过来教会用户使用。
- ⚡ **小模型兜底，省 token** — 内置 2B（移动端）/ 4B（PC）量化模型：断网时可应急对话，日常处理大量简单文本；复杂任务再交给云端或更大的本地模型。
- 🎨 **多模态统一调度** — 识图与语音先转成结构化输入，再由主推理模型判断任务类型，分派给图像、声音、代码等能力。

### 🧪 设计亮点：AI 私有沙箱

这是项目最核心的差异化设计：AI 拥有一个**专属文本沙箱仓库**，可以在任何时间写任何内容，但**不能执行脚本**。

- **写给自己看**：默认不为人类阅读做适配，用于自我分析、总结、研究，甚至可选的人格建模；
- **先草稿、后确认**：需要修改主数据库的操作（如更新日程）先落在沙箱，用户确认后才生效；
- **主动标注幻觉**：AI 清楚自己在这一区域可能产生幻觉，并会标注哪些内容属于推测；
- **可读可改，但不是命令**：用户随时可以查看和编辑；用户反馈会被理解为“工作指导”，用于对冲过拟合，而不是直接问责。

> **场景示例**：「帮我整理这周 DDL。」
>
> AI 查询 SQLite 任务表与本地知识库 → 生成计划并写入沙箱 → 你确认后写入主日程；全程数据不出本地。

## 🏗️ 架构总览

```mermaid
flowchart TB
    UI["🖥️ Avalonia 桌面端"] --> SHELL["🧠 界面壳<br/>ShellViewModel"]
    SHELL --> AGENT["编排：AgentProtocol + ModelRouter<br/>工具注册表 · 审批门"]
    AGENT --> MODEL["主推理模型<br/>云端 API（OpenAI 兼容）/ 本地 GGUF"]
    MODEL --> VISION["👁️ 识图（Ollama 视觉模型）"]
    MODEL --> ASR["🎙️ 语音识别"]
    AGENT --> DB["🗄️ SQLite<br/>任务 · 日程 · 待确认"]
    AGENT --> KB["📚 SQLite 全文检索<br/>知识库（同一个库文件）"]
    AGENT --> FS["📂 只读文件工具"]
    AGENT --> SB["🧪 沙箱<br/>AI 私有文本仓库"]
    AGENT --> MAIL["📬 Thunderbird 本地邮件"]
    AGENT --> WEB["🌐 网页 / 门户读取<br/>WebView2 登录一次"]
    LOCAL["⚡ 本地小模型 0.5B–7B"] -.->|离线兜底 · 隐私脱敏| AGENT
```

四层解耦：**交互**（Avalonia）→ **编排**（自研 AgentProtocol + ModelRouter + 审批门）→ **模型**（云端 / 本地）→ **数据**（SQLite，知识库用全文检索）。工具经进程内的 MCP 列出和调用，不开端口；所有模型均可配置，读写权限彼此独立。

## 🛠️ 技术栈

| 层 | 选型 | 说明 |
| :--- | :--- | :--- |
| UI | Avalonia 12.1.6 | 跨平台桌面，轻量、.NET 生态；目前只发布 Windows x64 |
| 本地模型 | LLamaSharp + GGUF | Qwen2.5 0.5B–7B（Q4_K_M），CPU，可选 Vulkan |
| 多模态 | 语音输入 · 识字 · 识图 | 都可用；图片里的字由程序自带的识字读，不要 Ollama；看懂字以外的内容才要本机的 Ollama 和识图模型 |
| 数据层 | SQLite 3 | 任务、日程、待确认、门户事件，零配置本地存储 |
| 知识库 | SQLite 全文检索 | 与主库同一个文件，回答带来源引用 |
| AI 编排 | 自研（AgentProtocol + ApprovalGate） | 工具调用、权限隔离；工具经进程内的 MCP 列出和调用，不开端口 |
| 集成 | Thunderbird 本地库 · WebView2 门户 | 邮件读本机副本；门户登录一次后扫描日程与作业 |

## 🔐 权限与隐私边界

| 区域 | AI 读 | AI 写 | 用户读 | 用户写 | 说明 |
| :--- | :---: | :---: | :---: | :---: | :--- |
| 主数据库 | ✅ | 🟡 需确认 | ✅ | ✅ | 任务 / 日程 |
| 知识库 | ✅ | ❌ | ✅ | ✅ | 只读检索 |
| AI 沙箱 | ✅ | ✅ | ✅ | ✅ | AI 可写，标注幻觉 |
| 文件系统 | ✅ | ❌ | ✅ | ✅ | 本地 / NAS / 网盘只读 |
| 程序代码 / 文档 | ✅ | ❌ | ✅ | ✅ | AI 只读，用于自我解释与教学 |
| 邮件（Thunderbird 本地库） | ✅ | ❌ | ✅ | ✅ | 总结 · 标注 · 分类 |

> **只读权限近乎无限，写入权限严格受限且彼此解耦——令 AI 全知，令用户全能。**

## 🗺️ 路线图

- [x] **需求与架构设计** — 场景调研、功能架构、MCP 权限模型
- [x] **Phase 1 · 核心骨架** — Avalonia UI + SQLite + 本地知识库；对话、任务、日历、待确认、资料精读均已跑通
- [x] **Phase 2 · MCP 工具层** — 数据库、知识库、文件、沙箱、邮箱以工具形式接入，写入统一走审批门
- [ ] **Phase 3 · 多模态** — 语音输入、识图已接入；扒谱没做
- [x] **Phase 4 · 主动能力** — 邮件读取与学校门户读取（登录一次 → 待确认卡）已落地；更多来源待接
- [ ] **Phase 5 · 移动端** — 编译 Android 原生库，适配移动端性能与交互 · **长期待办，未排期**，评估见 [docs/ANDROID-PORT.md](docs/ANDROID-PORT.md)

<details>
<summary><b>🔭 更远的探索</b></summary>

- 🎼 AI 扒谱，辅助音乐学习
- 🎨 提炼图片风格，辅助艺术学习
- 📄 PDF / PPT 定位讲解：已做成「资料精读」，框哪里讲哪里（PPT 要电脑上有 Office，或先另存为 PDF）
- 🌐 覆盖在原文上的翻译（识字和框选翻译已经有了）
- 📖 电子书翻译与注释
- ✍️ 数位板手绘笔记兼容
- 🧱 文本资源化：界面文字已放进语言文件；程序拼的句子还写在代码里

</details>

## 🆚 与同类工具对比

| 能力 | Obsidian | NotebookLM | 通用 AI Agent | **CogniCustos** |
| :--- | :---: | :---: | :---: | :---: |
| 本地存储 | ✅ | ❌ | ❌ | ✅ |
| 无需登录 | ✅ | ❌ | ❌ | ✅ |
| AI 对话 | 插件 | ✅ | ✅ | ✅ |
| 本地模型 | ❌ | ❌ | ❌ | ✅ |
| 知识库 | ✅ | ✅ | 🟡 有限 | ✅ |
| 主动提醒 | ❌ | ❌ | 🟡 有限 | ✅ |
| 隐私 | 高 | 低 | 低 | 高 |
| 成本 | 免费 / 插件 | 免费 / 订阅 | 订阅 | 低 |

## 📦 MVP 范围

<details>
<summary><b>做什么 / 暂不做什么（点击展开）</b></summary>

| 模块 | MVP 包含 | 后续规划（Future Work） |
| :--- | :--- | :--- |
| UI | Avalonia 桌面端（Windows x64） | Android 适配（长期待办，见 docs/ANDROID-PORT.md） |
| 本地模型 | LLamaSharp + GGUF，0.5B–7B 量化 | 多模型自动切换 |
| 数据库 / 知识库 | SQLite（含全文检索） | 云同步、多模态知识库 |
| AI 编排 | 自研编排 + 审批门 | 复杂多 Agent |
| 工具层 | 工具注册表（数据库、知识库、文件、沙箱、邮箱） | 邮件、社交、NAS、云盘 |
| 多模态 | 可选：语音转文字 | 图像识别、音乐扒谱、艺术风格提取 |
| 主动能力 | 本地提醒、邮件读取、门户扫描 | 社交读取、自动排程 |
| 隐私 | 全本地存储，云端 API 可选 | 本地模型隐私网关完整实现 |

</details>

## 📈 评估与验收

- **功能完成度**：MVP 功能通过率
- **性能**：本地模型首 token 延迟、知识库检索响应时间
- **可用性**：SUS 问卷、任务完成时间
- **隐私**：所有数据是否确实存储于本地
- **用户反馈**：邀请 10 名大学生参与可用性测试与访谈

<details>
<summary><b>🧪 MVP 验收测试用例（示例）</b></summary>

- 用户输入任务，AI 正确分类并写入 SQLite
- 知识库检索返回相关文档
- AI 沙箱的写入不会污染主数据库
- 无网络时，本地模型仍可对话
- 调用云端 API 前，本地模型完成脱敏检测

</details>

## 🚀 快速开始

### 下载运行（推荐）

1. 到 [Releases](../../releases/tag/ver1.0.21_261201) 下载 **CogniCustos-ver1.0.21_261201-win-x64.zip**；
2. 解压到任意目录（免安装，不需要另外装 .NET 运行时）；压缩包里就是 `CogniCustos/` 这一个文件夹，解开即用；
3. 进入 `CogniCustos` 文件夹，双击 `CogniCustos.exe`。

环境要求：

- Windows 10 1809+ / Windows 11（x64）
- **WebView2 Runtime**：Win11 和较新的 Win10 已自带；若「登录门户」打不开窗口，装一次 [Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) 即可
- 学校门户按 Moodle 形状适配（默认是 USM 的 `elearning.usm.my/sidang2627`，可在「设置 → 门户」改种子地址）
- 云端模型可选：在「设置 → 模型配置」填 OpenAI 兼容端点；不填也能用，本地与演示功能照常

第一次使用的建议顺序：**设置 → 门户 → 登录门户 → 立即扫描 → 回主界面看待确认**（每张卡可以校对后再确认）。

### 从源码运行

```bash
dotnet run --project samples/CogniCustos.Sample          # 可运行界面
dotnet run --project tools/CogniCustos.Ui.Tests          # 界面测试
dotnet run --project src/CogniCustos.Selftest            # 后端自检
```

自包含发布、单文件、体积开销等细节见 [docs/README-CORE.md](docs/README-CORE.md)。

### 这个版本里有什么（ver1.0.21_261201）

> 相对 ver1.0.20：本地模型改为在设置页按需下载，发布包默认不内置——问答模型（Qwen2.5 多档）、图片识字 PP-OCRv3（约 13 MB，新增）、语音 Whisper small / large-v3-turbo；环境检查与使用说明同步。

- 自检和界面测试的条数以 `dotnet run --project src/CogniCustos.Selftest` 和 `dotnet run --project tools/CogniCustos.Ui.Tests` 打印的为准；`Sample --check`（确认 → 落库全链路）通过
- 任务 / 日历 / 待确认（可校对再确认）/ 知识库（按页导入、回答带来源）/ 点读（PDF 框选提问）
- 学校门户读取：登录一次 → 待确认卡 → 确认落库，更新归档不删除（[docs/PORTAL-WEB.md](docs/PORTAL-WEB.md)）
- AI 笔记（请求记录、待核实标记、给助手的指导）与学习计划（step 1：后端排块 + 周视图）
- 中英双语、浅色主题、四区模型（原始区 / 沙箱 / 主库 / 知识库）
- 数据只在 `%LOCALAPPDATA%\CogniCustos`：把新版本解压到别的目录，设置与数据库照样在

**参与与交流**

- 有想法或使用场景？欢迎开 [Issue](../../issues) 讨论
- 想一起实现？欢迎提交 [Pull Request](../../pulls)
- 如果这个方向对你有启发，点个 ⭐ Star 关注进展

## 📚 参考方向

<details>
<summary><b>设计与文献参考</b>（持续补充）</summary>

- SDG 4 优质教育报告
- 大学生时间管理 / 学业压力研究
- 本地 AI / 边缘推理
- MCP 协议文档、Agent 编排与工具调用相关文档
- SQLite FTS5 / 全文检索
- 隐私计算与本地优先架构

正式版将补充更多可引用的论文与规范。

</details>

---

<div align="center">

<sub><b>CogniCustos</b> · Cognition × Custos · 认知的守护者</sub><br/>
<sub>对齐 <b>SDG 4 优质教育</b> · MySTIE（AI · 数字技术 · 教育）· Madani（创新 · 可持续 · 信任 · 关怀）</sub><br/>
<sub>项目处于早期阶段 · <b>ver1.0.21_261201</b> 可运行版本已发布 · 欢迎 Issue / Discussion / PR · License 待定</sub>

</div>
