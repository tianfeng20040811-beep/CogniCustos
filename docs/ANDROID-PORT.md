# 安卓移植评估（长期待办，未排期）

> **状态：长期可能待办的规划，不是任务单。**
>
> 本文件记录的是一次「如果要做 Android 版，大概要动多少东西」的评估结论。仓库里**没有**对应的
> 分支、Issue 或承诺；什么时候启动，取决于是否真的出现移动端的使用需求（见 §7 决策点）。
> 现在动它属于提前优化，会把桌面版的节奏拖慢。

---

## 1. 一句话结论

业务内核（审批门、SQLite 存储、知识库检索、门户抓取与解析）**基本可以复用**；
真正的工作量在**平台外壳、UI 形态**，以及两个「在手机上根本不存在」的数据来源：
Thunderbird 的本地邮件库、WebView2。

粗估（1 人、有 Android 经验）：

- **MVP**（任务 / 日历 / 待确认 / 知识库 / 门户读取）：**3–4 周**
- **功能对等**（含本地模型、PDF 点读、邮件）：**8–12 周**

## 2. 现状盘点（2026-12-01 实测）

| 项目 | 目标框架 | 代码量 | 平台相关 |
|---|---|---|---|
| `CogniCustos.Core` | net8.0 | 11.5k 行 | 无（纯 .NET） |
| `CogniCustos.Contracts` | net8.0 | 0.4k 行 | 无 |
| `CogniCustos.Ui` | net8.0 | 17.8k 行 / 8 个视图 | Avalonia（**支持 Android**），但布局是桌面画布 |
| `CogniCustos.Documents` | net8.0 | 0.7k 行 | Docnet（PDFium 原生）+ PdfPig |
| `CogniCustos.Adapters` | net8.0 | 0.8k 行 | `System.Speech`（Windows SAPI）、LLamaSharp、一处 `kernel32.dll` |
| `CogniCustos.Portal.Windows` | net8.0-windows | 0.3k 行 | WebView2（WinForms）、DPAPI |
| `CogniCustos.Desktop` | net8.0-windows | 0.5k 行 | 桌面外壳 |
| `CogniCustos.Selftest` | net8.0 | 4.6k 行 | 无（可继续在 CI 跑） |

Windows 绑定只有这些（已核对，不含注释）：

| 位置 | 绑定 | 移植方式 |
|---|---|---|
| `Portal.Windows/WebView2PortalLogin.cs` | WebView2 + WinForms | 换 Android `WebView` + `CookieManager` |
| `Portal.Windows/PortalCookieStore.cs` | `ProtectedData`（DPAPI） | 换 Android Keystore |
| `Adapters/SystemSpeechRecognizer.cs` | `System.Speech` | 换 Android `SpeechRecognizer` |
| `Adapters/LlamaModelProvider.cs:181` | `kernel32.dll` DllImport | 条件编译 |
| `DocumentOpener` / `OfficePdfConverter` | `OperatingSystem.IsWindows()` 分支 | 保留判断，补 Android 分支 |
| 三个 `net8.0-windows` 项目 | TFM | 新增 `net8.0-android` 头 |

其余 36k 行里没有 Windows API。

## 3. 三条路线

| 路线 | 做法 | 评价 |
|---|---|---|
| **A. Avalonia 加 Android target** | 新增 `CogniCustos.Android`（`net8.0-android`），复用 Ui/Core，平台能力抽成接口 | **推荐**：UI 代码不重写，工作量集中在布局与平台服务 |
| B. MAUI 重做 | 用 MAUI 重写界面 | 等于把 17.8k 行 UI 重做一遍，不划算 |
| C. 后端 + 手机浏览器 | Core 跑在电脑或服务器，手机当客户端 | 和「本地优先」冲突；门户 Cookie 在手机上，链路更绕 |

## 4. 分阶段计划（若启动）

| 阶段 | 内容 | 估时 | 产出 |
|---|---|---|---|
| **0. 平台抽象** | 抽 6–8 个接口：路径/数据目录、通知、语音、加密存储、登录窗口、PDF 打开；Windows 实现保持现有行为 | 3–5 天 | 桌面版行为不变，测试全绿 |
| **1. 最小壳** | Android 项目 + 任务 / 日历 / 待确认三个页面（无模型、无 PDF、无门户） | 1–2 周 | 真机上能记任务、看日历、确认卡片 |
| **2. 门户读取** | Android WebView 登录 + `CookieManager` 导出 + Keystore 保存会话 | 2–3 天 | 手机上一次登录，扫描出待确认卡 |
| **3. 知识库 + 云端模型** | 检索、回答、来源引用；本地模型作为可选 | 3–5 天 | 能在手机上提问并引用资料 |
| **4. 本地模型 + 点读** | LLamaSharp Android 原生库、模型下载与缓存；PDF 渲染与框选 | 2–3 周 | 离线可用（低端机可能跑不动 4B） |
| **邮件（单列）** | 不能照搬：Thunderbird 本地库在 Android 上不存在，需改 IMAP + OAuth | 2 周+ | 建议先砍掉这一块 |

**先做阶段 0 再决定**：它是唯一「即使不继续也值得做」的一步，且不破坏桌面版。

## 5. 具体改动量

- 新增 1 个项目（约 300–500 行：`MainActivity`、Avalonia 宿主、权限、通知）；
- 6–8 个平台接口 + 两套实现（现有 WebView2 / DPAPI / SAPI 代码变成「Windows 实现」，不浪费）；
- `Core` 增加几十行平台判断（数据目录、加密存储选择）；
- `Ui` 8 个视图中：设置、学习计划、待确认需要**新布局**（竖屏单列 + 底部导航），其余 5 个改动较小；
- 构建链：`dotnet build -f net8.0-android`、签名、真机冒烟（现在仓库没有 CI）。

## 6. 风险

| 风险 | 说明 | 缓解 |
|---|---|---|
| **包体积** | LLamaSharp + PDFium + 模型，基础 APK 60–100 MB，模型另下 0.5–2 GB | 模型按需下载；首发不打包模型 |
| **手机内存/性能** | 4B 量化在 6–8 GB 设备勉强，低端机不可行 | 手机端默认云端模型，本地模型可选 |
| **后台限制** | 「每日抓取」在 Android 上受 Doze / 省电策略限制，不能保证准点 | WorkManager + 前台服务 + 用户白名单引导 |
| **Cookie 不共享** | WebView 与 HttpClient 不同源，需手动导出 | 复用现有 `PortalSession` 抽象，Windows/Android 各写一个导出 |
| **触屏语义** | 现有卡片是桌面交互（悬停、详情抽屉、快捷键） | 每个页面单独设计触屏路径，不按桌面版等比缩放 |
| **没有 Android 构建经验** | 无 CI、无签名流程 | 阶段 0 先打通一条 `dotnet build` + 真机安装 |

## 7. 决策点（什么时候才值得启动）

出现下列任一信号，再考虑排期：

1. 有真实用户明确要求移动端（而不是「以后可能」）；
2. 桌面上「随时随地记一条 / 看一眼今天」的诉求明显高于「坐下来整理」；
3. 桌面版功能与稳定性已经稳定一段时间，团队有余力维护第二个平台。

在这些信号出现之前，本文件只作为**设计预研**保留，不排期、不开分支。

## 8. 与其它文档的关系

- 桌面版的结构与规则：`docs/README-CORE.md`、`docs/PARTITION-MODEL.md`
- 门户读取的实现细节：`docs/PORTAL-WEB.md`
- 本项目路线图：`README.md` 的「路线图」一节（Phase 5 移动端）
