# Tablet baseline over adb. Reads only, except: resets the gfxinfo counters, and -ColdStarts restarts the app.
# The panel must be open and connected before the run (see docs/custom/VALIDATION-1.0.md).
param(
    [Parameter(Mandatory)][string]$OutDir,
    [string]$Serial,
    [string]$Label = 'default',
    [int]$Reps = 3,
    [int]$WarmupSec = 60,
    [int]$WindowSec = 60,
    [int]$ColdStarts = 0,
    [int]$TraceSec = 0
)
$ErrorActionPreference = 'Stop'
$package = 'net.oxog.phonebox.deskpanel'
if (-not $Serial) {
    $devices = @(adb devices | Select-String '^(\S+)\s+device$' | ForEach-Object { $_.Matches[0].Groups[1].Value })
    if ($devices.Count -ne 1) { throw "Expected exactly one device, found $($devices.Count): pass -Serial" }
    $Serial = $devices[0]
}
function Sh([string]$command) { (adb -s $Serial shell $command) -join "`n" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
# a dozing screen renders nothing and reports no launch time: such a run would be worthless
if ((Sh 'dumpsys power') -notmatch 'mWakefulness=Awake') { throw 'The tablet screen is off: wake and unlock it first' }
# behind the lock screen the activity is never drawn: no launch time and no frames
if ((Sh 'dumpsys window') -match 'isKeyguardShowing=true') { throw 'The tablet is locked: unlock it first' }

function Get-PanelProcesses {
    # the app, its WebView renderer and the WebView provider services
    (Sh 'ps -A -o PID,NAME') -split "`n" | ForEach-Object {
        $pid_, $name = $_.Trim() -split '\s+', 2
        if ($name -eq $package -or $name -like 'com.android.webview*' -or $name -eq 'surfaceflinger' -or $name -like '*surfaceflinger') {
            [pscustomobject]@{ Pid = [int]$pid_; Name = $name }
        }
    }
}
function Get-Ticks($processes) {
    $ticks = @{}
    foreach ($p in $processes) {
        $stat = Sh "cat /proc/$($p.Pid)/stat 2>/dev/null"
        if ($stat) { $f = ($stat -replace '^.*\) ', '') -split ' '; $ticks[$p.Pid] = [long]$f[11] + [long]$f[12] }
    }
    $ticks
}
function Get-Number([string]$text, [string]$pattern) { if ($text -match $pattern) { [double]$Matches[1] } else { $null } }

[ordered]@{
    date = (Get-Date -Format s); label = $Label; model = (Sh 'getprop ro.product.model'); android = (Sh 'getprop ro.build.version.release')
    rom = (Sh 'getprop ro.lineage.version'); webview = (Sh 'dumpsys webviewupdate | grep -i current').Trim()
    version = (Sh "dumpsys package $package | grep -E 'versionName|lastUpdateTime'").Trim() -replace '\s+', ' '
    brightness = (Sh 'settings get system screen_brightness'); battery = (Sh 'dumpsys battery') -replace '\s+', ' '
    reps = $Reps; warmupSec = $WarmupSec; windowSec = $WindowSec
} | ConvertTo-Json | Set-Content (Join-Path $OutDir "conditions-$Label.json") -Encoding UTF8

if ($ColdStarts -gt 0) {
    $activity = ((Sh "cmd package resolve-activity --brief -c android.intent.category.LAUNCHER $package") -split "`n")[-1].Trim()
    $starts = foreach ($i in 1..$ColdStarts) {
        $null = Sh "am force-stop $package"; Start-Sleep -Seconds 5
        $result = Sh "am start -W -n $activity"
        Start-Sleep -Seconds 10
        [pscustomobject]@{ label = $Label; run = $i; totalTimeMs = (Get-Number $result 'TotalTime:\s*(\d+)'); waitTimeMs = (Get-Number $result 'WaitTime:\s*(\d+)') }
    }
    $starts | Export-Csv (Join-Path $OutDir "coldstart-$Label.csv") -NoTypeInformation
    $starts | Format-Table -AutoSize
}

if (-not (Sh "pidof $package")) { throw 'The panel app is not running: open it on the tablet first' }
Start-Sleep -Seconds $WarmupSec
$hz = [double](Sh 'getconf CLK_TCK')
$memory = @(); $cpu = @(); $frames = @()
foreach ($rep in 1..$Reps) {
    $processes = @(Get-PanelProcesses)
    $null = Sh "dumpsys gfxinfo $package reset"
    $t0 = Get-Ticks $processes
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Seconds $WindowSec
    $t1 = Get-Ticks $processes
    $seconds = $clock.Elapsed.TotalSeconds
    foreach ($p in $processes) {
        if ($t0.ContainsKey($p.Pid) -and $t1.ContainsKey($p.Pid)) {
            $cpu += [pscustomobject]@{ label = $Label; rep = $rep; process = $p.Name; pctOfOneCore = [Math]::Round(($t1[$p.Pid] - $t0[$p.Pid]) / $hz / $seconds * 100, 2) }
        }
        if ($p.Name -notlike '*surfaceflinger') {
            $info = Sh "dumpsys meminfo $($p.Pid)"
            Set-Content (Join-Path $OutDir "meminfo-$Label-$rep-$($p.Pid).txt") $info -Encoding UTF8
            $memory += [pscustomobject]@{ label = $Label; rep = $rep; process = $p.Name
                pssKB = (Get-Number $info 'TOTAL PSS:\s*(\d+)'); graphicsKB = (Get-Number $info 'Graphics:\s*(\d+)')
                javaHeapKB = (Get-Number $info 'Java Heap:\s*(\d+)'); nativeHeapKB = (Get-Number $info 'Native Heap:\s*(\d+)') }
        }
    }
    $gfx = Sh "dumpsys gfxinfo $package framestats"
    Set-Content (Join-Path $OutDir "gfxinfo-$Label-$rep.txt") $gfx -Encoding UTF8
    $total = Get-Number $gfx 'Total frames rendered:\s*(\d+)'
    $battery = Sh 'dumpsys battery'
    $frames += [pscustomobject]@{ label = $Label; rep = $rep; frames = $total; fps = [Math]::Round($total / $seconds, 2)
        jankyPct = (Get-Number $gfx 'Janky frames:\s*\d+ \(([\d.]+)%'); p50ms = (Get-Number $gfx '50th percentile:\s*(\d+)ms')
        p95ms = (Get-Number $gfx '95th percentile:\s*(\d+)ms'); p99ms = (Get-Number $gfx '99th percentile:\s*(\d+)ms')
        batteryLevel = (Get-Number $battery 'level:\s*(\d+)'); batteryTempC = (Get-Number $battery 'temperature:\s*(\d+)') / 10
        availableMB = [Math]::Round((Get-Number (Sh 'cat /proc/meminfo') 'MemAvailable:\s*(\d+)') / 1024, 0) }
}
$memory | Export-Csv (Join-Path $OutDir "memory-$Label.csv") -NoTypeInformation
$cpu | Export-Csv (Join-Path $OutDir "cpu-$Label.csv") -NoTypeInformation
$frames | Export-Csv (Join-Path $OutDir "frames-$Label.csv") -NoTypeInformation

if ($TraceSec -gt 0) {
    # one-shot atrace capture: nothing keeps tracing afterwards. (Perfetto records no ftrace data on this 3.18 kernel.)
    Set-Content (Join-Path $OutDir "trace-$Label.txt") (Sh "atrace -t $TraceSec sched freq idle gfx view wm") -Encoding UTF8
}
$memory | Format-Table -AutoSize
$cpu | Format-Table -AutoSize
$frames | Format-Table -AutoSize
