<#
.SYNOPSIS
  Runs the checks on a release package that design 37 (table in 3.2, step 5) asks for, in one go, and compares them with an
  earlier run of this script.

.DESCRIPTION
  Each part gets a new, empty data folder (COGNICUSTOS_HOME under -Out) with the cloud off and Thunderbird off:
    1 package    the zip unzipped into an empty folder; one .exe; .NET -RuntimeVersion (8 places, as publish-release.ps1 checks);
                 the built-in and OCR models, no speech model (12-17) but its libraries; source\ and README.md
                 (kept, 12-14 ruling on contradiction 1); licences for onnxruntime; no .lib
    2 env-check  14 rows, exit 0 or 2, no user folder, user or computer name (Ollama on a closed port)
    3 no-ollama  Ollama on a closed port: reading the text in pictures, a picture into To confirm, speech from audio files
                 (with -SpeechModel, put first where Settings downloads it: the data folder's models\speech)
    4 rerun      --check, --model-status and --env-check twice in the same data folder: the second run gives the same result
    5 gpu        UseGpu on: the environment check's graphics row, and the built-in model loaded on Vulkan (device named)
    6 phrasings  the 15 everyday phrasings (the package check of 12-07: V01-V15) on each model tier, one data folder per case
    7 howto-code an implementation question ("where is the reminder implemented?"): the answer cites a file from source\,
                 and the README beside the program can be found

  Every --ask run gets --today -Today (2026-12-14 unless given), so its dates read the same whatever day the check runs.
  With -LockFile, model runs take that lock file (waiting while someone else holds it; held per part or per case, released
  after; only this script's own lock is removed). Processes are stopped only by the PID this script started.
  Output under -Out: results.csv (part, item, result, detail), summary.md, logs\, phrasings\<tier>.txt and, with -Previous,
  compare.md. Nothing is written into the package folder or the repository. Timings are printed but are only meaningful
  when nothing else runs on the computer.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\package-check.ps1 -Package <release folder>\<name>.zip `
      -Out <output folder>\pkgchk-<commit> -Pictures <test pictures> -Audio <test audio> `
      -Previous <output folder>\pkgchk-<earlier commit> -LockFile <shared lock file>
#>
param(
    [Parameter(Mandatory = $true)] [string]$Package,
    [Parameter(Mandatory = $true)] [string]$Out,
    # pic1_past_notice.png, pic2_one_future.png, pic3_two_items.png (made-up notices; not in the repository)
    [string]$Pictures = "",
    # *_clean.wav, synthesised sentences (not in the repository); a silent file is made here
    [string]$Audio = "",
    # design 60, section 7: ggml-small-q5_1.bin, copied into a part's data folder (models\speech) the way Settings downloads it,
    # before the audio files run; without it the package has no speech model and the audio files are skipped
    [string]$SpeechModel = "",
    # 12-17 ruling (AskToday.cs; design 52 item 7): every --ask run counts its days from this day at 09:00, so the check reads
    # the same dates whatever day it runs (the picture's 17 December stays in the future); "" runs on the real day
    [string]$Today = "2026-12-14",
    [string]$Previous = "",
    [string[]]$Tiers = @("builtin", "qwen2.5:3b"),
    [string]$OllamaUrl = "http://127.0.0.1:11434",
    [string[]]$Parts = @("package", "env-check", "no-ollama", "rerun", "gpu", "phrasings", "howto-code"),
    [string]$LockFile = "",
    # 12-14: the .NET runtime the package must carry (P01: .NET 10, LTS, supported until 2028-11-14)
    [string]$RuntimeVersion = "10.0.16",
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = "Stop"
# with -File a list arrives as one string: "package,howto-code"
$Parts = @($Parts | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Tiers = @($Tiers | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$utf8 = New-Object Text.UTF8Encoding($false)
$results = New-Object Collections.Generic.List[object]
$lockTag = "package-check pid " + $PID + " " + (Get-Date -Format "MM-dd HH:mm")
$closedPort = "http://127.0.0.1:9"

# The .NET runtime the program folder carries (P01: .NET 10, LTS until 2028-11-14).
# Eight places, each must be the version asked for: the two runtimes in runtimeconfig.json and deps.json, three files' own
# version (hostfxr.dll, System.Private.CoreLib.dll, System.Windows.Forms.dll) and the version the apphost (the .exe) carries.
function Get-RuntimeVersions([string]$dir, [string]$exeFile, [string]$builtName) {
    $found = [ordered]@{}
    $config = Join-Path $dir ($builtName + ".runtimeconfig.json")
    if (Test-Path -LiteralPath $config) {
        foreach ($f in @(([IO.File]::ReadAllText($config) | ConvertFrom-Json).runtimeOptions.includedFrameworks)) { $found["runtimeconfig " + $f.name] = [string]$f.version }
    }
    $deps = Join-Path $dir ($builtName + ".deps.json")
    if (Test-Path -LiteralPath $deps) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($deps), '"runtimepack\.(Microsoft\.[A-Za-z]+\.App)\.Runtime\.win-x64"\s*:\s*"([^"]+)"')) { $found["deps " + $m.Groups[1].Value] = $m.Groups[2].Value }
    }
    # P01 (12-17): .NET 10's System.Private.CoreLib.dll says "10.0.16-servicing.26569.110+<commit>" where the other files say
    # "10.0.16+<commit>" (same commit, same file version); only that label is dropped, so a preview runtime still fails
    foreach ($file in @("hostfxr.dll", "System.Private.CoreLib.dll", "System.Windows.Forms.dll")) {
        $path = Join-Path $dir $file
        if (Test-Path -LiteralPath $path) { $found[$file] = ([string](Get-Item -LiteralPath $path).VersionInfo.ProductVersion) -replace '-servicing\.[0-9.]+', '' -replace '[ +].*$', '' }
    }
    # the apphost keeps "<version> @Commit: <hash>" as UTF-16 text; its version resource is the program's own
    $exePath = Join-Path $dir $exeFile
    if (Test-Path -LiteralPath $exePath) {
        $bytes = [IO.File]::ReadAllBytes($exePath)
        foreach ($start in @(0, 1)) {
            $m = [regex]::Match([Text.Encoding]::Unicode.GetString($bytes, $start, $bytes.Length - $start), '(\d+\.\d+\.\d+) @Commit: [0-9a-f]{40}')
            if ($m.Success) { $found["apphost"] = $m.Groups[1].Value; break }
        }
    }
    return $found
}

function Test-RuntimeVersions([string]$dir, [string]$exeFile, [string]$builtName, [string]$want) {
    $found = Get-RuntimeVersions $dir $exeFile $builtName
    $need = @("runtimeconfig Microsoft.NETCore.App", "runtimeconfig Microsoft.WindowsDesktop.App", "deps Microsoft.NETCore.App", "deps Microsoft.WindowsDesktop.App",
        "hostfxr.dll", "System.Private.CoreLib.dll", "System.Windows.Forms.dll", "apphost")
    $bad = @($need | Where-Object { -not $found.Contains($_) -or $found[$_] -ne $want } | ForEach-Object { $_ + " " + $(if ($found.Contains($_)) { $found[$_] } else { "missing" }) })
    return [pscustomobject]@{ Ok = ($bad.Count -eq 0); Bad = $bad; Count = $need.Count }
}

function Say([string]$text) { Write-Host ("[{0}] {1}" -f (Get-Date -Format "HH:mm:ss"), $text) }

function Add-Result([string]$part, [string]$item, [string]$result, [string]$detail) {
    $results.Add([pscustomobject]@{ part = $part; item = $item; result = $result; detail = ($detail -replace "[\r\n]+", " ").Trim() })
    Say ("{0,-10} {1,-28} {2} {3}" -f $part, $item, $result, $detail)
}

# ---------- the model lock: wait for it, hold it for one part, remove it only if it is ours ----------
function Enter-ModelLock {
    if (-not $LockFile) { return }
    while ($true) {
        try {
            $stream = [IO.File]::Open($LockFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            $bytes = $utf8.GetBytes($lockTag)
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Close()
            return
        }
        catch [IO.IOException] {
            Say ("model lock held by someone else, waiting: " + (Get-Content -LiteralPath $LockFile -Raw -ErrorAction SilentlyContinue))
            Start-Sleep -Seconds 30
        }
    }
}

function Exit-ModelLock {
    if ($LockFile -and (Test-Path -LiteralPath $LockFile) -and ((Get-Content -LiteralPath $LockFile -Raw -ErrorAction SilentlyContinue) -eq $lockTag)) {
        Remove-Item -LiteralPath $LockFile -Force
    }
}

# ---------- data folders and runs ----------
function New-Home([string]$name, [hashtable]$settings) {
    $dir = Join-Path $Out ("homes\" + $name)
    if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path (Join-Path $dir "state") | Out-Null
    $base = @{ CloudEnabled = $false; UseThunderbird = $false; UiLanguage = "zh"; LocalModelSource = "builtin"; OllamaBaseUrl = $closedPort }
    foreach ($key in $settings.Keys) { $base[$key] = $settings[$key] }
    [IO.File]::WriteAllText((Join-Path $dir "state\settings.json"), ($base | ConvertTo-Json), $utf8)
    return $dir
}

# design 60, section 7: the speech model where Settings downloads it (<data folder>\models\speech); false without -SpeechModel
function Copy-SpeechModel([string]$homeDir) {
    if (-not $SpeechModel -or -not (Test-Path -LiteralPath $SpeechModel)) { return $false }
    $dir = Join-Path $homeDir "models\speech"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Copy-Item -LiteralPath $SpeechModel -Destination (Join-Path $dir "ggml-small-q5_1.bin") -Force
    return $true
}

function Get-TierSettings([string]$tier) {
    if ($tier -eq "builtin") { return @{ LocalModelSource = "builtin" } }
    return @{ LocalModelSource = "ollama"; OllamaModel = $tier; OllamaBaseUrl = $OllamaUrl }
}

# the program writes UTF-8 for some commands and the console code page (GBK on a Chinese Windows) for others: each line is
# read as UTF-8 when it is valid UTF-8, else in the computer's ANSI code page
$strictUtf8 = New-Object Text.UTF8Encoding($false, $true)
function ConvertFrom-Output([byte[]]$bytes) {
    $lines = New-Object Collections.Generic.List[string]
    $start = 0
    for ($i = 0; $i -le $bytes.Length; $i++) {
        if ($i -eq $bytes.Length -or $bytes[$i] -eq 10) {
            $count = $i - $start
            if ($count -gt 0 -and $bytes[$i - 1] -eq 13) { $count-- }
            $line = ""
            if ($count -gt 0) {
                try { $line = $strictUtf8.GetString($bytes, $start, $count) }
                catch { $line = [Text.Encoding]::Default.GetString($bytes, $start, $count) }
            }
            $lines.Add($line.TrimStart([char]0xFEFF))
            $start = $i + 1
        }
    }
    return ($lines -join "`r`n")
}

# runs the program; the PID it started is the only one it may stop
function Invoke-Program([string]$homeDir, [string[]]$programArgs, [string]$logName) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $script:exe
    if ($Today -and ($programArgs -contains "--ask") -and -not ($programArgs -contains "--today")) { $programArgs = @($programArgs) + @("--today", $Today) }
    $info.Arguments = ($programArgs | ForEach-Object { if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ } }) -join ' '
    $info.WorkingDirectory = $script:work
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    $info.EnvironmentVariables["COGNICUSTOS_HOME"] = $homeDir
    if ($info.EnvironmentVariables.ContainsKey("DOTNET_ROLL_FORWARD")) { $info.EnvironmentVariables.Remove("DOTNET_ROLL_FORWARD") }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $p = [Diagnostics.Process]::Start($info)
    $started = $p.Id
    $outBytes = New-Object IO.MemoryStream
    $errBytes = New-Object IO.MemoryStream
    $copyOut = $p.StandardOutput.BaseStream.CopyToAsync($outBytes)
    $copyErr = $p.StandardError.BaseStream.CopyToAsync($errBytes)
    $code = -1
    if ($p.WaitForExit($TimeoutSeconds * 1000)) { $p.WaitForExit(); $code = $p.ExitCode }
    else { try { Stop-Process -Id $started -Force } catch { } }
    try { [void]$copyOut.Wait(10000); [void]$copyErr.Wait(10000) } catch { }
    $errText = ConvertFrom-Output $errBytes.ToArray()
    $text = (ConvertFrom-Output $outBytes.ToArray()) + $(if ($errText.Trim().Length -gt 0) { "`r`n[stderr]`r`n" + $errText } else { "" })
    $log = Join-Path $Out ("logs\" + $logName + ".txt")
    [IO.File]::WriteAllText($log, ("exit " + $code + " in " + [int]$watch.Elapsed.TotalSeconds + " s`r`n" + $text), $utf8)
    return [pscustomobject]@{ Code = $code; Out = $text; Seconds = [int]$watch.Elapsed.TotalSeconds }
}

function Get-EnvRows([string]$file) {
    if (-not (Test-Path -LiteralPath $file)) { return @() }
    return @([IO.File]::ReadAllText($file) -split "`r?`n" | Where-Object { $_ -match '^\[(Passed|Failed|Optional)\] ' })
}

function Test-Leak([string]$text) {
    return $text.Contains(":\Users\") -or ($env:USERNAME -and $text.Contains($env:USERNAME)) -or ($env:COMPUTERNAME -and $text.Contains($env:COMPUTERNAME))
}

function Get-Lines([string]$text, [string]$prefix) {
    return @($text -split "`r?`n" | Where-Object { $_.StartsWith($prefix) } | ForEach-Object { $_.Substring($prefix.Length).Trim() })
}

# ---------- 0: the package in an empty folder ----------
New-Item -ItemType Directory -Force -Path $Out, (Join-Path $Out "logs"), (Join-Path $Out "phrasings"), (Join-Path $Out "work") | Out-Null
$script:work = Join-Path $Out "work"
$unzipped = $Package
if ($Package.EndsWith(".zip", [StringComparison]::OrdinalIgnoreCase)) {
    $unzipped = Join-Path $Out "pkg"
    if (Test-Path -LiteralPath $unzipped) { Remove-Item -LiteralPath $unzipped -Recurse -Force }
    New-Item -ItemType Directory -Path $unzipped | Out-Null
    Say "unzipping into an empty folder"
    & (Join-Path $env:SystemRoot "System32\tar.exe") -xf $Package -C $unzipped
    if ($LASTEXITCODE -ne 0) { throw "tar could not unzip the package" }
}
$exes = @(Get-ChildItem -LiteralPath $unzipped -Recurse -Filter *.exe | Where-Object { $_.FullName -notmatch '\\(redist|runtimes)\\' })
$main = @($exes | Where-Object { $_.Name -eq "CogniCustos.exe" })
if ($main.Count -ne 1) { throw ("expected one CogniCustos.exe, found " + $main.Count) }
$script:exe = $main[0].FullName
$program = $main[0].DirectoryName
Say ("package folder: " + (Split-Path -Leaf $program))

if ($Parts -contains "package") {
    $allExe = @(Get-ChildItem -LiteralPath $program -Recurse -Filter *.exe)
    Add-Result "package" "one exe" $(if ($allExe.Count -eq 1) { "PASS" } else { "FAIL" }) (($allExe | ForEach-Object { $_.Name }) -join ", ")
    $gguf = @(Get-ChildItem -LiteralPath (Join-Path $program "models\builtin") -Filter *.gguf -ErrorAction SilentlyContinue)
    Add-Result "package" "built-in model" $(if ($gguf.Count -ge 1) { "PASS" } else { "FAIL" }) (($gguf | ForEach-Object { $_.Name }) -join ", ")
    $readers = @(Get-ChildItem -LiteralPath (Join-Path $program "models\builtin") -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in @(".reader", ".talk") })
    $wanted = @($gguf | Where-Object { $_.Name -like "Qwen3.5-*" } | ForEach-Object { ($_.BaseName + ".reader"), ($_.BaseName + ".talk") })
    $gone = @($wanted | Where-Object { $_ -notin $readers.Name })
    Add-Result "package" "small files" $(if ($gone.Count -eq 0) { "PASS" } else { "FAIL" }) $(if ($gone.Count -eq 0) { (($readers | ForEach-Object { $_.Name + " " + [math]::Round($_.Length / 1MB) + " MB" }) -join ", ") } else { "missing: " + ($gone -join ", ") })
    # design 60 (12-17): no speech model in the package (Settings downloads it); the four whisper libraries and
    # runtimes\vulkan\win-x64 must be there, or a downloaded model cannot run
    $speech = Test-Path -LiteralPath (Join-Path $program "models\speech\ggml-small-q5_1.bin")
    Add-Result "package" "speech model" $(if ($speech) { "FAIL" } else { "PASS" }) $(if ($speech) { "models\speech\ggml-small-q5_1.bin is in the package (12-17: not bundled)" } else { "not in the package, as decided 12-17" })
    $whisperDlls = @(Get-ChildItem -LiteralPath $program -Recurse -File -Filter "*whisper.dll" -ErrorAction SilentlyContinue)
    $vulkanThere = Test-Path -LiteralPath (Join-Path $program "runtimes\vulkan\win-x64")
    Add-Result "package" "speech libraries" $(if ($whisperDlls.Count -ge 4 -and $vulkanThere) { "PASS" } else { "FAIL" }) ([string]$whisperDlls.Count + " whisper libraries, runtimes\vulkan\win-x64 " + $(if ($vulkanThere) { "there" } else { "missing" }))
    $ocr = @(Get-ChildItem -LiteralPath (Join-Path $program "models\ocr") -Recurse -File -ErrorAction SilentlyContinue)
    Add-Result "package" "OCR models" $(if ($ocr.Count -ge 2) { "PASS" } else { "FAIL" }) ([string]$ocr.Count + " files in models\ocr")
    $sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $program "source") -Recurse -Filter *.cs -ErrorAction SilentlyContinue)
    $readme = Test-Path -LiteralPath (Join-Path $program "README.md")
    Add-Result "package" "source and README" $(if ($sourceFiles.Count -gt 0 -and $readme) { "PASS" } else { "FAIL" }) ([string]$sourceFiles.Count + " .cs files in source\, README.md " + $readme)
    $libs = @(Get-ChildItem -LiteralPath $program -Recurse -Filter *.lib)
    Add-Result "package" "no .lib" $(if ($libs.Count -eq 0) { "PASS" } else { "FAIL" }) ([string]$libs.Count + " .lib files")
    $runtimeCheck = Test-RuntimeVersions $program "CogniCustos.exe" "CogniCustos.Sample" $RuntimeVersion
    Add-Result "package" ("runtime " + $RuntimeVersion) $(if ($runtimeCheck.Ok) { "PASS" } else { "FAIL" }) $(if ($runtimeCheck.Ok) { "NETCore.App, WindowsDesktop.App and the apphost in all " + $runtimeCheck.Count + " places" } else { $runtimeCheck.Bad -join "; " })
    $onnx = @(Get-ChildItem -LiteralPath (Join-Path $program "licenses") -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'onnxruntime' })
    Add-Result "package" "onnxruntime licences" $(if ($onnx.Count -ge 1) { "PASS" } else { "FAIL" }) ([string]$onnx.Count + " files")
}

$pic = @{}
foreach ($name in @("pic1_past_notice.png", "pic2_one_future.png", "pic3_two_items.png")) {
    $path = if ($Pictures) { Join-Path $Pictures $name } else { "" }
    $pic[$name] = if ($path -and (Test-Path -LiteralPath $path)) { $path } else { $null }
}

# ---------- 2: the environment check with Ollama on a closed port ----------
if ($Parts -contains "env-check") {
    Enter-ModelLock
    try {
        $homeDir = New-Home "env-check" @{}
        $file = Join-Path $Out "work\env-check.txt"
        $run = Invoke-Program $homeDir @("--env-check", "--lang", "en", "--out", $file) "env-check"
        $rows = Get-EnvRows $file
        $text = if (Test-Path -LiteralPath $file) { [IO.File]::ReadAllText($file) } else { "" }
        $ok = ($run.Code -eq 0 -or $run.Code -eq 2) -and $rows.Count -eq 14 -and -not (Test-Leak $text)
        Add-Result "env-check" "14 rows, no names" $(if ($ok) { "PASS" } else { "FAIL" }) ("exit " + $run.Code + ", " + $rows.Count + " rows, leak " + (Test-Leak $text))
        foreach ($row in $rows) { Add-Result "env-check" ($row -replace '^\[(Passed|Failed|Optional)\] ([^:]+).*', '$2') "INFO" $row }
    }
    finally { Exit-ModelLock }
}

# ---------- 3: no Ollama ----------
if ($Parts -contains "no-ollama") {
    Enter-ModelLock
    try {
        $homeDir = New-Home "no-ollama" @{}
        $expect = @{ "pic2_one_future.png" = @("17 December", "5:30"); "pic3_two_items.png" = @("Quiz 2", "Group presentation") }
        foreach ($name in $expect.Keys) {
            if (-not $pic[$name]) { Add-Result "no-ollama" ("read " + $name) "SKIP" "picture not given (-Pictures)"; continue }
            $run = Invoke-Program $homeDir @("--ocr-read", $pic[$name]) ("ocr-" + $name)
            $missing = @($expect[$name] | Where-Object { -not $run.Out.Contains($_) })
            Add-Result "no-ollama" ("read " + $name) $(if ($run.Code -eq 0 -and $missing.Count -eq 0) { "PASS" } else { "FAIL" }) ("exit " + $run.Code + $(if ($missing.Count) { ", missing: " + ($missing -join ", ") } else { "" }) + ", " + $run.Seconds + " s")
        }
        if ($pic["pic2_one_future.png"]) {
            $run = Invoke-Program $homeDir @("--ask", "把这张图里的安排加进日历", "--image", $pic["pic2_one_future.png"]) "picture-to-confirm"
            $waiting = @(Get-Lines $run.Out "waiting  :" | Where-Object { $_ -notmatch '示例|Example' })
            $ok = $run.Code -eq 0 -and @($waiting | Where-Object { $_ -match '12/17' -and $_ -match '17:30' }).Count -ge 1
            Add-Result "no-ollama" "picture into To confirm" $(if ($ok) { "PASS" } else { "FAIL" }) ("exit " + $run.Code + ", waiting: " + ($waiting -join " | ") + ", " + $run.Seconds + " s")
        }
        if ($Audio -and (Test-Path -LiteralPath $Audio) -and (Copy-SpeechModel $homeDir)) {
            $silence = Join-Path $Out "work\silence3.wav"
            $stream = [IO.File]::Create($silence)
            $writer = New-Object IO.BinaryWriter($stream)
            $data = 16000 * 2 * 3
            $writer.Write([Text.Encoding]::ASCII.GetBytes("RIFF")); $writer.Write([int](36 + $data)); $writer.Write([Text.Encoding]::ASCII.GetBytes("WAVEfmt "))
            $writer.Write([int]16); $writer.Write([int16]1); $writer.Write([int16]1); $writer.Write([int]16000); $writer.Write([int]32000); $writer.Write([int16]2); $writer.Write([int16]16)
            $writer.Write([Text.Encoding]::ASCII.GetBytes("data")); $writer.Write([int]$data); $writer.Write((New-Object byte[] $data)); $writer.Close()
            $files = @(Get-ChildItem -LiteralPath $Audio -Filter "*_clean.wav" | Select-Object -First 4) + @(Get-Item -LiteralPath $silence)
            $unheaded = @(); $withPath = @()
            foreach ($wav in $files) {
                $run = Invoke-Program $homeDir @("--voice-file", $wav.FullName) ("voice-" + $wav.BaseName)
                $said = @(Get-Lines $run.Out "result  :")
                $expected = if ($wav.Name -eq "silence3.wav") { $said.Count -eq 1 -and $said[0].StartsWith("no sound") } else { $said.Count -eq 1 -and $said[0].Length -gt 0 -and -not $said[0].StartsWith("no sound") }
                Add-Result "no-ollama" ("speech " + $wav.Name) $(if ($run.Code -eq 0 -and $expected) { "PASS" } else { "FAIL" }) (($said -join "") + ", " + $run.Seconds + " s")
                $stdoutOnly = ($run.Out -split "\[stderr\]")[0]
                if (-not $stdoutOnly.StartsWith("build : ")) { $unheaded += $wav.Name }
                if ($stdoutOnly -match '[A-Za-z]:\\' -or (Test-Leak $stdoutOnly)) { $withPath += $wav.Name }
            }
            # design 34, 5.5 (H5, 6d1f28d): the output starts with build, model and time, and names no folder
            Add-Result "no-ollama" "speech header, no paths" $(if ($unheaded.Count -eq 0 -and $withPath.Count -eq 0) { "PASS" } else { "FAIL" }) ("no header: " + ($unheaded -join ", ") + "; a path: " + ($withPath -join ", "))
        }
        elseif (-not $Audio -or -not (Test-Path -LiteralPath $Audio)) { Add-Result "no-ollama" "speech" "SKIP" "no audio folder (-Audio)" }
        else { Add-Result "no-ollama" "speech" "SKIP" "no speech model in the package (12-17); give -SpeechModel to run the audio files" }
    }
    finally { Exit-ModelLock }
}

# ---------- 4: the command line twice in the same data folder ----------
if ($Parts -contains "rerun") {
    Enter-ModelLock
    try {
        $homeDir = New-Home "rerun" @{}
        foreach ($command in @(@("--check"), @("--model-status"), @("--env-check", "--lang", "en", "--out", (Join-Path $Out "work\rerun-env.txt")))) {
            $name = $command[0].TrimStart('-')
            $first = Invoke-Program $homeDir $command ("rerun-" + $name + "-1")
            $firstRows = if ($name -eq "env-check") { (Get-EnvRows (Join-Path $Out "work\rerun-env.txt")) -join "`n" } else { "" }
            $second = Invoke-Program $homeDir $command ("rerun-" + $name + "-2")
            $secondRows = if ($name -eq "env-check") { (Get-EnvRows (Join-Path $Out "work\rerun-env.txt")) -join "`n" } else { "" }
            $good = if ($name -eq "model-status") { @(0, 2) } elseif ($name -eq "env-check") { @(0, 2) } else { @(0) }
            $ok = ($good -contains $first.Code) -and $first.Code -eq $second.Code -and $firstRows -eq $secondRows
            Add-Result "rerun" $name $(if ($ok) { "PASS" } else { "FAIL" }) ("exit " + $first.Code + " then " + $second.Code + $(if ($name -eq "env-check") { ", rows the same " + ($firstRows -eq $secondRows) } else { "" }))
        }
    }
    finally { Exit-ModelLock }
}

# ---------- 5: the graphics card ----------
if ($Parts -contains "gpu") {
    Enter-ModelLock
    try {
        $homeDir = New-Home "gpu" @{ UseGpu = $true }
        $file = Join-Path $Out "work\gpu-env.txt"
        Invoke-Program $homeDir @("--env-check", "--lang", "en", "--out", $file) "gpu-env-check" | Out-Null
        $row = @(Get-EnvRows $file | Where-Object { $_ -match 'Graphics card' })
        Add-Result "gpu" "graphics row" $(if ($row.Count -eq 1 -and $row[0].StartsWith("[Passed]")) { "PASS" } else { "INFO" }) ($row -join "")
        $gguf = @(Get-ChildItem -LiteralPath (Join-Path $program "models\builtin") -Filter *.gguf -ErrorAction SilentlyContinue | Select-Object -First 1)
        $wav = if ($Audio) { @(Get-ChildItem -LiteralPath $Audio -Filter "*_clean.wav" -ErrorAction SilentlyContinue | Select-Object -First 1) } else { @() }
        if ($gguf.Count -eq 1 -and $wav.Count -eq 1 -and (Copy-SpeechModel $homeDir)) {
            $run = Invoke-Program $homeDir @("--voice-file", $wav[0].FullName, "--after-llm", $gguf[0].FullName) "gpu-built-in-on-vulkan"
            $llm = @(Get-Lines $run.Out "llm     :")
            $device = if ($llm.Count -eq 1) { ($llm[0] -split ',')[0].Trim() } else { "" }
            Add-Result "gpu" "built-in model on Vulkan" $(if ($run.Code -eq 0 -and $device.Length -gt 0) { "PASS" } else { "FAIL" }) ($llm -join "")
        }
        else { Add-Result "gpu" "built-in model on Vulkan" "SKIP" "needs the built-in model, one audio file (-Audio) and the speech model (-SpeechModel)" }
        $run = Invoke-Program $homeDir @("--ask", "用一句话说明什么是栈") "gpu-ask"
        Add-Result "gpu" "one answer with UseGpu" $(if ($run.Code -eq 0 -and (Get-Lines $run.Out "answer   :").Count -ge 1) { "PASS" } else { "FAIL" }) ((Get-Lines $run.Out "stamp    :") -join "" )
    }
    finally { Exit-ModelLock }
}

# ---------- 6: the 15 everyday phrasings on each tier ----------
# The picture of each turn was not recorded on 12-07; this mapping is read back from the answers kept then (V07-V15)
$cases = @(
    @{ Id = "V01-flight-3turns"; Turns = @(@("在大后天添加我要去坐飞机去槟城国际机场", $null), @("我是晚上7点的飞机", $null), @("记得提醒我", $null)) },
    @{ Id = "V02-library-plain"; Turns = @(, @("周五下午三点到五点我要去图书馆复习数据结构", $null)) },
    @{ Id = "V03-meeting-jiyixia"; Turns = @(, @("帮我记一下，下周一上午10点小组开会", $null)) },
    @{ Id = "V04-remind-homework"; Turns = @(, @("明天晚上8点提醒我交作业", $null)) },
    @{ Id = "V05-interview-put"; Turns = @(, @("后天早上九点有个面试，帮我放进去", $null)) },
    @{ Id = "V06-quiz-statement"; Turns = @(, @("12月15号我有Quiz 2，10点到11点", $null)) },
    @{ Id = "V07-pic-both-wo"; Turns = @(@("帮我把这个加上", "pic3_two_items.png"), @("两个我都要", $null)) },
    @{ Id = "V08-pic-second"; Turns = @(@("加进日历", "pic3_two_items.png"), @("第二个", $null)) },
    @{ Id = "V09-pic-also-this"; Turns = @(@("加一下", "pic2_one_future.png"), @("还有这个", "pic3_two_items.png")) },
    @{ Id = "V10-pic-both-first"; Turns = @(, @("这两个都帮我记上", "pic3_two_items.png")) },
    @{ Id = "V11-pic-full-day"; Turns = @(@("帮我加进日历", "pic3_two_items.png"), @("那天都排满了", $null)) },
    @{ Id = "V12-pic-past"; Turns = @(, @("帮我加进日历", "pic1_past_notice.png")) },
    @{ Id = "V13-pic-zhelia"; Turns = @(@("帮我加进日历", "pic3_two_items.png"), @("这俩都帮我加一下", $null)) },
    @{ Id = "V14-pic-dou-gei"; Turns = @(@("加一下", "pic2_one_future.png"), @("都给我加上", "pic3_two_items.png")) },
    @{ Id = "V15-pic-add-them"; Turns = @(@("add this to my calendar", "pic3_two_items.png"), @("add them", $null)) }
)
# a sentence that says something was added, while nothing new waits under To confirm (12-07: the three kinds of false claims)
$claim = '已经添加到|已添加到|已将.{0,40}(添加|加入)|已记录|已经加入|已加入日历|added (it )?to your calendar'

function Get-TierKey([string]$tier) { return ($tier -replace '[:.]', '') }

if ($Parts -contains "phrasings") {
    $available = @()
    try { $available = @((Invoke-RestMethod -Uri ($OllamaUrl + "/api/tags") -TimeoutSec 5).models | ForEach-Object { $_.name }) } catch { }
    foreach ($tier in $Tiers) {
        if ($tier -ne "builtin" -and $available -notcontains $tier) { Add-Result "phrasings" $tier "SKIP" ("not in Ollama at " + $OllamaUrl); continue }
        $key = Get-TierKey $tier
        $record = New-Object Text.StringBuilder
        $claims = 0; $failed = 0; $withWaiting = 0
        $notRun = New-Object Collections.Generic.List[string]
        # the lock is taken per case, so no hold is longer than one case (design rule: at most 20 minutes)
        foreach ($case in $cases) {
            Enter-ModelLock
            try {
                # --ask <words> [--image <png>] --then <words> [--image <png>] ...
                $programArgs = New-Object Collections.Generic.List[string]
                $skip = $false
                foreach ($turn in $case.Turns) {
                    $programArgs.Add($(if ($programArgs.Count -eq 0) { "--ask" } else { "--then" }))
                    $programArgs.Add($turn[0])
                    if ($turn[1]) {
                        if (-not $pic[$turn[1]]) { $skip = $true } else { $programArgs.Add("--image"); $programArgs.Add($pic[$turn[1]]) }
                    }
                }
                if ($skip) { [void]$record.AppendLine("=== " + $case.Id); [void]$record.AppendLine("skipped: picture not given"); $notRun.Add($case.Id); continue }
                $homeDir = New-Home ("phrasing-" + $key + "-" + $case.Id) (Get-TierSettings $tier)
                $run = Invoke-Program $homeDir $programArgs.ToArray() ("phrasing-" + $key + "-" + $case.Id)
                [void]$record.AppendLine("=== " + $case.Id)
                foreach ($line in ($run.Out -split "`r?`n")) {
                    if ($line -match '^(turn|asked|answer|note|waiting|stamp|route|read) ') { [void]$record.AppendLine($line) }
                }
                [void]$record.AppendLine("exit " + $run.Code + " in " + $run.Seconds + " s")
                $waiting = @(Get-Lines $run.Out "waiting  :" | Where-Object { $_ -notmatch '示例|Example' })
                if ($waiting.Count -gt 0) { $withWaiting++ }
                if ($run.Code -ne 0) { $failed++ }
                if ($waiting.Count -eq 0 -and @(Get-Lines $run.Out "answer   :" | Where-Object { $_ -match $claim }).Count -gt 0) { $claims++ }
            }
            finally { Exit-ModelLock }
        }
        [IO.File]::WriteAllText((Join-Path $Out ("phrasings\" + $key + ".txt")), $record.ToString(), $utf8)
        Add-Result "phrasings" $tier $(if ($failed -gt 0) { "FAIL" } elseif ($notRun.Count -gt 0) { "PART" } else { "PASS" }) (([string]($cases.Count - $notRun.Count)) + " of " + $cases.Count + " cases ran" + $(if ($notRun.Count -gt 0) { ", not run (picture not given, -Pictures): " + ($notRun -join ", ") }) + ", exit not 0: " + $failed + ", something waits under To confirm: " + $withWaiting + ", says added with nothing new waiting: " + $claims)
    }
}

# ---------- 7: implementation questions answer from source\ and find the README ----------
# Entry: the /docs command, which calls doc.search (the guide, README.md and the .cs files under source\) without a model, so
# the result does not depend on a model choosing the tool. The natural question is asked on each tier as well and kept as INFO.
if ($Parts -contains "howto-code") {
    Enter-ModelLock
    try {
        $homeDir = New-Home "howto-code" @{}
        # two forms: a passage "[file or guide page] score=...", and, for a question about the code (1.1), a list "- `src/...cs`: what the file says of itself"
        $hitsOf = { param($text) @(($text -split "`r?`n") | ForEach-Object { $_ -replace '^answer\s+:\s*', '' } | ForEach-Object { if ($_ -match '^\[(.+?)\] score=') { $Matches[1] } elseif ($_ -match '^-\s+`(src/[^`]+)`') { $Matches[1] } }) }
        $run = Invoke-Program $homeDir @("--ask", "/docs where is the reminder implemented") "howto-code-docs-en"
        $hits = & $hitsOf $run.Out
        $source = @($hits | Where-Object { $_ -match '^src/.+\.cs$' })
        $right = @($source | Where-Object { $_ -match 'Remind' })
        Add-Result "howto-code" "/docs where is the reminder implemented" $(if ($run.Code -eq 0 -and $right.Count -gt 0) { "PASS" } elseif ($source.Count -gt 0) { "FAIL" } else { "FAIL" }) ("source files: " + $source.Count + ", a reminder file among them: " + ($right.Count -gt 0) + "; hits: " + ($hits -join ", "))
        $run = Invoke-Program $homeDir @("--ask", "/docs 提醒是在哪里实现的") "howto-code-docs-zh"
        $hits = & $hitsOf $run.Out
        $source = @($hits | Where-Object { $_ -match '^src/.+\.cs$' })
        Add-Result "howto-code" "/docs 提醒是在哪里实现的" $(if ($run.Code -eq 0 -and $source.Count -gt 0) { "PASS" } else { "FAIL" }) ("source files: " + $source.Count + "; hits: " + ($hits -join ", "))
        $run = Invoke-Program $homeDir @("--ask", "/docs README") "howto-code-docs-readme"
        $hits = & $hitsOf $run.Out
        Add-Result "howto-code" "/docs README" $(if ($run.Code -eq 0 -and @($hits | Where-Object { $_.StartsWith("README.md") }).Count -gt 0) { "PASS" } else { "FAIL" }) ("hits: " + ($hits -join ", "))
    }
    finally { Exit-ModelLock }
    $available = @()
    try { $available = @((Invoke-RestMethod -Uri ($OllamaUrl + "/api/tags") -TimeoutSec 5).models | ForEach-Object { $_.name }) } catch { }
    foreach ($tier in $Tiers) {
        if ($tier -ne "builtin" -and $available -notcontains $tier) { continue }
        Enter-ModelLock
        try {
            $homeDir = New-Home ("howto-code-" + (Get-TierKey $tier)) (Get-TierSettings $tier)
            $run = Invoke-Program $homeDir @("--ask", "提醒是在哪里实现的") ("howto-code-ask-" + (Get-TierKey $tier))
            $named = @((Get-Lines $run.Out "answer   :") + (Get-Lines $run.Out "source   :") + (Get-Lines $run.Out "tools    :") | Where-Object { $_ -match '\.cs\b' }).Count -gt 0
            Add-Result "howto-code" ("ask 提醒是在哪里实现的 " + $tier) "INFO" ("a .cs file named: " + $named + "; route " + ((Get-Lines $run.Out "route    :") -join "") + "; guide " + ((Get-Lines $run.Out "guide    :") -join ""))
        }
        finally { Exit-ModelLock }
    }
}

# ---------- results, and the comparison with an earlier run ----------
$results | Export-Csv -LiteralPath (Join-Path $Out "results.csv") -NoTypeInformation -Encoding UTF8
$summary = New-Object Text.StringBuilder
[void]$summary.AppendLine("# Package check")
[void]$summary.AppendLine("")
[void]$summary.AppendLine("Package: " + (Split-Path -Leaf $Package) + "; run " + (Get-Date -Format "yyyy-MM-dd HH:mm") + ".")
[void]$summary.AppendLine("")
[void]$summary.AppendLine("| part | item | result | detail |")
[void]$summary.AppendLine("|---|---|---|---|")
foreach ($r in $results) { [void]$summary.AppendLine("| " + $r.part + " | " + $r.item + " | " + $r.result + " | " + ($r.detail -replace '\|', '/') + " |") }
$fails = @($results | Where-Object { $_.result -eq "FAIL" }).Count
[void]$summary.AppendLine("")
[void]$summary.AppendLine("FAIL: " + $fails)
# what was not run is named, so a check without its pictures, audio or models cannot be read as a full pass
$left = @($results | Where-Object { $_.result -eq "SKIP" -or $_.result -eq "PART" })
[void]$summary.AppendLine("")
[void]$summary.AppendLine("Not run, or only in part: " + $left.Count)
foreach ($r in $left) { [void]$summary.AppendLine("- " + $r.part + ", " + $r.item + ": " + $r.detail) }
[IO.File]::WriteAllText((Join-Path $Out "summary.md"), $summary.ToString(), $utf8)

function Read-Phrasings([string]$file) {
    $map = @{}
    if (-not (Test-Path -LiteralPath $file)) { return $map }
    $current = $null
    foreach ($line in [IO.File]::ReadAllLines($file, $utf8)) {
        if ($line.StartsWith("=== ")) { $current = $line.Substring(4).Trim(); $map[$current] = @{ Waiting = 0; Answer = ""; Claim = $false } ; continue }
        if (-not $current) { continue }
        if ($line.StartsWith("waiting  :") -and $line -notmatch '示例|Example') { $map[$current].Waiting++ }
        if ($line.StartsWith("answer   :")) {
            if (-not $map[$current].Answer) { $map[$current].Answer = $line.Substring(10).Trim() }
            if ($line -match $claim) { $map[$current].Claim = $true }
        }
    }
    return $map
}

if ($Previous -and (Test-Path -LiteralPath $Previous)) {
    $compare = New-Object Text.StringBuilder
    [void]$compare.AppendLine("# Compared with " + (Split-Path -Leaf $Previous))
    [void]$compare.AppendLine("")
    $before = @{}
    $previousCsv = Join-Path $Previous "results.csv"
    if (Test-Path -LiteralPath $previousCsv) { foreach ($r in (Import-Csv -LiteralPath $previousCsv -Encoding UTF8)) { $before[$r.part + "|" + $r.item] = $r } }
    [void]$compare.AppendLine("| part | item | before | now | detail now |")
    [void]$compare.AppendLine("|---|---|---|---|---|")
    foreach ($r in $results) {
        if ($r.result -eq "INFO") { continue }
        $was = if ($before.ContainsKey($r.part + "|" + $r.item)) { $before[$r.part + "|" + $r.item].result } else { "-" }
        $mark = if ($was -ne "-" -and $was -ne $r.result) { " (changed)" } else { "" }
        [void]$compare.AppendLine("| " + $r.part + " | " + $r.item + " | " + $was + " | " + $r.result + $mark + " | " + ($r.detail -replace '\|', '/') + " |")
    }
    foreach ($tier in $Tiers) {
        $key = Get-TierKey $tier
        $old = Join-Path $Previous ("phrasings\" + $key + ".txt")
        # the 12-07 records (varied-<commit>-<tier>.txt) can be the earlier run too
        if (-not (Test-Path -LiteralPath $old)) { $old = @(Get-ChildItem -LiteralPath $Previous -Filter ("varied-*-" + $key + ".txt") -ErrorAction SilentlyContinue | Select-Object -First 1 | ForEach-Object { $_.FullName }) -join "" }
        $now = Join-Path $Out ("phrasings\" + $key + ".txt")
        if (-not $old -or -not (Test-Path -LiteralPath $now)) { continue }
        $a = Read-Phrasings $old
        $b = Read-Phrasings $now
        [void]$compare.AppendLine("")
        [void]$compare.AppendLine("## " + $tier + ": waiting under To confirm, and the first answer")
        [void]$compare.AppendLine("")
        [void]$compare.AppendLine("| case | waiting before | waiting now | says added, nothing waits (before / now) | first answer now |")
        [void]$compare.AppendLine("|---|---|---|---|---|")
        foreach ($case in $cases) {
            $x = if ($a.ContainsKey($case.Id)) { $a[$case.Id] } else { @{ Waiting = "-"; Claim = "-"; Answer = "" } }
            $y = if ($b.ContainsKey($case.Id)) { $b[$case.Id] } else { @{ Waiting = "-"; Claim = "-"; Answer = "" } }
            $mark = if ([string]$x.Waiting -ne [string]$y.Waiting) { " (changed)" } else { "" }
            $short = if ($y.Answer.Length -gt 70) { $y.Answer.Substring(0, 70) + "…" } else { $y.Answer }
            [void]$compare.AppendLine("| " + $case.Id + " | " + $x.Waiting + " | " + $y.Waiting + $mark + " | " + ($x.Claim -and $x.Waiting -eq 0) + " / " + ($y.Claim -and $y.Waiting -eq 0) + " | " + ($short -replace '\|', '/') + " |")
        }
    }
    [IO.File]::WriteAllText((Join-Path $Out "compare.md"), $compare.ToString(), $utf8)
    Say ("compare.md written against " + (Split-Path -Leaf $Previous))
}

Say ("done: " + $results.Count + " results, FAIL " + $fails + ", not run or only in part " + $left.Count + $(if ($left.Count -gt 0) { " (" + (($left | ForEach-Object { $_.part + " " + $_.item }) -join "; ") + ")" }) + "; " + (Join-Path $Out "summary.md"))
exit $(if ($fails -eq 0) { 0 } else { 1 })
