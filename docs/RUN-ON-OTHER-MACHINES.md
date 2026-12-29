# 换机运行评估 · Running on another machine

> 结论先说：**在另一台 Windows 10/11 x64 上可以直接运行**；若缺 WebView2 / Office / Thunderbird，对应功能会降级并给出说明，程序本身不崩。
> **在 macOS / Linux 上目前不能运行**（UI 与 Core 能编译，但宿主与 Windows 适配器缺失），这是结构性的，不是配置问题。
> 扫描范围：`src/`、`samples/`、`tools/` 下全部 C#/XAML/项目文件（排除 `bin/`、`obj/`）。

---

## A. 只能在 Windows 上运行的部分

| 位置 | 依赖 | 别的系统上的表现 |
|---|---|---|
| `CogniCustos.Sample`（`net10.0-windows`） | Win32 宿主 + Avalonia Windows 后端 | **无法构建/运行** |
| `CogniCustos.Desktop`（`net10.0-windows`） | 同上（旧宿主） | 无法构建/运行 |
| `CogniCustos.Portal.Windows`（`net10.0-windows`） | WebView2、DPAPI（`ProtectedData`） | 门户登录与加密 cookie 不可用；代码里有 `OperatingSystem.IsWindows()` 检查，会明确提示 |
| `CogniCustos.Adapters`（`net10.0`，但含 Windows 实现） | `System.Speech`（SAPI）、`kernel32!GetShortPathNameW`、Vulkan 原生 DLL | 语音：探针捕获异常 → 显示"没有可用的麦克风或引擎"；短路径：`try/catch` 返回 null；本地模型：没有 Windows 原生 DLL 就加载不了 |
| `CogniCustos.Documents`（`net10.0`，但含 Windows 实现） | Office COM / `ProgramFiles`（`OfficePdfConverter`） | 已检查 `IsWindows`，返回"只有 Windows 上才能自动转换" |
| `Tokens.axaml` 的 `IconFont` | Segoe Fluent / MDL2 | 只发 Windows 所以正常；精简镜像缺字体时本轮已加 `Segoe UI Symbol` 回退，不会出现空方框 |

**说明**：`System.Windows.Input` 只用到 `ICommand`（来自 `System.ObjectModel`），不是 WPF，跨平台无影响。

---

## B. 能跑但会降级的功能

| 功能 | 缺什么时降级 | 降级表现 |
|---|---|---|
| 语音输入 | Windows 语音识别未启用 / 无麦克风 | 按钮置灰并说明原因 |
| 门户读取 | WebView2 Runtime 或登录态 | 登录失败提示；扫描无结果 |
| 知识库导入 docx/pptx | Office / LibreOffice | 课件卡明确报"读不了这个文件" |
| 邮件 | Thunderbird 未安装 / 未配置 | 邮件列表为空，不报错 |
| 本地模型 GPU | 无 Vulkan 驱动 | 回退 CPU 推理（慢，但可用） |
| 本地模型首次使用 | 没有下载模型 | 设置里提示下载，选择后才有 |

---

## C. 外部软件依赖（Windows 机器上也要有）

| 依赖 | 用途 | 缺失影响 |
|---|---|---|
| WebView2 Runtime | 门户登录 | 门户功能不可用（Win11 一般自带） |
| Microsoft Office 或 LibreOffice | docx/pptx 转 PDF 后解析 | 这两类课件读不了（PDF 不受影响） |
| Thunderbird | 邮件读取（本机副本） | 邮件功能为空 |
| Ollama（可选） | 本地模型 / 视觉 | 可不用；内置模型可替代 |
| .NET 运行时 | — | **不需要**：发布是 self-contained |

---

## D. 本机 / 个人信息硬编码（扫描结果）

| 项 | 扫描结果 | 判定 |
|---|---|---|
| 绝对路径（`C:\Users\…`、`D:\…`） | **没有**（只有一处注释示例） | 通过 |
| 用户名 | 无 | 通过 |
| 真实邮箱 | 1 处文档注释，已改占位符（v1.0.12） | 已修 |
| `elearning.usm.my` | 仅注释与自检数据；运行时是设置项（种子地址），默认为空 | 通过 |
| `127.0.0.1:11434`（Ollama） | 默认值，设置里可改（v1.0.12 修复为跟随设置） | 通过 |
| `wth373737`（更新仓库） | 默认值，可用 `COGNICUSTOS_UPDATE_OWNER/REPO` 覆盖 | 通过 |
| 盘符假设 | 无；数据目录是设置项 | 通过 |
| 固定屏幕尺寸 | 已改为按工作区夹取（v1.0.12） | 已修 |
| 字体 | 主题带回退链；图标字体无回退 → 本轮已补 | 已修 |
| 时间/时区 | 用本机 `DateTime.Today`，符合"用户的今天" | 通过 |
| 日期/时间解析 | 关键处用 `InvariantCulture` / `TryParseExact` | 通过 |

**没有发现**绑定本机硬件型号、驱动器号、用户名或本机网络地址的代码。

---

## E. 配置层面的假设（换机后值得留意）

| 假设 | 代码里的处理 | 换机风险 |
|---|---|---|
| 内存决定模型推荐 | `GC.GetGCMemoryInfo()` 动态读取 | 无 |
| GPU 加速 | 用户开关 + Vulkan DLL 是否存在 | 关掉即可 |
| DPI / 小屏 | 已按 `WorkingArea ÷ Scaling` 夹取 | 无 |
| 系统语言 | 只有 zh / en 资源，缺键回退英文 | 无 |
| 系统区域（日期格式） | 关键解析用固定格式 | 无 |
| 磁盘空间 | 下载课件前不检查剩余空间 | 极低 |

---

## F. 换到另一台 Windows 机器：自检清单

| # | 步骤 | 期望 |
|---|---|---|
| 1 | 解压到**另一个盘**，进入 `CogniCustos\` 双击 | 能启动；标题里数据目录是 `%LOCALAPPDATA%\CogniCustos` |
| 2 | 不连网启动 | 正常打开，不报错 |
| 3 | 设置 → 隐私 → 查看版本 | 显示当前版本，无异常 |
| 4 | 门户 → 登录 | 若缺 WebView2，应看到明确的"WebView2 启动失败"而不是崩溃 |
| 5 | 邮件 → 邮件抓取配置 | 无 Thunderbird 时列表为空，不崩 |
| 6 | 打开一张 docx/pptx 课件卡（若已下载） | 无 Office 时应报"读不了这个文件"，而不是卡死 |
| 7 | 语音按钮 | 无麦克风/引擎时置灰并说明 |
| 8 | 本地模型 | 未下载时提示下载；选择后能下载（网络允许时） |
| 9 | 缩放调到 125%，窗口最大化/还原 | 界面不裁切、不溢出 |
| 10 | 切换语言 → 重启 | 语言保持 |

---

## G. 如果要真正跨平台（macOS / Linux）

结构性工作，不是修几个硬编码：

| 需要替换 | 现状 | 方向 |
|---|---|---|
| 宿主 | WinForms / Windows 后端 | Avalonia 跨平台宿主（`net10.0` + `UseAvalonia` 各平台后端） |
| 门户登录 + cookie | WebView2 + DPAPI | 各平台浏览器内核（WebKitGTK / WKWebView）+ Keychain / libsecret |
| 语音 | SAPI | Whisper / OS 原生 API |
| docx/pptx | Office COM | LibreOffice headless（跨平台） |
| 本地模型 | LLamaSharp Windows 原生库 | 各平台原生 runtime 包 |
| 图标字体 | Segoe | Material Symbols / 内置图标字体 |

评估：**约 3–5 个适配器替换 + 发布管线**，与 `docs/ANDROID-PORT.md` 里列的长期规划一致，当前不做。

---

## H. 本轮改动

- `IconFont` 增加 `Segoe UI Symbol` 回退（精简 Windows 镜像缺 Segoe 图标字体时不显示空方框）。
- 其余扫描项均已通过或在前几版修过：数据目录可配置、窗口适配、Ollama 地址跟随设置、更新仓库可覆盖、真实邮箱改占位符。
