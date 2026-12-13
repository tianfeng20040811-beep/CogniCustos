<#
.SYNOPSIS
  Design 34, ruling 3: watch which remote endpoints CogniCustos connects to (table T15).

.DESCRIPTION
  Every 250 ms reads netstat -ano (TCP and TCPv6) for the CogniCustos process(es) and their child processes, and keeps one row per
  remote address and port: first seen, last seen, times seen. Writes net_<time>.csv into -Out when stopped (Ctrl+C, the
  -Seconds limit, or the -StopFile appearing). Only the endpoint is recorded, never any content; no packet capture.
  A connection shorter than the interval can be missed.

.EXAMPLE
  powershell -File net-watch.ps1 -Out .\results            # until Ctrl+C
  powershell -File net-watch.ps1 -Out .\results -Names CogniCustos,CogniCustos.Sample -StopFile .\stop.flag
#>
param(
    [string]$Out = '.',
    [string[]]$Names = @('CogniCustos'),
    [int]$IntervalMs = 250,
    [int]$Seconds = 0,
    [string]$StopFile = ''
)
$ErrorActionPreference = 'Stop'
# -File passes "a,b" as one string: split it here
$Names = @($Names | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
New-Item -ItemType Directory -Force $Out | Out-Null
$started = Get-Date
$file = Join-Path $Out ('net_' + $started.ToString('yyyyMMdd-HHmmss') + '.csv')
$seen = @{}
$watched = @{}
$polls = 0
$denied = 0
$ids = @()

function Get-Watched {
    $all = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name
    $ids = @($all | Where-Object { $Names -contains [IO.Path]::GetFileNameWithoutExtension($_.Name) } | ForEach-Object { [int]$_.ProcessId })
    $more = $true
    while ($more) {
        $more = $false
        foreach ($p in $all) {
            if ($ids -contains [int]$p.ParentProcessId -and -not ($ids -contains [int]$p.ProcessId)) { $ids += [int]$p.ProcessId; $more = $true }
        }
    }
    foreach ($p in $all) { if ($ids -contains [int]$p.ProcessId) { $script:watched[[int]$p.ProcessId] = $p.Name } }
    return $ids
}

function Write-Result {
    $rows = foreach ($k in $seen.Keys) { $seen[$k] }
    $rows = @($rows | Sort-Object first_seen)
    if ($rows.Count -eq 0) {
        'remote_address,remote_port,process,first_seen,last_seen,times_seen' | Set-Content -Encoding utf8 $file
    } else {
        $rows | Select-Object remote_address, remote_port, process, first_seen, last_seen, times_seen |
            Export-Csv -NoTypeInformation -Encoding utf8 $file
    }
    $names = ($watched.Values | Sort-Object -Unique) -join ' '
    $span = ((Get-Date) - $started).TotalMilliseconds
    "net-watch: $polls polls, asked every $IntervalMs ms, measured $([math]::Round($span / [math]::Max($polls, 1))) ms per poll, from $($started.ToString('HH:mm:ss')) to $((Get-Date).ToString('HH:mm:ss')); processes seen: $(if ($names) { $names } else { 'none' }); endpoints: $($rows.Count); reads refused: $denied"
    "wrote $file"
}

try {
    while ($true) {
        if ($Seconds -gt 0 -and ((Get-Date) - $started).TotalSeconds -ge $Seconds) { break }
        if ($StopFile -and (Test-Path $StopFile)) { break }
        $polls++
        if ($polls % 20 -eq 1 -or $ids.Count -eq 0) { $ids = Get-Watched }
        if ($ids.Count -gt 0) {
            try {
                # netstat -ano takes about 40 ms here; Get-NetTCPConnection about 1 s, too slow for 250 ms
                $conns = @(foreach ($proto in 'TCP', 'TCPv6') {
                        foreach ($line in (netstat -ano -p $proto)) {
                            $f = $line.Trim() -split '\s+'
                            if ($f.Count -lt 5 -or $f[0] -ne 'TCP') { continue }
                            $owner = 0
                            if (-not [int]::TryParse($f[4], [ref]$owner) -or -not ($ids -contains $owner)) { continue }
                            $cut = $f[2].LastIndexOf(':')
                            $addr = $f[2].Substring(0, $cut).Trim('[', ']')
                            if ($addr -in @('0.0.0.0', '::', '*')) { continue }
                            [pscustomobject]@{ RemoteAddress = $addr; RemotePort = [int]$f[2].Substring($cut + 1); OwningProcess = $owner }
                        }
                    })
                if ($LASTEXITCODE -ne 0) { $denied++ }
            } catch { $denied++; $conns = @() }
            $now = (Get-Date).ToString('HH:mm:ss.fff')
            foreach ($c in $conns) {
                $key = "$($c.RemoteAddress)|$($c.RemotePort)"
                if ($seen.ContainsKey($key)) { $seen[$key].last_seen = $now; $seen[$key].times_seen++ }
                else {
                    $seen[$key] = [pscustomobject]@{ remote_address = $c.RemoteAddress; remote_port = $c.RemotePort
                        process = $watched[$c.OwningProcess]; first_seen = $now; last_seen = $now; times_seen = 1 }
                }
            }
        }
        Start-Sleep -Milliseconds $IntervalMs
    }
}
finally { Write-Result }
