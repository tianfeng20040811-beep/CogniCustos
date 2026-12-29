<#
  Design 39, Z7 R2-R3: writes THIRD-PARTY-NOTICES.txt (English, UTF-8) and licenses\ into a staged package folder.

  - every NuGet package of the win-x64 target in project.assets.json: its .nuspec licence expression, its licence
    file (copied to licenses\<package>.txt), or its licence URL;
  - the .NET runtime packs that put files into the package: their own licence and notice files, copied as they are;
  - docs\release\third-party-extra.json for the rest (native libraries copied by build targets, VC++, the model).

  It fails, naming the thing, when a package has no licence in any of the three forms and no entry in the
  hand-written table; when a .dll/.exe/.gguf/.bin/.ttf/.otf in the package is not ours and matches no package
  file, runtime-pack file or table entry; when a package that carries native libraries has no table entry whose
  'inside' names it; or when a table entry has an empty 'licence' or 'source'.
  Prints "notices: <n>" on success. Run by scripts\publish-release.ps1 after the other systems' runtimes are gone.
#>
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [Parameter(Mandatory = $true)][string]$AssetsFile,
    [Parameter(Mandatory = $true)][string]$ExtraFile
)

$ErrorActionPreference = "Stop"
function Fail([string]$text) { Write-Host ("FAILED: " + $text); exit 1 }

if (-not (Test-Path -LiteralPath $AssetsFile)) { Fail ("no project.assets.json at " + $AssetsFile) }
if (-not (Test-Path -LiteralPath $ExtraFile)) { Fail ("no hand-written table at " + $ExtraFile) }
$assets = [IO.File]::ReadAllText($AssetsFile, [Text.Encoding]::UTF8) | ConvertFrom-Json
$extra = [IO.File]::ReadAllText($ExtraFile, [Text.Encoding]::UTF8) | ConvertFrom-Json

$cacheRoot = @($assets.packageFolders.PSObject.Properties | ForEach-Object { $_.Name })[0]
$target = $assets.targets.PSObject.Properties | Where-Object { $_.Name -like "*/win-x64" } | Select-Object -First 1
if (-not $target) { Fail "project.assets.json has no win-x64 target (publish with -r win-x64 first)" }

$licDir = Join-Path $AppDir "licenses"
New-Item -ItemType Directory -Force -Path $licDir | Out-Null
$known = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$lines = New-Object System.Collections.Generic.List[string]
$count = 0
$problems = New-Object System.Collections.Generic.List[string]

# --- the hand-written table first: its names are needed for the package checks
foreach ($item in $extra.items) {
    if ([string]::IsNullOrWhiteSpace($item.licence) -or [string]::IsNullOrWhiteSpace($item.source)) {
        $problems.Add("third-party-extra.json: '" + $item.name + "' has an empty licence or source")
    }
}
$insideNames = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($item in $extra.items) { foreach ($p in @($item.inside)) { if ($p) { [void]$insideNames.Add($p) } } }

# --- NuGet packages
$lines.Add("== NuGet packages ==")
$lines.Add("")
$packages = @($target.Value.PSObject.Properties | Where-Object { $_.Value.type -eq "package" })
foreach ($pkg in $packages) {
    $id, $version = $pkg.Name -split "/", 2
    $library = $assets.libraries.($pkg.Name)
    $folder = Join-Path $cacheRoot $library.path
    $nuspec = Get-ChildItem -LiteralPath $folder -Filter "*.nuspec" -ErrorAction SilentlyContinue | Select-Object -First 1
    $licence = $null
    if ($nuspec) {
        [xml]$xml = [IO.File]::ReadAllText($nuspec.FullName, [Text.Encoding]::UTF8)
        $meta = $xml.package.metadata
        $node = $meta.license
        if ($node -and $node.type -eq "expression") { $licence = $node.InnerText.Trim() }
        elseif ($node -and $node.type -eq "file") {
            $src = Join-Path $folder ($node.InnerText.Trim())
            if (Test-Path -LiteralPath $src) {
                Copy-Item -LiteralPath $src -Destination (Join-Path $licDir ($id + ".txt")) -Force
                $licence = "see licenses\" + $id + ".txt"
            }
        }
        elseif ($meta.licenseUrl) { $licence = $meta.licenseUrl.Trim() }
    }
    if (-not $licence -and -not $insideNames.Contains($id)) { $problems.Add("NuGet package " + $pkg.Name + " has no licence in its .nuspec and no entry in third-party-extra.json") }
    if (-not $licence) { $licence = "see the entry below that names this package" }
    # merge point 1 (12-10): a package that ships its own notices for code built into its libraries (ONNX Runtime's
    # ThirdPartyNotices.txt) has them copied as they are, beside its licence
    $notice = Get-ChildItem -LiteralPath $folder -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^(ThirdPartyNotices|THIRD-PARTY-NOTICES)(\.txt|\.md)?$' } | Select-Object -First 1
    if ($notice) {
        Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $licDir ($id + ".notices.txt")) -Force
        $licence = $licence + "; its own third-party notices: licenses\" + $id + ".notices.txt"
    }
    $lines.Add($id + " " + $version + " - " + $licence)
    $count++

    # every file the package puts into a win-x64 build, by name
    foreach ($group in @("runtime", "native", "resource", "runtimeTargets")) {
        $entries = $pkg.Value.$group
        if ($entries) { foreach ($e in $entries.PSObject.Properties) { [void]$known.Add((Split-Path -Leaf $e.Name)) } }
    }
    # a package that carries native libraries must be named by a table entry
    $carriesNative = @($library.files | Where-Object { $_ -match '^(runtimes|LLamaSharpRuntimes)/win(-x64)?/native/.+\.dll$' }).Count -gt 0
    if ($carriesNative -and -not $insideNames.Contains($id)) { $problems.Add("NuGet package " + $pkg.Name + " carries native libraries but no third-party-extra.json entry has it in 'inside'") }
}

# --- .NET runtime packs: their own licence and notice files, as they are
$lines.Add("")
$lines.Add("== .NET runtime ==")
$lines.Add("")
$framework = @($assets.project.frameworks.PSObject.Properties)[0].Value
foreach ($dep in @($framework.downloadDependencies | Where-Object { $_.name -in @("Microsoft.NETCore.App.Runtime.win-x64", "Microsoft.WindowsDesktop.App.Runtime.win-x64") })) {
    $version = ($dep.version -replace '[\[\]\s]', '' -split ',')[0]
    $folder = Join-Path $cacheRoot ($dep.name.ToLowerInvariant() + "\" + $version)
    if (-not (Test-Path -LiteralPath $folder)) { continue }
    $packFiles = @(Get-ChildItem -LiteralPath (Join-Path $folder "runtimes\win-x64") -Recurse -File -ErrorAction SilentlyContinue)
    $used = @($packFiles | Where-Object { Test-Path -LiteralPath (Join-Path $AppDir $_.Name) }).Count
    if ($used -eq 0) { continue }
    foreach ($f in $packFiles) { [void]$known.Add($f.Name) }
    $copied = @()
    foreach ($name in @("LICENSE.TXT", "LICENSE", "THIRD-PARTY-NOTICES.TXT")) {
        $src = Join-Path $folder $name
        if (Test-Path -LiteralPath $src) {
            $dest = $dep.name + "." + $name
            if (-not $dest.EndsWith(".TXT", [StringComparison]::OrdinalIgnoreCase)) { $dest += ".txt" }
            Copy-Item -LiteralPath $src -Destination (Join-Path $licDir $dest) -Force
            $copied += "licenses\" + $dest
        }
    }
    if ($copied.Count -eq 0) { $problems.Add("runtime pack " + $dep.name + " " + $version + " has no licence file") }
    $lines.Add($dep.name + " " + $version + " - see " + ($copied -join ", "))
    $count++
}

# --- the hand-written table
$lines.Add("")
$lines.Add("== Other components ==")
$lines.Add("")
$patterns = New-Object System.Collections.Generic.List[string]
foreach ($item in $extra.items) {
    $licence = $item.licence
    if ($item.licenceFile -and @($item.inside).Count -gt 0) {
        $lib = $assets.libraries.PSObject.Properties | Where-Object { ($_.Name -split "/")[0] -eq @($item.inside)[0] } | Select-Object -First 1
        $src = if ($lib) { Join-Path (Join-Path $cacheRoot $lib.Value.path) $item.licenceFile } else { $null }
        if ($src -and (Test-Path -LiteralPath $src)) {
            $dest = ($item.name -replace '[^A-Za-z0-9.+-]+', '-').Trim('-') + ".txt"
            Copy-Item -LiteralPath $src -Destination (Join-Path $licDir $dest) -Force
            $licence += "; licenses\" + $dest
        }
        else { $problems.Add("third-party-extra.json: the licence file of '" + $item.name + "' is not in its package") }
    }
    if ($item.licenceText) {
        $src = Join-Path (Split-Path -Parent $ExtraFile) $item.licenceText
        if (Test-Path -LiteralPath $src) {
            Copy-Item -LiteralPath $src -Destination $licDir -Force
            $licence += "; licenses\" + (Split-Path -Leaf $src)
        }
        else { $problems.Add("third-party-extra.json: no licence text at " + $item.licenceText + " for '" + $item.name + "'") }
    }
    $lines.Add($item.name + " (" + $item.version + ") - " + $licence + " - " + $item.source)
    if (@($item.files).Count -gt 0) { $lines.Add("  files: " + (@($item.files) -join ", ")) }
    if ($item.sha256) { $lines.Add("  SHA-256: " + $item.sha256) }
    foreach ($p in @($item.files)) { if ($p) { $patterns.Add($p) } }
    $count++
}

# --- every binary in the package must be accounted for
$root = (Resolve-Path -LiteralPath $AppDir).Path.TrimEnd('\')
foreach ($file in Get-ChildItem -LiteralPath $AppDir -Recurse -File) {
    if ($file.Extension -notin @(".dll", ".exe", ".gguf", ".bin", ".ttf", ".otf")) { continue }
    if ($file.Name -like "CogniCustos*") { continue }
    $relative = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
    if ($known.Contains($file.Name)) { continue }
    $hit = $false
    foreach ($p in $patterns) { if ($relative -like $p) { $hit = $true; break } }
    if (-not $hit) { $problems.Add("file in the package with no licence source: " + $relative) }
}

if ($problems.Count -gt 0) { Fail (($problems | Select-Object -Unique) -join "; ") }

$head = @(
    "CogniCustos - third-party notices",
    "",
    "This package includes the third-party components listed below. Each is used under its own licence;",
    "licence texts that ship with a component are in the licenses folder next to this file.",
    "The CogniCustos code itself is under the LICENSE file next to this file.",
    "")
$lines.Add("")
$lines.Add("(" + $count + " entries)")
$text = (($head + $lines) -join "`r`n") + "`r`n"
[IO.File]::WriteAllText((Join-Path $AppDir "THIRD-PARTY-NOTICES.txt"), $text, (New-Object Text.UTF8Encoding($false)))
Write-Host ("notices: " + $count)
exit 0
