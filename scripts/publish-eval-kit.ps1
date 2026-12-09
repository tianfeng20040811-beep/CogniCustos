<#
  Design 34, 5.4: the evaluation kit, CogniCustos-eval-kit-<commit>.zip, holding eval-kit\ with the eval\ folder
  and the four scripts from scripts\eval. Unzip it inside the package folder (eval-kit\ next to the program) and
  use it only with the package built from the same commit (COMMIT.txt says which).

    scripts\publish-eval-kit.ps1 -Out <folder> [-AllowMissingCommands]

  Stops when the work tree has changes (the zip is named after HEAD). Stops when this commit's program does not
  have the commands usability-prepare.cmd calls (--mail-folder, --mail-important come with design 28): an
  unknown command would open the program window instead. -AllowMissingCommands builds the kit anyway, for
  measure-pc.cmd alone.
  Exit codes: 0 done; 3 work tree has changes; 6 commands missing; 5 a file is missing.
#>
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [switch]$AllowMissingCommands
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

if (git -C $root status --porcelain) {
    Write-Host "publish-eval-kit: the work tree has changes; commit first (the zip is named after HEAD)"
    exit 3
}
$commit = (git -C $root rev-parse --short=7 HEAD).Trim()

$sources = (Get-ChildItem (Join-Path $root 'samples\CogniCustos.Sample') -Filter *.cs | Get-Content -Raw) -join "`n"
$missing = @('"--mail-folder"', '"--mail-important"') | Where-Object { -not $sources.Contains($_) }
if ($missing -and -not $AllowMissingCommands) {
    Write-Host ("publish-eval-kit: this commit's program has no " + ($missing -join ', ') + "; usability-prepare.cmd needs them (design 28). Use -AllowMissingCommands for a kit with measure-pc.cmd only.")
    exit 6
}

$need = @('eval\README.md', 'eval\screen-60.tsv', 'eval\usability\notice.png', 'eval\usability\notice.txt',
    'eval\usability\ABC123_L3.pdf', 'eval\usability\task-cards.md', 'eval\usability\record-sheet.md',
    'scripts\eval\measure-pc.cmd', 'scripts\eval\usability-prepare.cmd', 'scripts\eval\usability-start.cmd',
    'scripts\eval\usability-clean.cmd')
$absent = $need | Where-Object { -not (Test-Path (Join-Path $root $_)) }
if ($absent) {
    Write-Host ("publish-eval-kit: missing " + ($absent -join ', '))
    exit 5
}

$Out = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$stage = Join-Path ([IO.Path]::GetTempPath()) ("cc-eval-kit-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$kit = Join-Path $stage 'eval-kit'
try {
    New-Item -ItemType Directory -Force -Path $kit | Out-Null
    Copy-Item (Join-Path $root 'eval') (Join-Path $kit 'eval') -Recurse
    Copy-Item (Join-Path $root 'scripts\eval\*.cmd') $kit
    $note = @(
        "CogniCustos evaluation kit",
        "commit: $commit",
        "built: $(Get-Date -Format 'yyyy-MM-dd HH:mm')",
        "Use only with the CogniCustos package built from the same commit. Unzip so that eval-kit sits next to the program.",
        $(if ($missing) { "Not in this kit's program: " + ($missing -join ', ') + ". usability-prepare.cmd will not work; measure-pc.cmd does." } else { "All commands the scripts call are in this commit." })
    )
    [IO.File]::WriteAllLines((Join-Path $kit 'COMMIT.txt'), $note, (New-Object Text.UTF8Encoding $false))
    $zip = Join-Path $Out "CogniCustos-eval-kit-$commit.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    # entry names with forward slashes: ZipFile.CreateFromDirectory on Windows PowerShell 5.1 writes backslashes
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in (Get-ChildItem $kit -Recurse -File | Sort-Object FullName)) {
            $name = 'eval-kit/' + $file.FullName.Substring($kit.Length + 1).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {
        $archive.Dispose()
    }
    $count = (Get-ChildItem $kit -Recurse -File).Count
    Write-Host "eval kit: $zip ($count files, $((Get-Item $zip).Length) bytes)"
} finally {
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
}
exit 0
