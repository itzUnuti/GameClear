# Measures startup, memory and idle CPU of a published executable, using a throw-away data folder.
param([Parameter(Mandatory)][string]$Exe, [string]$Out = 'benchmark.md', [int]$Seconds = 60, [int]$TraySeconds = 360)
$ErrorActionPreference = 'Stop'
$env:GAMECLEAR_DATA = Join-Path ([IO.Path]::GetTempPath()) ("gc-bench-" + [guid]::NewGuid())
$Exe = (Resolve-Path $Exe).Path

function Sample($p, [int]$Seconds) {
    Start-Sleep 15
    $p.Refresh(); $cpu = $p.TotalProcessorTime
    Start-Sleep $Seconds
    $p.Refresh()
    $private = (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($p.Id)").WorkingSetPrivate
    [pscustomobject]@{
        Cpu     = '{0:0.000} %' -f (($p.TotalProcessorTime - $cpu).TotalSeconds / $Seconds / [Environment]::ProcessorCount * 100)
        Private = '{0:0} MB' -f ($private / 1MB)
        Working = '{0:0} MB' -f ($p.WorkingSet64 / 1MB)
    }
}

$starts = 1..5 | ForEach-Object {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process $Exe -PassThru
    while ($p.MainWindowHandle -eq 0 -and $clock.Elapsed.TotalSeconds -lt 30) { Start-Sleep -Milliseconds 20; $p.Refresh() }
    $ms = $clock.ElapsedMilliseconds
    Stop-Process -Id $p.Id; $p.WaitForExit()
    $ms
}

$p = Start-Process $Exe -PassThru; $open = Sample $p $Seconds; Stop-Process -Id $p.Id; $p.WaitForExit()
$p = Start-Process $Exe -ArgumentList '--minimized' -PassThru; $hidden = Sample $p $TraySeconds; Stop-Process -Id $p.Id; $p.WaitForExit()

$os = (Get-CimInstance Win32_OperatingSystem).Caption
@"
Executable: $(Split-Path $Exe -Leaf)
Machine: $os, $([Environment]::ProcessorCount) logical processors, $((Get-Process).Count) processes running

| Measure | Window open | Tray only |
|---|---|---|
| CPU, average (open: $Seconds s, tray: $TraySeconds s) | $($open.Cpu) | $($hidden.Cpu) |
| Private working set | $($open.Private) | $($hidden.Private) |
| Total working set | $($open.Working) | $($hidden.Working) |

Time to main window, 5 launches (ms): $($starts -join ', ')
"@ | Set-Content $Out
Get-Content $Out
