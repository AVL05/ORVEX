# Agent baseline on Windows: startup, idle / stream / process-list load, loopback latency. See tools/perf/README.md.
# Starts its OWN instance on a separate port with a fixture config and stops only that process.
# Pass the connected tablet serial in -IgnoreSerial so the instance never touches it.
param(
    [Parameter(Mandatory)][string]$AgentExe,
    [Parameter(Mandatory)][string]$OutDir,
    [string]$IgnoreSerial = '',
    [int]$Port = 18765,
    [int]$Reps = 3,
    [int]$WarmupSec = 30,
    [int]$DurationSec = 120,
    [int]$IntervalSec = 2,
    [int]$LatencyRequests = 1000,
    [int]$StartupRuns = 5,
    # folder holding dotnet-counters.exe / dotnet-trace.exe (dotnet tool install --tool-path): adds one profiled window
    [string]$DiagnosticsDir = '',
    # observe an agent that is already running (e.g. with the tablet connected): never started, queried or stopped
    [int]$AttachId = 0
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$fixtureDir = Join-Path $OutDir 'fixture'
New-Item -ItemType Directory -Force -Path $fixtureDir | Out-Null
$config = Join-Path $fixtureDir 'config.json'
$text = Get-Content (Join-Path $repo 'agent\PhoneBox.Agent\config.default.json') -Raw -Encoding UTF8
$ignored = if ($IgnoreSerial) { '"' + $IgnoreSerial + '"' } else { '' }
$text = $text -replace '"ignoredDeviceSerials"\s*:\s*\[\s*\]', ('"ignoredDeviceSerials": [' + $ignored + '], "pilotControls": { "startAdbServer": false }')
[IO.File]::WriteAllText($config, $text, (New-Object Text.UTF8Encoding $false))

if ($AttachId) { $StartupRuns = 0; $LatencyRequests = 0; $AgentExe = (Get-Process -Id $AttachId).Path }
elseif (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) { throw "Port $Port is already in use" }
$base = "http://127.0.0.1:$Port"
$logical = [Environment]::ProcessorCount
Add-Type -AssemblyName System.Net.Http
$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromSeconds(5)

function Start-Agent {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $AgentExe -ArgumentList '--port', $Port, '--config', "`"$config`"" -PassThru -WindowStyle Hidden
    while ($sw.Elapsed.TotalSeconds -lt 60) {
        if ($p.HasExited) { throw "Agent exited with code $($p.ExitCode)" }
        try { if ($http.GetAsync("$base/api/state").Result.IsSuccessStatusCode) { return @{ Process = $p; StartupMs = $sw.ElapsedMilliseconds } } } catch { }
        Start-Sleep -Milliseconds 25
    }
    Stop-Process -Id $p.Id -Force
    throw 'Agent did not answer within 60 s'
}
function Stop-Agent($p) {
    if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; $p.WaitForExit(10000) | Out-Null }
    Start-Sleep -Seconds 2
}
function Get-ContextSwitches($id) {
    $map = @{}
    foreach ($t in Get-CimInstance Win32_PerfRawData_PerfProc_Thread -Filter "IDProcess=$id") { $map[$t.IDThread] = [double]$t.ContextSwitchesPersec }
    $map
}
# only threads alive at both ends: a sum of totals goes backwards when a pool thread exits
function Get-ContextSwitchDelta($before, $after) {
    $sum = 0.0
    foreach ($id in $after.Keys) { $sum += $after[$id] - $(if ($before.ContainsKey($id)) { $before[$id] } else { 0 }) }
    $sum
}
function Get-Percentile([double[]]$values, [double]$p) {
    $sorted = $values | Sort-Object
    $i = [Math]::Ceiling($p / 100 * $sorted.Count) - 1
    [double]$sorted[[Math]::Max(0, $i)]
}

# --- conditions ---
$os = Get-CimInstance Win32_OperatingSystem
$conditions = [ordered]@{
    date = (Get-Date -Format s); os = "$($os.Caption) $($os.BuildNumber)"; cpu = (Get-CimInstance Win32_Processor).Name
    logical = $logical; ramGB = [Math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
    powerPlan = ((powercfg /getactivescheme) -replace '.*\((.*)\).*', '$1')
    onBattery = [bool](Get-CimInstance Win32_Battery | Where-Object BatteryStatus -eq 1)
    agentSha256 = (Get-FileHash $AgentExe -Algorithm SHA256).Hash.ToLower()
    claudeProcesses = @(Get-Process claude -ErrorAction SilentlyContinue).Count
    codexProcesses = @(Get-Process codex -ErrorAction SilentlyContinue).Count
    reps = $Reps; warmupSec = $WarmupSec; durationSec = $DurationSec; intervalSec = $IntervalSec
}
$conditions | ConvertTo-Json | Set-Content (Join-Path $OutDir 'conditions.json') -Encoding UTF8

# --- startup (run 1 may include single-file extraction and a cold file cache) ---
$startup = for ($i = 1; $i -le $StartupRuns; $i++) {
    $a = Start-Agent
    [pscustomobject]@{ run = $i; msToFirstState = $a.StartupMs }
    Stop-Agent $a.Process
}
$startup | Export-Csv (Join-Path $OutDir 'startup.csv') -NoTypeInformation

# --- load scenarios ---
$agent = if ($AttachId) { Get-Process -Id $AttachId } else { (Start-Agent).Process }
$samples = New-Object Collections.Generic.List[object]
$summary = New-Object Collections.Generic.List[object]
$stream = $null
try {
    Start-Sleep -Seconds $WarmupSec
    foreach ($rep in 1..$Reps) {
        $scenarios = if ($AttachId) { @('attached') } else { 'idle', 'stream', 'stream+procs' }
        foreach ($scenario in $scenarios) {
            $streamFile = Join-Path $OutDir "stream-$rep-$($scenario -replace '\+','-').sse"
            if ($scenario -like 'stream*') {
                $stream = Start-Process curl.exe -ArgumentList '-s', '-N', "$base/api/stream" -RedirectStandardOutput $streamFile -PassThru -WindowStyle Hidden
            }
            Start-Sleep -Seconds 10
            $agent.Refresh()
            $cpu0 = $agent.TotalProcessorTime.TotalMilliseconds
            $ctx0 = Get-ContextSwitches $agent.Id
            $io0 = Get-CimInstance Win32_Process -Filter "ProcessId=$($agent.Id)"
            $bytes0 = if ($stream) { (Get-Item $streamFile).Length } else { 0 }
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $lastCpu = $cpu0; $lastT = 0.0; $n = 0
            $rows = New-Object Collections.Generic.List[object]
            while ($clock.Elapsed.TotalSeconds -lt $DurationSec) {
                Start-Sleep -Seconds $IntervalSec
                if ($scenario -eq 'stream+procs') { $null = $http.GetAsync("$base/api/procs").Result.Content.ReadAsStringAsync().Result }
                $agent.Refresh()
                $now = $agent.TotalProcessorTime.TotalMilliseconds
                $t = $clock.Elapsed.TotalMilliseconds
                $row = [pscustomobject]@{
                    scenario = $scenario; rep = $rep; t = [Math]::Round($t / 1000, 1)
                    cpuPct = [Math]::Round(($now - $lastCpu) / ($t - $lastT) / $logical * 100, 3)
                    privateMB = [Math]::Round($agent.PrivateMemorySize64 / 1MB, 1)
                    workingSetMB = [Math]::Round($agent.WorkingSet64 / 1MB, 1)
                    threads = $agent.Threads.Count; handles = $agent.HandleCount
                    children = if ($n % 5 -eq 0) { (@(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($agent.Id)") | ForEach-Object Name) -join ' ' } else { $null }
                    systemCpuPct = if ($n % 5 -eq 0) { (Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'").PercentProcessorTime } else { $null }
                }
                $rows.Add($row); $samples.Add($row)
                $lastCpu = $now; $lastT = $t; $n++
            }
            $seconds = $clock.Elapsed.TotalSeconds
            $agent.Refresh()
            $io1 = Get-CimInstance Win32_Process -Filter "ProcessId=$($agent.Id)"
            $ctx1 = Get-ContextSwitches $agent.Id
            $bytes1 = if ($stream) { (Get-Item $streamFile).Length } else { 0 }
            $cpu = [double[]]($rows | ForEach-Object cpuPct)
            $sys = $rows | Where-Object { $null -ne $_.systemCpuPct } | Measure-Object systemCpuPct -Average
            $summary.Add([pscustomobject]@{
                scenario = $scenario; rep = $rep
                cpuMeanPct = [Math]::Round(($agent.TotalProcessorTime.TotalMilliseconds - $cpu0) / ($seconds * 1000) / $logical * 100, 3)
                cpuP95Pct = Get-Percentile $cpu 95
                cpuMaxPct = ($cpu | Measure-Object -Maximum).Maximum
                privateMB = [Math]::Round(($rows | Measure-Object privateMB -Average).Average, 1)
                workingSetMB = [Math]::Round(($rows | Measure-Object workingSetMB -Average).Average, 1)
                threadsMax = ($rows | Measure-Object threads -Maximum).Maximum
                handlesMax = ($rows | Measure-Object handles -Maximum).Maximum
                children = (($rows | ForEach-Object children | Where-Object { $_ } | ForEach-Object { $_ -split ' ' } | Sort-Object -Unique) -join ' ')
                contextSwitchesPerSec = [Math]::Round((Get-ContextSwitchDelta $ctx0 $ctx1) / $seconds, 0)
                ioReadKBPerSec = [Math]::Round(($io1.ReadTransferCount - $io0.ReadTransferCount) / 1KB / $seconds, 1)
                ioWriteKBPerSec = [Math]::Round(($io1.WriteTransferCount - $io0.WriteTransferCount) / 1KB / $seconds, 2)
                ioReadOpsPerSec = [Math]::Round(($io1.ReadOperationCount - $io0.ReadOperationCount) / $seconds, 1)
                streamKBPerSec = [Math]::Round(($bytes1 - $bytes0) / 1KB / $seconds, 2)
                systemCpuPct = [Math]::Round($sys.Average, 1)
            })
            if ($stream) { Stop-Process -Id $stream.Id -Force -ErrorAction SilentlyContinue; $stream.WaitForExit(5000) | Out-Null; $stream = $null; Remove-Item $streamFile -ErrorAction SilentlyContinue }
            $samples | Export-Csv (Join-Path $OutDir 'samples.csv') -NoTypeInformation
            $summary | Export-Csv (Join-Path $OutDir 'summary.csv') -NoTypeInformation
        }
    }

    # --- loopback latency over a kept-alive connection; paced so it measures the request, not a saturated server ---
    $paths = if ($LatencyRequests) { '/api/state', '/api/config', '/api/work', '/api/procs' } else { @() }
    $latency = foreach ($path in $paths) {
        foreach ($i in 1..20) { $null = $http.GetAsync("$base$path").Result.Content.ReadAsByteArrayAsync().Result }
        $ms = New-Object double[] $LatencyRequests
        $size = 0; $failed = 0
        foreach ($i in 0..($LatencyRequests - 1)) {
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $response = $http.GetAsync("$base$path").Result
            $body = $response.Content.ReadAsByteArrayAsync().Result
            $ms[$i] = $sw.Elapsed.TotalMilliseconds
            $size = $body.Length
            if (-not $response.IsSuccessStatusCode) { $failed++ }
            Start-Sleep -Milliseconds 15
        }
        [pscustomobject]@{ path = $path; n = $LatencyRequests; failed = $failed; bytes = $size
            p50ms = [Math]::Round((Get-Percentile $ms 50), 2); p95ms = [Math]::Round((Get-Percentile $ms 95), 2); p99ms = [Math]::Round((Get-Percentile $ms 99), 2) }
    }
    $latency | Export-Csv (Join-Path $OutDir 'latency.csv') -NoTypeInformation

    # attribution, with a stream client attached: allocation/GC counters, then sampled stacks (not at the same time)
    if ($DiagnosticsDir) {
        $streamFile = Join-Path $OutDir 'stream-diag.sse'
        $stream = Start-Process curl.exe -ArgumentList '-s', '-N', "$base/api/stream" -RedirectStandardOutput $streamFile -PassThru -WindowStyle Hidden
        & (Join-Path $DiagnosticsDir 'dotnet-counters.exe') collect -p $agent.Id --counters System.Runtime --refresh-interval 5 --duration 00:01:00 --format csv -o (Join-Path $OutDir 'counters.csv')
        & (Join-Path $DiagnosticsDir 'dotnet-trace.exe') collect -p $agent.Id --duration 00:01:00 -o (Join-Path $OutDir 'agent.nettrace')
        Stop-Process -Id $stream.Id -Force -ErrorAction SilentlyContinue; $stream.WaitForExit(5000) | Out-Null; $stream = $null
        Remove-Item $streamFile -ErrorAction SilentlyContinue
    }
}
finally {
    if ($stream) { Stop-Process -Id $stream.Id -Force -ErrorAction SilentlyContinue }
    if (-not $AttachId) { Stop-Agent $agent }
    $http.Dispose()
}
$startup | Format-Table -AutoSize
$summary | Format-Table scenario, rep, cpuMeanPct, cpuP95Pct, cpuMaxPct, privateMB, workingSetMB, threadsMax, handlesMax, contextSwitchesPerSec -AutoSize
$latency | Format-Table -AutoSize
