<#
.SYNOPSIS
  Builds the CogniCustos release zip and checks it in a folder that never held the program (design 08, 6.3).

.DESCRIPTION
  Steps: version and package name (R1) -> dotnet publish (self-contained, win-x64, not single-file, with
  -p:Version) -> extra files -> privacy check (R3) -> zip (R7) -> checks in a new folder (R4) ->
  release-check.txt next to the zip (R6).

  The script never makes a tag, never pushes and never uploads. It does not fetch packages from the
  internet: without -AllowRuntimeDownload, dotnet publish may only use the local NuGet package cache
  (plus any -ExtraSource folder), and a missing runtime pack stops the run with dotnet's own message.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\publish-release.ps1 -OutDir D:\CogniCustos-release
#>
param(
    [string]$Version,
    [string]$OutDir = "artifacts\release",
    [string[]]$ExtraSource = @(),
    [switch]$Flat,
    [switch]$FrameworkDependent,
    [switch]$AllowRuntimeDownload,
    [string]$VerifyOnly,
    # user test 12-06 (#23): the VC++ runtime files the native libraries import, copied next to the program (app-local)
    # design 39, Z8: no default; docs\RELEASE.md says where the four files come from
    [string]$RedistDir,
    # design 08, F-R4 / user test 12-06 (#24): the built-in model put into models\builtin, so the package answers with nothing else installed
    [string]$ModelFile,
    # 12-27: the small reading files (LoRA adapters, "<model file name without .gguf>.reader"): the one for the built-in model and the one for the bigger model
    # Settings offers. The program looks for them beside the model and in models\builtin. "<model>.talk" beside it is the small file for a word back and a short explanation
    [string[]]$ReaderFiles = @(),
    # design 39, Z8 R3: a package without the built-in model only on purpose (such a package is not given to anyone)
    [switch]$NoModel,
    # 22a G7 (12-10 ruling): the folder with the two PP-OCRv3 .onnx files for offline OCR, copied to models\ocr\
    [string]$OcrDir,
    # a package without offline OCR only on purpose (pictures into the calendar then need the vision model)
    [switch]$NoOcr,
    # design 29, step 6: the local speech model (ggml-small-q5_1.bin, size and SHA-256 checked), copied to models\speech\
    [string]$SpeechModelFile,
    # design 60 (12-17): without -SpeechModelFile the package has no speech model (Settings downloads it); this switch says the same
    [switch]$NoSpeechModel,
    # design 49, 5-2: a package whose Malay texts are not all proofread only on purpose. The interface then says under the choice of Malay
    # that no person has proofread them (Lang.Malay.Note); the group decided on 12-25 to hand in such a package. Without it the script stops and counts them
    [switch]$MalayDraft,
    # design 49, 5-2 (12-24): the Malay interface stays out of the menus of this package until it is proofread; such a package may be given to others
    [switch]$WithoutMalay,
    # run only that check and say how many texts are left
    [switch]$MalayCheckOnly,
    # #24: the guide for classmates (UTF-8 text), written as README-run.txt instead of the short one
    [string]$ReadmeFile,
    # design 24, 7.1: run only the privacy check on a folder (exit 1 when it finds something), to test the check itself
    [string]$PrivacyCheckOnly,
    # P01 (12-17): .NET 10, LTS until 2028-11-14 (Microsoft's support policy page); .NET 8 support ended on 2026-11-10. Passed
    # as -p:RuntimeFrameworkVersion; the runtime packs come from the local feed (-ExtraSource). After publishing, both runtimes
    # and the apphost must be this version, else the run stops (no silent fall back to the SDK's default patch).
    [string]$RuntimeVersion = "10.0.16",
    # 12-14 review: the word list the push scans use (scan_words.py, kept outside the repository; a file or its folder). Read
    # only: every file of the package is searched for the user's name, real name and e-mail, and only the file and the kind of
    # word are printed. Without it the release check says "not checked".
    [string]$PrivacyWords,
    # design 08, F-R6: also run the self-test and the interface tests on the source being packed (about 25 minutes more; the
    # interface tests need a signed-in desktop). release-check.txt gets one line each, passed/total, and the whole output is in
    # release-check.selftest.log and release-check.ui-tests.log. A failing test is counted there and does not fail the package.
    [switch]$RunTests
)

# design 24, R1a: the one program in the package. The project keeps its name; the script renames the exe.
$ExeName = "CogniCustos.exe"
$BuiltExe = "CogniCustos.Sample.exe"

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Say([string]$step, [string]$text) { Write-Host ("[{0}] {1}" -f $step, $text) }
function Fail([string]$text) { Write-Host ("FAILED: " + $text); exit 1 }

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

function Run-Git([string[]]$gitArgs) {
    # Windows PowerShell 5.1 turns a native program's stderr into an error record; with Stop that would end the script
    $saved = $ErrorActionPreference; $ErrorActionPreference = "Continue"
    $out = & git -C $repo @gitArgs 2>$null
    $code = $LASTEXITCODE
    $ErrorActionPreference = $saved
    if ($code -ne 0) { return $null }
    return ($out -join "`n").Trim()
}

# ---------------------------------------------------------------- version and name (R1)

# the program's own version is written once, in Directory.Build.props; the update check compares it with the newest release tag
function Get-PropsVersion {
    $props = Join-Path $repo "Directory.Build.props"
    if (-not (Test-Path -LiteralPath $props)) { return "" }
    if ([IO.File]::ReadAllText($props) -match '<Version>\s*(\d+\.\d+\.\d+)\s*</Version>') { return $Matches[1] }
    return ""
}

function Get-Release {
    $commit = Run-Git @("rev-parse", "--short", "HEAD")
    $tag = Run-Git @("describe", "--tags", "--match", "ver*", "--abbrev=0")
    $own = Get-PropsVersion
    if ($Version) {
        if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail "-Version takes three numbers, for example 1.0.14" }
        $number = $Version
        $label = if ($tag -and $tag -match ('^ver' + [regex]::Escape($Version) + '(_|$)')) { $tag } else { "ver" + $Version }
    }
    elseif ($own) {
        # a tag of the same number keeps its full name (ver1.0.23_261224); a tag that says more than the code stops the run
        $number = $own
        $label = if ($tag -and $tag -match ('^ver' + [regex]::Escape($own) + '(_|$)')) { $tag } else { "ver" + $own }
        if ($tag -and $tag -match '^ver(\d+\.\d+\.\d+)' -and [version]$Matches[1] -gt [version]$own) {
            Fail ("the code says version " + $own + " in Directory.Build.props, but the newest tag is " + $tag + "; raise the version there")
        }
    }
    else {
        if (-not $tag) { Fail "no ver* tag found and no -Version given; the version belongs to the repository owner, so give -Version or fetch the tags" }
        if ($tag -notmatch '^ver(\d+\.\d+\.\d+)') { Fail ("the tag " + $tag + " does not start with verX.Y.Z") }
        $number = $Matches[1]
        $label = $tag
    }
    $name = "CogniCustos-" + $label
    $exact = Run-Git @("describe", "--tags", "--exact-match", "--match", $label, "HEAD")
    if (-not $exact -and $commit) { $name += "-dev-" + $commit }
    $dirty = Run-Git @("status", "--porcelain", "--untracked-files=no")
    if ($dirty) { $name += "-dirty" }
    $name += "-win-x64"
    if ($FrameworkDependent) { $name += "-fd" }
    return [pscustomobject]@{ Number = $number; Label = $label; Name = $name; Commit = $commit }
}

# ---------------------------------------------------------------- the three small files

function Write-Extras([string]$folder, [string]$label) {
    $measure = "@echo off`r`necho Measuring. This can take 10 to 60 minutes. Keep this window open.`r`nstart `"`" /wait `"%~dp0" + $ExeName + "`" --measure --out `"%~dp0measure-results`"`r`necho Finished. Please send back the folder measure-results.`r`npause`r`n"
    [IO.File]::WriteAllText((Join-Path $folder "measure.cmd"), $measure, (New-Object Text.ASCIIEncoding))

    # design 24, R4h: the environment check for a problem report, its result opened in Notepad
    $envCheck = "@echo off`r`nstart `"`" /wait `"%~dp0" + $ExeName + "`" --env-check --out `"%~dp0env-check.txt`"`r`nnotepad `"%~dp0env-check.txt`"`r`n"
    [IO.File]::WriteAllText((Join-Path $folder "env-check.cmd"), $envCheck, (New-Object Text.ASCIIEncoding))

    # the Chinese lines are kept as base64 of their UTF-8 text, so this script file stays ASCII (PowerShell 5.1 reads it right);
    # {0} in them is the program's file name
    $startZh = if ($FrameworkDependent) { "5ZCv5Yqo77ya5Y+M5Ye7IHswfeOAgumcgOimgeWFiOijhSAuTkVUIDgg5qGM6Z2i6L+Q6KGM5pe244CC" } else { "5ZCv5Yqo77ya5Y+M5Ye7IHswfeOAguS4jeeUqOWuieijhe+8jOS4jemcgOimgeWPpuijhSAuTkVU44CC" }
    $startEn = if ($FrameworkDependent) { "Start: double-click " + $ExeName + ". It needs the .NET 10 Desktop Runtime." } else { "Start: double-click " + $ExeName + ". Nothing to install; .NET is included." }
    $lines = @(
        ("CogniCustos " + $label),
        "",
        ((Utf8 $startZh) -f $ExeName),
        (Utf8 "5pWw5o2u77ya5L+d5a2Y5Zyo6L+Z5Y+w55S16ISR55qEICVMT0NBTEFQUERBVEElXENvZ25pQ3VzdG9z77yM5LiN5Zyo6L+Z5Liq5paH5Lu25aS56YeM77yb5Yig5o6J6L+Z5Liq5paH5Lu25aS55LiN5Lya5Yig5o6J5pWw5o2u44CC"),
        (Utf8 "5rWL6YeP77ya5Y+M5Ye7IG1lYXN1cmUuY21k77yM562J5a6D57uT5p2f77yM5oqKIG1lYXN1cmUtcmVzdWx0cyDmlofku7blpLnlj5Hlm57mnaXjgILnu5Pmnpzph4zmsqHmnInnlLXohJHlkI3jgIHnlKjmiLflkI3lkozmlofku7bot6/lvoTjgII="),
        (Utf8 "55m75b2V5a2m5qCh6Zeo5oi36ZyA6KaBIFdlYlZpZXcyIFJ1bnRpbWXvvIhXaW5kb3dzIDExIOWSjOi+g+aWsOeahCBXaW5kb3dzIDEwIOiHquW4pu+8ieOAgg=="),
        "",
        $startEn,
        "Data: kept on this computer under %LOCALAPPDATA%\CogniCustos, not in this folder; deleting this folder does not delete your data.",
        "Measuring: double-click measure.cmd, wait until it ends, and send back the folder measure-results. The results hold no computer name, user name or file path.",
        "Signing in to the school portal needs the WebView2 Runtime (included in Windows 11 and recent Windows 10)."
    )
    [IO.File]::WriteAllText((Join-Path $folder "README-run.txt"), ($lines -join "`r`n") + "`r`n", (New-Object Text.UTF8Encoding($true)))
    Copy-Item (Join-Path $repo "LICENSE") (Join-Path $folder "LICENSE") -Force
}

function Utf8([string]$base64) { return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($base64)) }

# ---------------------------------------------------------------- #23: the VC++ runtime the native libraries need

Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.IO;
public static class PeImports {
    public static string[] Of(string path) {
        var names = new List<string>();
        var b = File.ReadAllBytes(path);
        if (b.Length < 0x40 || b[0] != 'M' || b[1] != 'Z') return names.ToArray();
        int pe = BitConverter.ToInt32(b, 0x3C);
        if (pe <= 0 || pe + 24 > b.Length || BitConverter.ToUInt32(b, pe) != 0x4550) return names.ToArray();
        int sections = BitConverter.ToUInt16(b, pe + 6);
        int optSize = BitConverter.ToUInt16(b, pe + 20);
        int opt = pe + 24;
        bool plus = BitConverter.ToUInt16(b, opt) == 0x20B;
        int dirs = opt + (plus ? 112 : 96);
        uint importRva = BitConverter.ToUInt32(b, dirs + 8);
        if (importRva == 0) return names.ToArray();
        int sec = opt + optSize;
        Func<uint, int> off = rva => {
            for (int i = 0; i < sections; i++) {
                int s = sec + i * 40;
                uint va = BitConverter.ToUInt32(b, s + 12), size = Math.Max(BitConverter.ToUInt32(b, s + 8), BitConverter.ToUInt32(b, s + 16)), raw = BitConverter.ToUInt32(b, s + 20);
                if (rva >= va && rva < va + size) return (int)(rva - va + raw);
            }
            return -1;
        };
        int d = off(importRva);
        while (d > 0 && d + 20 <= b.Length) {
            uint nameRva = BitConverter.ToUInt32(b, d + 12);
            if (nameRva == 0) break;
            int n = off(nameRva);
            if (n > 0) { int e = n; while (e < b.Length && b[e] != 0) e++; names.Add(System.Text.Encoding.ASCII.GetString(b, n, e - n)); }
            d += 20;
        }
        return names.ToArray();
    }
}
"@

# every VC++ runtime DLL any native library or the program imports must be in the program's own folder (where Windows looks first)
function Test-Redist([string]$folder) {
    $missing = @{}
    foreach ($f in Get-ChildItem -LiteralPath $folder -Recurse -File -Include *.dll, *.exe) {
        foreach ($name in [PeImports]::Of($f.FullName)) {
            if ($name -match '^(msvcp|vcruntime|vcomp|concrt)\d+(_\d+)?\.dll$' -and -not (Test-Path (Join-Path $folder $name))) { $missing[$name.ToLowerInvariant()] = $f.Name }
        }
    }
    return $missing
}

# ---------------------------------------------------------------- the zip (R7)

# entries are named with '/' (CreateFromDirectory on .NET Framework writes '\', which other unzip tools misread)
function New-Zip([string]$folder, [string]$zip, [bool]$withFolder) {
    $prefix = if ($withFolder) { (Split-Path -Leaf $folder) + "/" } else { "" }
    $stream = [IO.File]::Open($zip, [IO.FileMode]::CreateNew)
    $archive = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem -LiteralPath $folder -Recurse -File | ForEach-Object {
            $name = $prefix + $_.FullName.Substring($folder.Length).TrimStart('\').Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally {
        $archive.Dispose()
        $stream.Dispose()
    }
}

# ---------------------------------------------------------------- privacy (R3)

# 12-14 review: what the package must not carry. (1) folders and files of a user's data; (2) a user folder path, either
# slash, any case, ASCII or UTF-16, in every text file the package carries (source\, guide\, README, licences, json,
# config ...) and in our own binaries (CogniCustos*.dll and the exe); other people's binaries are left out of (2), since
# some carry their authors' build paths (NAudio); (3) with -PrivacyWords, the user's own words in every file but the models.
$PrivacyTextExt = @(".cs", ".md", ".txt", ".json", ".config", ".xml", ".axaml", ".html", ".htm", ".csv", ".ini", ".yml", ".yaml", ".ps1", ".bat", ".cmd", ".props", ".targets", ".resx")
$UserFolderPath = New-Object Text.RegularExpressions.Regex('[A-Za-z]:[\\/]+users[\\/]', [Text.RegularExpressions.RegexOptions]::IgnoreCase)

function Test-UserFolderPath([byte[]]$bytes) {
    if ($UserFolderPath.IsMatch([Text.Encoding]::GetEncoding(28591).GetString($bytes))) { return $true }
    foreach ($start in @(0, 1)) {
        if ($bytes.Length -gt $start -and $UserFolderPath.IsMatch([Text.Encoding]::Unicode.GetString($bytes, $start, $bytes.Length - $start))) { return $true }
    }
    return $false
}

# the words come from the push tools' list; this reads it and prints "<file><TAB><kind>" for each file that holds one
$PrivacyWordsScan = @'
import os, sys
sys.path.insert(0, sys.argv[1])
import scan_words as W
kinds = (("user name or user folder", W.USER), ("real name", W.REAL_NAME), ("e-mail", W.USER_EMAIL))
root = sys.argv[2]
hits = 0
for folder, _, names in os.walk(root):
    for name in names:
        if os.path.splitext(name)[1].lower() in (".gguf", ".onnx", ".bin"):
            continue
        path = os.path.join(folder, name)
        data = open(path, "rb").read()
        texts = (data.decode("latin-1"), data.decode("utf-8", "ignore"), data.decode("utf-16-le", "ignore"), data[1:].decode("utf-16-le", "ignore"))
        for kind, pattern in kinds:
            if any(pattern.search(text) for text in texts):
                print(os.path.relpath(path, root) + "\t" + kind)
                hits += 1
sys.exit(1 if hits else 0)
'@

function Test-PersonalWords([string]$folder) {
    $words = $PrivacyWords
    if (Test-Path -LiteralPath $words -PathType Leaf) { $words = Split-Path -Parent $words }
    if (-not (Test-Path -LiteralPath (Join-Path $words "scan_words.py"))) { return @("the word list (scan_words.py) is not in the folder given to -PrivacyWords") }
    $python = Get-Command py -ErrorAction SilentlyContinue
    if (-not $python) { $python = Get-Command python -ErrorAction SilentlyContinue }
    if (-not $python) { return @("Python is needed to read the word list") }
    $scan = Join-Path ([IO.Path]::GetTempPath()) ("cc-words-" + [Guid]::NewGuid().ToString("N").Substring(0, 8) + ".py")
    [IO.File]::WriteAllText($scan, $PrivacyWordsScan, (New-Object Text.UTF8Encoding($false)))
    try {
        $saved = $ErrorActionPreference; $ErrorActionPreference = "Continue"
        $lines = @(& $python.Source -I -X utf8 $scan $words $folder 2>&1 | ForEach-Object { [string]$_ })
        $code = $LASTEXITCODE
        $ErrorActionPreference = $saved
    }
    finally { Remove-Item -LiteralPath $scan -Force -ErrorAction SilentlyContinue }
    if ($code -eq 0) { return @() }
    $named = @($lines | Where-Object { $_ -match "`t" } | ForEach-Object { ($_ -split "`t")[0] + " (holds the user's " + ($_ -split "`t")[1] + ")" })
    if ($named.Count -gt 0) { return $named }
    return @("the word scan stopped (exit " + $code + ")")
}

function Test-Privacy([string]$folder) {
    $badDirs = @("data", "state", "profile")
    $badFiles = @("settings.json", "portal-cookies.bin")
    $badExt = @(".db", ".jsonl")
    $found = @()
    Get-ChildItem -LiteralPath $folder -Recurse -Force | ForEach-Object {
        $rel = $_.FullName.Substring($folder.Length).TrimStart('\')
        if ($_.PSIsContainer) { if ($badDirs -contains $_.Name.ToLowerInvariant()) { $found += $rel } }
        elseif (($badFiles -contains $_.Name.ToLowerInvariant()) -or ($badExt -contains $_.Extension.ToLowerInvariant())) { $found += $rel }
    }
    Get-ChildItem -LiteralPath $folder -Recurse -File | ForEach-Object {
        $ext = $_.Extension.ToLowerInvariant()
        $own = ($_.Name -like "CogniCustos*") -and ($ext -eq ".dll" -or $ext -eq ".exe")
        if ($own -or ($PrivacyTextExt -contains $ext) -or $_.Name -like "README*") {
            if (Test-UserFolderPath ([IO.File]::ReadAllBytes($_.FullName))) {
                $found += ($_.FullName.Substring($folder.Length).TrimStart('\') + " (holds a user folder path)")
            }
        }
    }
    if ($PrivacyWords) { $found += @(Test-PersonalWords $folder) }
    return $found
}

function Get-PrivacyLine {
    "no data, state, profile, settings.json, *.db, *.jsonl or portal-cookies.bin; no user folder path in any text file or our binaries; " +
        $(if ($PrivacyWords) { "the user's own words (push list) in no file" } else { "the user's own words not checked (no -PrivacyWords)" })
}

# ---------------------------------------------------------------- checks in a new folder (R4)

function Invoke-Exe([string]$exe, [string[]]$exeArgs, [string]$work, [string]$homeDir, [bool]$rollForward) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $exe
    $info.Arguments = ($exeArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.WorkingDirectory = $work
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.CreateNoWindow = $true
    $info.EnvironmentVariables["COGNICUSTOS_HOME"] = $homeDir
    if ($rollForward) { $info.EnvironmentVariables["DOTNET_ROLL_FORWARD"] = "LatestMajor" }
    elseif ($info.EnvironmentVariables.ContainsKey("DOTNET_ROLL_FORWARD")) { $info.EnvironmentVariables.Remove("DOTNET_ROLL_FORWARD") }
    $p = [Diagnostics.Process]::Start($info)
    $stdout = $p.StandardOutput.ReadToEndAsync()
    $stderr = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit(900000)) { try { $p.Kill() } catch { }; return [pscustomobject]@{ Code = -1; Last = "timeout"; Out = "" } }
    $p.WaitForExit()
    $text = $stdout.Result + $stderr.Result
    $lines = @($text -split "`r?`n" | Where-Object { $_.Trim().Length -gt 0 })
    $last = if ($lines.Count -gt 0) { $lines[-1].Trim() } else { "" }
    return [pscustomobject]@{ Code = $p.ExitCode; Last = $last; Out = $text }
}

# 12-07: every check's full output is kept beside release-check.txt (release-check.<name>.log); a failure
# also prints its last lines, so a failure in the new folder can be read afterwards
function Save-Output([string]$logDir, [string]$name, $run) {
    if (-not $logDir) { return }
    $file = Join-Path $logDir ("release-check." + $name + ".log")
    $text = "exit " + $run.Code + "`r`n" + $run.Out
    [IO.File]::WriteAllText($file, $text, (New-Object Text.UTF8Encoding($false)))
    if ($run.Code -ne 0 -and -not ($name -eq "model-status" -and $run.Code -eq 2)) {
        Say "verify" ("--" + $name + " failed; its last lines (all of it in " + (Split-Path -Leaf $file) + "):")
        @($run.Out -split "`r?`n" | Where-Object { $_.Trim().Length -gt 0 } | Select-Object -Last 40) | ForEach-Object { Write-Host ("    " + $_) }
    }
}

# ---------------------------------------------------------------- the source's own tests (-RunTests, design 08, F-R6)

# what the tests print, without this computer: the repository, temp and user folders, any other drive, the user's and computer's name
function Remove-MachineNames([string]$text) {
    foreach ($pair in @(@($repo, "<repo>"), @([IO.Path]::GetTempPath().TrimEnd('\'), "<temp>"), @($env:USERPROFILE, "<user folder>"))) {
        if (-not $pair[0]) { continue }
        foreach ($form in @($pair[0], $pair[0].Replace('\', '/'), $pair[0].Replace('\', '\\'))) {
            $text = [Text.RegularExpressions.Regex]::Replace($text, [Text.RegularExpressions.Regex]::Escape($form), $pair[1], 'IgnoreCase')
        }
    }
    $text = [Text.RegularExpressions.Regex]::Replace($text, '(?<![A-Za-z0-9])[A-Za-z]:(?=[\\/])', '<drive>')
    $text = [Text.RegularExpressions.Regex]::Replace($text, '([\\/])Users(?=[\\/])', '$1<users>', 'IgnoreCase')
    foreach ($name in @($env:USERNAME, $env:COMPUTERNAME)) {
        if ($name) { $text = [Text.RegularExpressions.Regex]::Replace($text, '(?<![A-Za-z0-9])' + [Text.RegularExpressions.Regex]::Escape($name) + '(?![A-Za-z0-9])', '<name>', 'IgnoreCase') }
    }
    return $text
}

# one test program on the source in the repository: "<passed>/<total> passed", or why there is no count
function Invoke-SourceTests([string]$project, [string]$name, [string]$logDir) {
    Say "tests" ($name + ": dotnet run --project " + $project)
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = "dotnet"
    $info.Arguments = "run --project " + $project
    $info.WorkingDirectory = $repo
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    # dotnet sets its console to UTF-8, and the test program it starts writes in that console
    $encoding = New-Object Text.UTF8Encoding($false)
    $info.StandardOutputEncoding = $encoding
    $info.StandardErrorEncoding = $encoding
    $info.CreateNoWindow = $true
    # all of the tests, whatever part or name this window was last set to; and no package from the internet, as for the publish
    foreach ($key in @($info.EnvironmentVariables.Keys)) { if ($key -like "CC_*") { $info.EnvironmentVariables.Remove($key) } }
    if (-not $AllowRuntimeDownload) {
        $info.EnvironmentVariables["RestoreSources"] = ((& dotnet nuget locals global-packages -l) -replace '^global-packages:\s*', '').Trim().TrimEnd('\')
    }
    $p = [Diagnostics.Process]::Start($info)
    $stdout = $p.StandardOutput.ReadToEndAsync()
    $stderr = $p.StandardError.ReadToEndAsync()
    # two hours; the process tree is stopped after it (dotnet run starts the test program as a child), and what it wrote is kept
    $late = -not $p.WaitForExit(7200000)
    if ($late) { & taskkill /PID $p.Id /T /F | Out-Null }
    $p.WaitForExit()
    $text = Remove-MachineNames ($stdout.Result + $stderr.Result)
    [IO.File]::WriteAllText((Join-Path $logDir ("release-check." + $name + ".log")), "exit " + $p.ExitCode + "`r`n" + $text, (New-Object Text.UTF8Encoding($false)))
    # the self-test ends with "passed=N failed=M", the interface tests with "ALL PASS" or "N FAILURE(S)"; without that line the run broke off
    $passed = [Text.RegularExpressions.Regex]::Matches($text, '(?m)^\s*PASS\s').Count
    $failed = [Text.RegularExpressions.Regex]::Matches($text, '(?m)^\s*FAIL\s').Count
    $ended = $text -match '(?m)^(ALL PASS|\d+ FAILURE\(S\))\s*$'
    if ($text -match '(?m)^passed=(\d+) failed=(\d+)\s*$') { $passed = [int]$Matches[1]; $failed = [int]$Matches[2]; $ended = $true }
    $line = $passed.ToString() + "/" + ($passed + $failed) + " passed" + $(if ($ended) { "" } else { ", then stopped (" + $(if ($late) { "two hours" } else { "exit " + $p.ExitCode }) + ")" })
    Say "tests" ($name + ": " + $line)
    return $line
}

function Test-Zip([string]$zip) {
    $logDir = Split-Path -Parent $zip
    Get-ChildItem -LiteralPath $logDir -Filter "release-check.*.log" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    $root = Join-Path ([IO.Path]::GetTempPath()) ("cc-release-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
    $app = Join-Path $root "app"; $homeDir = Join-Path $root "home"; $work = Join-Path $root "work"
    New-Item -ItemType Directory -Force $app, $homeDir, $work | Out-Null
    $results = [ordered]@{}
    try {
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $app)
        # design 24, R1b: exactly one program in the package, and it is $ExeName
        $exes = @(Get-ChildItem -LiteralPath $app -Recurse -Filter "*.exe")
        $results["exe-check"] = if ($exes.Count -eq 1 -and $exes[0].Name -eq $ExeName) { "PASS (" + $ExeName + " is the only .exe)" } else { "FAIL (" + $exes.Count + " .exe files: " + (($exes | ForEach-Object { $_.Name }) -join ", ") + ")" }
        $exe = $exes | Where-Object { $_.Name -eq $ExeName } | Select-Object -First 1
        if (-not $exe) { $results["start"] = "FAIL (no " + $ExeName + " in the zip)"; return $results }
        $fd = $exe.Directory.Name -like "*-fd" -or -not (Test-Path (Join-Path $exe.DirectoryName "coreclr.dll"))
        $results["runtime"] = if ($fd) { "framework-dependent (checked with DOTNET_ROLL_FORWARD=LatestMajor)" } else { "included (DOTNET_ROLL_FORWARD cleared)" }
        if (-not $fd) {
            $runtimeCheck = Test-RuntimeVersions $exe.DirectoryName $ExeName ([IO.Path]::GetFileNameWithoutExtension($BuiltExe)) $RuntimeVersion
            $results["runtime-version"] = if ($runtimeCheck.Ok) { "PASS (" + $RuntimeVersion + " in all " + $runtimeCheck.Count + " places)" } else { "FAIL (not " + $RuntimeVersion + ": " + ($runtimeCheck.Bad -join "; ") + ")" }
        }
        $privacyFound = @(Test-Privacy $exe.DirectoryName)
        $results["privacy"] = if ($privacyFound.Count -eq 0) { "PASS (" + (Get-PrivacyLine) + ")" } else { "FAIL (" + ($privacyFound -join "; ") + ")" }
        $results["guide"] = if (Test-Path (Join-Path $exe.DirectoryName "guide")) { "present" } else { "missing" }
        # design 29, step 6 and design 60: the four whisper libraries and runtimes\vulkan\win-x64 must be there; no speech model in the
        # package is the 12-17 decision (Settings downloads it), and a model given with -SpeechModelFile is named
        $speechFile = Join-Path $exe.DirectoryName "models\speech\ggml-small-q5_1.bin"
        $whisperCount = @(Get-ChildItem -LiteralPath $exe.DirectoryName -Recurse -File -Filter "*whisper.dll" -ErrorAction SilentlyContinue).Count
        $vulkanThere = Test-Path -LiteralPath (Join-Path $exe.DirectoryName "runtimes\vulkan\win-x64")
        $results["speech"] = if ($whisperCount -lt 4 -or -not $vulkanThere) { "FAIL (" + $whisperCount + " whisper libraries, runtimes\vulkan\win-x64 " + $(if ($vulkanThere) { "there" } else { "missing" }) + ")" }
            elseif (Test-Path -LiteralPath $speechFile) { "PASS (models\speech\ggml-small-q5_1.bin, " + $whisperCount + " whisper libraries)" }
            else { "PASS (no speech model in the package, as decided 12-17; " + $whisperCount + " whisper libraries)" }
        # design 39, Z7 R4: the notices file is in the package; its last line is "(<n> entries)"
        $noticesFile = Join-Path $exe.DirectoryName "THIRD-PARTY-NOTICES.txt"
        # @( ) around the whole if: assigning an if's output unrolls a one-item array into a string
        $noticesLast = @(if (Test-Path -LiteralPath $noticesFile) { [IO.File]::ReadAllLines($noticesFile) | Where-Object { $_ -match '^\((\d+) entries\)$' } })
        $results["notices"] = if ($noticesLast.Count -eq 1 -and $noticesLast[0] -match '(\d+)') { $Matches[1] } else { "FAIL (no THIRD-PARTY-NOTICES.txt with an entry count in the package)" }

        $check = Invoke-Exe $exe.FullName @("--check") $work $homeDir $fd
        Save-Output $logDir "check" $check
        $results["check"] = if ($check.Code -eq 0) { "PASS (exit 0: " + $check.Last + ")" } else { "FAIL (exit " + $check.Code + ": " + $check.Last + ")" }
        Say "verify" ("--check exit " + $check.Code)

        $status = Invoke-Exe $exe.FullName @("--model-status") $work $homeDir $fd
        Save-Output $logDir "model-status" $status
        $results["model-status"] = if ($status.Code -eq 0 -or $status.Code -eq 2) { "PASS (exit " + $status.Code + ")" } else { "FAIL (exit " + $status.Code + ": " + $status.Last + ")" }
        Say "verify" ("--model-status exit " + $status.Code)

        $measureOut = Join-Path $work "measure"
        $machine = Invoke-Exe $exe.FullName @("--measure", "--only", "machine", "--out", $measureOut, "--label", "release") $work $homeDir $fd
        Save-Output $logDir "measure-machine" $machine
        $ok = $machine.Code -eq 0 -and @(Get-ChildItem -LiteralPath $measureOut -Recurse -Filter "machine.csv" -ErrorAction SilentlyContinue).Count -eq 1
        $results["measure-machine"] = if ($ok) { "PASS (exit 0, machine.csv written)" } else { "FAIL (exit " + $machine.Code + ": " + $machine.Last + ")" }
        Say "verify" ("--measure --only machine exit " + $machine.Code)

        # design 24, R1b and 3.4: the environment check runs to the end (14 rows since design 29 added speech), exit 0 or 2 (a required row failed,
        # e.g. -NoModel), and its result names no user folder, user or computer
        $envOut = Join-Path $work "env-check.txt"
        $envRun = Invoke-Exe $exe.FullName @("--env-check", "--lang", "en", "--out", $envOut) $work $homeDir $fd
        Save-Output $logDir "env-check" $envRun
        $envText = if (Test-Path -LiteralPath $envOut) { [IO.File]::ReadAllText($envOut) } else { "" }
        $rows = @($envText -split "`r?`n" | Where-Object { $_ -match '^\[(Passed|Failed|Optional)\] ' }).Count
        $leak = $envText.Contains(":\Users\") -or ($env:USERNAME -and $envText.Contains($env:USERNAME)) -or ($env:COMPUTERNAME -and $envText.Contains($env:COMPUTERNAME))
        $results["env-check"] = if (($envRun.Code -eq 0 -or $envRun.Code -eq 2) -and $rows -eq 14 -and -not $leak) { "PASS (exit " + $envRun.Code + ", 14 rows, no user or computer name)" } else { "FAIL (exit " + $envRun.Code + ", " + $rows + " rows" + $(if ($leak) { ", names a user folder, user or computer" } else { "" }) + ")" }
        Say "verify" ("--env-check exit " + $envRun.Code)

        $results["user-folder-untouched"] = "COGNICUSTOS_HOME pointed at a new empty folder"
    }
    finally {
        Start-Sleep -Milliseconds 500
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    }
    return $results
}

# design 49, 5-2: the assembly metadata Directory.Build.props writes for -WithoutMalay: the key and "true", each after its length
function Test-OffersMalay([string]$uiDll) {
    $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($uiDll))
    return $text.IndexOf("WithoutMalay" + [char]4 + "true", [StringComparison]::Ordinal) -lt 0
}

function Write-Report([string]$path, $release, [string]$zip, [int]$files, $results, [string]$command) {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $zip).Length
    $lines = @(
        "CogniCustos release check",
        ("version: " + $release.Number + " (" + $release.Label + ")"),
        ("commit: " + $release.Commit),
        ("checked: " + (Get-Date -Format "yyyy-MM-dd HH:mm zzz")),
        ("zip: " + (Split-Path -Leaf $zip)),
        ("zip bytes: " + $size),
        ("zip sha256: " + $hash),
        ("files: " + $files),
        ("exe: " + $ExeName)
    )
    if ($null -ne $offersMalay) { $lines += ("malay interface: " + $(if (-not $offersMalay) { "not in this package (-WithoutMalay)" } elseif ($malayUnread.Count -gt 0) { "in this package, " + $malayUnread.Count + " texts not proofread (-MalayDraft)" } else { "in this package, proofread" })) }
    foreach ($k in $results.Keys) { $lines += ($k + ": " + $results[$k]) }
    $lines += ("command: " + $command)
    [IO.File]::WriteAllText($path, ($lines -join "`r`n") + "`r`n", (New-Object Text.UTF8Encoding($false)))
}

# design 60, section 7: "Qwen2.5 1.5B" from qwen2.5-1.5b-instruct-q4_k_m.gguf; another model file is named by its file name
function Get-ModelLabel([string]$fileName) {
    if ($fileName -match '^(?i)qwen(\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)b') { return "Qwen" + $Matches[1] + " " + $Matches[2] + "B" }
    return [IO.Path]::GetFileNameWithoutExtension($fileName)
}

function Test-AllPassed($results) {
    foreach ($k in @("exe-check", "privacy", "check", "model-status", "measure-machine", "env-check")) {
        if (-not $results.Contains($k) -or -not ([string]$results[$k]).StartsWith("PASS")) { return $false }
    }
    if (-not $results.Contains("notices") -or -not ([string]$results["notices"] -match '^\d+$')) { return $false }
    if ($results.Contains("runtime-version") -and -not ([string]$results["runtime-version"]).StartsWith("PASS")) { return $false }
    return $true
}

# ---------------------------------------------------------------- main

$out = if ([IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $repo $OutDir }
New-Item -ItemType Directory -Force $out | Out-Null
$commandLine = "scripts\publish-release.ps1" + ($(if ($Version) { " -Version " + $Version } else { "" })) + ($(if ($Flat) { " -Flat" } else { "" })) +
    ($(if ($FrameworkDependent) { " -FrameworkDependent" } else { "" })) + ($(if ($AllowRuntimeDownload) { " -AllowRuntimeDownload" } else { "" })) +
    ($(if ($ExtraSource.Count -gt 0) { " -ExtraSource <local feed>" } else { "" })) + ($(if (-not $FrameworkDependent) { " -RuntimeVersion " + $RuntimeVersion } else { "" })) + ($(if ($PrivacyWords) { " -PrivacyWords <push word list>" } else { "" })) +
    ($(if ($WithoutMalay) { " -WithoutMalay" } else { "" })) + ($(if ($MalayDraft) { " -MalayDraft" } else { "" })) +
    ($(if ($RunTests) { " -RunTests" } else { "" }))

if ($PrivacyCheckOnly) {
    $found = @(Test-Privacy ((Resolve-Path -LiteralPath $PrivacyCheckOnly).Path))
    if ($found.Count -gt 0) { Fail ("personal data in the folder: " + ($found -join ", ")) }
    Write-Host "OK no personal data found"
    exit 0
}

if ($VerifyOnly) {
    if ($RunTests) { Fail "-RunTests tests the source being packed; -VerifyOnly packs nothing" }
    if (-not (Test-Path -LiteralPath $VerifyOnly)) { Fail "the zip given to -VerifyOnly does not exist" }
    $zipPath = (Resolve-Path -LiteralPath $VerifyOnly).Path
    $results = Test-Zip $zipPath
    $entries = [IO.Compression.ZipFile]::OpenRead($zipPath); $count = $entries.Entries.Count; $entries.Dispose()
    $release = [pscustomobject]@{ Number = "(from the zip)"; Label = [IO.Path]::GetFileNameWithoutExtension($zipPath); Commit = "(not built here)" }
    Write-Report (Join-Path (Split-Path -Parent $zipPath) "release-check.txt") $release $zipPath $count $results "scripts\publish-release.ps1 -VerifyOnly <zip>"
    if (Test-AllPassed $results) { Write-Host ("OK " + (Split-Path -Leaf $zipPath)) } else { Fail "a check in the new folder did not pass; see release-check.txt" }
    exit 0
}

# design 49, 5-2: docs\malay-read.tsv has one line per interface text a person has read: the key, a tab, and the first 12
# characters of the SHA-256 of the Malay text as it was read (UTF-8, as written in the file, lines ending in LF). A text changed afterwards has another
# number, so it counts as not read. The sentences the program puts together are not in this file; they are read in the same table.
function Get-MalayUnread {
    $lang = Join-Path $repo "src\CogniCustos.Ui\Resources\Lang.ms.axaml"
    if (-not (Test-Path -LiteralPath $lang)) { return @() }
    $read = @{}
    $list = Join-Path $repo "docs\malay-read.tsv"
    if (Test-Path -LiteralPath $list) {
        foreach ($line in [IO.File]::ReadAllLines($list)) { $two = $line.Split("`t"); if ($two.Count -ge 2) { $read[$two[0]] = $two[1].Trim() } }
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    $left = New-Object Collections.Generic.List[string]
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText($lang).Replace("`r`n", "`n"), '<x:String x:Key="([^"]+)"[^>]*>([^<]*)</x:String>')) {
        $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($m.Groups[2].Value))).Replace("-", "").Substring(0, 12).ToLowerInvariant()
        if ($read[$m.Groups[1].Value] -ne $hash) { $left.Add($m.Groups[1].Value) }
    }
    return $left.ToArray()
}
if ($WithoutMalay -and $MalayDraft) { Fail "-WithoutMalay leaves the Malay interface out and -MalayDraft packs it unread: give only one of them" }
$malayUnread = @(Get-MalayUnread)
if ($WithoutMalay) {
    Say "malay" ("the interface is offered in Chinese and English only (-WithoutMalay); " + $malayUnread.Count + " Malay texts wait for a proofreader")
}
elseif ($malayUnread.Count -gt 0) {
    $first = ($malayUnread | Select-Object -First 5) -join ", "
    if (-not $MalayDraft) { Fail ("" + $malayUnread.Count + " Malay texts are not proofread (docs\malay-read.tsv), the first: " + $first + ". -WithoutMalay packs without the Malay interface; -MalayDraft packs them anyway; the interface says that no person has proofread them") }
    Say "malay" ("" + $malayUnread.Count + " texts are not proofread; packed on purpose (-MalayDraft)")
}
if ($MalayCheckOnly) { Write-Host "OK every Malay text of the interface is proofread, packed on purpose, or left out of the package"; exit 0 }

# design 39, Z8 R1-R4: every input checked before dotnet publish, so a missing file stops the run in seconds
$redistFiles = @("msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll")
if (-not $RedistDir -or @($redistFiles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $RedistDir $_)) }).Count -gt 0) {
    Fail "give -RedistDir, the folder that holds msvcp140.dll, msvcp140_1.dll, vcruntime140.dll, vcruntime140_1.dll and vcomp140.dll (see docs\RELEASE.md)"
}
if (-not $ModelFile -and -not $NoModel) { Fail "give -ModelFile, or -NoModel for a package without the built-in model" }
if ($ModelFile -and -not (Test-Path -LiteralPath $ModelFile)) { Fail ("the model file does not exist: " + $ModelFile) }
# "powershell -File" hands a list over as one string with commas
$ReaderFiles = @($ReaderFiles | ForEach-Object { $_ -split "," } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($reader in $ReaderFiles) {
    if (-not (Test-Path -LiteralPath $reader)) { Fail ("the reading file does not exist: " + $reader) }
    if ([IO.Path]::GetExtension($reader) -notin @(".reader", ".talk")) { Fail ("a small file must be named <model>.reader or <model>.talk: " + $reader) }
}
# 22a G7: both OCR models or a stop that names the missing one
$OcrFiles = @("ch_PP-OCRv3_det_infer.onnx", "ch_PP-OCRv3_rec_infer.onnx")
if (-not $OcrDir -and -not $NoOcr) { Fail "give -OcrDir (the folder with the two PP-OCRv3 .onnx files), or -NoOcr for a package without offline OCR" }
if ($OcrDir) {
    $missingOcr = @($OcrFiles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $OcrDir $_)) })
    if ($missingOcr.Count -gt 0) { Fail ("the OCR folder " + $OcrDir + " lacks: " + ($missingOcr -join ", ")) }
}
# design 29, step 6: the speech model must be the very file the program expects (SpeechModelCatalog.Small)
$speechName = "ggml-small-q5_1.bin"
$speechBytes = 190085487
$speechSha = "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb"
# design 60 (12-17): no -SpeechModelFile means no speech model in the package, not a failure (-NoSpeechModel says the same)
if ($SpeechModelFile -and $NoSpeechModel) { Fail "give -SpeechModelFile or -NoSpeechModel, not both" }
if ($SpeechModelFile) {
    if (-not (Test-Path -LiteralPath $SpeechModelFile)) { Fail ("the speech model file does not exist: " + $SpeechModelFile) }
    if ((Split-Path -Leaf $SpeechModelFile) -ne $speechName) { Fail ("the speech model must be named " + $speechName + ": " + $SpeechModelFile) }
    if ((Get-Item -LiteralPath $SpeechModelFile).Length -ne $speechBytes) { Fail ("the speech model is not " + $speechBytes + " bytes: " + $SpeechModelFile) }
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $SpeechModelFile).Hash.ToLowerInvariant() -ne $speechSha) { Fail ("the speech model's SHA-256 is not " + $speechSha) }
}
if (-not $ReadmeFile) { $ReadmeFile = Join-Path $repo "docs\release\README-run.md" }
if (-not (Test-Path -LiteralPath $ReadmeFile)) { Fail ("the readme does not exist: " + $ReadmeFile) }

$release = Get-Release
Say "publish" ($release.Name + " (version " + $release.Number + ")")

$stage = Join-Path $out ("stage-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$appDir = Join-Path $stage $release.Name
try {
    $publishArgs = @("publish", (Join-Path $repo "samples\CogniCustos.Sample\CogniCustos.Sample.csproj"), "-c", "Release", "-r", "win-x64",
        "--self-contained", $(if ($FrameworkDependent) { "false" } else { "true" }), "-p:PublishSingleFile=false",
        ("-p:Version=" + $release.Number), "-o", $appDir, "-nologo", "-v", "q",
        # design 24, R1d: no .pdb files and no pdb path (which holds the packing computer's user folder) in the binaries
        "-p:DebugType=none", "-p:DebugSymbols=false")
    # design 45, 1-7 B: the day of packing, which Settings > App details shows (Directory.Build.props makes it assembly metadata)
    $publishArgs += ("-p:CogniCustosPackDate=" + (Get-Date -Format "yyyy-MM-dd"))
    if ($WithoutMalay) { $publishArgs += "-p:CogniCustosWithoutMalay=true" }
    if (-not $FrameworkDependent) { $publishArgs += ("-p:RuntimeFrameworkVersion=" + $RuntimeVersion) }
    if (-not $AllowRuntimeDownload) {
        $cache = ((& dotnet nuget locals global-packages -l) -replace '^global-packages:\s*', '').Trim().TrimEnd('\')   # a trailing backslash would escape the quote PowerShell 5.1 adds
        $publishArgs += @("--source", $cache)
        foreach ($s in $ExtraSource) { $publishArgs += @("--source", $s.TrimEnd('\')) }
    }
    $saved = $ErrorActionPreference; $ErrorActionPreference = "Continue"
    $publishOut = & dotnet @publishArgs 2>&1
    $publishCode = $LASTEXITCODE
    $ErrorActionPreference = $saved
    if ($publishCode -ne 0) {
        $publishOut | ForEach-Object { Write-Host $_ }
        if (-not $AllowRuntimeDownload -and -not $FrameworkDependent) {
            Write-Host "self-contained publish needs the .NET 10 runtime packs from nuget.org; ask first, then run again with -AllowRuntimeDownload"
        }
        Fail "dotnet publish failed"
    }

    # read back from the published file, so a build that was not made again cannot say otherwise than the switch
    $offersMalay = Test-OffersMalay (Join-Path $appDir "CogniCustos.Ui.dll")
    if ($WithoutMalay -eq $offersMalay) { Fail ("the published program " + $(if ($offersMalay) { "still offers" } else { "does not offer" }) + " the Malay interface; delete samples\CogniCustos.Sample\obj and src\CogniCustos.Ui\obj and run again") }
    Say "malay" $(if ($offersMalay) { "the program offers the Malay interface" } else { "the program does not offer the Malay interface" })

    # design 24, R1: one program in the package. CogniCustos.Sample.exe becomes $ExeName (the launcher finds
    # CogniCustos.Sample.dll by the name built into it, so its two json files keep their names); the UI sample's
    # own exe and its two json files, the runtime's createdump.exe and every .pdb go.
    $built = Join-Path $appDir $BuiltExe
    if (-not (Test-Path -LiteralPath $built)) { Fail ("dotnet publish did not write " + $BuiltExe) }
    Move-Item -LiteralPath $built -Destination (Join-Path $appDir $ExeName) -Force
    foreach ($name in @("CogniCustos.Ui.exe", "CogniCustos.Ui.runtimeconfig.json", "CogniCustos.Ui.deps.json", "createdump.exe")) {
        $p = Join-Path $appDir $name
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force }
    }
    Get-ChildItem -LiteralPath $appDir -Recurse -File -Filter "*.pdb" | Remove-Item -Force
    # as in Tianhao's packing steps (docs\README-CORE.md, 94a716e): WebView2's XML documentation is not needed to run
    Get-ChildItem -LiteralPath $appDir -Recurse -File -Filter "Microsoft.Web.WebView2*.xml" | Remove-Item -Force
    Say "exe" ($BuiltExe + " renamed to " + $ExeName + "; the other .exe files, every .pdb and the WebView2 XML docs removed")
    if (-not $FrameworkDependent) {
        $runtimeCheck = Test-RuntimeVersions $appDir $ExeName ([IO.Path]::GetFileNameWithoutExtension($BuiltExe)) $RuntimeVersion
        if (-not $runtimeCheck.Ok) { Fail ("the published runtime is not " + $RuntimeVersion + ": " + ($runtimeCheck.Bad -join "; ")) }
        Say "runtime" (".NET " + $RuntimeVersion + " in all " + $runtimeCheck.Count + " places (NETCore.App, WindowsDesktop.App, apphost)")
    }

    # design 24, R1e: the README the assistant reads names the program as it is in the package (the staged copy only)
    $readme = Join-Path $appDir "README.md"
    if (Test-Path -LiteralPath $readme) {
        $text = [IO.File]::ReadAllText($readme, [Text.Encoding]::UTF8)
        [IO.File]::WriteAllText($readme, $text.Replace($BuiltExe, $ExeName), (New-Object Text.UTF8Encoding($false)))
    }

    Write-Extras $appDir $release.Label

    # #23: the VC++ runtime files beside the program (Microsoft's own redistributable files, 14.52; source in design 00 section 6);
    # merge point 1 (12-10): msvcp140_1.dll added, ONNX Runtime (offline picture reading) imports it
    foreach ($dll in @("msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll")) {
        $src = Join-Path $RedistDir $dll
        if (-not (Test-Path -LiteralPath $src)) { Fail ("the VC++ runtime file " + $dll + " is not in " + $RedistDir + " (see docs\RELEASE.md)") }
        Copy-Item -LiteralPath $src -Destination (Join-Path $appDir $dll) -Force
    }

    # #24: native libraries for other systems are not needed in a Windows x64 package
    $runtimes = Join-Path $appDir "runtimes"
    if (Test-Path -LiteralPath $runtimes) {
        # design 29, step 8: runtimes\vulkan holds the speech model's GPU libraries; only its win-x64 folder stays
        Get-ChildItem -LiteralPath $runtimes -Directory | Where-Object { $_.Name -ne "win-x64" -and $_.Name -ne "win" -and $_.Name -ne "vulkan" } |
            ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force }
        $vulkanDir = Join-Path $runtimes "vulkan"
        if (Test-Path -LiteralPath $vulkanDir) {
            Get-ChildItem -LiteralPath $vulkanDir -Directory | Where-Object { $_.Name -ne "win-x64" } |
                ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force }
        }
    }

    # merge point 1 (12-10): import libraries (.lib, ONNX Runtime's are 22 MB) are for linking and never loaded
    Get-ChildItem -LiteralPath $appDir -File -Filter "*.lib" | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }

    $missingRedist = Test-Redist $appDir
    if ($missingRedist.Count -gt 0) { Fail ("VC++ runtime files imported but not in the package: " + (($missingRedist.Keys | ForEach-Object { $_ + " (by " + $missingRedist[$_] + ")" }) -join ", ")) }
    Say "redist" "every VC++ runtime file the native libraries import is beside the program"

    # #24: the built-in model inside the package (models\builtin is read from the program's folder)
    if ($ModelFile) {
        $builtin = Join-Path $appDir "models\builtin"
        New-Item -ItemType Directory -Force -Path $builtin | Out-Null
        Copy-Item -LiteralPath $ModelFile -Destination (Join-Path $builtin (Split-Path -Leaf $ModelFile)) -Force
        Say "model" ((Split-Path -Leaf $ModelFile) + ", " + [math]::Round((Get-Item -LiteralPath $ModelFile).Length / 1MB) + " MB")
        foreach ($reader in $ReaderFiles) {
            Copy-Item -LiteralPath $reader -Destination (Join-Path $builtin (Split-Path -Leaf $reader)) -Force
            Say "reader" ((Split-Path -Leaf $reader) + ", " + [math]::Round((Get-Item -LiteralPath $reader).Length / 1MB) + " MB")
        }
        foreach ($ending in @(".reader", ".talk")) {
            $own = [IO.Path]::GetFileNameWithoutExtension($ModelFile) + $ending
            if ((Split-Path -Leaf $ModelFile) -like "Qwen3.5-*" -and -not (Test-Path -LiteralPath (Join-Path $builtin $own))) { Fail ("the built-in model needs its small file: give " + $own + " with -ReaderFiles") }
        }
    }

    # design 29, step 6: the four whisper libraries must be in the package, or the local speech model cannot load
    $whisperDlls = @(Get-ChildItem -LiteralPath $appDir -Recurse -File -Filter "*whisper.dll")
    if ($whisperDlls.Count -lt 4) { Fail ("the package has " + $whisperDlls.Count + " whisper libraries, not the four of Whisper.net.Runtime: " + (($whisperDlls | ForEach-Object { $_.Name }) -join ", ")) }
    Say "whisper" (($whisperDlls | ForEach-Object { $_.Name } | Sort-Object) -join ", ")
    if ($SpeechModelFile) {
        $speech = Join-Path $appDir "models\speech"
        New-Item -ItemType Directory -Force -Path $speech | Out-Null
        Copy-Item -LiteralPath $SpeechModelFile -Destination (Join-Path $speech $speechName) -Force
        Say "speech" ("models\speech\" + $speechName + ", " + [math]::Round($speechBytes / 1MB) + " MB, SHA-256 checked")
    }

    # 22a G7: the offline OCR models beside the program (models\ocr is one of the places the program looks)
    if ($OcrDir) {
        $ocr = Join-Path $appDir "models\ocr"
        New-Item -ItemType Directory -Force -Path $ocr | Out-Null
        foreach ($f in $OcrFiles) { Copy-Item -LiteralPath (Join-Path $OcrDir $f) -Destination (Join-Path $ocr $f) -Force }
        Say "ocr" ("models\ocr: " + ($OcrFiles -join ", "))
    }

    # design 39, Z7 R2-R3: THIRD-PARTY-NOTICES.txt and licenses\ from the .nuspec files, the runtime packs and
    # docs\release\third-party-extra.json; anything without a licence source stops the run and is named
    $noticeOut = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "third-party-notices.ps1") `
        -AppDir $appDir -AssetsFile (Join-Path $repo "samples\CogniCustos.Sample\obj\project.assets.json") `
        -ExtraFile (Join-Path $repo "docs\release\third-party-extra.json")
    $noticeCode = $LASTEXITCODE
    if ($noticeCode -ne 0) { $noticeOut | ForEach-Object { Write-Host $_ }; Fail "third-party notices: a file or package has no licence source (see the line above)" }
    Say "notices" (($noticeOut | Select-Object -Last 1) + ", THIRD-PARTY-NOTICES.txt and licenses\ written")

    # #24: the classmates' guide instead of the short README. Design 24, 4.3 item 7: {unpacked} and {free} are
    # measured here (free = unpacked + the built-in model, for the one copy a Chinese path needs; up to 0.5 GB)
    $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $ReadmeFile).Path, [Text.Encoding]::UTF8)
    $unpackedBytes = (Get-ChildItem -LiteralPath $appDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
    $modelBytes = if ($ModelFile) { (Get-Item -LiteralPath $ModelFile).Length } else { 0 }
    $unpackedText = ([math]::Ceiling($unpackedBytes / 1GB * 10) / 10).ToString("0.0", [Globalization.CultureInfo]::InvariantCulture) + " GB"
    $freeText = ([math]::Ceiling(($unpackedBytes + $modelBytes) / 1GB * 2) / 2).ToString("0.0", [Globalization.CultureInfo]::InvariantCulture) + " GB"
    $text = $text.Replace("{unpacked}", $unpackedText).Replace("{free}", $freeText)
    # design 60, section 7: {bundled.zh} and {bundled.en} say which models this package really carries. The sentences are in
    # docs\release\bundled-lines.json (UTF-8), so this script stays plain ASCII for Windows PowerShell 5.1
    $bundledLines = [IO.File]::ReadAllText((Join-Path $repo "docs\release\bundled-lines.json"), [Text.Encoding]::UTF8) | ConvertFrom-Json
    $bundledKind = if ($ModelFile -and $OcrDir) { "both" } elseif ($ModelFile) { "model" } elseif ($OcrDir) { "ocr" } else { "none" }
    $modelLabel = if ($ModelFile) { Get-ModelLabel (Split-Path -Leaf $ModelFile) } else { "" }
    $text = $text.Replace("{bundled.zh}", $bundledLines.$bundledKind.zh.Replace("{model}", $modelLabel)).Replace("{bundled.en}", $bundledLines.$bundledKind.en.Replace("{model}", $modelLabel))
    if ($text -match '\{(bundled|unpacked|free)') { Fail ("README-run still has a placeholder after filling it: " + $Matches[0]) }
    [IO.File]::WriteAllText((Join-Path $appDir "README-run.txt"), $text, (New-Object Text.UTF8Encoding($true)))
    Say "readme" ("README-run.txt: unpacked " + $unpackedText + ", free " + $freeText + ", models in the package: " + $bundledKind)
    $files = @(Get-ChildItem -LiteralPath $appDir -Recurse -File).Count
    Say "stage" ($files.ToString() + " files")

    $bad = @(Test-Privacy $appDir)
    if ($bad.Count -gt 0) { Fail ("personal data in the package: " + ($bad -join ", ")) }
    Say "privacy" (Get-PrivacyLine)

    $zip = Join-Path $out ($release.Name + ".zip")
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    New-Zip $appDir $zip (-not $Flat)
    Say "zip" ((Split-Path -Leaf $zip) + ", " + [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1) + " MB")
}
finally {
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}

$results = Test-Zip $zip
if ($RunTests) {
    $results["selftest"] = Invoke-SourceTests "src/CogniCustos.Selftest" "selftest" $out
    $results["ui-tests"] = Invoke-SourceTests "tools/CogniCustos.Ui.Tests" "ui-tests" $out
}
Write-Report (Join-Path $out "release-check.txt") $release $zip $files $results $commandLine
if (Test-AllPassed $results) { Write-Host ("OK " + (Split-Path -Leaf $zip)) } else { Fail "a check in the new folder did not pass; see release-check.txt" }
