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
    [string]$RedistDir = "D:\CogniCustos-redist\x64",
    # design 08, F-R4 / user test 12-06 (#24): the built-in model put into models\builtin, so the package answers with nothing else installed
    [string]$ModelFile,
    # #24: the guide for classmates (UTF-8 text), written as README-run.txt instead of the short one
    [string]$ReadmeFile
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Say([string]$step, [string]$text) { Write-Host ("[{0}] {1}" -f $step, $text) }
function Fail([string]$text) { Write-Host ("FAILED: " + $text); exit 1 }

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

function Get-Release {
    $commit = Run-Git @("rev-parse", "--short", "HEAD")
    $tag = Run-Git @("describe", "--tags", "--match", "ver*", "--abbrev=0")
    if ($Version) {
        if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail "-Version takes three numbers, for example 1.0.14" }
        $number = $Version
        $label = if ($tag -and $tag -match ('^ver' + [regex]::Escape($Version) + '(_|$)')) { $tag } else { "ver" + $Version }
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
    $measure = "@echo off`r`necho Measuring. This can take 10 to 60 minutes. Keep this window open.`r`nstart `"`" /wait `"%~dp0CogniCustos.Sample.exe`" --measure --out `"%~dp0measure-results`"`r`necho Finished. Please send back the folder measure-results.`r`npause`r`n"
    [IO.File]::WriteAllText((Join-Path $folder "measure.cmd"), $measure, (New-Object Text.ASCIIEncoding))

    # the Chinese lines are kept as base64 of their UTF-8 text, so this script file stays ASCII (PowerShell 5.1 reads it right)
    $startZh = if ($FrameworkDependent) { "5ZCv5Yqo77ya5Y+M5Ye7IENvZ25pQ3VzdG9zLlNhbXBsZS5leGXjgILpnIDopoHlhYjoo4UgLk5FVCA4IOahjOmdoui/kOihjOaXtuOAgg==" } else { "5ZCv5Yqo77ya5Y+M5Ye7IENvZ25pQ3VzdG9zLlNhbXBsZS5leGXjgILkuI3nlKjlronoo4XvvIzkuI3pnIDopoHlj6boo4UgLk5FVOOAgg==" }
    $startEn = if ($FrameworkDependent) { "Start: double-click CogniCustos.Sample.exe. It needs the .NET 8 Desktop Runtime." } else { "Start: double-click CogniCustos.Sample.exe. Nothing to install; .NET is included." }
    $lines = @(
        ("CogniCustos " + $label),
        "",
        (Utf8 $startZh),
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
    return $found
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

function Test-Zip([string]$zip) {
    $logDir = Split-Path -Parent $zip
    Get-ChildItem -LiteralPath $logDir -Filter "release-check.*.log" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    $root = Join-Path ([IO.Path]::GetTempPath()) ("cc-release-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
    $app = Join-Path $root "app"; $homeDir = Join-Path $root "home"; $work = Join-Path $root "work"
    New-Item -ItemType Directory -Force $app, $homeDir, $work | Out-Null
    $results = [ordered]@{}
    try {
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $app)
        $exe = Get-ChildItem -LiteralPath $app -Recurse -Filter "CogniCustos.Sample.exe" | Select-Object -First 1
        if (-not $exe) { $results["start"] = "FAIL (no CogniCustos.Sample.exe in the zip)"; return $results }
        $fd = $exe.Directory.Name -like "*-fd" -or -not (Test-Path (Join-Path $exe.DirectoryName "coreclr.dll"))
        $results["runtime"] = if ($fd) { "framework-dependent (checked with DOTNET_ROLL_FORWARD=LatestMajor)" } else { "included (DOTNET_ROLL_FORWARD cleared)" }
        $results["guide"] = if (Test-Path (Join-Path $exe.DirectoryName "guide")) { "present" } else { "missing" }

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

        $results["user-folder-untouched"] = "COGNICUSTOS_HOME pointed at a new empty folder"
    }
    finally {
        Start-Sleep -Milliseconds 500
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    }
    return $results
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
        ("files: " + $files)
    )
    foreach ($k in $results.Keys) { $lines += ($k + ": " + $results[$k]) }
    $lines += ("command: " + $command)
    [IO.File]::WriteAllText($path, ($lines -join "`r`n") + "`r`n", (New-Object Text.UTF8Encoding($false)))
}

function Test-AllPassed($results) {
    foreach ($k in @("check", "model-status", "measure-machine")) {
        if (-not $results.Contains($k) -or -not ([string]$results[$k]).StartsWith("PASS")) { return $false }
    }
    return $true
}

# ---------------------------------------------------------------- main

$out = if ([IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $repo $OutDir }
New-Item -ItemType Directory -Force $out | Out-Null
$commandLine = "scripts\publish-release.ps1" + ($(if ($Version) { " -Version " + $Version } else { "" })) + ($(if ($Flat) { " -Flat" } else { "" })) +
    ($(if ($FrameworkDependent) { " -FrameworkDependent" } else { "" })) + ($(if ($AllowRuntimeDownload) { " -AllowRuntimeDownload" } else { "" })) +
    ($(if ($ExtraSource.Count -gt 0) { " -ExtraSource <local feed>" } else { "" }))

if ($VerifyOnly) {
    if (-not (Test-Path -LiteralPath $VerifyOnly)) { Fail "the zip given to -VerifyOnly does not exist" }
    $zipPath = (Resolve-Path -LiteralPath $VerifyOnly).Path
    $results = Test-Zip $zipPath
    $entries = [IO.Compression.ZipFile]::OpenRead($zipPath); $count = $entries.Entries.Count; $entries.Dispose()
    $release = [pscustomobject]@{ Number = "(from the zip)"; Label = [IO.Path]::GetFileNameWithoutExtension($zipPath); Commit = "(not built here)" }
    Write-Report (Join-Path (Split-Path -Parent $zipPath) "release-check.txt") $release $zipPath $count $results "scripts\publish-release.ps1 -VerifyOnly <zip>"
    if (Test-AllPassed $results) { Write-Host ("OK " + (Split-Path -Leaf $zipPath)) } else { Fail "a check in the new folder did not pass; see release-check.txt" }
    exit 0
}

$release = Get-Release
Say "publish" ($release.Name + " (version " + $release.Number + ")")

$stage = Join-Path $out ("stage-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$appDir = Join-Path $stage $release.Name
try {
    $publishArgs = @("publish", (Join-Path $repo "samples\CogniCustos.Sample\CogniCustos.Sample.csproj"), "-c", "Release", "-r", "win-x64",
        "--self-contained", $(if ($FrameworkDependent) { "false" } else { "true" }), "-p:PublishSingleFile=false",
        ("-p:Version=" + $release.Number), "-o", $appDir, "-nologo", "-v", "q")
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
            Write-Host "self-contained publish needs the .NET 8 runtime packs from nuget.org; ask first, then run again with -AllowRuntimeDownload"
        }
        Fail "dotnet publish failed"
    }

    Write-Extras $appDir $release.Label

    # #23: the four VC++ runtime files beside the program (Microsoft's own redistributable files, 14.52; source in design 00 section 6)
    foreach ($dll in @("msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll")) {
        $src = Join-Path $RedistDir $dll
        if (-not (Test-Path -LiteralPath $src)) { Fail ("the VC++ runtime file " + $dll + " is not in " + $RedistDir + " (see design 00 section 6)") }
        Copy-Item -LiteralPath $src -Destination (Join-Path $appDir $dll) -Force
    }

    # #24: native libraries for other systems are not needed in a Windows x64 package
    $runtimes = Join-Path $appDir "runtimes"
    if (Test-Path -LiteralPath $runtimes) {
        Get-ChildItem -LiteralPath $runtimes -Directory | Where-Object { $_.Name -ne "win-x64" -and $_.Name -ne "win" } |
            ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force }
    }

    $missingRedist = Test-Redist $appDir
    if ($missingRedist.Count -gt 0) { Fail ("VC++ runtime files imported but not in the package: " + (($missingRedist.Keys | ForEach-Object { $_ + " (by " + $missingRedist[$_] + ")" }) -join ", ")) }
    Say "redist" "every VC++ runtime file the native libraries import is beside the program"

    # #24: the built-in model inside the package (models\builtin is read from the program's folder)
    if ($ModelFile) {
        if (-not (Test-Path -LiteralPath $ModelFile)) { Fail ("the model file does not exist: " + $ModelFile) }
        $builtin = Join-Path $appDir "models\builtin"
        New-Item -ItemType Directory -Force -Path $builtin | Out-Null
        Copy-Item -LiteralPath $ModelFile -Destination (Join-Path $builtin (Split-Path -Leaf $ModelFile)) -Force
        Say "model" ((Split-Path -Leaf $ModelFile) + ", " + [math]::Round((Get-Item -LiteralPath $ModelFile).Length / 1MB) + " MB")
    }

    # #24: the classmates' guide instead of the short README
    if ($ReadmeFile) {
        if (-not (Test-Path -LiteralPath $ReadmeFile)) { Fail ("the readme does not exist: " + $ReadmeFile) }
        $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $ReadmeFile).Path, [Text.Encoding]::UTF8)
        [IO.File]::WriteAllText((Join-Path $appDir "README-run.txt"), $text, (New-Object Text.UTF8Encoding($true)))
    }
    $files = @(Get-ChildItem -LiteralPath $appDir -Recurse -File).Count
    Say "stage" ($files.ToString() + " files")

    $bad = @(Test-Privacy $appDir)
    if ($bad.Count -gt 0) { Fail ("personal data in the package: " + ($bad -join ", ")) }
    Say "privacy" "no data, state, profile, settings.json, *.db, *.jsonl or portal-cookies.bin"

    $zip = Join-Path $out ($release.Name + ".zip")
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    New-Zip $appDir $zip (-not $Flat)
    Say "zip" ((Split-Path -Leaf $zip) + ", " + [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1) + " MB")
}
finally {
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}

$results = Test-Zip $zip
Write-Report (Join-Path $out "release-check.txt") $release $zip $files $results $commandLine
if (Test-AllPassed $results) { Write-Host ("OK " + (Split-Path -Leaf $zip)) } else { Fail "a check in the new folder did not pass; see release-check.txt" }
