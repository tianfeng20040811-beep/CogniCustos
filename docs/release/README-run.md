# CogniCustos 使用说明

## 中文

**这是什么**：CogniCustos 是一个在你自己电脑上运行的学习助手。资料和记录都留在这台电脑上；不联网也能用。

**电脑要求**
- Windows 10 或 Windows 11，64 位。
- 解压后约 {unpacked}；硬盘留出约 {free}。
- 内存建议 8 GB 以上（内存小也能用，只是回答慢一些）。
- .NET 和运行库都已经在压缩包里，不用另装。模型不在包里：第一次用之前在 设置 › 模型配置 里按需下载（见下面「要下载的模型」）。

**第一次使用**
1. 右键点压缩包，选「全部解压缩」，解压到一个找得到的地方，比如桌面。放在桌面或文档里，不要放进 Program Files。不要在压缩包里直接双击运行。文件夹名字里有中文也没关系。
2. 打开解压出来的文件夹，双击 `CogniCustos.exe`。
3. 如果弹出蓝色窗口「Windows 已保护你的电脑」，点「更多信息」，再点「仍要运行」。弹这个窗口，是因为这个学生项目没有买商业数字签名，不是病毒。
4. 第一次打开要等几秒。之后看到的是「今天」页，可以直接在右边的助手里提问。

**第一次打开会看到什么**
- 文件夹路径里有中文时，装了本机模型后第一次提问前要把它复制一份，多等一会儿，只有这一次。
- 打开显卡加速后，第一次回答要等大约一分钟，之后就快了。

**要下载的模型**（在 设置 › 模型配置 里按需下载，程序包里不内置）
- 有的包带着内置的本机问答模型 Qwen2.5 1.5B（比如课程交付包）。设置 › 模型配置 里本机问答模型已经显示装好的，就不用再下载，直接提问。
- 本机问答模型（Qwen2.5，0.5B – 7B，约 0.4 – 4.7 GB）：点「检查」选一个大小再下载；也可以改用 Ollama 或云端模型。
- 图片识字模型 PP-OCRv3（约 13 MB）：下载后，图片里的文字在本机读，不用 Ollama。
- 语音模型 Whisper small（约 190 MB）或更准的 large-v3-turbo（约 574 MB）：下载后语音输入在本机识别，不联网；不装时用 Windows 自带的语音识别。
- 不下载模型也能用：不装问答模型时用 Ollama / 云端；不装识字模型时图片交给 Ollama 识图模型；不装语音模型时用 Windows 语音识别。

**不用联网的功能**：提问、学习计划、资料精读（打开 PDF 框选提问）、知识库、日历和任务。所有改动都要你点「确认」才会写进去。

**语音输入**：默认用 Windows 自带的语音识别；在 设置 › 模型配置 的「语音」一行可以下载本机语音模型（Whisper，不联网）。按麦克风没有反应时，在 Windows 设置 › 隐私和安全性 › 麦克风里允许桌面应用使用麦克风。

**要额外准备的功能**（不用也不影响别的功能）
- 学校门户：设置 › 学校门户，填门户网址后，在弹出的窗口里自己登录。程序看不到你的密码。
- 登录门户要 WebView2 Runtime。Windows 11 自带；没有时从这个网址安装：https://developer.microsoft.com/microsoft-edge/webview2/
- 邮件：要先装 Thunderbird，并登录你的学校邮箱，再到设置 › 邮件读取里打开。
- 识图：先在 设置 › 模型配置 的「图片识字模型（PP-OCRv3）」下载约 13 MB 的识字模型，图片和截图里的字就能在本机读，不用另装 Ollama。想让它看懂没有字的图，或换更大的模型，再装 Ollama（ollama.com）和一个识图模型：装好后在命令提示符里运行 `ollama pull qwen3-vl:2b-instruct`。没装 Ollama 时，「检查这台电脑」里 Ollama 那一行也是「通过」，写着「没连上 Ollama。内置模型照常用，图片里的字本机也能读」（识字模型装了才这么说）。

**出了问题怎么告诉我们**：打开 设置 › 通用 › 检查这台电脑，点「复制结果」，粘贴发给我们。程序打不开时，双击 `env-check.cmd`，把 `env-check.txt` 发给我们。里面没有电脑名、用户名和你的资料。

**数据放在哪里**
- 你的资料和记录在 `%LOCALAPPDATA%\CogniCustos`，不在解压出来的文件夹里。
- 删掉程序文件夹不会删掉你的数据。要连数据一起删，照下面「全部删掉」做。

**全部删掉**
1. 删掉 `%LOCALAPPDATA%\CogniCustos`。在设置里另选过数据文件夹的，那个文件夹也删。
2. 删掉解压出来的文件夹。程序没有往系统里装东西。
3. 程序路径和 Windows 用户名都有中文时，复制的模型在 `C:\ProgramData\CogniCustos\models` 或系统盘的 `CogniCustos-models`，也删。

## English

**What it is**: CogniCustos is a study assistant that runs on your own computer. Your materials and records stay on this computer, and it works offline.

**Requirements**
- Windows 10 or Windows 11, 64-bit.
- About {unpacked} after extracting; keep about {free} of disk space free.
- 8 GB of memory or more is recommended. It also runs with less, just more slowly.
- Nothing else to install: .NET and the runtime libraries are inside the zip. Models are not bundled: download what you need in Settings › Model settings (see "Models to download" below).

**First use**
1. Right-click the zip, choose "Extract All", and extract it somewhere you can find, such as the Desktop. Put it on the Desktop or in Documents, not in Program Files. Do not run it from inside the zip. Chinese characters in the folder name are fine.
2. Open the extracted folder and double-click `CogniCustos.exe`.
3. If a blue "Windows protected your PC" window appears, click "More info", then "Run anyway". It appears because this student project has no paid code-signing certificate; it is not a virus.
4. The first start takes a few seconds. You then see the Today page and can ask the assistant on the right.

**What the first start looks like**
- If the folder path has Chinese characters, once a local model is installed it is copied once before the first question. This takes a little longer.
- After you turn on graphics acceleration, the first answer takes about a minute. Later answers are fast.

**Models to download** (in Settings › Model settings, on demand; nothing is bundled in the zip)
- Some packages, such as the course delivery package, include the built-in local chat model Qwen2.5 1.5B. If Settings › Model settings already shows the local chat model as installed, there is nothing to download: just ask.
- Local chat model (Qwen2.5, 0.5B – 7B, about 0.4 – 4.7 GB): click Check, pick a size, then download. Or use Ollama or a cloud model instead.
- Picture text reader PP-OCRv3 (about 13 MB): once downloaded, text in pictures is read on this computer without Ollama.
- Speech model Whisper small (about 190 MB) or the more accurate large-v3-turbo (about 574 MB): once downloaded, speech input is recognised offline; without it Windows speech recognition is used.
- It also works without downloading any model: no chat model means Ollama / cloud, no reader means the Ollama vision model, no speech model means Windows speech recognition.

**Works offline**: questions, the study plan, Intensive reading (open a PDF, box a part, ask), the knowledge base, the calendar and tasks. Nothing is written until you click Confirm.

**Speech input**: Windows speech recognition is used by default; in Settings › Model settings, the speech row offers the local Whisper model (offline). If the microphone button does nothing, allow desktop apps to use the microphone in Windows Settings › Privacy & security › Microphone.

**Needs extra setup** (optional; the rest works without it)
- School portal: Settings › School portal. Enter the portal address, then sign in yourself in the window that opens. The app never sees your password.
- Signing in to the portal needs the WebView2 Runtime. Windows 11 has it; if it is missing, install it from: https://developer.microsoft.com/microsoft-edge/webview2/
- Mail: install Thunderbird and sign in to your university mailbox first, then turn it on in Settings › Mail reading.
- Pictures: download the text reader (PP-OCRv3, about 13 MB) in Settings › Model settings and text in pictures and screenshots is read on this computer without Ollama. To have it understand pictures without text, or use a larger model, install Ollama (ollama.com) and a vision model; after installing Ollama, run `ollama pull qwen3-vl:2b-instruct` in a Command Prompt.

**If something does not work**: Open Settings › General › Check this computer, click "Copy result" and paste it to us. If the app does not open, double-click `env-check.cmd` and send us `env-check.txt`. It holds no computer name, user name or study data.

**Where your data is**
- Your data is in `%LOCALAPPDATA%\CogniCustos`, not in the extracted folder.
- Deleting the app folder does not delete your data. To remove the data too, follow "Remove everything" below.

**Remove everything**
1. Delete `%LOCALAPPDATA%\CogniCustos`. If you chose another data folder in Settings, delete that folder too.
2. Delete the extracted folder. The app installs nothing into the system.
3. If both the app's path and your Windows user name have Chinese characters, the copied model is in `C:\ProgramData\CogniCustos\models` or `CogniCustos-models` on the system drive; delete it too.
