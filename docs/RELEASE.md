# 打发布包

给同学的包是一个压缩包，解压就能用（不用装 .NET、VC++ 运行库或 Ollama）。脚本是 `scripts\publish-release.ps1`，在任何一台 Windows 电脑上都能打，只要备好下面三样东西。

## 要装的

- .NET SDK 10 或更新（`dotnet --list-sdks` 能看到）。
- Git（脚本用它取版本号和提交号）。
- Windows PowerShell 5.1（Windows 自带）。

## 要备的文件（不进仓库）

1. VC++ 运行库五个文件，放在同一个文件夹里，打包时用 `-RedistDir` 指给脚本。来源：微软官方的 VC_redist.x64.exe（https://aka.ms/vc14/vc_redist.x64.exe），版本 14.52.37029.0；从安装包里取出这五个文件，不用安装。

| 文件 | 字节数 | SHA-256 |
|---|---|---|
| msvcp140.dll | 652,136 | 59d325227321d52b9a523ea401ce6787a5d59f78229a0ff3a6f124e5d3445685 |
| msvcp140_1.dll | 35,696 | 1c6522f4d005539109aa040f063659704bfda94a224142f50942573cfbcf7ec9 |
| vcruntime140.dll | 176,488 | eb1ee979bf02324712346e5bdbfc59c785388bc50d18cc2688aae4b0734915a0 |
| vcruntime140_1.dll | 50,544 | a14b4a42a2c6df04d6d53a8340816023d953406f7f3d94996c7cab30c414ff63 |
| vcomp140.dll | 213,864 | 294397f642d824a97de354aa625f993a97f34d729eca1bde56d5a897ae574888 |

2. 内置模型（`-ModelFile`）：`Qwen3.5-2B-Q4_K_M.gguf`，1,280,835,840 字节，SHA-256 `aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223`，来自 huggingface.co/unsloth/Qwen3.5-2B-GGUF（提交 f6d5376b）。
   读句子用的小附加文件（`-ReaderFiles`）：`Qwen3.5-2B-Q4_K_M.reader`（配内置模型，必须有）和 `Qwen3.5-4B-Q4_K_M.reader`（配设置里可下载的 4B）。回一句闲聊、用一两句话讲概念的小附加文件，同一个参数给：`Qwen3.5-2B-Q4_K_M.talk`（配内置模型，必须有）和 `Qwen3.5-4B-Q4_K_M.talk`（配设置里可下载的 4B）。四个都放进 `models\builtin`。
   也可以换成 Qwen3.5（Apache-2.0，Qwen 官方页上没找到 GGUF，用的是 unsloth 转的，2026-12-26 核对过）：
   - `Qwen3.5-2B-Q4_K_M.gguf`，1,280,835,840 字节，SHA-256 `aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223`，来自 huggingface.co/unsloth/Qwen3.5-2B-GGUF。
   - `Qwen3.5-4B-Q4_K_M.gguf`，2,740,937,888 字节，SHA-256 `00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4`，来自 huggingface.co/unsloth/Qwen3.5-4B-GGUF。带它的 zip 会超过 2 GiB，放不进 GitHub 发布页（单个文件要小于 2 GiB，见 docs.github.com 的 About releases）。
3. 语音模型（`-SpeechModelFile`，可选。不给就不带，`-NoSpeechModel` 写不写都一样；学生在 设置 › 模型配置 的「语音」一行下载，没下载时麦克风用 Windows 语音识别）：`ggml-small-q5_1.bin`，190,085,487 字节，SHA-256 `ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb`，来自 huggingface.co/ggerganov/whisper.cpp，MIT。脚本核对文件名、字节数和 SHA-256，对不上就停，再拷到包里的 `models\speech\`。脚本还查包里有没有 Whisper.net.Runtime 的四个 `*whisper.dll`，少了也停。本机文件在 `D:\CogniCustos-models\speech\`，不进仓库。更准的 large-v3-turbo（574 MB）不进包，学生在设置里自己下载；它用显卡时要的 `runtimes\vulkan\win-x64\`（约 58 MB）由 NuGet 带进来，脚本删别的系统的文件时留着它。
4. 离线识字模型（`-OcrDir`，放两个文件的文件夹，本机是 `D:\cc-work\models\ocr\`，不进仓库）：`ch_PP-OCRv3_det_infer.onnx`，2,432,880 字节，SHA-256 `3439588c030faea393a54515f51e983d8e155b19a2e8aba7891934c1cf0de526`；`ch_PP-OCRv3_rec_infer.onnx`，10,690,752 字节，SHA-256 `897a3ededb38fee0dae2c1ccee38241f37df202c9509e3abca02e9217c5ee615`。都来自 PyPI 包 rapidocr-onnxruntime 1.2.3（pypi.org/project/rapidocr-onnxruntime/1.2.3/），模型是 PaddleOCR 的 PP-OCRv3，Apache-2.0。脚本把它们拷到包里的 `models\ocr\`。ONNX Runtime 1.32.0（MIT）由 NuGet 带进来，不用另给。

包里的语音显卡运行库：`runtimes\vulkan\win-x64\`（Whisper.net.Runtime.Vulkan 1.9.1，五个 dll，59,985,408 字节）。只在下载了 large-v3-turbo、内置模型又在独立显卡上时用到；为它包多了约 57.2 MB（解压后），zip 里约 17.2 MB。没有这个文件夹或电脑没有 Vulkan 时，语音照常用处理器上的 small（12-10 实测，记录在 `最新\实测记录_2026-12-10\语音实跑.md`）。

给同学的使用说明在仓库里：`docs\release\README-run.md`，脚本默认就用它（换别的用 `-ReadmeFile`），里面的 `{unpacked}`、`{free}` 由脚本量出来填上；`{bundled.zh}`、`{bundled.en}` 由脚本按这次真放进包里的模型写，四种句子在 `docs\release\bundled-lines.json`。填完还有占位，脚本就停。

## 命令

```
powershell -ExecutionPolicy Bypass -File scripts\publish-release.ps1 -OutDir D:\out\release -RedistDir D:\tools\vc-redist\x64 -ModelFile D:\models\Qwen3.5-2B-Q4_K_M.gguf -ReaderFiles D:\models\Qwen3.5-2B-Q4_K_M.reader,D:\models\Qwen3.5-4B-Q4_K_M.reader,D:\models\Qwen3.5-2B-Q4_K_M.talk,D:\models\Qwen3.5-4B-Q4_K_M.talk -OcrDir D:\cc-work\models\ocr -SpeechModelFile D:\CogniCustos-models\speech\ggml-small-q5_1.bin
```

课程交付包带问答模型 Qwen3.5 2B（连同读句子、回闲聊的小附加文件）和识字模型 PP-OCRv3，不带语音模型：

```
powershell -ExecutionPolicy Bypass -File scripts\publish-release.ps1 -OutDir D:\out\release -RedistDir D:\tools\vc-redist\x64 -ModelFile D:\models\Qwen3.5-2B-Q4_K_M.gguf -ReaderFiles D:\models\Qwen3.5-2B-Q4_K_M.reader,D:\models\Qwen3.5-4B-Q4_K_M.reader,D:\models\Qwen3.5-2B-Q4_K_M.talk,D:\models\Qwen3.5-4B-Q4_K_M.talk -OcrDir D:\cc-work\models\ocr -NoSpeechModel
```

- 少了 `-RedistDir`、`-ModelFile` 或 `-OcrDir`（或 `-OcrDir` 的文件夹里缺两个模型之一），脚本几秒内停下并说缺哪个。故意不带模型时加 `-NoModel`，不带离线识字时加 `-NoOcr`；语音模型不给就不带，`-NoSpeechModel` 写不写都一样。现在三种模型都可以不内置：程序在 设置 › 模型配置 里按需下载（问答模型、PP-OCRv3 约 13 MB、Whisper small 约 190 MB / large-v3-turbo 约 574 MB），所以不带模型的包也是可用的默认做法。
- 马来文界面有没校对的键时，脚本停下，说还有几条（校对过的记在 `docs/malay-read.tsv`，改过的字要重新看）。给别人的包在校对完以前加 `-WithoutMalay`：不检查校对，程序里没有马来文界面（语言菜单只有中文和 English，以前选过马来文的打开是 English；用马来文提问照旧用马来文回答），`release-check.txt` 里写着 `malay interface: not in this package`。马来文没有真人校对也要放进去的包加 `-MalayDraft`（小组 12-25 决定交的那一版这样打）：界面上选马来文时写着没有经过真人校对；两个不能一起用。校对完以后两个都不加，把 README 的「课后 5」补上马来文界面。只想数一数，加 `-MalayCheckOnly`。
- 脚本默认只用本机的 NuGet 缓存。这台电脑第一次打包、缓存里没有 .NET 运行时包时，加 `-AllowRuntimeDownload`（会从 nuget.org 下载），或用 `-ExtraSource <文件夹>` 指向已下好的包。
- 版本号只写在一个地方：`Directory.Build.props` 的 `<Version>`。打包、设置页和「检查更新」都用它；发新版以前先改它，再打标签 `ver<版本>_<日期>`。脚本遇到比它新的标签会停下，叫你先改。临时要打别的号，加 `-Version 1.0.24` 这样的三个数。
- 工作区有没提交的改动时，包名里会带 `-dirty`；这样的包不给人。

## 打完看什么

包旁边的 `release-check.txt`：

- `exe: CogniCustos.exe`：包里只有这一个程序。
- `exe-check`、`check`、`model-status`、`measure-machine` 几行都是 `PASS`：脚本在一个新文件夹里解压并跑过。
- `notices: <条数>`：包里有 `THIRD-PARTY-NOTICES.txt` 和 `licenses\`。第三方许可从各 NuGet 包的 `.nuspec`、.NET 运行时包和 `docs\release\third-party-extra.json` 生成；包里有对不上任何来源的文件时，脚本会停下并说出文件名。加了新的底层库或模型，先在这个表里加一项（许可名照官方页面写）。
- `zip bytes`、`zip sha256`：发给别人时一起给，对方可以核对。

哪一行没过，同一个文件夹里的 `release-check.<名字>.log` 有那一步的全部输出。
