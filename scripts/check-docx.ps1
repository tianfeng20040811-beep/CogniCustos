<#
  Design 33, 5.3 c: checks a .docx the reader exported (N3), without downloading or installing anything.

  - 结构: the package opens; exactly the five parts of R31 and the settings part in that order; every part is XML;
    word/document.xml has the WordprocessingML root; every Override and every relationship points to a part in the package.
  - Word: when App Paths\Winword.exe is registered, opens the file read-only through COM, reads the paragraph count and
    the compatibility mode (under 15 Word shows 「兼容性模式」), closes.
  - LibreOffice: when soffice.exe is found, converts it to PDF (headless) in a temporary folder and checks the PDF is over 1 KB.

  Prints one line: 结构 / Word / LibreOffice：通过、没过、没装 (each with a short reason). Exit code 0 only when the
  structure passed and nothing that is installed failed.
#>
param([Parameter(Mandatory = $true)][string]$File)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$path = (Resolve-Path -LiteralPath $File).Path
$parts = @("[Content_Types].xml", "_rels/.rels", "word/document.xml", "word/styles.xml", "word/_rels/document.xml.rels", "word/settings.xml")
$wordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"

function Test-Structure([string]$docx) {
    $zip = [IO.Compression.ZipFile]::OpenRead($docx)
    try {
        $names = @($zip.Entries | ForEach-Object { $_.FullName })
        if (($names -join "|") -ne ($parts -join "|")) { return "没过（部件是 " + ($names -join ", ") + "）" }
        $xml = @{}
        foreach ($n in $names) {
            $reader = New-Object IO.StreamReader($zip.GetEntry($n).Open(), (New-Object Text.UTF8Encoding($false)))
            try { $doc = New-Object Xml.XmlDocument; $doc.LoadXml($reader.ReadToEnd()); $xml[$n] = $doc }
            catch { return "没过（" + $n + " 不是 XML：" + $_.Exception.Message + "）" }
            finally { $reader.Dispose() }
        }
        $root = $xml["word/document.xml"].DocumentElement
        if ($root.LocalName -ne "document" -or $root.NamespaceURI -ne $wordNs) { return "没过（document.xml 的根不对）" }
        foreach ($o in $xml["[Content_Types].xml"].DocumentElement.ChildNodes) {
            if ($o.LocalName -eq "Override" -and -not ($names -contains $o.GetAttribute("PartName").TrimStart("/"))) { return "没过（Override 指向不存在的部件）" }
        }
        $top = $xml["_rels/.rels"].DocumentElement.FirstChild.GetAttribute("Target")
        if (-not ($names -contains $top)) { return "没过（关系指向不存在的部件）" }
        foreach ($r in $xml["word/_rels/document.xml.rels"].DocumentElement.ChildNodes) {
            if (-not ($names -contains ("word/" + $r.GetAttribute("Target")))) { return "没过（关系指向不存在的部件）" }
        }
        return "通过"
    }
    finally { $zip.Dispose() }
}

function Test-Word([string]$docx) {
    $key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Winword.exe"
    if (-not (Test-Path -LiteralPath $key)) { return "没装" }
    $word = $null
    $doc = $null
    # Word started for automation stays running while any COM reference is alive: the ones already there are left alone
    $before = @(Get-CimInstance Win32_Process -Filter "Name='WINWORD.EXE'" | ForEach-Object { $_.ProcessId })
    try {
        $word = New-Object -ComObject Word.Application
        $word.Visible = $false
        $word.DisplayAlerts = 0
        # FileName, ConfirmConversions, ReadOnly, AddToRecentFiles
        $doc = $word.Documents.Open($docx, $false, $true, $false)
        $count = $doc.Paragraphs.Count
        $mode = $doc.CompatibilityMode
        $doc.Close(0)
        if ($mode -lt 15) { return "没过（兼容性模式 " + $mode + "）" }
        return "通过（" + $count + " 段）"
    }
    catch { return "没过（" + $_.Exception.Message + "）" }
    finally {
        if ($doc) { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($doc) }
        if ($word) { try { $word.Quit() } catch { }; [void][Runtime.InteropServices.Marshal]::ReleaseComObject($word) }
        [GC]::Collect(); [GC]::WaitForPendingFinalizers()
        # only an automation Word this check started, if it is still there after five seconds
        for ($k = 0; $k -lt 10; $k++) {
            $left = @(Get-CimInstance Win32_Process -Filter "Name='WINWORD.EXE'" |
                Where-Object { $before -notcontains $_.ProcessId -and $_.CommandLine -like '*/Automation*' })
            if ($left.Count -eq 0) { break }
            if ($k -eq 9) { $left | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } }
            Start-Sleep -Milliseconds 500
        }
    }
}

function Test-LibreOffice([string]$docx) {
    $soffice = @("C:\Program Files\LibreOffice\program\soffice.exe", "C:\Program Files (x86)\LibreOffice\program\soffice.exe") |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $soffice) { $found = Get-Command soffice.exe -ErrorAction SilentlyContinue; if ($found) { $soffice = $found.Source } }
    if (-not $soffice) { return "没装" }
    $out = Join-Path ([IO.Path]::GetTempPath()) ("check-docx-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $out | Out-Null
    try {
        & $soffice --headless --convert-to pdf --outdir $out $docx | Out-Null
        $pdf = Get-ChildItem -LiteralPath $out -Filter "*.pdf" | Select-Object -First 1
        if ($pdf -and $pdf.Length -gt 1024) { return "通过（PDF " + [math]::Round($pdf.Length / 1KB) + " KB）" }
        return "没过（没有转出大于 1 KB 的 PDF）"
    }
    catch { return "没过（" + $_.Exception.Message + "）" }
    finally { Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue }
}

$structure = try { Test-Structure $path } catch { "没过（" + $_.Exception.Message + "）" }
$word = Test-Word $path
$office = Test-LibreOffice $path
Write-Host ("结构：" + $structure + " / Word：" + $word + " / LibreOffice：" + $office)
$failed = -not $structure.StartsWith("通过") -or $word.StartsWith("没过") -or $office.StartsWith("没过")
if ($failed) { exit 1 } else { exit 0 }
